using Hotel.Api.Dtos;
using Hotel.Api.Errors;
using Hotel.Api.Extensions;
using Hotel.DAL.Data;
using Hotel.DAL.Entities;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Hotel.Api.Controllers;

[ApiController]
[Route("api/bookings")]
public class BookingsController : ControllerBase
{
    private readonly AppDbContext _db;

    public BookingsController(AppDbContext db)
    {
        _db = db;
    }

    [HttpGet]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<PagedResult<BookingListItemDto>>> GetAll([FromQuery] BookingQuery query, CancellationToken ct)
    {
        IQueryable<Booking> bookings = _db.Bookings;

        if (query.Status is not null)
        {
            bookings = bookings.Where(b => b.Status == query.Status);
        }

        if (query.GuestId is not null)
        {
            bookings = bookings.Where(b => b.GuestId == query.GuestId);
        }

        bookings = query.Desc
            ? bookings.OrderByDescending(b => b.CheckIn).ThenByDescending(b => b.Id)
            : bookings.OrderBy(b => b.CheckIn).ThenBy(b => b.Id);

        var page = await bookings
            .Select(b => new
            {
                b.Id,
                GuestName = b.Guest.FullName,
                b.CheckIn,
                b.CheckOut,
                RoomsCount = b.Rooms.Count,
                PricePerNight = b.Rooms.Sum(r => r.PricePerNight),
                b.Status,
            })
            .ToPagedResultAsync(query, ct);

        // Кількість ночей і сума рахуються в C#, бо різницю DateOnly SQLite не обчислює
        var items = page.Items
            .Select(b =>
            {
                var nights = b.CheckOut.DayNumber - b.CheckIn.DayNumber;
                return new BookingListItemDto(
                    b.Id, b.GuestName, b.CheckIn, b.CheckOut,
                    nights, b.RoomsCount, nights * b.PricePerNight, b.Status);
            })
            .ToList();

        return new PagedResult<BookingListItemDto>(items, page.Page, page.PageSize, page.TotalCount);
    }

    [HttpGet("{id:int}")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<BookingDetailsDto>> GetById(int id, CancellationToken ct)
    {
        return await LoadDetailsAsync(id, ct) ?? throw new NotFoundException("Бронювання", id);
    }

    [HttpPost]
    [ProducesResponseType(StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<BookingDetailsDto>> Create(CreateBookingDto dto, CancellationToken ct)
    {
        if (!await _db.Guests.AnyAsync(g => g.Id == dto.GuestId, ct))
        {
            throw new NotFoundException("Гість", dto.GuestId);
        }

        var booking = new Booking
        {
            GuestId = dto.GuestId,
            CheckIn = dto.CheckIn,
            CheckOut = dto.CheckOut,
            CreatedAt = DateTime.UtcNow,
            Status = BookingStatus.Booked,
        };
        _db.Bookings.Add(booking);
        await _db.SaveChangesAsync(ct);

        return CreatedAtAction(nameof(GetById), new { id = booking.Id }, await LoadDetailsAsync(booking.Id, ct));
    }

    [HttpPost("{id:int}/rooms")]
    [ProducesResponseType(StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<BookingRoomDto>> AddRoom(int id, AddBookingRoomDto dto, CancellationToken ct)
    {
        var booking = await FindBookingAsync(id, ct);
        EnsureRoomsEditable(booking);

        var room = await _db.Rooms
            .Include(r => r.RoomType)
            .FirstOrDefaultAsync(r => r.Id == dto.RoomId, ct)
            ?? throw new NotFoundException("Номер", dto.RoomId);

        if (await _db.BookingRooms.AnyAsync(l => l.BookingId == booking.Id && l.RoomId == room.Id, ct))
        {
            throw new ConflictException($"Номер {room.Number} уже додано в це бронювання");
        }

        // Ціна копіюється, щоб пізніша зміна в каталозі не впливала на бронювання
        var line = new BookingRoom
        {
            BookingId = booking.Id,
            RoomId = room.Id,
            GuestsCount = dto.GuestsCount,
            PricePerNight = room.PricePerNight,
        };
        _db.BookingRooms.Add(line);
        await _db.SaveChangesAsync(ct);

        return CreatedAtAction(nameof(GetById), new { id = booking.Id },
            new BookingRoomDto(line.Id, room.Id, room.Number, room.RoomType.Name, line.GuestsCount, line.PricePerNight));
    }

    [HttpPut("{id:int}/rooms/{lineId:int}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> UpdateRoom(int id, int lineId, UpdateBookingRoomDto dto, CancellationToken ct)
    {
        var booking = await FindBookingAsync(id, ct);
        EnsureRoomsEditable(booking);

        var line = await FindLineAsync(booking.Id, lineId, ct);
        line.GuestsCount = dto.GuestsCount;
        await _db.SaveChangesAsync(ct);
        return NoContent();
    }

    [HttpDelete("{id:int}/rooms/{lineId:int}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> RemoveRoom(int id, int lineId, CancellationToken ct)
    {
        var booking = await FindBookingAsync(id, ct);
        EnsureRoomsEditable(booking);

        var line = await FindLineAsync(booking.Id, lineId, ct);
        _db.BookingRooms.Remove(line);
        await _db.SaveChangesAsync(ct);
        return NoContent();
    }

    [HttpPost("{id:int}/check-in")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public Task<IActionResult> CheckIn(int id, CancellationToken ct) =>
        ChangeStatusAsync(id, BookingStatus.Booked, BookingStatus.CheckedIn, ct);

    [HttpPost("{id:int}/check-out")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public Task<IActionResult> CheckOut(int id, CancellationToken ct) =>
        ChangeStatusAsync(id, BookingStatus.CheckedIn, BookingStatus.CheckedOut, ct);

    [HttpPost("{id:int}/cancel")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public Task<IActionResult> Cancel(int id, CancellationToken ct) =>
        ChangeStatusAsync(id, BookingStatus.Booked, BookingStatus.Cancelled, ct);

    private async Task<BookingDetailsDto?> LoadDetailsAsync(int id, CancellationToken ct)
    {
        return await _db.Bookings
            .Where(b => b.Id == id)
            .Select(b => new BookingDetailsDto(
                b.Id, b.GuestId, b.Guest.FullName, b.CheckIn, b.CheckOut, b.CreatedAt, b.Status,
                b.Rooms
                    .OrderBy(l => l.Id)
                    .Select(l => new BookingRoomDto(
                        l.Id, l.RoomId, l.Room.Number, l.Room.RoomType.Name, l.GuestsCount, l.PricePerNight))
                    .ToList()))
            .FirstOrDefaultAsync(ct);
    }

    private async Task<Booking> FindBookingAsync(int id, CancellationToken ct)
    {
        return await _db.Bookings.FindAsync([id], ct)
            ?? throw new NotFoundException("Бронювання", id);
    }

    // Пошук за парою id, тому позиція іншого бронювання дає 404
    private async Task<BookingRoom> FindLineAsync(int bookingId, int lineId, CancellationToken ct)
    {
        return await _db.BookingRooms.FirstOrDefaultAsync(l => l.Id == lineId && l.BookingId == bookingId, ct)
            ?? throw new NotFoundException("Позиція бронювання", lineId);
    }

    private static void EnsureRoomsEditable(Booking booking)
    {
        if (booking.Status != BookingStatus.Booked)
        {
            throw new ConflictException(
                $"Номери можна змінювати лише в бронюванні зі статусом Booked, поточний статус {booking.Status}");
        }
    }

    private async Task<IActionResult> ChangeStatusAsync(
        int id, BookingStatus from, BookingStatus to, CancellationToken ct)
    {
        var booking = await FindBookingAsync(id, ct);
        if (booking.Status != from)
        {
            throw new ConflictException($"Перехід {booking.Status} → {to} недопустимий");
        }

        booking.Status = to;
        await _db.SaveChangesAsync(ct);
        return NoContent();
    }
}

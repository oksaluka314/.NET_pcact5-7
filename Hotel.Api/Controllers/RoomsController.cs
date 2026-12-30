using Hotel.Api.Auth;
using Hotel.Api.Dtos;
using Hotel.Api.Errors;
using Hotel.Api.Extensions;
using Hotel.DAL.Data;
using Hotel.DAL.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Hotel.Api.Controllers;

[ApiController]
[Route("api/rooms")]
[Authorize(Policy = Policies.AdminOnly)]
public class RoomsController : ControllerBase
{
    private readonly AppDbContext _db;

    public RoomsController(AppDbContext db)
    {
        _db = db;
    }

    [HttpGet]
    [AllowAnonymous]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<PagedResult<RoomListItemDto>>> GetAll([FromQuery] RoomQuery query, CancellationToken ct)
    {
        IQueryable<Room> rooms = _db.Rooms;

        if (query.RoomTypeId is not null)
        {
            rooms = rooms.Where(r => r.RoomTypeId == query.RoomTypeId);
        }

        if (query.MinCapacity is not null)
        {
            rooms = rooms.Where(r => r.Capacity >= query.MinCapacity);
        }

        rooms = (query.SortBy, query.Desc) switch
        {
            ("pricePerNight", false) => rooms.OrderBy(r => r.PricePerNight).ThenBy(r => r.Id),
            ("pricePerNight", true) => rooms.OrderByDescending(r => r.PricePerNight).ThenBy(r => r.Id),
            (_, true) => rooms.OrderByDescending(r => r.Floor).ThenBy(r => r.Number).ThenBy(r => r.Id),
            _ => rooms.OrderBy(r => r.Floor).ThenBy(r => r.Number).ThenBy(r => r.Id),
        };

        return await rooms
            .Select(r => new RoomListItemDto(
                r.Id, r.Number, r.RoomType.Name, r.Floor, r.PricePerNight, r.Capacity))
            .ToPagedResultAsync(query, ct);
    }

    [HttpGet("{id:int}")]
    [AllowAnonymous]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<RoomDetailsDto>> GetById(int id, CancellationToken ct)
    {
        var room = await _db.Rooms
            .Where(r => r.Id == id)
            .Select(r => new RoomDetailsDto(
                r.Id, r.Number, r.Floor, r.PricePerNight, r.Capacity, r.RoomTypeId, r.RoomType.Name))
            .FirstOrDefaultAsync(ct);

        return room ?? throw new NotFoundException("Номер", id);
    }

    [HttpPost]
    [ProducesResponseType(StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<RoomDto>> Create(SaveRoomDto dto, CancellationToken ct)
    {
        await EnsureRoomTypeExistsAsync(dto.RoomTypeId, ct);
        await EnsureNumberIsFreeAsync(dto.Number, null, ct);

        var room = new Room
        {
            RoomTypeId = dto.RoomTypeId,
            Number = dto.Number,
            Floor = dto.Floor,
            PricePerNight = dto.PricePerNight,
            Capacity = dto.Capacity,
        };
        _db.Rooms.Add(room);
        await _db.SaveChangesAsync(ct);

        return CreatedAtAction(nameof(GetById), new { id = room.Id }, room.ToDto());
    }

    [HttpPut("{id:int}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Update(int id, SaveRoomDto dto, CancellationToken ct)
    {
        var room = await FindRoomAsync(id, ct);
        await EnsureRoomTypeExistsAsync(dto.RoomTypeId, ct);
        await EnsureNumberIsFreeAsync(dto.Number, id, ct);

        room.RoomTypeId = dto.RoomTypeId;
        room.Number = dto.Number;
        room.Floor = dto.Floor;
        room.PricePerNight = dto.PricePerNight;
        room.Capacity = dto.Capacity;
        await _db.SaveChangesAsync(ct);
        return NoContent();
    }

    [HttpDelete("{id:int}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Delete(int id, CancellationToken ct)
    {
        var room = await FindRoomAsync(id, ct);
        if (await _db.BookingRooms.AnyAsync(b => b.RoomId == id, ct))
        {
            throw new ConflictException($"Номер {room.Number} не можна видалити, бо він є в бронюваннях");
        }

        _db.Rooms.Remove(room);
        await _db.SaveChangesAsync(ct);
        return NoContent();
    }

    private async Task<Room> FindRoomAsync(int id, CancellationToken ct)
    {
        return await _db.Rooms.FindAsync([id], ct)
            ?? throw new NotFoundException("Номер", id);
    }

    private async Task EnsureRoomTypeExistsAsync(int roomTypeId, CancellationToken ct)
    {
        if (!await _db.RoomTypes.AnyAsync(t => t.Id == roomTypeId, ct))
        {
            throw new NotFoundException("Тип номера", roomTypeId);
        }
    }

    // exceptId – номер, який зараз змінюється, його власний Number конфліктом не вважається
    private async Task EnsureNumberIsFreeAsync(string number, int? exceptId, CancellationToken ct)
    {
        if (await _db.Rooms.AnyAsync(r => r.Number == number && r.Id != exceptId, ct))
        {
            throw new ConflictException($"Номер кімнати {number} уже існує");
        }
    }
}

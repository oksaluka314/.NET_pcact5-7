using Hotel.Api.Dtos;
using Hotel.DAL.Data;
using Hotel.DAL.Entities;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Hotel.Api.Controllers;

[ApiController]
[Route("api/rooms")]
public class RoomsController : ControllerBase
{
    private readonly AppDbContext _db;

    public RoomsController(AppDbContext db)
    {
        _db = db;
    }

    [HttpGet]
    public async Task<ActionResult<List<RoomDto>>> GetAll(CancellationToken ct)
    {
        return await _db.Rooms
            .OrderBy(r => r.Floor)
            .ThenBy(r => r.Number)
            .Select(r => r.ToDto())
            .ToListAsync(ct);
    }

    [HttpGet("{id:int}")]
    public async Task<ActionResult<RoomDto>> GetById(int id, CancellationToken ct)
    {
        var room = await _db.Rooms.FindAsync([id], ct);
        return room is null ? NotFound() : room.ToDto();
    }

    [HttpPost]
    public async Task<ActionResult<RoomDto>> Create(SaveRoomDto dto, CancellationToken ct)
    {
        if (await _db.Rooms.AnyAsync(r => r.Number == dto.Number, ct))
        {
            return NumberConflict(dto.Number);
        }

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
    public async Task<IActionResult> Update(int id, SaveRoomDto dto, CancellationToken ct)
    {
        var room = await _db.Rooms.FindAsync([id], ct);
        if (room is null)
        {
            return NotFound();
        }

        // Сам номер, що змінюється, не враховується, інакше його не можна було б зберегти без зміни Number
        if (await _db.Rooms.AnyAsync(r => r.Number == dto.Number && r.Id != id, ct))
        {
            return NumberConflict(dto.Number);
        }

        room.RoomTypeId = dto.RoomTypeId;
        room.Number = dto.Number;
        room.Floor = dto.Floor;
        room.PricePerNight = dto.PricePerNight;
        room.Capacity = dto.Capacity;
        await _db.SaveChangesAsync(ct);
        return NoContent();
    }

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id, CancellationToken ct)
    {
        var room = await _db.Rooms.FindAsync([id], ct);
        if (room is null)
        {
            return NotFound();
        }

        _db.Rooms.Remove(room);
        await _db.SaveChangesAsync(ct);
        return NoContent();
    }

    private ConflictObjectResult NumberConflict(string number) =>
        Conflict($"Номер кімнати {number} уже існує");
}

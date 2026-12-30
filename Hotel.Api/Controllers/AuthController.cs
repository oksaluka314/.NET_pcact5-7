using Hotel.Api.Auth;
using Hotel.Api.Dtos;
using Hotel.Api.Errors;
using Hotel.DAL.Data;
using Hotel.DAL.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Hotel.Api.Controllers;

[ApiController]
[Route("api/auth")]
[AllowAnonymous]
public class AuthController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly IPasswordHasher<User> _hasher;
    private readonly TokenService _tokens;

    public AuthController(AppDbContext db, IPasswordHasher<User> hasher, TokenService tokens)
    {
        _db = db;
        _hasher = hasher;
        _tokens = tokens;
    }

    [HttpPost("register")]
    [ProducesResponseType(StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<MeDto>> Register(RegisterDto dto, CancellationToken ct)
    {
        var email = dto.Email.Trim().ToLowerInvariant();
        if (await _db.Users.AnyAsync(u => u.Email == email, ct))
        {
            throw new ConflictException($"Користувач з email {email} уже існує");
        }

        // Роль не приймається із запиту, інакше будь-хто міг би зареєструватися адміністратором
        var role = await _db.Roles.FirstAsync(r => r.Name == RoleNames.Customer, ct);
        var user = new User { Email = email, RoleId = role.Id, CreatedAt = DateTime.UtcNow };
        user.PasswordHash = _hasher.HashPassword(user, dto.Password);

        var guest = new Guest { FullName = dto.FullName.Trim(), Phone = dto.Phone, User = user };
        _db.Guests.Add(guest);
        await _db.SaveChangesAsync(ct);

        return Created("/api/me", new MeDto(user.Id, user.Email, role.Name, guest.Id, guest.FullName));
    }

    [HttpPost("login")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<TokenDto>> Login(LoginDto dto, CancellationToken ct)
    {
        var email = dto.Email.Trim().ToLowerInvariant();
        var user = await _db.Users
            .Include(u => u.Role)
            .FirstOrDefaultAsync(u => u.Email == email, ct);

        // Одне повідомлення на всі причини, щоб не підказувати, який email зареєстровано
        if (user is null
            || !user.IsActive
            || _hasher.VerifyHashedPassword(user, user.PasswordHash, dto.Password) == PasswordVerificationResult.Failed)
        {
            return Problem(
                statusCode: StatusCodes.Status401Unauthorized,
                title: "Не вдалося увійти",
                detail: "Неправильний email або пароль");
        }

        return _tokens.CreateToken(user);
    }
}

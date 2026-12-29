using System.ComponentModel.DataAnnotations;

namespace Hotel.Api.Dtos;

public record RoomTypeDto(int Id, string Name, string? Description);

public record SaveRoomTypeDto(
    [StringLength(100, MinimumLength = 2, ErrorMessage = "Назва має містити від 2 до 100 символів")] string Name,
    [StringLength(500, ErrorMessage = "Опис має містити до 500 символів")] string? Description);

namespace Hotel.Api.Dtos;

public record RoomTypeDto(int Id, string Name, string? Description);

public record SaveRoomTypeDto(string Name, string? Description);

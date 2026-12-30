using System.ComponentModel.DataAnnotations;
using Hotel.DAL.Entities;

namespace Hotel.Api.Dtos;

public record BookingListItemDto(
    int Id, string GuestName, DateOnly CheckIn, DateOnly CheckOut,
    int Nights, int RoomsCount, decimal TotalPrice, BookingStatus Status);

public record BookingRoomDto(
    int Id, int RoomId, string RoomNumber, string RoomTypeName, int GuestsCount, decimal PricePerNight);

public record BookingDetailsDto(
    int Id, int GuestId, string GuestName, DateOnly CheckIn, DateOnly CheckOut,
    DateTime CreatedAt, BookingStatus Status, List<BookingRoomDto> Rooms)
{
    public int Nights => CheckOut.DayNumber - CheckIn.DayNumber;
    public decimal TotalPrice => Nights * Rooms.Sum(r => r.PricePerNight);
}

public class BookingQuery : PageQuery
{
    public BookingStatus? Status { get; set; }
    public int? GuestId { get; set; }
    public bool Desc { get; set; } = true;
}

public record CreateBookingDto(
    [Range(1, int.MaxValue, ErrorMessage = "Вкажіть гостя")] int? GuestId,
    DateOnly CheckIn,
    DateOnly CheckOut) : IValidatableObject
{
    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (CheckIn == default)
        {
            yield return new ValidationResult("Вкажіть дату заїзду", [nameof(CheckIn)]);
        }

        if (CheckOut <= CheckIn)
        {
            yield return new ValidationResult(
                "Дата виїзду має бути пізніше за дату заїзду", [nameof(CheckOut)]);
        }
    }
}

public record AddBookingRoomDto(
    [Range(1, int.MaxValue, ErrorMessage = "Вкажіть номер")] int RoomId,
    [Range(1, 10, ErrorMessage = "Кількість гостей має бути від 1 до 10")] int GuestsCount);

public record UpdateBookingRoomDto(
    [Range(1, 10, ErrorMessage = "Кількість гостей має бути від 1 до 10")] int GuestsCount);

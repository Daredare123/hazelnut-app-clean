using System.ComponentModel.DataAnnotations;

namespace HazelnutVeb.Models;

public class ReservationCreateViewModel
{
    public int? ClientId { get; set; }

    [Display(Name = "Име на нов клиент")]
    public string? NewClientName { get; set; }

    [Display(Name = "Телефон")]
    public string? NewClientPhone { get; set; }

    [Display(Name = "Град")]
    public string? NewClientCity { get; set; }

    [Required(ErrorMessage = "Внеси количина.")]
    [Range(0.01, double.MaxValue, ErrorMessage = "Количината мора да биде поголема од 0.")]
    [Display(Name = "Количина (kg)")]
    public double Quantity { get; set; }

    [Required(ErrorMessage = "Избери датум.")]
    [DataType(DataType.Date)]
    [Display(Name = "Датум на преземање")]
    public DateTime Date { get; set; } = DateTime.Today;

    [Required]
    [Display(Name = "Артикл")]
    public string ProductType { get; set; } = HazelnutProductTypes.Roasted;

    public bool CanManageReservations { get; set; }

    public List<Client> Clients { get; set; } = new();
}

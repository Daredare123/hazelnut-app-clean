using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc.ModelBinding;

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

    [BindNever]
    public string ProductType { get; set; } = HazelnutProductTypes.Roasted;

    [BindNever]
    public string ProductName { get; set; } = "Печени лешници 500 g";

    [BindNever]
    public int ProductUnitWeightGrams { get; set; } = 500;

    [BindNever]
    public double ProductUnitPrice { get; set; } = 600;

    [BindNever]
    public double AvailableRoastedKg { get; set; }

    public double PricePerKg => ProductUnitWeightGrams > 0
        ? ProductUnitPrice / (ProductUnitWeightGrams / 1000d)
        : 0;

    public double TotalPrice => Quantity * PricePerKg;

    public bool CanManageReservations { get; set; }

    public List<Client> Clients { get; set; } = new();
}

using System.ComponentModel.DataAnnotations;

namespace HazelnutVeb.Models;

public class Product
{
    public int Id { get; set; }

    [Required, StringLength(160)]
    public string Name { get; set; } = string.Empty;

    [StringLength(80)]
    public string? Sku { get; set; }

    [Required, StringLength(30)]
    public string ProductType { get; set; } = HazelnutProductTypes.Roasted;

    [Range(1, 100000)]
    public int UnitWeightGrams { get; set; } = 500;

    [Range(0, 100000000)]
    public double PricePerUnit { get; set; }

    [StringLength(500)]
    public string? Description { get; set; }

    public bool IsActive { get; set; } = true;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public ICollection<Sale> Sales { get; set; } = new List<Sale>();

    public string ProductTypeDisplayName => HazelnutProductTypes.DisplayName(ProductType);
    public string UnitLabel => $"{UnitWeightGrams:N0} g";
}

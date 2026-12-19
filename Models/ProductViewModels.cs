using System.ComponentModel.DataAnnotations;

namespace HazelnutVeb.Models;

public class SaleCreateViewModel
{
    [Required(ErrorMessage = "Избери производ.")]
    public int ProductId { get; set; }

    [Range(1, 100000, ErrorMessage = "Внеси најмалку едно пакување.")]
    public int PackageCount { get; set; } = 1;

    [DataType(DataType.Date)]
    public DateTime Date { get; set; } = DateTime.Now;

    [StringLength(160)]
    public string? ClientName { get; set; }

    public List<Product> Products { get; set; } = new();
}

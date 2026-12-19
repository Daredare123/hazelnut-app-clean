using System;

namespace HazelnutVeb.Models
{
    public class Sale
    {
        public int Id { get; set; }
        public DateTime Date { get; set; }
        public double QuantityKg { get; set; }
        public double PricePerKg { get; set; }
        public double Total { get; set; }
        public string ClientName { get; set; }
        public string ProductType { get; set; } = HazelnutProductTypes.Roasted;
        public int? ProductId { get; set; }
        public int PackageCount { get; set; }
        public Product? Product { get; set; }
    }
}

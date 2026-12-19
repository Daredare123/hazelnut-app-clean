namespace HazelnutVeb.Models
{
    public class Inventory
    {
        public int Id { get; set; }
        public double TotalKg { get; set; }
        public double RawKg { get; set; }
        public double RoastedKg { get; set; }
        public double RawLowStockThresholdKg { get; set; } = 5;
        public double RoastedLowStockThresholdKg { get; set; } = 5;
        public double RawFiveWeightGrams { get; set; }
        public double RoastedFiveWeightGrams { get; set; }

        public void RecalculateTotal() => TotalKg = RawKg + RoastedKg;

        public double GetStock(string productType) =>
            productType == HazelnutProductTypes.Raw ? RawKg : RoastedKg;

        public double GetLowStockThreshold(string productType) =>
            productType == HazelnutProductTypes.Raw ? RawLowStockThresholdKg : RoastedLowStockThresholdKg;

        public void SetStock(string productType, double quantity)
        {
            if (productType == HazelnutProductTypes.Raw)
            {
                RawKg = quantity;
            }
            else
            {
                RoastedKg = quantity;
            }

            RecalculateTotal();
        }
    }

    public static class HazelnutProductTypes
    {
        public const string Raw = "Raw";
        public const string Roasted = "Roasted";

        public static string DisplayName(string productType) =>
            productType == Raw ? "Сурови лешници" : "Печени лешници";
    }
}

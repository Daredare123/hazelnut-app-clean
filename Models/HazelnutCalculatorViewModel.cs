namespace HazelnutVeb.Models;

public class HazelnutCalculatorViewModel
{
    public double RawQuantityKg { get; set; }
    public double RawFiveWeightGrams { get; set; }
    public double RoastedFiveWeightGrams { get; set; }
    public double? RoastedOutputKg { get; set; }
    public double? WeightLossPercent { get; set; }
    public string? ErrorMessage { get; set; }
}

namespace HazelnutVeb.Models;

public class AdminDashboardViewModel
{
    public DateTime Today { get; set; }
    public double TodayRevenue { get; set; }
    public double TodayQuantityKg { get; set; }
    public int TodaySalesCount { get; set; }

    public double TotalStockKg { get; set; }
    public double RawStockKg { get; set; }
    public double RoastedStockKg { get; set; }
    public double RawStockThresholdKg { get; set; }
    public double RoastedStockThresholdKg { get; set; }

    public int ActiveReservationsCount { get; set; }
    public double ReservedQuantityKg { get; set; }
    public int ActiveUsersCount { get; set; }
    public int InactiveUsersCount { get; set; }
    public int ActiveProductsCount { get; set; }

    public List<AdminAlertViewModel> Alerts { get; set; } = new();
    public List<AdminReservationSummaryViewModel> UpcomingReservations { get; set; } = new();
    public List<AdminSaleSummaryViewModel> RecentSales { get; set; } = new();
}

public class AdminAlertViewModel
{
    public string Title { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public string Icon { get; set; } = "bi-info-circle";
    public string Tone { get; set; } = "amber";
    public string? LinkText { get; set; }
    public string? LinkUrl { get; set; }
}

public class AdminReservationSummaryViewModel
{
    public int Id { get; set; }
    public string ClientName { get; set; } = string.Empty;
    public DateTime Date { get; set; }
    public double QuantityKg { get; set; }
    public string ProductType { get; set; } = HazelnutProductTypes.Roasted;
    public string Status { get; set; } = string.Empty;
}

public class AdminSaleSummaryViewModel
{
    public DateTime Date { get; set; }
    public string ClientName { get; set; } = string.Empty;
    public double QuantityKg { get; set; }
    public double Total { get; set; }
}

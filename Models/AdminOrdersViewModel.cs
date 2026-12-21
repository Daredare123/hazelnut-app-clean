namespace HazelnutVeb.Models;

public class AdminOrdersViewModel
{
    public List<Sale> Sales { get; set; } = new();
    public List<Reservation> Reservations { get; set; } = new();
}

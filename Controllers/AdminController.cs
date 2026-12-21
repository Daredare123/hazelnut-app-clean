using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using HazelnutVeb.Data;
using HazelnutVeb.Models;
using HazelnutVeb.Security;

namespace HazelnutVeb.Controllers
{
    [PermissionAuthorize(PermissionNames.UsersManage)]
    public class AdminController : Controller
    {
        private readonly AppDbContext _context;

        public AdminController(AppDbContext context)
        {
            _context = context;
        }

        public async Task<IActionResult> Index()
        {
            // Sales are stored as PostgreSQL timestamptz values, so query using UTC boundaries.
            var today = DateTime.UtcNow.Date;
            var tomorrow = today.AddDays(1);
            var model = new AdminDashboardViewModel { Today = today };

            try
            {
                var todaySales = _context.Sales
                    .AsNoTracking()
                    .Where(sale => sale.Date >= today && sale.Date < tomorrow);
                model.TodaySalesCount = await todaySales.CountAsync();
                model.TodayRevenue = await todaySales.Select(sale => (double?)sale.Total).SumAsync() ?? 0;
                model.TodayQuantityKg = await todaySales.Select(sale => (double?)sale.QuantityKg).SumAsync() ?? 0;

                var inventory = await _context.Inventory.AsNoTracking().OrderBy(item => item.Id).FirstOrDefaultAsync();
                if (inventory != null)
                {
                    model.TotalStockKg = inventory.TotalKg;
                    model.RawStockKg = inventory.RawKg;
                    model.RoastedStockKg = inventory.RoastedKg;
                    model.RawStockThresholdKg = inventory.RawLowStockThresholdKg;
                    model.RoastedStockThresholdKg = inventory.RoastedLowStockThresholdKg;
                }

                var activeReservations = _context.Reservations
                    .AsNoTracking()
                    .Where(reservation => reservation.Status == "Pending" || reservation.Status == "Approved");
                model.ActiveReservationsCount = await activeReservations.CountAsync();
                model.ReservedQuantityKg = await activeReservations.Select(reservation => (double?)reservation.Quantity).SumAsync() ?? 0;

                model.ActiveUsersCount = await _context.Users.CountAsync(user => user.IsActive);
                model.InactiveUsersCount = await _context.Users.CountAsync(user => !user.IsActive);
                model.ActiveProductsCount = await _context.Products.CountAsync(product => product.IsActive);

                var upcomingReservations = await _context.Reservations
                    .AsNoTracking()
                    .Include(reservation => reservation.Client)
                    .Where(reservation => reservation.Status == "Pending" || reservation.Status == "Approved")
                    .OrderBy(reservation => reservation.Date)
                    .Take(5)
                    .ToListAsync();
                model.UpcomingReservations = upcomingReservations.Select(reservation => new AdminReservationSummaryViewModel
                {
                    Id = reservation.Id,
                    ClientName = reservation.Client?.Name ?? "Непознат клиент",
                    Date = reservation.Date,
                    QuantityKg = reservation.Quantity,
                    ProductType = reservation.ProductType,
                    Status = reservation.Status
                }).ToList();

                var recentSales = await _context.Sales
                    .AsNoTracking()
                    .OrderByDescending(sale => sale.Date)
                    .Take(5)
                    .ToListAsync();
                model.RecentSales = recentSales.Select(sale => new AdminSaleSummaryViewModel
                {
                    Date = sale.Date,
                    ClientName = string.IsNullOrWhiteSpace(sale.ClientName) ? "Готовинска продажба" : sale.ClientName,
                    QuantityKg = sale.QuantityKg,
                    Total = sale.Total
                }).ToList();

                BuildAlerts(model);
            }
            catch (Exception)
            {
                model.Alerts.Add(new AdminAlertViewModel
                {
                    Title = "Провери ја конекцијата",
                    Description = "Некои податоци моментално не се достапни. Освежи ја страницата повторно.",
                    Icon = "bi-cloud-slash",
                    Tone = "red"
                });
            }

            return View(model);
        }

        [HttpGet]
        public async Task<IActionResult> Orders()
        {
            var model = new AdminOrdersViewModel
            {
                Sales = await _context.Sales
                    .AsNoTracking()
                    .Include(sale => sale.Product)
                    .OrderByDescending(sale => sale.Date)
                    .ToListAsync(),
                Reservations = await _context.Reservations
                    .AsNoTracking()
                    .Include(reservation => reservation.Client)
                    .OrderByDescending(reservation => reservation.Date)
                    .ToListAsync()
            };

            return View(model);
        }

        private static void BuildAlerts(AdminDashboardViewModel model)
        {
            if (model.RawStockKg <= model.RawStockThresholdKg)
            {
                model.Alerts.Add(new AdminAlertViewModel
                {
                    Title = "Ниска залиха на сурови лешници",
                    Description = $"Останати се {model.RawStockKg:N2} kg од минимални {model.RawStockThresholdKg:N2} kg.",
                    Icon = "bi-exclamation-triangle-fill",
                    Tone = "amber",
                    LinkText = "Отвори залиха",
                    LinkUrl = "/Inventory/Update"
                });
            }

            if (model.RoastedStockKg <= model.RoastedStockThresholdKg)
            {
                model.Alerts.Add(new AdminAlertViewModel
                {
                    Title = "Ниска залиха на печени лешници",
                    Description = $"Останати се {model.RoastedStockKg:N2} kg од минимални {model.RoastedStockThresholdKg:N2} kg.",
                    Icon = "bi-exclamation-triangle-fill",
                    Tone = "amber",
                    LinkText = "Отвори залиха",
                    LinkUrl = "/Inventory/Update"
                });
            }

            if (model.ActiveReservationsCount > 0)
            {
                model.Alerts.Add(new AdminAlertViewModel
                {
                    Title = $"{model.ActiveReservationsCount} активни резервации",
                    Description = $"Вкупно {model.ReservedQuantityKg:N2} kg се резервирани за клиенти.",
                    Icon = "bi-calendar2-check-fill",
                    Tone = "blue",
                    LinkText = "Прегледај",
                    LinkUrl = "/Reservations/Index"
                });
            }

            if (model.InactiveUsersCount > 0)
            {
                model.Alerts.Add(new AdminAlertViewModel
                {
                    Title = $"{model.InactiveUsersCount} деактивирани корисници",
                    Description = "Провери дали сè уште треба да им биде блокиран пристапот.",
                    Icon = "bi-person-slash",
                    Tone = "purple",
                    LinkText = "Управувај",
                    LinkUrl = "/Users/Index"
                });
            }

            if (model.Alerts.Count == 0)
            {
                model.Alerts.Add(new AdminAlertViewModel
                {
                    Title = "Сè е во ред",
                    Description = "Нема критични задачи за администраторот во овој момент.",
                    Icon = "bi-check-circle-fill",
                    Tone = "green"
                });
            }
        }
    }
}

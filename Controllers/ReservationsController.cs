using System;
using System.Linq;
using System.Threading.Tasks;
using System.Security.Claims;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using HazelnutVeb.Data;
using HazelnutVeb.Models;
using HazelnutVeb.Services;
using HazelnutVeb.Security;

namespace HazelnutVeb.Controllers
{
    [PermissionAuthorize(PermissionNames.ReservationsView)]
    public class ReservationsController : Controller
    {
        private readonly AppDbContext _context;
        private readonly NotificationService _notificationService;
        private readonly EmailService _emailService;
        private readonly PushNotificationService _pushNotificationService;

        public ReservationsController(AppDbContext context, NotificationService notificationService, EmailService emailService, PushNotificationService pushNotificationService)
        {
            _context = context;
            _notificationService = notificationService;
            _emailService = emailService;
            _pushNotificationService = pushNotificationService;
        }

        public async Task<IActionResult> Index()
        {
            try
            {
                var query = _context.Reservations
                    .Include(r => r.Client)
                    .AsQueryable();

                var email = CurrentEmail();
                if (!CanManageReservations())
                {
                    query = query.Where(r => r.Client != null && r.Client.Email == email);
                }

                var reservations = await query
                    .OrderByDescending(r => r.Date)
                    .ToListAsync() ?? new List<Reservation>();
                return View(reservations);
            }
            catch (Exception)
            {
                return View(new List<Reservation>());
            }
        }

        [PermissionAuthorize(PermissionNames.ReservationsCreate)]
        public IActionResult MyOrders()
        {
            return View();
        }

        [PermissionAuthorize(PermissionNames.ReservationsCreate)]
        public async Task<IActionResult> Create()
        {
            var model = new ReservationCreateViewModel
            {
                Date = DateTime.Today,
                CanManageReservations = CanManageReservations()
            };
            await LoadClientsAsync(model);
            await LoadReservationProductAsync(model);
            return View(model);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [PermissionAuthorize(PermissionNames.ReservationsCreate)]
        public async Task<IActionResult> Create(ReservationCreateViewModel model)
        {
            model.CanManageReservations = CanManageReservations();
            await LoadClientsAsync(model);
            await LoadReservationProductAsync(model);

            var email = CurrentEmail();
            if (string.IsNullOrEmpty(email))
            {
                ModelState.AddModelError("", "Не можевме да ја потврдиме најавата.");
                return View(model);
            }

            Client? client = null;
            if (CanManageReservations())
            {
                if (model.ClientId.HasValue)
                {
                    client = await _context.Clients.FirstOrDefaultAsync(item => item.Id == model.ClientId.Value);
                    if (client == null)
                    {
                        ModelState.AddModelError(nameof(model.ClientId), "Избраниот клиент не постои.");
                    }
                }
                else if (!string.IsNullOrWhiteSpace(model.NewClientName))
                {
                    client = new Client
                    {
                        Name = model.NewClientName.Trim(),
                        Phone = string.IsNullOrWhiteSpace(model.NewClientPhone) ? "Unknown" : model.NewClientPhone.Trim(),
                        City = string.IsNullOrWhiteSpace(model.NewClientCity) ? "Unknown" : model.NewClientCity.Trim()
                    };
                }
                else
                {
                    ModelState.AddModelError(nameof(model.ClientId), "Избери постоечки клиент или внеси име на нов клиент.");
                }
            }
            else
            {
                client = await _context.Clients.FirstOrDefaultAsync(c => c.Email == email);
                if (client == null)
                {
                    client = new Client
                    {
                        Email = email,
                        Name = User.Identity?.Name ?? email,
                        Phone = "Unknown",
                        City = "Unknown"
                    };
                }
            }

            if (!ModelState.IsValid || client == null)
            {
                return View(model);
            }

            try
            {
                // Reservations are intentionally limited to the standard roasted 500g product.
                model.ProductType = HazelnutProductTypes.Roasted;

                var reservation = new Reservation
                {
                    ClientId = client.Id,
                    Quantity = model.Quantity,
                    ProductType = model.ProductType,
                    PricePerKg = model.PricePerKg,
                    Total = model.TotalPrice,
                    Date = DateTime.SpecifyKind(model.Date == DateTime.MinValue ? DateTime.Today : model.Date, DateTimeKind.Utc),
                    // Admin reservations are already confirmed because they were entered after the phone call.
                    Status = CanManageReservations() ? "Approved" : "Pending"
                };

                var inventory = await _context.Inventory.FirstOrDefaultAsync();
                if (inventory == null)
                {
                    inventory = new Inventory { TotalKg = 0, RawLowStockThresholdKg = 5, RoastedLowStockThresholdKg = 5 };
                    _context.Inventory.Add(inventory);
                    await _context.SaveChangesAsync();
                }

                var currentStock = inventory.GetStock(reservation.ProductType);
                if (reservation.Quantity > currentStock)
                {
                    ModelState.AddModelError(nameof(model.Quantity), $"Нема доволно {HazelnutProductTypes.DisplayName(reservation.ProductType).ToLowerInvariant()}. Моментално: {currentStock:N2} kg");
                    return View(model);
                }

                if (client.Id == 0)
                {
                    _context.Clients.Add(client);
                }

                _context.Reservations.Add(reservation);
                
                inventory.SetStock(reservation.ProductType, currentStock - reservation.Quantity);
                _context.Update(inventory);
                
                await _context.SaveChangesAsync();

                if (!CanManageReservations())
                {
                    try
                    {
                        var user = await _context.Users.FirstOrDefaultAsync(u => u.Email == email);
                        var fullName = user?.FullName ?? client.Name;

                        var admins = await _context.Users
                            .Where(u => u.Role == "Admin" && u.Email != email)
                            .ToListAsync();

                        foreach (var admin in admins)
                        {
                            if (!string.IsNullOrEmpty(admin.Email))
                            {
                                await _emailService.SendEmailAsync(
                                    admin.Email,
                                    "Нова резервација",
                                    $"Имате нова резервација.\n\nКлиент: {fullName}\nКоличина: {reservation.Quantity} кг\nДатум: {reservation.Date:dd.MM.yyyy}\n\nНајавете се во системот за да ја прегледате."
                                );
                            }

                            if (!string.IsNullOrEmpty(admin.FcmToken))
                            {
                                await _pushNotificationService.SendAsync(
                                    admin.FcmToken,
                                    "Нова резервација",
                                    "Имате нова резервација."
                                );
                            }
                        }
                    }
                    catch (Exception ex)
                    {
                        Console.WriteLine($"Error sending admin notification emails: {ex.Message}");
                    }
                }

                if (inventory.GetStock(reservation.ProductType) <= inventory.GetLowStockThreshold(reservation.ProductType))
                {
                    await _notificationService.SendLowInventoryNotification(
                        inventory.GetStock(reservation.ProductType),
                        HazelnutProductTypes.DisplayName(reservation.ProductType),
                        inventory.GetLowStockThreshold(reservation.ProductType));

                    await _pushNotificationService.SendToAdminsAsync(
                        "Ниско ниво на залиха",
                        $"{HazelnutProductTypes.DisplayName(reservation.ProductType)}: {inventory.GetStock(reservation.ProductType):N2} kg.");
                }

                TempData["PackagingAnimation"] = "reservation";
                return RedirectToAction(nameof(Index));
            }
            catch (Exception ex)
            {
                ModelState.AddModelError("", ex.InnerException?.Message ?? ex.Message);
                return View(model);
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [PermissionAuthorize(PermissionNames.ReservationsManage)]
        public async Task<IActionResult> Approve(int id)
        {
            var reservation = await _context.Reservations.Include(r => r.Client).FirstOrDefaultAsync(r => r.Id == id);
            if (reservation == null || reservation.Status != "Pending") return NotFound();

            reservation.Status = "Approved";
            _context.Update(reservation);
            await _context.SaveChangesAsync();

            if (!string.IsNullOrEmpty(reservation.Client?.Email))
            {
                try
                {
                    var user = await _context.Users.FirstOrDefaultAsync(u => u.Email == reservation.Client.Email);
                    var fullName = user?.FullName ?? reservation.Client.Name;

                    await _emailService.SendEmailAsync(
                        reservation.Client.Email, 
                        "Вашата резервација е прифатена", 
                        $"Почитуван/а {fullName},\n\nВашата резервација од {reservation.Quantity} кг за датум {reservation.Date:dd.MM.yyyy} е успешно прифатена.\n\nВи благодариме."
                    );

                    if (!string.IsNullOrEmpty(user?.FcmToken))
                    {
                        await _pushNotificationService.SendAsync(
                            user.FcmToken, 
                            "Резервацијата е прифатена", 
                            "Вашата резервација е успешно прифатена."
                        );
                    }
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"Error sending approval email: {ex.Message}");
                }
            }

            return RedirectToAction(nameof(Index));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [PermissionAuthorize(PermissionNames.ReservationsManage)]
        public async Task<IActionResult> Reject(int id)
        {
            var reservation = await _context.Reservations.Include(r => r.Client).FirstOrDefaultAsync(r => r.Id == id);
            if (reservation == null || reservation.Status != "Pending") return NotFound();

            reservation.Status = "Rejected";

            var inventory = await _context.Inventory.FirstOrDefaultAsync();
            if (inventory != null)
            {
                var productType = reservation.ProductType == HazelnutProductTypes.Raw
                    ? HazelnutProductTypes.Raw
                    : HazelnutProductTypes.Roasted;
                inventory.SetStock(productType, inventory.GetStock(productType) + reservation.Quantity);
                _context.Update(inventory);
            }

            _context.Update(reservation);
            await _context.SaveChangesAsync();

            if (!string.IsNullOrEmpty(reservation.Client?.Email))
            {
                try
                {
                    var user = await _context.Users.FirstOrDefaultAsync(u => u.Email == reservation.Client.Email);
                    var fullName = user?.FullName ?? reservation.Client.Name;

                    await _emailService.SendEmailAsync(
                        reservation.Client.Email, 
                        "Вашата резервација е одбиена", 
                        $"Почитуван/а {fullName},\n\nЗа жал, вашата резервација од {reservation.Quantity} кг за датум {reservation.Date:dd.MM.yyyy} не можеме да ја реализираме.\n\nВе молиме контактирајте не за повеќе информации."
                    );

                    if (!string.IsNullOrEmpty(user?.FcmToken))
                    {
                        await _pushNotificationService.SendAsync(
                            user.FcmToken, 
                            "Резервацијата е одбиена", 
                            "Жалиме, вашата резервација е одбиена."
                        );
                    }
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"Error sending rejection email: {ex.Message}");
                }
            }

            return RedirectToAction(nameof(Index));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [PermissionAuthorize(PermissionNames.ReservationsManage)]
        public async Task<IActionResult> Complete(int id, double pricePerKg)
        {
            try
            {
                var reservation = await _context.Reservations.Include(r => r.Client).FirstOrDefaultAsync(r => r.Id == id);
                if (reservation == null || reservation.Status != "Approved")
                {
                    return NotFound();
                }

                reservation.Status = "Completed";
                _context.Update(reservation);

                var sale = new Sale
                {
                    Date = DateTime.UtcNow,
                    QuantityKg = reservation.Quantity,
                    PricePerKg = pricePerKg,
                    Total = reservation.Quantity * pricePerKg,
                    ClientName = reservation.Client?.Email ?? "Unknown",
                    ProductType = reservation.ProductType
                };

                _context.Sales.Add(sale);
                _context.Entry(sale).Property("ClientId").CurrentValue = reservation.ClientId;

                await _context.SaveChangesAsync();

                TempData["PackagingAnimation"] = "sale";
                return RedirectToAction(nameof(Index));
            }
            catch (Exception)
            {
                return RedirectToAction(nameof(Index));
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [PermissionAuthorize(PermissionNames.ReservationsManage)]
        public async Task<IActionResult> Cancel(int id, string? returnUrl = null)
        {
            try
            {
                var reservation = await _context.Reservations.FirstOrDefaultAsync(r => r.Id == id);
                if (reservation == null || (reservation.Status != "Pending" && reservation.Status != "Approved"))
                {
                    return NotFound();
                }

                reservation.Status = "Cancelled";
                _context.Update(reservation);

                var inventory = await _context.Inventory.FirstOrDefaultAsync();
                if (inventory == null)
                {
                    inventory = new Inventory { TotalKg = 0, RawLowStockThresholdKg = 5, RoastedLowStockThresholdKg = 5 };
                    _context.Inventory.Add(inventory);
                }

                var productType = reservation.ProductType == HazelnutProductTypes.Raw
                    ? HazelnutProductTypes.Raw
                    : HazelnutProductTypes.Roasted;
                inventory.SetStock(productType, inventory.GetStock(productType) + reservation.Quantity);
                _context.Update(inventory);

                await _context.SaveChangesAsync();

                TempData["AdminActionSuccess"] = "Резервацијата е сторнирана и залихата е вратена.";
                return Url.IsLocalUrl(returnUrl) ? Redirect(returnUrl) : RedirectToAction(nameof(Index));
            }
            catch (Exception)
            {
                return Url.IsLocalUrl(returnUrl) ? Redirect(returnUrl) : RedirectToAction(nameof(Index));
            }
        }

        private bool CanManageReservations() => User.HasClaim("permission", PermissionNames.ReservationsManage);

        private string? CurrentEmail() => User.FindFirstValue(ClaimTypes.Email);

        private async Task LoadClientsAsync(ReservationCreateViewModel model)
        {
            if (CanManageReservations())
            {
                model.Clients = await _context.Clients
                    .AsNoTracking()
                    .OrderBy(client => client.Name)
                    .ToListAsync();
            }
        }

        private async Task LoadReservationProductAsync(ReservationCreateViewModel model)
        {
            var product = await _context.Products
                .AsNoTracking()
                .Where(item => item.IsActive && item.ProductType == HazelnutProductTypes.Roasted)
                .OrderBy(item => item.Sku == "ROASTED-500" ? 0 : 1)
                .ThenBy(item => item.UnitWeightGrams == 500 ? 0 : 1)
                .ThenBy(item => item.Name)
                .FirstOrDefaultAsync();

            if (product != null)
            {
                model.ProductName = product.Name;
                model.ProductUnitWeightGrams = product.UnitWeightGrams;
                model.ProductUnitPrice = product.PricePerUnit > 0 ? product.PricePerUnit : 600;
            }

            var inventory = await _context.Inventory
                .AsNoTracking()
                .OrderBy(item => item.Id)
                .FirstOrDefaultAsync();
            model.AvailableRoastedKg = inventory?.RoastedKg ?? 0;
        }
    }
}

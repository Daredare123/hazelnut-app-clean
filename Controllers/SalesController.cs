using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using HazelnutVeb.Data;
using HazelnutVeb.Models;
using HazelnutVeb.Services;
using HazelnutVeb.Security;

namespace HazelnutVeb.Controllers
{
    [PermissionAuthorize(PermissionNames.SalesView)]
    public class SalesController : Controller
    {
        private readonly AppDbContext _context;
        private readonly NotificationService _notificationService;

        public SalesController(AppDbContext context, NotificationService notificationService)
        {
            _context = context;
            _notificationService = notificationService;
        }

        public async Task<IActionResult> Index()
        {
            try
            {
                var sales = await _context.Sales.ToListAsync() ?? new List<Sale>();
                return View(sales);
            }
            catch (Exception)
            {
                return View(new List<Sale>());
            }
        }

        [PermissionAuthorize(PermissionNames.SalesManage)]
        public IActionResult Create()
        {
            return View(new Sale { Date = DateTime.Now });
        }

        [HttpPost]
        [PermissionAuthorize(PermissionNames.SalesManage)]
        public async Task<IActionResult> Create(Sale sale)
        {
            if (!ModelState.IsValid)
            {
                return View(sale);
            }

            try 
            {
                // Fetch Inventory (create if not exists, but should exist from Program.cs)
                var inventory = await _context.Inventory.FirstOrDefaultAsync();
                if (inventory == null)
                {
                    inventory = new Inventory { TotalKg = 0, RawLowStockThresholdKg = 5, RoastedLowStockThresholdKg = 5 };
                    _context.Inventory.Add(inventory);
                    await _context.SaveChangesAsync();
                }

                sale.ProductType = sale.ProductType == HazelnutProductTypes.Raw
                    ? HazelnutProductTypes.Raw
                    : HazelnutProductTypes.Roasted;

                // Inventory Validation
                var currentStock = inventory.GetStock(sale.ProductType);
                if (sale.QuantityKg > currentStock)
                {
                    ModelState.AddModelError("QuantityKg", $"Нема доволно {HazelnutProductTypes.DisplayName(sale.ProductType).ToLowerInvariant()}. Моментално: {currentStock:N2} kg");
                    return View(sale);
                }

                // Calculate Total safely
                sale.Total = sale.QuantityKg * sale.PricePerKg;

                // Ensure Date is safely handled for PostgreSQL mapped UTC
                if (sale.Date != DateTime.MinValue)
                {
                    sale.Date = DateTime.SpecifyKind(sale.Date, DateTimeKind.Utc);
                }
                else 
                {
                    sale.Date = DateTime.UtcNow;
                }

                // Add Sale
                _context.Sales.Add(sale);
                
                // Update Inventory
                inventory.SetStock(sale.ProductType, currentStock - sale.QuantityKg);
                _context.Update(inventory);
                
                await _context.SaveChangesAsync();

                if (inventory.GetStock(sale.ProductType) <= inventory.GetLowStockThreshold(sale.ProductType))
                {
                    await _notificationService.SendLowInventoryNotification(
                        inventory.GetStock(sale.ProductType),
                        HazelnutProductTypes.DisplayName(sale.ProductType),
                        inventory.GetLowStockThreshold(sale.ProductType));
                }

                return RedirectToAction(nameof(Index));
            }
            catch (Exception ex)
            {
                ModelState.AddModelError("", ex.InnerException?.Message ?? ex.Message);
                return View(sale);
            }
        }

        [HttpPost]
        [PermissionAuthorize(PermissionNames.SalesManage)]
        public async Task<IActionResult> Delete(int id)
        {
            try
            {
                var sale = await _context.Sales.FirstOrDefaultAsync(s => s.Id == id);
                if (sale != null)
                {
                    var inventory = await _context.Inventory.FirstOrDefaultAsync();
                    if (inventory == null)
                    {
                        inventory = new Inventory { TotalKg = 0, RawLowStockThresholdKg = 5, RoastedLowStockThresholdKg = 5 };
                        _context.Inventory.Add(inventory);
                        await _context.SaveChangesAsync();
                    }
                    
                    // Revert the inventory
                    sale.ProductType = sale.ProductType == HazelnutProductTypes.Raw
                        ? HazelnutProductTypes.Raw
                        : HazelnutProductTypes.Roasted;
                    inventory.SetStock(sale.ProductType, inventory.GetStock(sale.ProductType) + sale.QuantityKg);
                    _context.Update(inventory);
                    
                    _context.Sales.Remove(sale);
                    await _context.SaveChangesAsync();
                }

                return RedirectToAction(nameof(Index));
            }
            catch (Exception)
            {
                return RedirectToAction(nameof(Index));
            }
        }
    }
}

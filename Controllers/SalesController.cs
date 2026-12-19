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
                var sales = await _context.Sales
                    .Include(sale => sale.Product)
                    .OrderByDescending(sale => sale.Date)
                    .ToListAsync() ?? new List<Sale>();
                return View(sales);
            }
            catch (Exception)
            {
                return View(new List<Sale>());
            }
        }

        [PermissionAuthorize(PermissionNames.SalesManage)]
        public async Task<IActionResult> Create()
        {
            var model = new SaleCreateViewModel
            {
                Date = DateTime.Now,
                PackageCount = 1,
                Products = await LoadActiveProductsAsync()
            };
            model.ProductId = model.Products
                .FirstOrDefault(product => product.ProductType == HazelnutProductTypes.Roasted && product.UnitWeightGrams == 500)?.Id
                ?? model.Products.FirstOrDefault()?.Id ?? 0;
            return View(model);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [PermissionAuthorize(PermissionNames.SalesManage)]
        public async Task<IActionResult> Create(SaleCreateViewModel model)
        {
            if (!ModelState.IsValid)
            {
                model.Products = await LoadActiveProductsAsync();
                return View(model);
            }

            try 
            {
                var product = await _context.Products.FirstOrDefaultAsync(item => item.Id == model.ProductId && item.IsActive);
                if (product == null)
                {
                    ModelState.AddModelError(nameof(model.ProductId), "Избраниот производ не постои или е деактивиран.");
                    model.Products = await LoadActiveProductsAsync();
                    return View(model);
                }

                // Fetch Inventory (create if not exists, but should exist from Program.cs)
                var inventory = await _context.Inventory.FirstOrDefaultAsync();
                if (inventory == null)
                {
                    inventory = new Inventory { TotalKg = 0, RawLowStockThresholdKg = 5, RoastedLowStockThresholdKg = 5 };
                    _context.Inventory.Add(inventory);
                    await _context.SaveChangesAsync();
                }

                var quantityKg = model.PackageCount * product.UnitWeightGrams / 1000d;
                var total = model.PackageCount * product.PricePerUnit;
                var pricePerKg = quantityKg > 0 ? total / quantityKg : 0;

                // Inventory Validation
                var currentStock = inventory.GetStock(product.ProductType);
                if (quantityKg > currentStock)
                {
                    ModelState.AddModelError(nameof(model.PackageCount), $"Нема доволно {HazelnutProductTypes.DisplayName(product.ProductType).ToLowerInvariant()}. Моментално: {currentStock:N2} kg");
                    model.Products = await LoadActiveProductsAsync();
                    return View(model);
                }

                var sale = new Sale
                {
                    Date = model.Date == DateTime.MinValue
                        ? DateTime.UtcNow
                        : DateTime.SpecifyKind(model.Date, DateTimeKind.Utc),
                    QuantityKg = quantityKg,
                    PricePerKg = pricePerKg,
                    Total = total,
                    ClientName = model.ClientName?.Trim() ?? string.Empty,
                    ProductType = product.ProductType,
                    ProductId = product.Id,
                    PackageCount = model.PackageCount
                };

                // Add Sale
                _context.Sales.Add(sale);
                
                // Update Inventory
                inventory.SetStock(product.ProductType, currentStock - quantityKg);
                _context.Update(inventory);
                
                await _context.SaveChangesAsync();

                if (inventory.GetStock(product.ProductType) <= inventory.GetLowStockThreshold(product.ProductType))
                {
                    await _notificationService.SendLowInventoryNotification(
                        inventory.GetStock(product.ProductType),
                        HazelnutProductTypes.DisplayName(product.ProductType),
                        inventory.GetLowStockThreshold(product.ProductType));
                }

                return RedirectToAction(nameof(Index));
            }
            catch (Exception ex)
            {
                ModelState.AddModelError("", ex.InnerException?.Message ?? ex.Message);
                model.Products = await LoadActiveProductsAsync();
                return View(model);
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

    private async Task<List<Product>> LoadActiveProductsAsync()
    {
        return await _context.Products
            .AsNoTracking()
            .Where(product => product.IsActive)
            .OrderBy(product => product.ProductType)
            .ThenBy(product => product.Name)
            .ToListAsync();
    }
}

}

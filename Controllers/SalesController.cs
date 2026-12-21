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
        private readonly PushNotificationService _pushNotificationService;

        public SalesController(AppDbContext context, NotificationService notificationService, PushNotificationService pushNotificationService)
        {
            _context = context;
            _notificationService = notificationService;
            _pushNotificationService = pushNotificationService;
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
            return View(await BuildSaleModelAsync());
        }

        [PermissionAuthorize(PermissionNames.SalesManage)]
        public async Task<IActionResult> CashRegister()
        {
            return View(await BuildSaleModelAsync());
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
                var error = await RecordSaleAsync(model);
                if (error != null)
                {
                    ModelState.AddModelError(string.Empty, error);
                    model.Products = await LoadActiveProductsAsync();
                    return View(model);
                }

                TempData["PackagingAnimation"] = "sale";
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
        [ValidateAntiForgeryToken]
        [PermissionAuthorize(PermissionNames.SalesManage)]
        public async Task<IActionResult> CashRegister(SaleCreateViewModel model)
        {
            if (!ModelState.IsValid)
            {
                model.Products = await LoadActiveProductsAsync();
                return View(model);
            }

            try
            {
                var error = await RecordSaleAsync(model);
                if (error != null)
                {
                    ModelState.AddModelError(string.Empty, error);
                    model.Products = await LoadActiveProductsAsync();
                    return View(model);
                }

                TempData["CashRegisterSuccess"] = $"Продажбата е зачувана: {model.PackageCount} пакувања.";
                TempData["PackagingAnimation"] = "sale";
                return RedirectToAction(nameof(CashRegister));
            }
            catch (Exception ex)
            {
                ModelState.AddModelError(string.Empty, ex.InnerException?.Message ?? ex.Message);
                model.Products = await LoadActiveProductsAsync();
                return View(model);
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [PermissionAuthorize(PermissionNames.SalesManage)]
        public async Task<IActionResult> Delete(int id, string? returnUrl = null)
        {
            try
            {
                var sale = await _context.Sales.FirstOrDefaultAsync(s => s.Id == id);
                if (sale != null)
                {
                    var deletedQuantity = sale.QuantityKg;
                    var deletedTotal = sale.Total;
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

                    await _pushNotificationService.SendToAdminsAsync(
                        "Продажбата е избришана",
                        $"Избришана е продажба од {deletedQuantity:N2} kg во вредност од {deletedTotal:N0} ден.");
                }

                TempData["AdminActionSuccess"] = "Продажбата е сторнирана и залихата е вратена.";
                return Url.IsLocalUrl(returnUrl) ? Redirect(returnUrl) : RedirectToAction(nameof(Index));
            }
            catch (Exception)
            {
                return Url.IsLocalUrl(returnUrl) ? Redirect(returnUrl) : RedirectToAction(nameof(Index));
            }
        }

    private async Task<SaleCreateViewModel> BuildSaleModelAsync()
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
        return model;
    }

    private async Task<string?> RecordSaleAsync(SaleCreateViewModel model)
    {
        var product = await _context.Products.FirstOrDefaultAsync(item => item.Id == model.ProductId && item.IsActive);
        if (product == null)
        {
            return "Избраниот производ не постои или е деактивиран.";
        }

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
        var currentStock = inventory.GetStock(product.ProductType);
        if (quantityKg > currentStock)
        {
            return $"Нема доволно {HazelnutProductTypes.DisplayName(product.ProductType).ToLowerInvariant()}. Моментално: {currentStock:N2} kg";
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

        _context.Sales.Add(sale);
        inventory.SetStock(product.ProductType, currentStock - quantityKg);
        _context.Update(inventory);
        await _context.SaveChangesAsync();

        await _pushNotificationService.SendToAdminsAsync(
            "Нова продажба",
            $"{model.PackageCount} пакувања · {HazelnutProductTypes.DisplayName(product.ProductType)} · {total:N0} ден.");

        if (inventory.GetStock(product.ProductType) <= inventory.GetLowStockThreshold(product.ProductType))
        {
            await _notificationService.SendLowInventoryNotification(
                inventory.GetStock(product.ProductType),
                HazelnutProductTypes.DisplayName(product.ProductType),
                inventory.GetLowStockThreshold(product.ProductType));

            await _pushNotificationService.SendToAdminsAsync(
                "Ниско ниво на залиха",
                $"{HazelnutProductTypes.DisplayName(product.ProductType)}: {inventory.GetStock(product.ProductType):N2} kg.");
        }

        return null;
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

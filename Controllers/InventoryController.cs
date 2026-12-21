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
    [PermissionAuthorize(PermissionNames.InventoryView)]
    public class InventoryController : Controller
    {
        private readonly AppDbContext _context;
        private readonly NotificationService _notificationService;
        private readonly PushNotificationService _pushNotificationService;

        public InventoryController(AppDbContext context, NotificationService notificationService, PushNotificationService pushNotificationService)
        {
            _context = context;
            _notificationService = notificationService;
            _pushNotificationService = pushNotificationService;
        }

        public async Task<IActionResult> Index()
        {
            try
            {
                var inventory = await _context.Inventory.FirstOrDefaultAsync();
                if (inventory == null)
                {
                    inventory = new Inventory { TotalKg = 0, RawLowStockThresholdKg = 5, RoastedLowStockThresholdKg = 5 };
                    _context.Inventory.Add(inventory);
                    await _context.SaveChangesAsync();
                }
                return View(inventory);
            }
            catch (Exception)
            {
                return View(new Inventory { TotalKg = 0 });
            }
        }

        [PermissionAuthorize(PermissionNames.InventoryManage)]
        public async Task<IActionResult> Update()
        {
            try
            {
                var inventory = await _context.Inventory.FirstOrDefaultAsync();
                if (inventory == null)
                {
                    inventory = new Inventory { TotalKg = 0, RawLowStockThresholdKg = 5, RoastedLowStockThresholdKg = 5 };
                    _context.Inventory.Add(inventory);
                    await _context.SaveChangesAsync();
                }
                return View(inventory);
            }
            catch (Exception)
            {
                return View(new Inventory { TotalKg = 0 });
            }
        }

        [HttpPost]
        [PermissionAuthorize(PermissionNames.InventoryManage)]
        public async Task<IActionResult> Update(Inventory inventory)
        {
            if (!ModelState.IsValid)
            {
                return View(inventory);
            }

            if (inventory.RawKg < 0 || inventory.RoastedKg < 0)
            {
                ModelState.AddModelError("RawKg", "Залихата не може да биде негативна.");
                ModelState.AddModelError("RoastedKg", "Залихата не може да биде негативна.");
                return View(inventory);
            }

            if (inventory.RawLowStockThresholdKg < 0 || inventory.RoastedLowStockThresholdKg < 0)
            {
                ModelState.AddModelError("RawLowStockThresholdKg", "Минималното ниво не може да биде негативно.");
                return View(inventory);
            }

            try
            {
                var dbInventory = await _context.Inventory.FirstOrDefaultAsync();
                if (dbInventory == null)
                {
                    dbInventory = new Inventory
                    {
                        RawKg = inventory.RawKg,
                        RoastedKg = inventory.RoastedKg,
                        RawLowStockThresholdKg = inventory.RawLowStockThresholdKg,
                        RoastedLowStockThresholdKg = inventory.RoastedLowStockThresholdKg,
                        RawFiveWeightGrams = inventory.RawFiveWeightGrams,
                        RoastedFiveWeightGrams = inventory.RoastedFiveWeightGrams
                    };
                    dbInventory.RecalculateTotal();
                    _context.Inventory.Add(dbInventory);
                }
                else
                {
                    dbInventory.RawKg = inventory.RawKg;
                    dbInventory.RoastedKg = inventory.RoastedKg;
                    dbInventory.RawLowStockThresholdKg = inventory.RawLowStockThresholdKg;
                    dbInventory.RoastedLowStockThresholdKg = inventory.RoastedLowStockThresholdKg;
                    dbInventory.RawFiveWeightGrams = inventory.RawFiveWeightGrams;
                    dbInventory.RoastedFiveWeightGrams = inventory.RoastedFiveWeightGrams;
                    dbInventory.RecalculateTotal();
                    _context.Update(dbInventory);
                }
                
                await _context.SaveChangesAsync();

                await _pushNotificationService.SendToAdminsAsync(
                    "Залихата е ажурирана",
                    $"Сурови: {dbInventory.RawKg:N2} kg · печени: {dbInventory.RoastedKg:N2} kg · вкупно: {dbInventory.TotalKg:N2} kg.");

                if (dbInventory.RawKg <= dbInventory.RawLowStockThresholdKg)
                {
                    await _notificationService.SendLowInventoryAlert(
                        HazelnutProductTypes.DisplayName(HazelnutProductTypes.Raw),
                        dbInventory.RawKg,
                        dbInventory.RawLowStockThresholdKg);

                    await _pushNotificationService.SendToAdminsAsync(
                        "Ниско ниво на залиха",
                        $"{HazelnutProductTypes.DisplayName(HazelnutProductTypes.Raw)}: {dbInventory.RawKg:N2} kg. Минимум: {dbInventory.RawLowStockThresholdKg:N2} kg.");
                }

                if (dbInventory.RoastedKg <= dbInventory.RoastedLowStockThresholdKg)
                {
                    await _notificationService.SendLowInventoryAlert(
                        HazelnutProductTypes.DisplayName(HazelnutProductTypes.Roasted),
                        dbInventory.RoastedKg,
                        dbInventory.RoastedLowStockThresholdKg);

                    await _pushNotificationService.SendToAdminsAsync(
                        "Ниско ниво на залиха",
                        $"{HazelnutProductTypes.DisplayName(HazelnutProductTypes.Roasted)}: {dbInventory.RoastedKg:N2} kg. Минимум: {dbInventory.RoastedLowStockThresholdKg:N2} kg.");
                }

                return RedirectToAction(nameof(Index));
            }
            catch (Exception ex)
            {
                ModelState.AddModelError("", ex.InnerException?.Message ?? ex.Message);
                return View(inventory);
            }
        }
    }
}

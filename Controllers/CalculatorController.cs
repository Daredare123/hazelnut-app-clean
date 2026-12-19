using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using HazelnutVeb.Data;
using HazelnutVeb.Models;
using HazelnutVeb.Security;

namespace HazelnutVeb.Controllers;

[PermissionAuthorize(PermissionNames.CalculatorView)]
public class CalculatorController : Controller
{
    private readonly AppDbContext _context;

    public CalculatorController(AppDbContext context)
    {
        _context = context;
    }

    [HttpGet]
    public async Task<IActionResult> Index()
    {
        var inventory = await GetInventoryAsync();
        return View(ToViewModel(inventory));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Calculate(HazelnutCalculatorViewModel model)
    {
        var inventory = await GetInventoryAsync();
        model.RawFiveWeightGrams = inventory.RawFiveWeightGrams;
        model.RoastedFiveWeightGrams = inventory.RoastedFiveWeightGrams;

        if (model.RawQuantityKg <= 0)
        {
            model.ErrorMessage = "Внеси количина на сурови лешници поголема од 0 kg.";
            return View("Index", model);
        }

        if (model.RawFiveWeightGrams <= 0 || model.RoastedFiveWeightGrams <= 0)
        {
            model.ErrorMessage = "Прво зачувај ги тежините на 5 сурови и 5 печени лешници.";
            return View("Index", model);
        }

        var conversionRatio = model.RoastedFiveWeightGrams / model.RawFiveWeightGrams;
        model.RoastedOutputKg = model.RawQuantityKg * conversionRatio;
        model.WeightLossPercent = Math.Max(0, (1 - conversionRatio) * 100);
        return View("Index", model);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [PermissionAuthorize(PermissionNames.InventoryManage)]
    public async Task<IActionResult> SaveCalibration(HazelnutCalculatorViewModel model)
    {
        if (model.RawFiveWeightGrams <= 0 || model.RoastedFiveWeightGrams <= 0)
        {
            TempData["CalculatorError"] = "Двете калибрациони тежини мора да бидат поголеми од 0 грама.";
            return RedirectToAction(nameof(Index));
        }

        var inventory = await GetInventoryAsync();
        inventory.RawFiveWeightGrams = model.RawFiveWeightGrams;
        inventory.RoastedFiveWeightGrams = model.RoastedFiveWeightGrams;
        await _context.SaveChangesAsync();

        TempData["CalculatorSuccess"] = "Калибрацијата е зачувана успешно.";
        return RedirectToAction(nameof(Index));
    }

    private async Task<Inventory> GetInventoryAsync()
    {
        var inventory = await _context.Inventory.FirstOrDefaultAsync();
        if (inventory != null)
        {
            return inventory;
        }

        inventory = new Inventory
        {
            RawLowStockThresholdKg = 5,
            RoastedLowStockThresholdKg = 5
        };
        inventory.RecalculateTotal();
        _context.Inventory.Add(inventory);
        await _context.SaveChangesAsync();
        return inventory;
    }

    private static HazelnutCalculatorViewModel ToViewModel(Inventory inventory) => new()
    {
        RawFiveWeightGrams = inventory.RawFiveWeightGrams,
        RoastedFiveWeightGrams = inventory.RoastedFiveWeightGrams
    };
}

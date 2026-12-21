using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using HazelnutVeb.Data;
using HazelnutVeb.Models;
using HazelnutVeb.Security;
using HazelnutVeb.Services;

namespace HazelnutVeb.Controllers;

[PermissionAuthorize(PermissionNames.ProductsManage)]
public class ProductsController : Controller
{
    private readonly AppDbContext _context;
    private readonly PushNotificationService _pushNotificationService;

    public ProductsController(AppDbContext context, PushNotificationService pushNotificationService)
    {
        _context = context;
        _pushNotificationService = pushNotificationService;
    }

    [HttpGet]
    public async Task<IActionResult> Index()
    {
        var products = await _context.Products
            .AsNoTracking()
            .OrderByDescending(product => product.IsActive)
            .ThenBy(product => product.Name)
            .ToListAsync();

        return View(products);
    }

    [HttpGet]
    public IActionResult Create()
    {
        return View(new Product
        {
            Name = "Печени лешници 500 g",
            ProductType = HazelnutProductTypes.Roasted,
            UnitWeightGrams = 500,
            IsActive = true
        });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(Product product)
    {
        Normalize(product);
        await ValidateSkuAsync(product);

        if (!ModelState.IsValid)
        {
            return View(product);
        }

        product.CreatedAt = DateTime.UtcNow;
        _context.Products.Add(product);
        await _context.SaveChangesAsync();
        await _pushNotificationService.SendToAdminsAsync(
            "Нов производ",
            $"{product.Name} · {product.PricePerUnit:N0} ден.");
        TempData["ProductsSuccess"] = $"Производот „{product.Name}“ е додаден.";
        return RedirectToAction(nameof(Index));
    }

    [HttpGet]
    public async Task<IActionResult> Edit(int id)
    {
        var product = await _context.Products.FindAsync(id);
        return product == null ? NotFound() : View(product);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(int id, Product product)
    {
        if (id != product.Id)
        {
            return NotFound();
        }

        Normalize(product);
        await ValidateSkuAsync(product);

        if (!ModelState.IsValid)
        {
            return View(product);
        }

        var existing = await _context.Products.FindAsync(id);
        if (existing == null)
        {
            return NotFound();
        }

        existing.Name = product.Name;
        existing.Sku = product.Sku;
        existing.ProductType = product.ProductType;
        existing.UnitWeightGrams = product.UnitWeightGrams;
        existing.PricePerUnit = product.PricePerUnit;
        existing.Description = product.Description;
        existing.IsActive = product.IsActive;
        await _context.SaveChangesAsync();
        await _pushNotificationService.SendToAdminsAsync(
            "Производот е изменет",
            $"{existing.Name} · {existing.PricePerUnit:N0} ден.");

        TempData["ProductsSuccess"] = $"Производот „{existing.Name}“ е зачуван.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ToggleActive(int id)
    {
        var product = await _context.Products.FindAsync(id);
        if (product == null)
        {
            return NotFound();
        }

        product.IsActive = !product.IsActive;
        await _context.SaveChangesAsync();
        await _pushNotificationService.SendToAdminsAsync(
            product.IsActive ? "Производот е активиран" : "Производот е деактивиран",
            product.Name);
        TempData["ProductsSuccess"] = product.IsActive
            ? $"Производот „{product.Name}“ е активиран."
            : $"Производот „{product.Name}“ е сокриен од нови продажби.";
        return RedirectToAction(nameof(Index));
    }

    private async Task ValidateSkuAsync(Product product)
    {
        if (string.IsNullOrWhiteSpace(product.Sku))
        {
            return;
        }

        var normalizedSku = product.Sku.Trim().ToLower();
        if (await _context.Products.AnyAsync(item => item.Id != product.Id && item.Sku != null && item.Sku.ToLower() == normalizedSku))
        {
            ModelState.AddModelError(nameof(product.Sku), "Оваа шифра веќе постои.");
        }
    }

    private static void Normalize(Product product)
    {
        product.Name = product.Name.Trim();
        product.Sku = string.IsNullOrWhiteSpace(product.Sku) ? null : product.Sku.Trim().ToUpperInvariant();
        product.ProductType = product.ProductType == HazelnutProductTypes.Raw
            ? HazelnutProductTypes.Raw
            : HazelnutProductTypes.Roasted;
        product.Description = string.IsNullOrWhiteSpace(product.Description) ? null : product.Description.Trim();
    }
}

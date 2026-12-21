using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using HazelnutVeb.Data;
using HazelnutVeb.Models;
using HazelnutVeb.Security;

namespace HazelnutVeb.Controllers;

[PermissionAuthorize(PermissionNames.UsersManage)]
public class UsersController : Controller
{
    private readonly AppDbContext _context;

    public UsersController(AppDbContext context)
    {
        _context = context;
    }

    [HttpGet]
    public async Task<IActionResult> Index()
    {
        var users = await _context.Users
            .AsNoTracking()
            .OrderBy(u => u.Role)
            .ThenBy(u => u.FullName)
            .ThenBy(u => u.Email)
            .ToListAsync();

        var roles = await _context.Roles
            .AsNoTracking()
            .Include(role => role.RolePermissions)
                .ThenInclude(rolePermission => rolePermission.Permission)
            .OrderBy(role => role.Name)
            .ToListAsync();

        var userCounts = users
            .GroupBy(user => user.Role ?? "Client", StringComparer.OrdinalIgnoreCase)
            .ToDictionary(group => group.Key, group => group.Count(), StringComparer.OrdinalIgnoreCase);

        var model = new UsersManagementViewModel
        {
            Users = users,
            Roles = roles.Select(role => new RoleSummaryViewModel
            {
                Id = role.Id,
                Name = role.Name,
                Description = role.Description,
                IsSystemRole = role.IsSystemRole,
                UserCount = userCounts.TryGetValue(role.Name, out var count) ? count : 0,
                Permissions = role.RolePermissions
                    .Select(rolePermission => rolePermission.Permission)
                    .OrderBy(permission => permission.Name)
                    .ToList()
            }).ToList()
        };

        return View(model);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> UpdateUserRole(int userId, string? roleName)
    {
        var user = await _context.Users.FirstOrDefaultAsync(item => item.Id == userId);
        var normalizedRoleName = roleName?.Trim();
        var role = string.IsNullOrWhiteSpace(normalizedRoleName)
            ? null
            : await _context.Roles.FirstOrDefaultAsync(item => item.Name.ToLower() == normalizedRoleName.ToLower());

        if (user == null || role == null)
        {
            TempData["UsersError"] = "Корисникот или улогата не постојат.";
            return RedirectToAction(nameof(Index));
        }

        if (string.Equals(user.Email, User.FindFirst(System.Security.Claims.ClaimTypes.Email)?.Value, StringComparison.OrdinalIgnoreCase)
            && !string.Equals(role.Name, "Admin", StringComparison.OrdinalIgnoreCase))
        {
            TempData["UsersError"] = "Не можеш сам/а да си ја отстраниш администраторската улога.";
            return RedirectToAction(nameof(Index));
        }

        if (string.Equals(user.Role, "Admin", StringComparison.OrdinalIgnoreCase)
            && !string.Equals(role.Name, "Admin", StringComparison.OrdinalIgnoreCase))
        {
            var adminCount = await _context.Users.CountAsync(item => item.Role != null && item.Role.ToLower() == "admin");
            if (adminCount <= 1)
            {
                TempData["UsersError"] = "Мора да остане најмалку еден администратор.";
                return RedirectToAction(nameof(Index));
            }
        }

        var roleChanged = !string.Equals(user.Role, role.Name, StringComparison.OrdinalIgnoreCase);
        user.Role = role.Name;
        if (roleChanged)
        {
            user.SecurityStamp = Guid.NewGuid().ToString("N");
        }
        await _context.SaveChangesAsync();
        TempData["UsersSuccess"] = $"Улогата на {user.FullName} е променета во „{role.Name}“.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ToggleUserStatus(int userId)
    {
        var user = await _context.Users.FirstOrDefaultAsync(item => item.Id == userId);
        if (user == null)
        {
            TempData["UsersError"] = "Корисникот не постои.";
            return RedirectToAction(nameof(Index));
        }

        if (IsCurrentUser(user))
        {
            TempData["UsersError"] = "Не можеш да го деактивираш сопствениот профил.";
            return RedirectToAction(nameof(Index));
        }

        if (user.IsActive && string.Equals(user.Role, "Admin", StringComparison.OrdinalIgnoreCase))
        {
            var activeAdminCount = await _context.Users.CountAsync(item =>
                item.IsActive && item.Role != null && item.Role.ToLower() == "admin");
            if (activeAdminCount <= 1)
            {
                TempData["UsersError"] = "Мора да остане најмалку еден активен администратор.";
                return RedirectToAction(nameof(Index));
            }
        }

        user.IsActive = !user.IsActive;
        user.SecurityStamp = Guid.NewGuid().ToString("N");
        await _context.SaveChangesAsync();

        TempData["UsersSuccess"] = user.IsActive
            ? $"Корисникот {user.FullName} е активиран."
            : $"Корисникот {user.FullName} е деактивиран.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteUser(int userId)
    {
        var user = await _context.Users.FirstOrDefaultAsync(item => item.Id == userId);
        if (user == null)
        {
            TempData["UsersError"] = "Корисникот не постои или веќе е избришан.";
            return RedirectToAction(nameof(Index));
        }

        if (IsCurrentUser(user))
        {
            TempData["UsersError"] = "Не можеш да го избришеш сопствениот профил додека си најавен/а.";
            return RedirectToAction(nameof(Index));
        }

        if (string.Equals(user.Role, "Admin", StringComparison.OrdinalIgnoreCase))
        {
            var adminCount = await _context.Users.CountAsync(item =>
                item.Role != null && item.Role.ToLower() == "admin");
            if (adminCount <= 1)
            {
                TempData["UsersError"] = "Последниот администратор не може да се избрише.";
                return RedirectToAction(nameof(Index));
            }
        }

        _context.Users.Remove(user);
        await _context.SaveChangesAsync();
        TempData["UsersSuccess"] = $"Корисничкиот профил на {user.FullName} е избришан. Историјата на продажбите е зачувана.";
        return RedirectToAction(nameof(Index));
    }

    [HttpGet]
    public async Task<IActionResult> CreateRole()
    {
        return View("EditRole", new RoleEditViewModel
        {
            AvailablePermissions = await LoadPermissionsAsync()
        });
    }

    [HttpGet]
    public async Task<IActionResult> EditRole(int id)
    {
        var role = await _context.Roles
            .Include(item => item.RolePermissions)
            .ThenInclude(rolePermission => rolePermission.Permission)
            .FirstOrDefaultAsync(item => item.Id == id);

        if (role == null)
        {
            return NotFound();
        }

        return View(new RoleEditViewModel
        {
            Id = role.Id,
            Name = role.Name,
            Description = role.Description,
            IsSystemRole = role.IsSystemRole,
            SelectedPermissions = role.RolePermissions
                .Select(rolePermission => rolePermission.Permission.Key)
                .ToList(),
            AvailablePermissions = await LoadPermissionsAsync()
        });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SaveRole(RoleEditViewModel model)
    {
        model.Name = model.Name?.Trim() ?? string.Empty;
        model.SelectedPermissions ??= new List<string>();

        if (string.IsNullOrWhiteSpace(model.Name))
        {
            ModelState.AddModelError(nameof(model.Name), "Внеси име на улогата.");
        }

        var duplicate = await _context.Roles.AnyAsync(role => role.Id != model.Id && role.Name.ToLower() == model.Name.ToLower());
        if (duplicate)
        {
            ModelState.AddModelError(nameof(model.Name), "Веќе постои улога со ова име.");
        }

        var existingRole = model.Id == 0
            ? null
            : await _context.Roles.Include(role => role.RolePermissions).FirstOrDefaultAsync(role => role.Id == model.Id);

        if (existingRole?.IsSystemRole == true && !string.Equals(existingRole.Name, model.Name, StringComparison.OrdinalIgnoreCase))
        {
            ModelState.AddModelError(nameof(model.Name), "Системската улога Admin не може да се преименува.");
        }

        if (!ModelState.IsValid)
        {
            model.AvailablePermissions = await LoadPermissionsAsync();
            return View("EditRole", model);
        }

        var role = existingRole ?? new AppRole();
        role.Name = existingRole?.IsSystemRole == true ? existingRole.Name : model.Name;
        role.Description = model.Description?.Trim();
        role.IsSystemRole = existingRole?.IsSystemRole ?? false;

        if (existingRole == null)
        {
            _context.Roles.Add(role);
        }
        else
        {
            _context.RolePermissions.RemoveRange(existingRole.RolePermissions);
            existingRole.RolePermissions.Clear();
        }

        var selectedKeys = model.SelectedPermissions
            .Where(key => !string.IsNullOrWhiteSpace(key))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        var permissions = await _context.Permissions
            .Where(permission => selectedKeys.Contains(permission.Key))
            .ToListAsync();

        foreach (var permission in permissions)
        {
            role.RolePermissions.Add(new RolePermission
            {
                Role = role,
                Permission = permission
            });
        }

        await _context.SaveChangesAsync();
        TempData["UsersSuccess"] = $"Улогата „{role.Name}“ е зачувана.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteRole(int id)
    {
        var role = await _context.Roles.FirstOrDefaultAsync(item => item.Id == id);
        if (role == null)
        {
            return RedirectToAction(nameof(Index));
        }

        if (role.IsSystemRole)
        {
            TempData["UsersError"] = "Системските улоги не може да се избришат.";
            return RedirectToAction(nameof(Index));
        }

        var hasUsers = await _context.Users.AnyAsync(user => user.Role != null && user.Role.ToLower() == role.Name.ToLower());
        if (hasUsers)
        {
            TempData["UsersError"] = "Прво префрли ги корисниците на друга улога.";
            return RedirectToAction(nameof(Index));
        }

        _context.Roles.Remove(role);
        await _context.SaveChangesAsync();
        TempData["UsersSuccess"] = $"Улогата „{role.Name}“ е избришана.";
        return RedirectToAction(nameof(Index));
    }

    private async Task<List<AppPermission>> LoadPermissionsAsync()
    {
        return await _context.Permissions.AsNoTracking().OrderBy(permission => permission.Name).ToListAsync();
    }

    private bool IsCurrentUser(User user)
    {
        var currentEmail = User.FindFirst(System.Security.Claims.ClaimTypes.Email)?.Value;
        return string.Equals(user.Email, currentEmail, StringComparison.OrdinalIgnoreCase);
    }
}

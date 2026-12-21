using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Security.Claims;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using HazelnutVeb.Data;
using HazelnutVeb.Models;
using Microsoft.AspNetCore.Identity;

namespace HazelnutVeb.Controllers
{
    public class AccountController : Controller
    {
        private readonly AppDbContext _context;
        private readonly ILogger<AccountController> _logger;

        public AccountController(AppDbContext context, ILogger<AccountController> logger)
        {
            _context = context;
            _logger = logger;
        }

        [HttpGet]
        public IActionResult Login(string? error)
        {
            if (!string.IsNullOrWhiteSpace(error))
            {
                ViewBag.Error = error;
            }

            return View();
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Login(LoginViewModel model)
        {
            if (!ModelState.IsValid)
            {
                ViewBag.Error = "Внеси валидна е-пошта и лозинка.";
                return View(model);
            }

            var email = model.Email.Trim().ToLowerInvariant();
            User? user;
            List<string> permissionKeys;

            try
            {
                user = await _context.Users
                    .FirstOrDefaultAsync(u => u.Email != null && u.Email.ToLower() == email);

                permissionKeys = user == null
                    ? new List<string>()
                    : await _context.RolePermissions
                        .AsNoTracking()
                        .Include(rp => rp.Role)
                        .Include(rp => rp.Permission)
                        .Where(rp => rp.Role.Name == (user.Role ?? "Client"))
                        .Select(rp => rp.Permission.Key)
                        .ToListAsync();
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Login failed because the database could not be reached for {Email}", email);
                ViewBag.Error = "Системот моментално не може да се поврзе со базата. Обиди се повторно подоцна.";
                return View(model);
            }

            if (user == null)
            {
                ViewBag.Error = "Е-поштата или лозинката не се точни.";
                return View(model);
            }

            if (!user.IsActive)
            {
                ViewBag.Error = "Овој кориснички профил е деактивиран. Обрати се кај администратор.";
                return View(model);
            }

            if (string.IsNullOrWhiteSpace(user.PasswordHash) ||
                !BCrypt.Net.BCrypt.Verify(model.Password, user.PasswordHash))
            {
                ViewBag.Error = "Е-поштата или лозинката не се точни.";
                return View(model);
            }

            if (string.IsNullOrWhiteSpace(user.SecurityStamp))
            {
                user.SecurityStamp = Guid.NewGuid().ToString("N");
                await _context.SaveChangesAsync();
            }

            // Store user email and Id in session
            HttpContext.Session.SetString("UserEmail", user.Email ?? string.Empty);
            HttpContext.Session.SetInt32("UserId", user.Id);
            HttpContext.Session.SetString("UserRole", user.Role ?? "Client");
            
            // To ensure existing [Authorize] attributes keep working, we also set CookieAuth.
            // If you want pure session explicitly as requested for protecting pages, see the explanation.
            var claims = new List<System.Security.Claims.Claim>
            {
                new System.Security.Claims.Claim(System.Security.Claims.ClaimTypes.Name, user.FullName ?? user.Email ?? string.Empty),
                new System.Security.Claims.Claim(System.Security.Claims.ClaimTypes.Email, user.Email ?? string.Empty),
                new System.Security.Claims.Claim(System.Security.Claims.ClaimTypes.Role, user.Role ?? "Client"),
                new System.Security.Claims.Claim("security_stamp", user.SecurityStamp)
            };

            claims.AddRange(permissionKeys.Select(permission =>
                new System.Security.Claims.Claim("permission", permission)));

            var claimsIdentity = new System.Security.Claims.ClaimsIdentity(claims, "Cookies");
            var claimsPrincipal = new System.Security.Claims.ClaimsPrincipal(claimsIdentity);
            await HttpContext.SignInAsync(
                "Cookies",
                claimsPrincipal,
                new AuthenticationProperties
                {
                    IsPersistent = model.RememberMe,
                    ExpiresUtc = DateTimeOffset.UtcNow.AddDays(model.RememberMe ? 30 : 1)
                });

            if (user.Role == "Admin" || permissionKeys.Contains(PermissionNames.DashboardView))
            {
                return Redirect("/Dashboard");
            }
            else
            {
                return RedirectToAction("Index", "Reservations");
            }
        }

        [HttpPost]
        [Authorize]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> UpdateName(UpdateProfileNameViewModel model)
        {
            var returnUrl = !string.IsNullOrWhiteSpace(model.ReturnUrl) && Url.IsLocalUrl(model.ReturnUrl)
                ? model.ReturnUrl
                : "/Dashboard";
            var email = User.FindFirstValue(ClaimTypes.Email);

            if (string.IsNullOrWhiteSpace(email))
            {
                TempData["ProfileError"] = "Не можевме да го потврдиме корисничкиот профил.";
                return LocalRedirect(returnUrl);
            }

            model.FullName = model.FullName?.Trim() ?? string.Empty;
            if (!ModelState.IsValid)
            {
                TempData["ProfileError"] = ModelState.Values
                    .SelectMany(value => value.Errors)
                    .Select(error => error.ErrorMessage)
                    .FirstOrDefault(message => !string.IsNullOrWhiteSpace(message))
                    ?? "Внеси валидно име и презиме.";
                return LocalRedirect(returnUrl);
            }

            try
            {
                var user = await _context.Users.FirstOrDefaultAsync(item =>
                    item.Email != null && item.Email.ToLower() == email.ToLower());

                if (user == null)
                {
                    TempData["ProfileError"] = "Корисничкиот профил не постои.";
                    return LocalRedirect(returnUrl);
                }

                if (!user.IsActive)
                {
                    TempData["ProfileError"] = "Профилот е деактивиран.";
                    return LocalRedirect(returnUrl);
                }

                if (string.Equals(user.FullName, model.FullName, StringComparison.Ordinal))
                {
                    TempData["ProfileSuccess"] = "Името е исто како досега.";
                    return LocalRedirect(returnUrl);
                }

                var now = DateTime.UtcNow;
                if (user.NameLastChangedAt.HasValue && user.NameLastChangedAt.Value > now.AddMonths(-1))
                {
                    var nextChange = user.NameLastChangedAt.Value.AddMonths(1).ToLocalTime();
                    TempData["ProfileError"] = $"Името може повторно да се смени по {nextChange:dd.MM.yyyy}.";
                    return LocalRedirect(returnUrl);
                }

                var permissionKeys = await _context.RolePermissions
                    .AsNoTracking()
                    .Include(rolePermission => rolePermission.Role)
                    .Include(rolePermission => rolePermission.Permission)
                    .Where(rolePermission => rolePermission.Role.Name == (user.Role ?? "Client"))
                    .Select(rolePermission => rolePermission.Permission.Key)
                    .ToListAsync();

                user.FullName = model.FullName;
                user.NameLastChangedAt = now;
                user.SecurityStamp = Guid.NewGuid().ToString("N");
                await _context.SaveChangesAsync();

                var claims = new List<Claim>
                {
                    new Claim(ClaimTypes.Name, user.FullName ?? user.Email ?? string.Empty),
                    new Claim(ClaimTypes.Email, user.Email ?? string.Empty),
                    new Claim(ClaimTypes.Role, user.Role ?? "Client"),
                    new Claim("security_stamp", user.SecurityStamp)
                };
                claims.AddRange(permissionKeys.Select(permission => new Claim("permission", permission)));

                var authentication = await HttpContext.AuthenticateAsync("Cookies");
                var properties = authentication.Properties ?? new AuthenticationProperties
                {
                    IsPersistent = true,
                    ExpiresUtc = DateTimeOffset.UtcNow.AddDays(7)
                };
                await HttpContext.SignInAsync(
                    "Cookies",
                    new ClaimsPrincipal(new ClaimsIdentity(claims, "Cookies")),
                    properties);

                TempData["ProfileSuccess"] = "Името е успешно променето.";
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Profile name update failed for {Email}", email);
                TempData["ProfileError"] = "Името не можеше да се промени. Обиди се повторно.";
            }

            return LocalRedirect(returnUrl);
        }

        [HttpGet]
        public IActionResult AccessDenied()
        {
            return View();
        }

        [HttpGet]
        public IActionResult Register(string? error)
        {
            if (!string.IsNullOrWhiteSpace(error))
            {
                ViewBag.ErrorMessage = error;
            }

            return View();
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Register(string email, string password, string confirmPassword, string fullName)
        {
            email = email?.Trim() ?? string.Empty;
            fullName = fullName?.Trim() ?? string.Empty;

            if (string.IsNullOrEmpty(email) || string.IsNullOrEmpty(password))
            {
                ViewBag.ErrorMessage = "Е-поштата и лозинката се задолжителни.";
                return View();
            }

            if (string.IsNullOrEmpty(fullName))
            {
                ViewBag.ErrorMessage = "Името и презимето се задолжителни.";
                return View();
            }

            if (password != confirmPassword)
            {
                ViewBag.ErrorMessage = "Лозинките не се совпаѓаат.";
                return View();
            }

            try
            {
                var normalizedEmail = email.ToLowerInvariant();
                if (await _context.Users.AnyAsync(u => u.Email != null && u.Email.ToLower() == normalizedEmail))
                {
                    ViewBag.ErrorMessage = "Оваа е-пошта веќе има профил.";
                    return View();
                }

                var user = new User
                {
                    FullName = fullName,
                    Email = email,
                    PasswordHash = BCrypt.Net.BCrypt.HashPassword(password),
                    Role = "Client",
                    IsActive = true,
                    SecurityStamp = Guid.NewGuid().ToString("N")
                };

                _context.Users.Add(user);
                await _context.SaveChangesAsync();

                var clientExists = await _context.Clients.AnyAsync(c => c.Email == user.Email);
                if (!clientExists)
                {
                    var client = new Client
                    {
                        Name = fullName,
                        Email = user.Email,
                        Phone = "Unknown",
                        City = "Unknown"
                    };
                    _context.Clients.Add(client);
                    await _context.SaveChangesAsync();
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Registration failed for {Email}", email);
                ViewBag.ErrorMessage = "Регистрацијата не успеа затоа што базата моментално не е достапна. Обиди се повторно подоцна.";
                return View();
            }

            return RedirectToAction("Login");
        }

        [HttpPost]
        [Authorize]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SaveFcmToken([FromBody] TokenModel model)
        {
            if (string.IsNullOrWhiteSpace(model?.Token))
            {
                return BadRequest("Invalid notification token.");
            }

            var email = User.FindFirstValue(ClaimTypes.Email);
            if (string.IsNullOrWhiteSpace(email))
            {
                return Unauthorized();
            }

            var user = await _context.Users.FirstOrDefaultAsync(u => u.Email != null && u.Email.ToLower() == email!.ToLower());

            if (user == null)
            {
                return NotFound("User not found.");
            }

            user.FcmToken = model.Token.Trim();
            await _context.SaveChangesAsync();
            return Ok();
        }

        public async Task<IActionResult> Logout()
        {
            HttpContext.Session.Clear();
            await HttpContext.SignOutAsync("Cookies");
            return RedirectToAction("Login");
        }
    }
}

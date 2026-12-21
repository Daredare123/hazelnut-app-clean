using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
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
        public async Task<IActionResult> SaveFcmToken([FromBody] TokenModel model)
        {
            var user = await _context.Users.FirstOrDefaultAsync(u => u.Email == model.Email);

            if (user == null)
            {
                Console.WriteLine("USER NOT FOUND ❌");
                return BadRequest();
            }

            user.FcmToken = model.Token;
            await _context.SaveChangesAsync();

            Console.WriteLine("TOKEN SAVED ✅");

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

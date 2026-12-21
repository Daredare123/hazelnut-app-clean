using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.DataProtection;
using FirebaseAdmin;
using Google.Apis.Auth.OAuth2;
using Microsoft.EntityFrameworkCore;
using HazelnutVeb.Data;
using Microsoft.Extensions.Logging;
using HazelnutVeb.Models;
using Microsoft.AspNetCore.Localization;
using Microsoft.AspNetCore.Mvc.Razor;
using HazelnutVeb.Services;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Http;
using System.Security.Claims;

var builder = WebApplication.CreateBuilder(args);

// Ensure configuration includes environment variables (default behavior is usually enough, but explicitly preserving it)
builder.Configuration
    .SetBasePath(Directory.GetCurrentDirectory())
    .AddJsonFile("appsettings.json", optional: true, reloadOnChange: true)
    .AddJsonFile($"appsettings.{builder.Environment.EnvironmentName}.json", optional: true, reloadOnChange: true)
    .AddEnvironmentVariables();

var supabaseConnection = builder.Configuration["SUPABASE_DB_CONNECTION"]
    ?? builder.Configuration.GetConnectionString("DefaultConnection");

builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseNpgsql(supabaseConnection));

// Render instances are replaced during deploys. Keep cookie-encryption keys in
// Supabase so an app restart does not invalidate authenticated sessions.
builder.Services.AddDataProtection()
    .PersistKeysToDbContext<AppDbContext>()
    .SetApplicationName("HazelnutVeb");


builder.Services.AddRazorPages();

// Add controllers with views
builder.Services.AddLocalization(options => options.ResourcesPath = "Resources");

builder.Services.AddControllersWithViews()
    .AddViewLocalization()
    .AddDataAnnotationsLocalization();
builder.Services.AddScoped<NotificationService>();
builder.Services.AddScoped<EmailService>();
builder.Services.AddHttpClient<AssistantService>(client =>
{
    client.BaseAddress = new Uri("https://api.openai.com/");
    client.Timeout = TimeSpan.FromSeconds(25);
});
builder.Services.AddSingleton<PushNotificationService>();

builder.Services.AddAuthentication("Cookies")
    .AddCookie("Cookies", options =>
    {
        options.LoginPath = "/Account/Login";
        options.Cookie.Name = "AuthCookie";
        options.Cookie.HttpOnly = true;
        options.ExpireTimeSpan = TimeSpan.FromDays(7);
        options.SlidingExpiration = true;
        options.Events.OnValidatePrincipal = async context =>
        {
            var email = context.Principal?.FindFirstValue(ClaimTypes.Email);
            var cookieStamp = context.Principal?.FindFirstValue("security_stamp");

            if (string.IsNullOrWhiteSpace(email))
            {
                context.RejectPrincipal();
                await context.HttpContext.SignOutAsync("Cookies");
                return;
            }

            try
            {
                var db = context.HttpContext.RequestServices.GetRequiredService<AppDbContext>();
                var user = await db.Users
                    .AsNoTracking()
                    .FirstOrDefaultAsync(item => item.Email != null && item.Email.ToLower() == email.ToLower());

                if (user == null || !user.IsActive ||
                    string.IsNullOrWhiteSpace(cookieStamp) ||
                    !string.Equals(user.SecurityStamp, cookieStamp, StringComparison.Ordinal))
                {
                    context.RejectPrincipal();
                    await context.HttpContext.SignOutAsync("Cookies");
                }
            }
            catch
            {
                // Keep an already signed-in user during a short database outage.
                // The next request after the database is available validates the account again.
            }
        };
    });

builder.Services.AddAuthorization();

builder.Services.AddSession(options =>
{
    options.IdleTimeout = TimeSpan.FromHours(2);
    options.Cookie.HttpOnly = true;
    options.Cookie.IsEssential = true;
});

builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    // Clear known proxies so it accepts headers from Render's load balancer
    options.KnownNetworks.Clear();
    options.KnownProxies.Clear();
});

var app = builder.Build();

var supportedCultures = new[] { "mk", "en" };
var localizationOptions = new RequestLocalizationOptions()
    .SetDefaultCulture(supportedCultures[0])
    .AddSupportedCultures(supportedCultures)
    .AddSupportedUICultures(supportedCultures);

app.UseRequestLocalization(localizationOptions);

// Configure the HTTP request pipeline.
if (!app.Environment.IsDevelopment())
{
    // Enable Production Exception handling to seamlessly route HTTP 500 errors to /Home/Error
    app.UseExceptionHandler("/Home/Error");
    app.UseHsts();
}

// A form opened before a deploy can contain an expired anti-forgery token.
// Redirect back to a fresh form instead of returning an empty HTTP 400 page.
app.UseStatusCodePages(async statusCodeContext =>
{
    var httpContext = statusCodeContext.HttpContext;
    if (httpContext.Response.StatusCode == StatusCodes.Status400BadRequest &&
        HttpMethods.IsPost(httpContext.Request.Method) &&
        httpContext.Request.Path.StartsWithSegments("/Account"))
    {
        var message = Uri.EscapeDataString("Формата истече. Страницата е освежена, обиди се повторно.");
        var destination = httpContext.Request.Path.StartsWithSegments("/Account/Register")
            ? $"/Account/Register?error={message}"
            : $"/Account/Login?error={message}";

        httpContext.Response.Redirect(destination);
    }

    await Task.CompletedTask;
});

using (var scope = app.Services.CreateScope())
{
    try
    {
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await DatabaseInitializer.InitializeAsync(db, app.Logger);
    }
    catch (Exception ex)
    {
        app.Logger.LogWarning("Database initialization failed. Running in preview mode: {Message}", ex.Message);
    }
}

app.UseForwardedHeaders();

app.UseHttpsRedirection();
app.UseStaticFiles();

app.UseRouting();
app.UseSession();
app.UseAuthentication();
app.UseAuthorization();

// Lightweight endpoint for uptime monitors. It does not require a database
// query, so it can wake the free Render instance without touching business data.
// Uptime monitors commonly use HEAD requests, so support both methods.
app.MapMethods("/health", new[] { "GET", "HEAD" }, () => Results.Ok(new { status = "ok" }));

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}");
app.MapRazorPages();


try
{
    var firebaseJson = Environment.GetEnvironmentVariable("FIREBASE_CONFIG");
    if (!string.IsNullOrEmpty(firebaseJson) && FirebaseApp.DefaultInstance == null)
    {
        FirebaseApp.Create(new AppOptions()
        {
            Credential = GoogleCredential.FromJson(firebaseJson)
        });
    }
}
catch (Exception ex)
{
    Console.WriteLine($"Firebase initialization failed: {ex.Message}");
}
app.Run();

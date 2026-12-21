using System.Globalization;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Json;
using HazelnutVeb.Data;
using HazelnutVeb.Models;
using Microsoft.EntityFrameworkCore;

namespace HazelnutVeb.Services;

public class AssistantService
{
    private readonly AppDbContext _context;
    private readonly HttpClient _httpClient;
    private readonly IConfiguration _configuration;
    private readonly ILogger<AssistantService> _logger;

    public AssistantService(
        AppDbContext context,
        HttpClient httpClient,
        IConfiguration configuration,
        ILogger<AssistantService> logger)
    {
        _context = context;
        _httpClient = httpClient;
        _configuration = configuration;
        _logger = logger;
    }

    public async Task<AssistantResponse> AskAsync(string message, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var cleanMessage = message.Trim();
        if (cleanMessage.Length > 700)
        {
            cleanMessage = cleanMessage[..700];
        }

        var normalized = cleanMessage.ToLowerInvariant();

        if (ContainsAny(normalized, "залиха", "залиха", "stock", "сурови", "суров", "печени", "печен", "колку имам", "kolku imam", "kilaza", "килажа"))
        {
            return await GetInventoryAnswerAsync(user, cancellationToken);
        }

        if (ContainsAny(normalized, "промет", "promet", "продажб", "prodazb", "приход", "prihod", "колку продадов", "kolku prodadov"))
        {
            return await GetSalesAnswerAsync(user, cancellationToken);
        }

        if (ContainsAny(normalized, "трошок", "трошоци", "trosok", "trosoci", "добивка", "dobivka", "профит", "profit"))
        {
            return await GetFinanceAnswerAsync(user, cancellationToken);
        }

        var actions = BuildNavigationActions(normalized, user);
        if (actions.Count > 0)
        {
            return new AssistantResponse
            {
                Reply = "Еве ја страницата што ти треба. Стисни на копчето и ќе те однесе директно таму.",
                Actions = actions
            };
        }

        var apiKey = _configuration["OPENAI_API_KEY"];
        if (!string.IsNullOrWhiteSpace(apiKey))
        {
            var aiReply = await AskOpenAiAsync(cleanMessage, user, apiKey, cancellationToken);
            if (!string.IsNullOrWhiteSpace(aiReply))
            {
                return new AssistantResponse
                {
                    Reply = aiReply,
                    IsAiPowered = true,
                    Actions = BuildSuggestedActions(user)
                };
            }
        }

        return new AssistantResponse
        {
            Reply = "Можам да ти проверам залиха, промет, трошоци и добивка, или да те однесам директно до калкулаторот, брзата каса, продажбите, извештаите и резервациите. Пробај со: „Провери залиха“ или „Отвори брза каса“.",
            Actions = BuildSuggestedActions(user)
        };
    }

    private async Task<AssistantResponse> GetInventoryAnswerAsync(ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        if (!Can(user, PermissionNames.InventoryView))
        {
            return new AssistantResponse { Reply = "Немаш дозвола за преглед на залихата." };
        }

        try
        {
            var inventory = await _context.Inventory.AsNoTracking().FirstOrDefaultAsync(cancellationToken);
            if (inventory == null)
            {
                return new AssistantResponse { Reply = "Сè уште нема внесена залиха." };
            }

            var culture = CultureInfo.GetCultureInfo("mk-MK");
            var rawStatus = inventory.RawKg <= inventory.RawLowStockThresholdKg ? "ниско ниво" : "во ред";
            var roastedStatus = inventory.RoastedKg <= inventory.RoastedLowStockThresholdKg ? "ниско ниво" : "во ред";
            var reply = $"Моментална залиха:\n• Сурови: {inventory.RawKg.ToString("N2", culture)} kg — {rawStatus}\n• Печени: {inventory.RoastedKg.ToString("N2", culture)} kg — {roastedStatus}\n• Вкупно: {inventory.TotalKg.ToString("N2", culture)} kg.";

            return new AssistantResponse
            {
                Reply = reply,
                Actions = BuildActions(user, (PermissionNames.InventoryView, "Отвори залиха", "/Inventory", "bi-box-seam"),
                    (PermissionNames.InventoryManage, "Ажурирај залиха", "/Inventory/Update", "bi-pencil-square"))
            };
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Assistant inventory check failed");
            return new AssistantResponse { Reply = "Не можев моментално да ја проверам залихата. Обиди се повторно." };
        }
    }

    private async Task<AssistantResponse> GetSalesAnswerAsync(ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        if (!Can(user, PermissionNames.SalesView))
        {
            return new AssistantResponse { Reply = "Немаш дозвола за преглед на продажбите." };
        }

        try
        {
            var sales = await _context.Sales.AsNoTracking().ToListAsync(cancellationToken);
            var monthStart = new DateTime(DateTime.Now.Year, DateTime.Now.Month, 1);
            var monthly = sales.Where(sale => sale.Date >= monthStart).ToList();
            var culture = CultureInfo.GetCultureInfo("mk-MK");
            var reply = $"Продажби:\n• Вкупен промет: {sales.Sum(sale => sale.Total).ToString("N0", culture)} ден.\n• Овој месец: {monthly.Sum(sale => sale.Total).ToString("N0", culture)} ден.\n• Продадена количина овој месец: {monthly.Sum(sale => sale.QuantityKg).ToString("N2", culture)} kg\n• Број на продажби овој месец: {monthly.Count}.";

            return new AssistantResponse
            {
                Reply = reply,
                Actions = BuildActions(user, (PermissionNames.SalesView, "Сите продажби", "/Sales", "bi-bag-check"),
                    (PermissionNames.ReportsView, "Отвори извештаи", "/Reports/DateRange", "bi-bar-chart"))
            };
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Assistant sales check failed");
            return new AssistantResponse { Reply = "Не можев моментално да го проверам прометот. Обиди се повторно." };
        }
    }

    private async Task<AssistantResponse> GetFinanceAnswerAsync(ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        if (!Can(user, PermissionNames.ReportsView) && !Can(user, PermissionNames.ExpensesView))
        {
            return new AssistantResponse { Reply = "Немаш дозвола за преглед на финансиските податоци." };
        }

        try
        {
            var sales = await _context.Sales.AsNoTracking().SumAsync(sale => (double?)sale.Total, cancellationToken) ?? 0;
            var expenses = await _context.Expenses.AsNoTracking().SumAsync(expense => (double?)expense.Amount, cancellationToken) ?? 0;
            var culture = CultureInfo.GetCultureInfo("mk-MK");
            var reply = $"Финансиски преглед:\n• Приход: {sales.ToString("N0", culture)} ден.\n• Трошоци: {expenses.ToString("N0", culture)} ден.\n• Нето добивка: {(sales - expenses).ToString("N0", culture)} ден.";

            return new AssistantResponse
            {
                Reply = reply,
                Actions = BuildActions(user, (PermissionNames.ReportsView, "Извештај по период", "/Reports/DateRange", "bi-file-earmark-bar-graph"),
                    (PermissionNames.ExpensesView, "Отвори трошоци", "/Expenses", "bi-wallet2"))
            };
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Assistant finance check failed");
            return new AssistantResponse { Reply = "Не можев моментално да ги проверам финансиските податоци. Обиди се повторно." };
        }
    }

    private async Task<string?> AskOpenAiAsync(string message, ClaimsPrincipal user, string apiKey, CancellationToken cancellationToken)
    {
        try
        {
            var context = await BuildBusinessContextAsync(cancellationToken);
            var model = _configuration["OPENAI_MODEL"] ?? "gpt-6.2-sol";
            var systemPrompt = $"Ти си Arenahazelnut AI, краток и практичен асистент за систем за залиха и продажби на лешници. Одговарај на јазикот на корисникот, најчесто македонски. Не измислувај бројки. Не кажувај дека си извршил промена во база; за промени упати го корисникот преку копче. Дај јасни чекори во максимум 5 кратки реченици. Корисничка улога: {user.FindFirstValue(ClaimTypes.Role) ?? "непозната"}.\n\nАктуелен контекст:\n{context}";
            var payload = new
            {
                model,
                input = new object[]
                {
                    new { role = "system", content = systemPrompt },
                    new { role = "user", content = message }
                },
                max_output_tokens = 450
            };

            using var request = new HttpRequestMessage(HttpMethod.Post, "v1/responses");
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
            request.Content = JsonContent.Create(payload);
            using var response = await _httpClient.SendAsync(request, cancellationToken);
            var json = await response.Content.ReadAsStringAsync(cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                _logger.LogWarning("OpenAI assistant request failed with {StatusCode}: {Body}", response.StatusCode, json[..Math.Min(json.Length, 500)]);
                return null;
            }

            using var document = JsonDocument.Parse(json);
            if (document.RootElement.TryGetProperty("output_text", out var outputText))
            {
                return outputText.GetString();
            }

            foreach (var output in document.RootElement.GetProperty("output").EnumerateArray())
            {
                if (!output.TryGetProperty("content", out var content)) continue;
                foreach (var item in content.EnumerateArray())
                {
                    if (item.TryGetProperty("text", out var text)) return text.GetString();
                }
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "OpenAI assistant request failed");
        }

        return null;
    }

    private async Task<string> BuildBusinessContextAsync(CancellationToken cancellationToken)
    {
        var inventory = await _context.Inventory.AsNoTracking().FirstOrDefaultAsync(cancellationToken);
        var sales = await _context.Sales.AsNoTracking().ToListAsync(cancellationToken);
        var expenses = await _context.Expenses.AsNoTracking().ToListAsync(cancellationToken);
        return $"Залиха: сурови {inventory?.RawKg ?? 0:N2} kg, печени {inventory?.RoastedKg ?? 0:N2} kg, вкупно {inventory?.TotalKg ?? 0:N2} kg. Продажби: {sales.Count}, промет {sales.Sum(sale => sale.Total):N0} ден. Трошоци: {expenses.Sum(expense => expense.Amount):N0} ден.";
    }

    private static List<AssistantAction> BuildNavigationActions(string message, ClaimsPrincipal user)
    {
        if (ContainsAny(message, "календар", "резервац", "rezervac"))
        {
            return BuildActions(user, (PermissionNames.ReservationsView, "Отвори резервации", "/Reservations", "bi-calendar2-check"));
        }
        if (ContainsAny(message, "кала", "kalk", "пресмет", "presmet"))
        {
            return BuildActions(user, (PermissionNames.CalculatorView, "Отвори калкулатор", "/Calculator", "bi-calculator"));
        }
        if (ContainsAny(message, "каса", "kasa", "cash", "брза продажб", "brza prodazb"))
        {
            return BuildActions(user, (PermissionNames.SalesManage, "Отвори брза каса", "/Sales/CashRegister", "bi-cash-coin"));
        }
        if (ContainsAny(message, "извешта", "izvest", "report"))
        {
            return BuildActions(user, (PermissionNames.ReportsView, "Отвори извештаи", "/Reports/DateRange", "bi-bar-chart"));
        }
        if (ContainsAny(message, "новa продажб", "нова продажб", "nova prodazb", "додади продажб"))
        {
            return BuildActions(user, (PermissionNames.SalesManage, "Нова продажба", "/Sales/Create", "bi-plus-circle"));
        }
        if (ContainsAny(message, "производ", "proizvod"))
        {
            return BuildActions(user, (PermissionNames.ProductsManage, "Отвори производи", "/Products", "bi-boxes"));
        }

        return new List<AssistantAction>();
    }

    private static List<AssistantAction> BuildSuggestedActions(ClaimsPrincipal user) =>
        BuildActions(user,
            (PermissionNames.InventoryView, "Провери залиха", "/Inventory", "bi-box-seam"),
            (PermissionNames.SalesManage, "Брза каса", "/Sales/CashRegister", "bi-cash-coin"),
            (PermissionNames.ReportsView, "Извештаи", "/Reports/DateRange", "bi-bar-chart"));

    private static List<AssistantAction> BuildActions(ClaimsPrincipal user, params (string Permission, string Label, string Url, string Icon)[] actions) =>
        actions.Where(action => Can(user, action.Permission))
            .Select(action => new AssistantAction { Label = action.Label, Url = action.Url, Icon = action.Icon })
            .ToList();

    private static bool Can(ClaimsPrincipal user, string permission) =>
        user.IsInRole("Admin") || user.HasClaim("permission", permission);

    private static bool ContainsAny(string value, params string[] needles) =>
        needles.Any(value.Contains);
}

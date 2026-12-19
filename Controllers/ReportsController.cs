using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using HazelnutVeb.Data;
using HazelnutVeb.Models;
using HazelnutVeb.Security;

namespace HazelnutVeb.Controllers
{
    [PermissionAuthorize(PermissionNames.ReportsView)]
    public class ReportsController : Controller
    {
        private readonly AppDbContext _context;

        public ReportsController(AppDbContext context)
        {
            _context = context;
        }

        public async Task<IActionResult> Monthly(int? month, int? year)
        {
            int m = month ?? DateTime.Now.Month;
            int y = year ?? DateTime.Now.Year;

            DateTime start = new DateTime(y, m, 1);
            DateTime end = start.AddMonths(1);

            try
            {
                var sales = await _context.Sales
                    .Where(s => s.Date >= start && s.Date < end)
                    .ToListAsync() ?? new List<Sale>();

                var expenses = await _context.Expenses
                    .Where(e => e.Date >= start && e.Date < end)
                    .ToListAsync() ?? new List<Expense>();

                var model = new MonthlyReportViewModel
                {
                    Month = m,
                    Year = y,
                    TotalSales = sales.Any() ? sales.Sum(s => s.Total) : 0,
                    TotalExpenses = expenses.Any() ? expenses.Sum(e => e.Amount) : 0,
                    TotalKg = sales.Any() ? sales.Sum(s => s.QuantityKg) : 0,
                    TotalTransactions = sales.Count
                };

                model.Profit = model.TotalSales - model.TotalExpenses;

                return View(model);
            }
            catch (Exception)
            {
                return View(new MonthlyReportViewModel
                {
                    Month = m,
                    Year = y,
                    TotalSales = 0,
                    TotalExpenses = 0,
                    TotalKg = 0,
                    TotalTransactions = 0,
                    Profit = 0
                });
            }
        }

        public async Task<IActionResult> Yearly(int year)
        {
            if (year == 0)
            {
                year = DateTime.Now.Year;
            }

            DateTime start = new DateTime(year, 1, 1);
            DateTime end = start.AddYears(1);

            try
            {
                var sales = await _context.Sales
                    .Where(s => s.Date >= start && s.Date < end)
                    .ToListAsync() ?? new List<Sale>();

                var model = new YearlyReportViewModel
                {
                    Year = year,
                    TotalRevenue = sales.Any() ? sales.Sum(s => s.QuantityKg * s.PricePerKg) : 0,
                    TotalQuantity = sales.Any() ? sales.Sum(s => s.QuantityKg) : 0,
                    TotalSalesCount = sales.Count
                };

                return View(model);
            }
            catch (Exception)
            {
                return View(new YearlyReportViewModel
                {
                    Year = year,
                    TotalRevenue = 0,
                    TotalQuantity = 0,
                    TotalSalesCount = 0
                });
            }
        }

        public async Task<IActionResult> DateRange(DateTime? startDate, DateTime? endDate)
        {
            var model = new DateRangeReportViewModel
            {
                StartDate = startDate?.Date,
                EndDate = endDate?.Date
            };

            if (startDate.HasValue && endDate.HasValue && startDate.Value.Date > endDate.Value.Date)
            {
                model.ErrorMessage = "Почетниот датум не може да биде после крајниот датум.";
                return View(model);
            }

            try
            {
                DateTime? start = startDate.HasValue
                    ? DateTime.SpecifyKind(startDate.Value.Date, DateTimeKind.Utc)
                    : null;
                DateTime? endExclusive = endDate.HasValue
                    ? DateTime.SpecifyKind(endDate.Value.Date.AddDays(1), DateTimeKind.Utc)
                    : null;

                var salesQuery = _context.Sales.AsNoTracking().AsQueryable();
                var expensesQuery = _context.Expenses.AsNoTracking().AsQueryable();

                if (start.HasValue)
                {
                    salesQuery = salesQuery.Where(s => s.Date >= start.Value);
                    expensesQuery = expensesQuery.Where(e => e.Date >= start.Value);
                }

                if (endExclusive.HasValue)
                {
                    salesQuery = salesQuery.Where(s => s.Date < endExclusive.Value);
                    expensesQuery = expensesQuery.Where(e => e.Date < endExclusive.Value);
                }

                var sales = await salesQuery.ToListAsync() ?? new List<Sale>();
                var expenses = await expensesQuery.ToListAsync() ?? new List<Expense>();

                model.TotalRevenue = sales.Sum(s => s.Total);
                model.TotalExpenses = expenses.Sum(e => e.Amount);
                model.Profit = model.TotalRevenue - model.TotalExpenses;
                model.TotalQuantity = sales.Sum(s => s.QuantityKg);
                model.TotalSalesCount = sales.Count;
                model.TotalExpenseCount = expenses.Count;

                return View(model);
            }
            catch (Exception)
            {
                model.ErrorMessage = "Извештајот моментално не може да се вчита. Обиди се повторно.";
                return View(model);
            }
        }
    }
}

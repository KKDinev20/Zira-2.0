using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Zira.Data;
using Zira.Data.Enums;
using Zira.Data.Models;

namespace Zira.Presentation;

public static class E2EDataSeeder
{
    private const string CurrencyCode = "BGN";

    public static async Task SeedAsync(IServiceProvider services, IConfiguration configuration)
    {
        var email = configuration["E2E:SeedUserEmail"];
        var password = configuration["E2E:SeedUserPassword"];

        if (string.IsNullOrEmpty(email) || string.IsNullOrEmpty(password))
        {
            return;
        }

        using var scope = services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var db = scope.ServiceProvider.GetRequiredService<EntityContext>();

        await EnsureCurrencyAsync(db);
        var user = await EnsureUserAsync(users, email, password);

        var today = DateTime.UtcNow.Date;
        var thisMonth = new DateTime(today.Year, today.Month, 1);

        if (!await db.Transactions.AnyAsync(t => t.UserId == user.Id))
        {
            AddTransactions(db, user.Id, today, thisMonth);
        }

        if (!await db.Budgets.AnyAsync(b => b.UserId == user.Id))
        {
            AddBudgets(db, user.Id, thisMonth);
        }

        if (!await db.SavingsGoals.AnyAsync(g => g.UserId == user.Id))
        {
            AddSavingsGoals(db, user.Id, today);
        }

        if (!await db.Reminders.AnyAsync(r => r.UserId == user.Id))
        {
            AddReminders(db, user.Id, today);
        }

        if (!await db.ReminderSettings.AnyAsync(s => s.UserId == user.Id))
        {
            // Off, so the background service never emails the test address
            db.ReminderSettings.Add(new ReminderSettings
            {
                Id = Guid.NewGuid(),
                UserId = user.Id,
                EnableBillReminders = false,
                EnableBudgetAlerts = false,
            });
        }

        await db.SaveChangesAsync();
    }

    private static async Task EnsureCurrencyAsync(EntityContext db)
    {
        if (!await db.Currencies.AnyAsync(c => c.Code == CurrencyCode))
        {
            db.Currencies.Add(new Currency { Code = CurrencyCode, Name = "Bulgarian Lev", Symbol = "лв." });
            await db.SaveChangesAsync();
        }
    }

    private static async Task<ApplicationUser> EnsureUserAsync(
        UserManager<ApplicationUser> users,
        string email,
        string password)
    {
        var user = await users.FindByEmailAsync(email);
        if (user != null)
        {
            return user;
        }

        user = new ApplicationUser
        {
            UserName = email,
            Email = email,
            EmailConfirmed = true,
            FirstName = "E2E",
            LastName = "Tester",
            Birthday = new DateTime(2000, 1, 1),
            PreferredCurrencyCode = CurrencyCode,
        };

        var result = await users.CreateAsync(user, password);
        if (!result.Succeeded)
        {
            throw new InvalidOperationException(
                "Could not create the E2E user: " + string.Join("; ", result.Errors.Select(e => e.Description)));
        }

        return user;
    }

    // Six months of salary, some freelance income and everyday expenses.
    // Amounts vary a little by month so the charts and comparisons have something to show.
    private static void AddTransactions(EntityContext db, Guid userId, DateTime today, DateTime thisMonth)
    {
        var expenses = new (Categories Category, decimal Amount, int Day, string Remark)[]
        {
            (Categories.Bills, 650m, 1, "Наем"),
            (Categories.Food, 180m, 3, "Супермаркет"),
            (Categories.Utilities, 95m, 5, "Ток"),
            (Categories.Utilities, 55m, 6, "Вода"),
            (Categories.Transportation, 90m, 8, "Гориво"),
            (Categories.Food, 140m, 12, "Супермаркет"),
            (Categories.Entertainment, 60m, 14, "Кино и вечеря"),
            (Categories.Healthcare, 40m, 18, "Аптека"),
            (Categories.Clothing, 120m, 21, "Зимно яке"),
        };

        var counter = 0;

        for (var monthsBack = 5; monthsBack >= 0; monthsBack--)
        {
            var monthStart = thisMonth.AddMonths(-monthsBack);

            // 0.90 to 1.15, different for each month
            var factor = 0.90m + (monthsBack % 4 * 0.08m);

            AddTransaction(
                db, userId, ref counter, TransactionType.Income, null, Sources.Salary,
                2400m, ClampToToday(monthStart, 1, today), "Заплата");

            if (monthsBack % 2 == 0)
            {
                AddTransaction(
                    db, userId, ref counter, TransactionType.Income, null, Sources.Freelance,
                    450m, ClampToToday(monthStart, 15, today), "Уебсайт за клиент");
            }

            foreach (var (category, amount, day, remark) in expenses)
            {
                var date = ClampToToday(monthStart, day, today);

                // Skip this month's expenses that would land in the future
                if (monthsBack == 0 && monthStart.AddDays(day - 1) > today)
                {
                    continue;
                }

                var value = category == Categories.Bills ? amount : Math.Round(amount * factor, 2);
                AddTransaction(db, userId, ref counter, TransactionType.Expense, category, null, value, date, remark);
            }
        }
    }

    private static void AddTransaction(
        EntityContext db,
        Guid userId,
        ref int counter,
        TransactionType type,
        Categories? category,
        Sources? source,
        decimal amount,
        DateTime date,
        string remark)
    {
        db.Transactions.Add(new Transaction
        {
            Id = Guid.NewGuid(),
            TransactionId = $"{date:yyyyMMdd}{++counter:D6}",
            UserId = userId,
            Type = type,
            Category = category,
            Source = source,
            Amount = amount,
            Date = date,
            Remark = remark,
            CurrencyCode = CurrencyCode,
        });
    }

    // This month and last month. The limits are chosen so this month shows one budget
    // under its threshold, one over the threshold and one exceeded.
    private static void AddBudgets(EntityContext db, Guid userId, DateTime thisMonth)
    {
        var budgets = new (Categories Category, decimal Amount, decimal Threshold)[]
        {
            (Categories.Food, 400m, 80m),
            (Categories.Utilities, 120m, 80m),
            (Categories.Transportation, 250m, 75m),
            (Categories.Entertainment, 150m, 70m),
        };

        var counter = 0;
        foreach (var month in new[] { thisMonth.AddMonths(-1), thisMonth })
        {
            foreach (var (category, amount, threshold) in budgets)
            {
                db.Budgets.Add(new Budget
                {
                    Id = Guid.NewGuid(),
                    BudgetId = $"{month:yyyyMM}{++counter:D6}",
                    UserId = userId,
                    Category = category,
                    Amount = amount,
                    WarningThreshold = threshold,
                    Month = month,
                    CurrencyCode = CurrencyCode,
                });
            }
        }
    }

    private static void AddSavingsGoals(EntityContext db, Guid userId, DateTime today)
    {
        db.SavingsGoals.AddRange(
            new SavingsGoal
            {
                Id = Guid.NewGuid(),
                UserId = userId,
                Name = "Нов лаптоп",
                TargetAmount = 2500m,
                CurrentAmount = 900m,
                TargetDate = today.AddMonths(6),
                CreatedAt = today.AddMonths(-3),
                Remark = "За университета",
                CurrencyCode = CurrencyCode,
            },
            new SavingsGoal
            {
                Id = Guid.NewGuid(),
                UserId = userId,
                Name = "Лятна ваканция",
                TargetAmount = 1500m,
                CurrentAmount = 1150m,
                TargetDate = today.AddMonths(4),
                CreatedAt = today.AddMonths(-5),
                CurrencyCode = CurrencyCode,
            },
            new SavingsGoal
            {
                Id = Guid.NewGuid(),
                UserId = userId,
                Name = "Спешен фонд",
                TargetAmount = 3000m,
                CurrentAmount = 3000m,
                TargetDate = today.AddMonths(-1),
                CreatedAt = today.AddMonths(-12),
                Remark = "Постигната цел",
                CurrencyCode = CurrencyCode,
            });
    }

    private static void AddReminders(EntityContext db, Guid userId, DateTime today)
    {
        db.Reminders.AddRange(
            new Reminder
            {
                Id = Guid.NewGuid(),
                UserId = userId,
                Title = "Сметка за ток",
                Amount = 95m,
                DueDate = today.AddDays(3),
                Status = ReminderStatus.Pending,
                CurrencyCode = CurrencyCode,
            },
            new Reminder
            {
                Id = Guid.NewGuid(),
                UserId = userId,
                Title = "Интернет",
                Amount = 35m,
                DueDate = today.AddDays(10),
                Status = ReminderStatus.Pending,
                CurrencyCode = CurrencyCode,
            },
            new Reminder
            {
                Id = Guid.NewGuid(),
                UserId = userId,
                Title = "Застраховка на колата",
                Remark = "Годишна вноска",
                Amount = 420m,
                DueDate = today.AddDays(-2),
                Status = ReminderStatus.Overdue,
                CurrencyCode = CurrencyCode,
            });
    }

    // The given day of the month, but never later than today
    private static DateTime ClampToToday(DateTime monthStart, int day, DateTime today)
    {
        var date = monthStart.AddDays(day - 1);
        return date > today ? today : date;
    }
}
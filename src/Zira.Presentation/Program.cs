using System;
using System.Linq;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Zira.Data;
using Zira.Data.Enums;
using Zira.Data.Models;
using Zira.Presentation;
using Zira.Services;
using Zira.Services.Identity.Constants;
using Zira.Services.Reminder.Internals;

var builder = WebApplication.CreateBuilder(args);
builder.Services
    .AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(
        CookieAuthenticationDefaults.AuthenticationScheme,
        options =>
        {
            options.LoginPath = "/login";
            options.LogoutPath = "/logout";
            options.AccessDeniedPath = "/access-denied";
        });

builder.Services.AddAuthorization(
    options =>
    {
        options.AddPolicy(
            Policies.UserPolicy,
            policyBuilder =>
            {
                policyBuilder.RequireAuthenticatedUser();
                policyBuilder.AddAuthenticationSchemes(CookieAuthenticationDefaults.AuthenticationScheme);
            });
    });

builder.Services.AddControllersWithViews(options => options.Filters.Add(new AutoValidateAntiforgeryTokenAttribute()));

builder.Services.AddHttpContextAccessor();

builder.Services.AddData(builder.Configuration);
builder.Services.AddServices(builder.Configuration);

builder.Services.Configure<AuthenticationOptions>(options =>
{
    options.DefaultScheme = CookieAuthenticationDefaults.AuthenticationScheme;
    options.DefaultAuthenticateScheme = CookieAuthenticationDefaults.AuthenticationScheme;
    options.DefaultChallengeScheme = CookieAuthenticationDefaults.AuthenticationScheme;
    options.DefaultSignInScheme = CookieAuthenticationDefaults.AuthenticationScheme;
});

var supportedCultures = new[] { "en", "bg" };
var defaultCulture = builder.Configuration["Localization:DefaultCulture"] ?? "en";

builder.Services.Configure<RequestLocalizationOptions>(options =>
{
    options.SetDefaultCulture(defaultCulture)
        .AddSupportedCultures(supportedCultures)
        .AddSupportedUICultures(supportedCultures);
});

var app = builder.Build();

var seedEmail = app.Configuration["E2E:SeedUserEmail"];
if (!string.IsNullOrEmpty(seedEmail))
{
    using var scope = app.Services.CreateScope();
    var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
    var db = scope.ServiceProvider.GetRequiredService<EntityContext>();
 
    if (await users.FindByEmailAsync(seedEmail) == null)
    {
        if (!await db.Currencies.AnyAsync(c => c.Code == "BGN"))
        {
            db.Currencies.Add(new Zira.Data.Models.Currency { Code = "BGN", Name = "Bulgarian Lev", Symbol = "лв." });
            await db.SaveChangesAsync();
        }
 
        var user = new ApplicationUser
        {
            UserName = seedEmail,
            Email = seedEmail,
            EmailConfirmed = true,
            FirstName = "E2E",
            LastName = "Tester",
            Birthday = new DateTime(2000, 1, 1),
            PreferredCurrencyCode = "BGN",
        };
 
        var result = await users.CreateAsync(user, app.Configuration["E2E:SeedUserPassword"]!);
        if (!result.Succeeded)
        {
            throw new InvalidOperationException(
                "Could not create the E2E user: " + string.Join("; ", result.Errors.Select(e => e.Description)));
        }
 
        // await users.AddToRoleAsync(user, "User");
 
        var today = DateTime.UtcNow.Date;
        var expenses = new (Categories Category, decimal Amount)[]
        {
            (Categories.Food, 320m),
            (Categories.Utilities, 150m),
            (Categories.Transportation, 90m),
            (Categories.Entertainment, 60m),
        };
        var counter = 0;
 
        for (var monthsBack = 5; monthsBack >= 0; monthsBack--)
        {
            var monthStart = new DateTime(today.Year, today.Month, 1).AddMonths(-monthsBack);
            var date = monthsBack == 0 ? new DateTime(Math.Min(today.Ticks, monthStart.AddDays(4).Ticks)) : monthStart.AddDays(9);
 
            db.Transactions.Add(new Zira.Data.Models.Transaction
            {
                Id = Guid.NewGuid(),
                TransactionId = $"{date:yyyyMMdd}{++counter:D6}",
                UserId = user.Id,
                Type = TransactionType.Income,
                Amount = 2000m,
                Date = date,
                CurrencyCode = "BGN",
            });
 
            foreach (var (category, amount) in expenses)
            {
                db.Transactions.Add(new Zira.Data.Models.Transaction
                {
                    Id = Guid.NewGuid(),
                    TransactionId = $"{date:yyyyMMdd}{++counter:D6}",
                    UserId = user.Id,
                    Type = TransactionType.Expense,
                    Category = category,
                    Amount = amount,
                    Date = date,
                    CurrencyCode = "BGN",
                });
            }
        }
 
        await db.SaveChangesAsync();
    }
}


await app.PrepareAsync();

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    app.UseHsts();
    app.UseHttpsRedirection();
}

app.UseStaticFiles();
app.UseRequestLocalization();

app.UseRouting();

app.UseAuthentication();
app.UseAuthorization();

app.MapHub<NotificationHub>("/notificationHub");

app.MapControllers();

app.Run();

public partial class Program
{
}
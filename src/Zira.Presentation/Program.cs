using System;
using System.Linq;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Zira.Data;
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

builder.Services.Configure<RequestLocalizationOptions>(options =>
{
    options.SetDefaultCulture("en")
        .AddSupportedCultures(supportedCultures)
        .AddSupportedUICultures(supportedCultures);
});

var app = builder.Build();

var seedEmail = app.Configuration["E2E:SeedUserEmail"];
if (!string.IsNullOrEmpty(seedEmail))
{
    using var scope = app.Services.CreateScope();
    var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();

    if (await users.FindByEmailAsync(seedEmail) == null)
    {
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

        // If Policies.UserPolicy requires a role, add it here, e.g.:
        // await users.AddToRoleAsync(user, "User");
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
using System.Linq;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Localization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Zira.Data;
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

// Localization:DefaultCulture forces a language (the e2e tests use "bg").
// Without it, the site follows the visitor's browser language and falls back to English.
var forcedCulture = builder.Configuration["Localization:DefaultCulture"];

builder.Services.Configure<RequestLocalizationOptions>(options =>
{
    options.SetDefaultCulture(forcedCulture ?? "en")
        .AddSupportedCultures(supportedCultures)
        .AddSupportedUICultures(supportedCultures);

    if (!string.IsNullOrEmpty(forcedCulture))
    {
        // Ignore the browser's Accept-Language header; the language toggle (cookie) still works
        options.RequestCultureProviders = options.RequestCultureProviders
            .Where(p => p is not AcceptLanguageHeaderRequestCultureProvider)
            .ToList();
    }
});

var app = builder.Build();

await app.PrepareAsync();

// Test account with sample data, only when E2E:SeedUserEmail is set (CI or a local test run)
await E2EDataSeeder.SeedAsync(app.Services, app.Configuration);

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
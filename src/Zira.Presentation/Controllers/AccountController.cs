using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Zira.Common;
using Zira.Data;
using Zira.Data.Models;
using Zira.Presentation.Extensions;
using Zira.Presentation.Models;

namespace Zira.Presentation.Controllers;

[Authorize(AuthenticationSchemes = CookieAuthenticationDefaults.AuthenticationScheme)]
public class AccountController : Controller
{
    private const string DefaultAvatarUrl = "/dashboard/assets/img/avatars/default.jpg";
    private const string AvatarUrlPrefix = "/uploads/avatars/";
    private static readonly string[] AllowedAvatarExtensions = { ".jpg", ".jpeg", ".png", ".gif" };

    private readonly UserManager<ApplicationUser> userManager;
    private readonly EntityContext context;
    private readonly IWebHostEnvironment webHostEnvironment;

    public AccountController(
        UserManager<ApplicationUser> userManager,
        EntityContext context,
        IWebHostEnvironment webHostEnvironment)
    {
        this.userManager = userManager;
        this.context = context;
        this.webHostEnvironment = webHostEnvironment;
    }

    // Create ProfileVM to return in the View
    [HttpGet("/profile")]
    public async Task<IActionResult> Profile()
    {
        await this.SetGlobalUserInfoAsync(this.userManager, this.context);

        var user = await this.userManager.GetUserAsync(this.User);
        if (user == null)
        {
            return this.RedirectToAction("Login", "Authentication");
        }

        var currencies = await this.context.Currencies.ToListAsync();
        this.ViewBag.Currencies = currencies;

        var viewModel = new ProfileViewModel
        {
            FirstName = user!.FirstName,
            LastName = user!.LastName,
            Email = user!.Email,
            BirthDate = user.Birthday,
            AvatarUrl = string.IsNullOrEmpty(user.ImageUrl)
                ? DefaultAvatarUrl
                : user.ImageUrl,
            PreferredCurrency = user.PreferredCurrency,
            PreferredCurrencyCode = user.PreferredCurrencyCode,
        };

        return this.View(viewModel);
    }

    [HttpPost("/profile/update")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> UpdateProfile(
        string firstName,
        string lastName,
        string email,
        DateTime birthDate,
        IFormFile? avatarFile,
        string preferredCurrency,
        bool resetAvatar = false)
    {
        var user = await this.userManager.GetUserAsync(this.User);
        if (user == null)
        {
            return this.RedirectToAction("Login", "Authentication");
        }

        user.FirstName = firstName;
        user.LastName = lastName;
        user.Email = email;
        user.NormalizedEmail = email.ToUpper();
        user.Birthday = birthDate;

        if (string.IsNullOrEmpty(preferredCurrency))
        {
            user.PreferredCurrencyCode = "BGN";
        }
        else
        {
            user.PreferredCurrencyCode = preferredCurrency;
        }

        var currency = await this.context.Currencies
            .FirstOrDefaultAsync(c => c.Code == user.PreferredCurrencyCode);

        if (currency != null)
        {
            user.PreferredCurrency = currency;
        }
        else
        {
            var defaultCurrency = await this.context.Currencies.FirstOrDefaultAsync(c => c.Code == "BGN");
            if (defaultCurrency != null)
            {
                user.PreferredCurrency = defaultCurrency;
                user.PreferredCurrencyCode = "BGN";
            }
        }

        var previousImageUrl = user.ImageUrl;

        if (resetAvatar)
        {
            user.ImageUrl = DefaultAvatarUrl;
        }
        else if (avatarFile != null && avatarFile.Length > 0)
        {
            if (!IsAllowedAvatar(avatarFile))
            {
                this.TempData["ErrorMessage"] = AccountText.InvalidAvatar;
                return this.RedirectToAction("Profile");
            }

            user.ImageUrl = await this.SaveAvatarAsync(avatarFile);
        }

        var result = await this.userManager.UpdateAsync(user);
        if (!result.Succeeded)
        {
            // The new upload is not used, so remove it again
            if (user.ImageUrl != previousImageUrl)
            {
                this.DeleteUploadedAvatar(user.ImageUrl);
            }

            this.TempData["ErrorMessage"] = AccountText.UpdateError;
            return this.RedirectToAction("Profile");
        }

        if (user.ImageUrl != previousImageUrl)
        {
            this.DeleteUploadedAvatar(previousImageUrl);
        }

        this.TempData["SuccessMessage"] = AccountText.ProfileSuccess;
        return this.RedirectToAction("Profile");
    }

    [HttpGet("/complete-profile")]
    public async Task<IActionResult> CompleteProfile()
    {
        var user = await this.userManager.GetUserAsync(this.User);
        if (user == null)
        {
            return this.RedirectToDefault();
        }

        var applicationUser = await this.context.Users
            .FirstOrDefaultAsync(u => u.Id == user.Id);

        var viewModel = new CompleteProfileViewModel
        {
            FirstName = applicationUser?.FirstName,
            LastName = applicationUser?.LastName,
            BirthDate = applicationUser?.Birthday ?? DateTime.MinValue,
            AvatarUrl = applicationUser?.ImageUrl,
        };

        return this.View(viewModel);
    }

    // Take params from the fields -> same as UpdateProfile
    [HttpPost("/complete-profile")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CompleteProfile(CompleteProfileViewModel model, IFormFile? avatarUrl)
    {
        if (this.ModelState.IsValid)
        {
            var user = await this.userManager.GetUserAsync(this.User);
            if (user == null)
            {
                return this.RedirectToAction(nameof(AuthenticationController.Login), "Authentication");
            }

            var applicationUser = await this.context.Users
                .FirstOrDefaultAsync(u => u.Id == user.Id);

            if (applicationUser != null)
            {
                applicationUser.FirstName = model.FirstName;
                applicationUser.LastName = model.LastName;
                applicationUser.Birthday = model.BirthDate;

                if (avatarUrl != null && avatarUrl.Length > 0)
                {
                    if (!IsAllowedAvatar(avatarUrl))
                    {
                        this.ModelState.AddModelError("AvatarUrl", AccountText.InvalidAvatar);
                        return this.View(model);
                    }

                    var previousImageUrl = applicationUser.ImageUrl;
                    applicationUser.ImageUrl = await this.SaveAvatarAsync(avatarUrl);
                    this.DeleteUploadedAvatar(previousImageUrl);
                }
                else if (string.IsNullOrEmpty(applicationUser.ImageUrl))
                {
                    applicationUser.ImageUrl = DefaultAvatarUrl;
                }

                applicationUser.PreferredCurrencyCode = "BGN";

                var defaultCurrency = await this.context.Currencies.FirstOrDefaultAsync(c => c.Code == "BGN");
                if (defaultCurrency != null)
                {
                    applicationUser.PreferredCurrency = defaultCurrency;
                }

                this.context.Users.Update(applicationUser);
                await this.context.SaveChangesAsync();

                return this.RedirectToDefault();
            }
        }

        return this.View(model);
    }

    [HttpGet("/profile/change-password")]
    public IActionResult ChangePassword(ChangePasswordViewModel model)
    {
        return this.View(model);
    }

    // Get user and change its password with userManager.ChangePasswordAsync
    [HttpPost("/profile/change-password")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ChangePasswordAsync(ChangePasswordViewModel model)
    {
        if (!this.ModelState.IsValid)
        {
            return this.View(model);
        }

        var user = await this.userManager.GetUserAsync(this.User);
        if (user == null)
        {
            return this.RedirectToAction("Login", "Authentication");
        }

        var result = await this.userManager.ChangePasswordAsync(user, model.CurrentPassword, model.NewPassword);
        if (!result.Succeeded)
        {
            foreach (var error in result.Errors)
            {
                this.ModelState.AddModelError(string.Empty, error.Description);
            }

            return this.View(model);
        }

        this.TempData["SuccessMessage"] = AccountText.PasswordSuccess;
        return this.RedirectToAction("Profile");
    }

    [HttpGet("/profile/notification-preferences")]
    public async Task<IActionResult> NotificationPreferences()
    {
        await this.SetGlobalUserInfoAsync(this.userManager, this.context);
        var user = await this.userManager.GetUserAsync(this.User);
        if (user == null)
        {
            return this.RedirectToAction("Login", "Authentication");
        }

        var settings = await this.context.ReminderSettings
            .FirstOrDefaultAsync(x => x.UserId == user.Id);

        if (settings == null)
        {
            settings = new ReminderSettings
            {
                EnableBillReminders = true,
                EnableBudgetAlerts = true,
            };
        }

        return this.View(settings);
    }

    // Call UpdateReminderSettings when getting the user
    [HttpPost("/profile/update-notifications")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> UpdateNotificationPreferences(
        bool enableBillReminders,
        bool enableBudgetAlerts)
    {
        var user = await this.userManager.GetUserAsync(this.User);
        if (user == null)
        {
            return this.RedirectToAction("Login", "Authentication");
        }

        await this.UpdateReminderSettings(user.Id, enableBillReminders, enableBudgetAlerts);

        this.TempData["SuccessMessage"] = AccountText.NotificationsSuccess;
        return this.RedirectToAction("NotificationPreferences");
    }

    // Create new ReminderSettings Model and add it to the db, else update it with the user's preferences
    private async Task UpdateReminderSettings(
        Guid userId,
        bool billReminders,
        bool budgetAlerts)
    {
        var settings = await this.context.ReminderSettings.FirstOrDefaultAsync(x => x.UserId == userId);

        if (settings == null)
        {
            settings = new ReminderSettings
            {
                UserId = userId,
                EnableBillReminders = billReminders,
                EnableBudgetAlerts = budgetAlerts,
            };
            await this.context.ReminderSettings.AddAsync(settings);
        }
        else
        {
            settings.EnableBillReminders = billReminders;
            settings.EnableBudgetAlerts = budgetAlerts;
            this.context.ReminderSettings.Update(settings);
        }

        await this.context.SaveChangesAsync();
    }

    private static bool IsAllowedAvatar(IFormFile file)
    {
        var extension = Path.GetExtension(file.FileName).ToLowerInvariant();
        return AllowedAvatarExtensions.Contains(extension);
    }

    private string AvatarFolderPath()
    {
        return Path.Combine(this.webHostEnvironment.WebRootPath, "uploads", "avatars");
    }

    // Save to wwwroot/uploads/avatars under a new random name and return the URL to store
    private async Task<string> SaveAvatarAsync(IFormFile file)
    {
        var folder = this.AvatarFolderPath();
        Directory.CreateDirectory(folder);

        var fileName = $"{Guid.NewGuid()}{Path.GetExtension(file.FileName).ToLowerInvariant()}";

        await using (var stream = new FileStream(Path.Combine(folder, fileName), FileMode.Create))
        {
            await file.CopyToAsync(stream);
        }

        return AvatarUrlPrefix + fileName;
    }

    // Delete an earlier upload; the default avatar and old-style paths are left alone
    private void DeleteUploadedAvatar(string? imageUrl)
    {
        if (string.IsNullOrEmpty(imageUrl)
            || !imageUrl.StartsWith(AvatarUrlPrefix, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        var path = Path.Combine(this.AvatarFolderPath(), Path.GetFileName(imageUrl));
        if (System.IO.File.Exists(path))
        {
            System.IO.File.Delete(path);
        }
    }
}
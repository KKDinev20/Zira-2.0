using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Zira.Common;
using Zira.Data;
using Zira.Data.Enums;
using Zira.Data.Models;
using Zira.Presentation.Extensions;
using Zira.Presentation.Models;
using Zira.Services.Identity.Constants;
using Zira.Services.Identity.Extensions;
using Zira.Services.Reminder.Internals;

namespace Zira.Presentation.Controllers
{
    [Authorize(Policies.UserPolicy)]
    public class AutomationController : Controller
    {
        private readonly EntityContext context;
        private readonly UserManager<ApplicationUser> userManager;
        private readonly IHubContext<NotificationHub> hubContext;
        private readonly ILogger<AutomationController> logger;

        public AutomationController(
            EntityContext context,
            UserManager<ApplicationUser> userManager,
            IHubContext<NotificationHub> hubContext,
            ILogger<AutomationController> logger)
        {
            this.context = context;
            this.userManager = userManager;
            this.hubContext = hubContext;
            this.logger = logger;
        }

        // Get the total reminders, the reminders for the view, calculate the total pages in order to map them all in PaginatedViewModel<ReminderViewModel>
        [HttpGet("/bill-reminders")]
        public async Task<IActionResult> BillReminders(int page = 1, int pageSize = 10)
        {
            await this.SetGlobalUserInfoAsync(this.userManager, this.context);

            var user = await this.userManager.GetUserAsync(this.User);
            if (user == null)
            {
                return this.RedirectToAction("Login", "Authentication");
            }

            pageSize = Paging.NormalizePageSize(pageSize);
            var totalReminders = await this.context.Reminders
                .Where(r => r.UserId == user.Id)
                .CountAsync();
            var totalPages = Paging.TotalPages(totalReminders, pageSize);
            page = Paging.ClampPage(page, totalPages);

            var reminders = await this.context.Reminders
                .Where(r => r.UserId == user.Id)
                .Include(r => r.Currency)
                .OrderBy(r => r.DueDate)
                .Select(
                    r => new ReminderViewModel
                    {
                        Id = r.Id,
                        Title = r.Title,
                        Amount = r.Amount,
                        DueDate = r.DueDate,
                        Currency = r.Currency,
                        CurrencyCode = r.CurrencyCode,
                    })
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
                .ToListAsync();

            var viewModel = new PaginatedViewModel<ReminderViewModel>
            {
                Items = reminders,
                CurrentPage = page,
                TotalPages = totalPages,
                PageSize = pageSize,
                ReminderCount = await this.context.Reminders.CountAsync(r => r.UserId == user.Id && !r.IsNotified),
            };

            return this.View(viewModel);
        }

        [HttpGet("/create-reminder")]
        public async Task<IActionResult> CreateReminder()
        {
            await this.SetGlobalUserInfoAsync(this.userManager, this.context);
            var availableCurrencies = await this.context.Currencies
                .Select(c => c.Code)
                .ToListAsync();
            var userId = this.User.GetUserId();
            var user = await this.userManager.FindByIdAsync(userId.ToString());
            this.ViewBag.Currencies = availableCurrencies;
            this.ViewBag.DefaultCurrency = user?.PreferredCurrencyCode ?? "BGN";

            return this.View(new ReminderViewModel());
        }

        // Create reminder and add it in the model
        // Set the title, remark, amount, duedate in the TempData
        [HttpPost("/create-reminder")]
        public async Task<IActionResult> CreateReminder(ReminderViewModel model)
        {
            await this.SetGlobalUserInfoAsync(this.userManager, this.context);

            if (!this.ModelState.IsValid)
            {
                return this.View(model);
            }

            var user = await this.userManager.GetUserAsync(this.User);
            if (user == null)
            {
                this.TempData["ErrorMessage"] = AccountText.UserNotFound;
                return this.View(model);
            }

            model.Currency = await this.context.Currencies
                .FirstOrDefaultAsync(c => c.Code == model.CurrencyCode);

            try
            {
                var reminder = new Reminder
                {
                    Id = Guid.NewGuid(),
                    UserId = user.Id,
                    Title = model.Title,
                    Remark = model.Remark,
                    Amount = model.Amount,
                    DueDate = model.DueDate,
                    Status = ReminderStatus.Pending,
                    IsNotified = false,
                    Currency = model.Currency,
                    CurrencyCode = model.CurrencyCode,
                };

                this.context.Reminders.Add(reminder);
                await this.context.SaveChangesAsync();

                this.TempData["ReminderTitle"] = reminder.Title;
                this.TempData["ReminderRemark"] = reminder.Remark;
                this.TempData["ReminderDueDate"] = reminder.DueDate.ToString("yyyy-MM-dd");
                this.TempData["ReminderAmount"] = reminder.Amount.ToString("N2");

                this.TempData["SuccessMessage"] = ReminderText.ReminderSuccess;
                return this.RedirectToAction("BillReminders");
            }
            catch (Exception ex)
            {
                this.logger.LogError(ex, "Failed to create reminder for user {UserId}", user.Id);
                this.TempData["ErrorMessage"] = ReminderText.ReminderCreateError;
                return this.View(model);
            }
        }

        // Generate the message body and add it to the receiveNotification method
        [HttpPost("/send-notification/{reminderId}")]
        public async Task<IActionResult> SendNotification(Guid reminderId)
        {
            var user = await this.userManager.GetUserAsync(this.User);
            if (user == null)
            {
                this.TempData["ErrorMessage"] = AccountText.UserNotFound;
                return this.RedirectToAction("BillReminders");
            }

            // Only the owner's own reminders: another user's id is treated as "not found"
            var reminder = await this.context.Reminders
                .FirstOrDefaultAsync(r => r.Id == reminderId && r.UserId == user.Id);

            if (reminder == null)
            {
                this.TempData["ErrorMessage"] = ReminderText.ReminderNotFound;
                return this.RedirectToAction("BillReminders");
            }

            var message = string.Format(
                ReminderText.NotificationMessage,
                reminder.Title,
                reminder.DueDate.ToString("yyyy-MM-dd"),
                reminder.Amount.ToString("N2"),
                reminder.CurrencyCode);

            await this.hubContext.Clients.User(user.Id.ToString()).SendAsync("ReceiveNotification", message);

            this.TempData["SuccessMessage"] = ReminderText.NotificationSuccess;
            return this.RedirectToAction("BillReminders");
        }
    }
}
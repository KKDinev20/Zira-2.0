using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Zira.Common;
using Zira.Data;
using Zira.Services.Common.Contracts;
using Zira.Services.Common.Models;

namespace Zira.Services.Reminder.Internals
{
    public class ReminderService : BackgroundService
    {
        // Users have no language setting yet, so reminder emails are sent in Bulgarian.
        // Set explicitly: a background service doesn't get a request culture.
        private static readonly CultureInfo EmailCulture = new CultureInfo("bg");

        private readonly IServiceScopeFactory scopeFactory;
        private readonly ILogger<ReminderService> logger;

        public ReminderService(IServiceScopeFactory scopeFactory, ILogger<ReminderService> logger)
        {
            this.scopeFactory = scopeFactory;
            this.logger = logger;
        }

        // Once a day: send each user an email about bills due in the next 7 days.
        // A failure is logged and never stops the app.
        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    await this.SendRemindersAsync(stoppingToken);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception ex)
                {
                    this.logger.LogError(ex, "Reminder run failed. Trying again in one day.");
                }

                try
                {
                    await Task.Delay(TimeSpan.FromDays(1), stoppingToken);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
            }
        }

        private static string BuildEmailBody(string name, IEnumerable<Data.Models.Reminder> bills,
            bool includeBudgetReminder)
        {
            static string E(string? text) => WebUtility.HtmlEncode(text ?? string.Empty);

            var body = new StringBuilder();
            body.Append(@"
<html>
<head>
    <style>
        body { font-family: Arial, sans-serif; }
        .container { padding: 20px; }
        .highlight { color: #d9534f; font-weight: bold; }
        .section-title { font-size: 18px; font-weight: bold; margin-top: 10px; }
        ul { padding-left: 20px; }
        li { margin-bottom: 5px; }
    </style>
</head>
<body>
    <div class='container'>");

            body.Append($"<h2>{E(string.Format(Emails.ReminderEmailGreeting, name))}</h2>");
            body.Append($"<p>{E(Emails.ReminderEmailIntro)}</p>");

            body.Append($"<p class='section-title'>{E(Emails.ReminderEmailUpcomingBills)}</p><ul>");
            foreach (var bill in bills)
            {
                body.Append(
                    $"<li><b>{E(bill.Title)}</b>: {E(Emails.ReminderEmailDueDate)}: " +
                    $"<span class='highlight'>{bill.DueDate:yyyy-MM-dd}</span>, {E(Emails.ReminderEmailAmount)}: " +
                    $"<span class='highlight'>{bill.Amount:N2} {E(bill.CurrencyCode ?? "BGN")}</span></li>");
            }

            body.Append("</ul>");

            if (includeBudgetReminder)
            {
                body.Append($"<p class='section-title'>{E(Emails.ReminderEmailBudgetTitle)}</p>");
                body.Append($"<p>{E(Emails.ReminderEmailBudgetText)}</p>");
            }

            body.Append($"<p>{E(Emails.ReminderEmailUtilityLinks)}</p><ul>");
            body.Append(
                $"<li><a href='https://evn.bg/Online/Login.aspx?returnurl=%2fOnline%2fLogin%2fInfo.aspx' target='_blank'>{E(Emails.ReminderEmailElectricity)}</a></li>");
            body.Append(
                $"<li><a href='https://vik-burgas.com/' target='_blank'>{E(Emails.ReminderEmailWater)}</a></li>");
            body.Append("</ul></div></body></html>");

            return body.ToString();
        }

        private async Task SendRemindersAsync(CancellationToken cancellationToken)
        {
            CultureInfo.CurrentCulture = EmailCulture;
            CultureInfo.CurrentUICulture = EmailCulture;

            using var scope = this.scopeFactory.CreateScope();
            var dbContext = scope.ServiceProvider.GetRequiredService<EntityContext>();
            var emailService = scope.ServiceProvider.GetRequiredService<IEmailService>();

            // Budget alerts alone are a generic tip, not news, so only users with bill reminders get an email
            var settings = await dbContext.ReminderSettings
                .Include(rs => rs.User)
                .Where(rs => rs.EnableBillReminders)
                .ToListAsync(cancellationToken);

            var dueBefore = DateTime.UtcNow.AddDays(7);

            foreach (var setting in settings)
            {
                var user = setting.User;
                if (user == null || string.IsNullOrWhiteSpace(user.Email))
                {
                    continue;
                }

                try
                {
                    var upcomingBills = await dbContext.Reminders
                        .Where(r => r.UserId == user.Id && !r.IsNotified && r.DueDate <= dueBefore)
                        .OrderBy(r => r.DueDate)
                        .ToListAsync(cancellationToken);

                    // Nothing to report: no email
                    if (upcomingBills.Count == 0)
                    {
                        continue;
                    }

                    var name = string.IsNullOrWhiteSpace(user.FirstName) ? user.UserName : user.FirstName;

                    await emailService.SendEmailAsync(new EmailModel
                    {
                        ToEmail = user.Email,
                        Subject = Emails.ReminderEmailSubject,
                        Body = BuildEmailBody(name ?? string.Empty, upcomingBills, setting.EnableBudgetAlerts),
                    });

                    // Mark as notified only once the email has gone out
                    foreach (var bill in upcomingBills)
                    {
                        bill.IsNotified = true;
                    }

                    await dbContext.SaveChangesAsync(cancellationToken);
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    // One user's failure must not stop the others
                    this.logger.LogError(ex, "Failed to send reminder email to user {UserId}", user.Id);
                }
            }
        }
    }
}
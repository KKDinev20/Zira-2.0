using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;

namespace Zira.Services.Reminder.Internals
{
    // Only the server sends notifications (through IHubContext<NotificationHub>).
    // The hub has no methods, so a client can't send messages to other users.
    [Authorize]
    public class NotificationHub : Hub
    {
    }
}

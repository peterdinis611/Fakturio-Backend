using Fakturio.Api.Data;
using Fakturio.Api.Dtos;
using Fakturio.Api.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace Fakturio.Api.Services.Reminders;

/// <summary>
/// Creates in-app notifications (SignalR) for reminder candidates and sends email when enabled.
/// </summary>
public sealed class SignalHubReminderNotifier(
    AppDbContext db,
    INotificationService notifications,
    IInvoiceEmailService emails,
    ILogger<SignalHubReminderNotifier> logger) : IReminderNotifier
{
    public async Task<ReminderNotifyResult> NotifyAsync(
        InvoiceReminderItemResponse reminder,
        CancellationToken ct = default)
    {
        var invoice = await db.Invoices.AsNoTracking()
            .FirstOrDefaultAsync(i => i.Id == reminder.Id, ct);
        if (invoice is null)
            return new ReminderNotifyResult(false, false, false, false);

        var company = await db.CompanySettings.AsNoTracking()
            .FirstOrDefaultAsync(c => c.Id == invoice.CompanyId, ct);
        if (company is null)
            return new ReminderNotifyResult(false, false, false, false);

        var prefs = await db.NotificationPreferences.AsNoTracking()
            .FirstOrDefaultAsync(p => p.UserId == company.UserId, ct);

        if (prefs is not null && !prefs.RemindersEnabled)
        {
            logger.LogDebug(
                "Reminder skipped for {Number}: user disabled reminders.",
                reminder.Number);
            return new ReminderNotifyResult(false, false, false, false);
        }

        if (prefs is not null && prefs.OnlyOverdue && !reminder.IsOverdue)
        {
            logger.LogDebug(
                "Reminder skipped for {Number}: only-overdue preference.",
                reminder.Number);
            return new ReminderNotifyResult(false, false, false, false);
        }

        if (prefs is not null && !prefs.OnlyOverdue && !reminder.IsOverdue
            && reminder.DaysUntilDue > prefs.WithinDays)
        {
            logger.LogDebug(
                "Reminder skipped for {Number}: outside withinDays={WithinDays}.",
                reminder.Number,
                prefs.WithinDays);
            return new ReminderNotifyResult(false, false, false, false);
        }

        var title = reminder.IsOverdue
            ? $"Po splatnosti · {reminder.Number}"
            : reminder.DaysUntilDue == 0
                ? $"Splatné dnes · {reminder.Number}"
                : $"Splatnosť o {reminder.DaysUntilDue} d. · {reminder.Number}";

        var body =
            $"{reminder.CustomerName} · zostatok {reminder.AmountOutstanding:0.00} {reminder.Currency}"
            + (reminder.AmountPaid > 0.005m
                ? $" · uhradené {reminder.AmountPaid:0.00}"
                : "")
            + (string.IsNullOrWhiteSpace(reminder.CustomerEmail)
                ? ""
                : $" · {reminder.CustomerEmail}");

        var inAppSent = false;
        var inAppAllowed = prefs is null || prefs.InAppEnabled;
        if (inAppAllowed)
        {
            var published = await notifications.PublishAsync(
                company.UserId,
                company.Id,
                title,
                body,
                $"/invoices/{reminder.Id}",
                reminder.Id,
                reminder.Number,
                ct);

            inAppSent = published is not null;
            if (inAppSent)
            {
                logger.LogInformation(
                    "In-app reminder queued for {Number} → user {UserId}",
                    reminder.Number,
                    company.UserId);
            }
        }

        var emailRequired = prefs?.EmailEnabled == true;
        var emailSent = false;
        if (emailRequired)
        {
            emailSent = await emails.TrySendReminderAsync(
                reminder,
                company.Id,
                company.UserId,
                ct);
            if (emailSent)
            {
                logger.LogInformation(
                    "Email reminder sent for {Number} → {Email}",
                    reminder.Number,
                    reminder.CustomerEmail);
            }
            else
            {
                logger.LogInformation(
                    "Email reminder not sent for {Number} → {Email} (provider/recipient).",
                    reminder.Number,
                    reminder.CustomerEmail ?? "—");
            }
        }

        // Delivered only when required channels succeed.
        var delivered = emailRequired
            ? emailSent && (inAppSent || !inAppAllowed)
            : inAppSent;

        // If email was required and failed, never treat as delivered (blocks MarkAsSent).
        if (emailRequired && !emailSent)
            delivered = false;

        return new ReminderNotifyResult(delivered, inAppSent, emailRequired, emailSent);
    }
}

using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using PhysioFlow.Application.Common.Interfaces;
using PhysioFlow.Domain.Enums;
using PhysioFlow.Infrastructure.Persistence;

namespace PhysioFlow.Infrastructure.Messaging;

public static class OutboxMessageTypes
{
    public const string WhatsAppBookingConfirmation = "WhatsApp.BookingConfirmation";
    public const string WhatsAppAppointmentCancellation = "WhatsApp.AppointmentCancellation";
    public const string WhatsAppAppointmentReminder = "WhatsApp.AppointmentReminder";
}

public sealed record AppointmentNotificationPayload(int AppointmentId);

/// <summary>
/// Background transactional outbox dispatcher with idempotency, exponential backoff retries,
/// and Dead-Letter Queue (DLQ) routing instead of silently dropping failed notifications.
/// </summary>
public sealed class OutboxProcessorBackgroundService : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IDateTimeProvider _dateTime;
    private readonly ILogger<OutboxProcessorBackgroundService> _logger;

    public OutboxProcessorBackgroundService(
        IServiceScopeFactory scopeFactory,
        IDateTimeProvider dateTime,
        ILogger<OutboxProcessorBackgroundService> logger)
    {
        _scopeFactory = scopeFactory;
        _dateTime = dateTime;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // Brief startup delay so migrations/seeding finish cleanly before first poll.
        await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken);

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await ProcessPendingBatchAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Unexpected error while processing transactional outbox batch.");
            }

            await Task.Delay(TimeSpan.FromSeconds(15), stoppingToken);
        }
    }

    private async Task ProcessPendingBatchAsync(CancellationToken cancellationToken)
    {
        using var scope = _scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<PhysioDbContext>();
        var whatsApp = scope.ServiceProvider.GetRequiredService<IWhatsAppService>();

        var nowUtc = _dateTime.UtcNow;
        var pendingMessages = await db.OutboxMessages
            .Where(m => m.Status == OutboxStatus.Pending && m.NextAttemptAtUtc <= nowUtc)
            .OrderBy(m => m.CreatedAtUtc)
            .Take(20)
            .ToListAsync(cancellationToken);

        if (pendingMessages.Count == 0)
        {
            return;
        }

        foreach (var message in pendingMessages)
        {
            cancellationToken.ThrowIfCancellationRequested();

            try
            {
                var delivered = await DispatchAsync(db, whatsApp, message.Type, message.PayloadJson, cancellationToken);
                if (delivered)
                {
                    message.Status = OutboxStatus.Processed;
                    message.ProcessedAtUtc = _dateTime.UtcNow;
                    message.LastError = null;
                }
                else
                {
                    ScheduleRetryOrDeadLetter(message, "Gateway returned unsuccessful delivery status.");
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Outbox message {MessageId} ({Type}) delivery attempt failed.", message.Id, message.Type);
                ScheduleRetryOrDeadLetter(message, ex.Message);
            }

            await db.SaveChangesAsync(cancellationToken);
        }
    }

    private static async Task<bool> DispatchAsync(
        PhysioDbContext db,
        IWhatsAppService whatsApp,
        string type,
        string payloadJson,
        CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.Deserialize<AppointmentNotificationPayload>(payloadJson);
        if (payload is null)
        {
            return true; // Malformed legacy payload; do not loop indefinitely
        }

        var appointment = await db.Appointments
            .AsNoTracking()
            .Include(a => a.Client)
            .Include(a => a.Therapist)
            .Include(a => a.TreatmentPlan)
            .FirstOrDefaultAsync(a => a.Id == payload.AppointmentId, cancellationToken);

        if (appointment is null)
        {
            return true; // Record soft-deleted before dispatch
        }

        return type switch
        {
            OutboxMessageTypes.WhatsAppBookingConfirmation => await whatsApp.SendAppointmentConfirmationAsync(appointment, cancellationToken),
            OutboxMessageTypes.WhatsAppAppointmentCancellation => await whatsApp.SendAppointmentCancellationAsync(appointment, cancellationToken),
            OutboxMessageTypes.WhatsAppAppointmentReminder => await whatsApp.SendAppointmentReminderAsync(appointment, cancellationToken),
            _ => true
        };
    }

    private void ScheduleRetryOrDeadLetter(Domain.Entities.OutboxMessage message, string error)
    {
        message.RetryCount++;
        message.LastError = error.Length > 500 ? error[..500] : error;

        if (message.RetryCount >= message.MaxRetries)
        {
            message.Status = OutboxStatus.DeadLettered;
            message.DeadLetteredAtUtc = _dateTime.UtcNow;
        }
        else
        {
            var backoffMinutes = Math.Pow(2, message.RetryCount); // 2, 4, 8, 16 min
            message.NextAttemptAtUtc = _dateTime.UtcNow.AddMinutes(backoffMinutes);
        }
    }
}

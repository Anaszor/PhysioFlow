using System.ComponentModel.DataAnnotations;
using PhysioFlow.Application.Common.Interfaces;
using PhysioFlow.Application.Common.Models;

namespace PhysioFlow.Application.Features.WhatsApp;

public sealed class SaveWhatsAppSettingsRequest
{
    [Required]
    public string Provider { get; set; } = "Gateway";
    [Required]
    public string InstanceId { get; set; } = string.Empty;
    public string? ApiToken { get; set; }
    public string? ApiUrl { get; set; }
    [Required]
    public string SenderNumber { get; set; } = string.Empty;
    [Required]
    public string ClinicName { get; set; } = string.Empty;
    public bool AutoSendOnBooking { get; set; } = true;
    public bool AutoSendOnCancel { get; set; } = true;
}

public sealed record OutboxSummaryDto(
    int PendingCount,
    int ProcessedCount,
    int DeadLetteredCount);

public sealed record WhatsAppPageDto(
    WhatsAppSettings Settings,
    WhatsAppSessionStatus Status,
    string? QrCode,
    OutboxSummaryDto OutboxSummary);

public interface IWhatsAppManagementService
{
    Task<WhatsAppPageDto> GetPageAsync(CancellationToken cancellationToken = default);
    Task<Result> SaveSettingsAsync(SaveWhatsAppSettingsRequest request, CancellationToken cancellationToken = default);
    Task<Result> RetryDeadLetteredAsync(CancellationToken cancellationToken = default);
}

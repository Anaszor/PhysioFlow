using PhysioFlow.Domain.Entities;

namespace PhysioFlow.Application.Common.Interfaces;

public class WhatsAppSettings
{
    public bool Enabled { get; set; } = true;
    public string Provider { get; set; } = "Gateway";
    public string InstanceId { get; set; } = string.Empty;
    public string ApiToken { get; set; } = string.Empty;
    public string ApiUrl { get; set; } = string.Empty;
    public string SenderNumber { get; set; } = string.Empty;
    public string ClinicName { get; set; } = "PhysioFlow Clinic";
    public bool AutoSendOnBooking { get; set; } = true;
    public bool AutoSendOnCancel { get; set; } = true;
}

public class WhatsAppSessionStatus
{
    public bool IsServerReachable { get; set; }
    public string Status { get; set; } = "disconnected";
    public string? Phone { get; set; }
    public string? PushName { get; set; }
    public bool EngineLoaded { get; set; }
    public string? ErrorMessage { get; set; }
    public bool IsReady => Status.Equals("ready", StringComparison.OrdinalIgnoreCase)
                        || Status.Equals("authorized", StringComparison.OrdinalIgnoreCase);
}

public class WhatsAppSendResult
{
    public bool Success { get; set; }
    public string? MessageId { get; set; }
    public string? ErrorMessage { get; set; }
}

public class WhatsAppPairingResult
{
    public bool Success { get; set; }
    public string? PairingCode { get; set; }
    public string? ErrorMessage { get; set; }
}

public interface IWhatsAppService
{
    Task<WhatsAppSettings> GetEffectiveSettingsAsync(CancellationToken cancellationToken = default);
    Task<WhatsAppSessionStatus> GetSessionStatusAsync(CancellationToken cancellationToken = default);
    Task<string?> GetQrCodeAsync(CancellationToken cancellationToken = default);
    Task<bool> StartSessionAsync(CancellationToken cancellationToken = default);
    Task<WhatsAppPairingResult> RequestPairingCodeAsync(string phoneNumber, CancellationToken cancellationToken = default);
    Task<WhatsAppSendResult> SendTextMessageAsync(string toPhone, string message, CancellationToken cancellationToken = default);
    Task<bool> SendAppointmentConfirmationAsync(Appointment appointment, CancellationToken cancellationToken = default);
    Task<bool> SendAppointmentCancellationAsync(Appointment appointment, CancellationToken cancellationToken = default);
    Task<bool> SendAppointmentReminderAsync(Appointment appointment, CancellationToken cancellationToken = default);
}

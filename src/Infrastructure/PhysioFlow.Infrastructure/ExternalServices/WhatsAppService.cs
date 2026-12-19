using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using PhysioFlow.Application.Common.Interfaces;
using PhysioFlow.Domain.Entities;
using PhysioFlow.Infrastructure.Persistence;

namespace PhysioFlow.Infrastructure.ExternalServices;

public sealed class WhatsAppService : IWhatsAppService
{
    public const string Prefix = "WhatsApp:";

    private readonly HttpClient _httpClient;
    private readonly WhatsAppSettings _fallbackSettings;
    private readonly PhysioDbContext _db;
    private readonly ILogger<WhatsAppService> _logger;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    public WhatsAppService(
        HttpClient httpClient,
        IOptions<WhatsAppSettings> options,
        PhysioDbContext db,
        ILogger<WhatsAppService> logger)
    {
        _httpClient = httpClient;
        _fallbackSettings = options.Value;
        _db = db;
        _logger = logger;
        _httpClient.Timeout = TimeSpan.FromSeconds(12);
    }

    public async Task<WhatsAppSettings> GetEffectiveSettingsAsync(CancellationToken cancellationToken = default)
    {
        var dbRows = await _db.ClinicSettings
            .AsNoTracking()
            .Where(s => s.Key.StartsWith(Prefix))
            .ToDictionaryAsync(s => s.Key, s => s.Value, StringComparer.OrdinalIgnoreCase, cancellationToken);

        return new WhatsAppSettings
        {
            Enabled = ReadBool(dbRows, $"{Prefix}Enabled", _fallbackSettings.Enabled),
            Provider = ReadString(dbRows, $"{Prefix}Provider", _fallbackSettings.Provider),
            InstanceId = ReadString(dbRows, $"{Prefix}InstanceId", _fallbackSettings.InstanceId),
            ApiToken = ReadString(dbRows, $"{Prefix}ApiToken", _fallbackSettings.ApiToken),
            ApiUrl = ReadString(dbRows, $"{Prefix}ApiUrl", _fallbackSettings.ApiUrl),
            SenderNumber = ReadString(dbRows, $"{Prefix}SenderNumber", _fallbackSettings.SenderNumber),
            ClinicName = ReadString(dbRows, $"{Prefix}ClinicName", _fallbackSettings.ClinicName),
            AutoSendOnBooking = ReadBool(dbRows, $"{Prefix}AutoSendOnBooking", _fallbackSettings.AutoSendOnBooking),
            AutoSendOnCancel = ReadBool(dbRows, $"{Prefix}AutoSendOnCancel", _fallbackSettings.AutoSendOnCancel)
        };
    }

    public async Task<WhatsAppSessionStatus> GetSessionStatusAsync(CancellationToken cancellationToken = default)
    {
        var settings = await GetEffectiveSettingsAsync(cancellationToken);

        if (string.IsNullOrWhiteSpace(settings.InstanceId) || string.IsNullOrWhiteSpace(settings.ApiToken))
        {
            return new WhatsAppSessionStatus
            {
                IsServerReachable = true,
                Status = "not_configured",
                ErrorMessage = "Gateway credentials are not configured."
            };
        }

        if (settings.Provider.Equals("GreenApi", StringComparison.OrdinalIgnoreCase))
        {
            return await GetGreenApiStatusAsync(settings, cancellationToken);
        }

        if (settings.Provider.Equals("UltraMsg", StringComparison.OrdinalIgnoreCase))
        {
            return await GetUltraMsgStatusAsync(settings, cancellationToken);
        }

        return await GetGatewayStatusAsync(settings, cancellationToken);
    }

    public async Task<string?> GetQrCodeAsync(CancellationToken cancellationToken = default)
    {
        var settings = await GetEffectiveSettingsAsync(cancellationToken);
        if (string.IsNullOrWhiteSpace(settings.InstanceId) || string.IsNullOrWhiteSpace(settings.ApiToken))
        {
            return null;
        }

        try
        {
            if (settings.Provider.Equals("GreenApi", StringComparison.OrdinalIgnoreCase))
            {
                var url = $"https://api.green-api.com/waInstance{settings.InstanceId}/qr/{settings.ApiToken}";
                using var response = await _httpClient.GetAsync(url, cancellationToken);
                if (!response.IsSuccessStatusCode)
                {
                    return null;
                }
                var body = await response.Content.ReadAsStringAsync(cancellationToken);
                using var doc = JsonDocument.Parse(body);
                if (doc.RootElement.TryGetProperty("message", out var msg))
                {
                    var b64 = msg.GetString();
                    return string.IsNullOrEmpty(b64) ? null : (b64.StartsWith("data:image") ? b64 : $"data:image/png;base64,{b64}");
                }
                return null;
            }

            if (string.IsNullOrWhiteSpace(settings.ApiUrl))
            {
                return null;
            }

            var baseUrl = settings.ApiUrl.TrimEnd('/');
            using var req = CreateAuthorizedRequest(HttpMethod.Get, $"{baseUrl}/api/sessions/{settings.InstanceId}/qr", settings.ApiToken);
            using var resp = await _httpClient.SendAsync(req, cancellationToken);
            if (!resp.IsSuccessStatusCode)
            {
                return null;
            }

            var text = await resp.Content.ReadAsStringAsync(cancellationToken);
            using var qrDoc = JsonDocument.Parse(text);
            if (qrDoc.RootElement.TryGetProperty("qr", out var qrEl))
            {
                var val = qrEl.GetString();
                return string.IsNullOrEmpty(val) ? null : (val.StartsWith("data:image") ? val : $"data:image/png;base64,{val}");
            }
            return null;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Unable to retrieve WhatsApp QR code.");
            return null;
        }
    }

    public async Task<bool> StartSessionAsync(CancellationToken cancellationToken = default)
    {
        var settings = await GetEffectiveSettingsAsync(cancellationToken);
        if (string.IsNullOrWhiteSpace(settings.ApiUrl) || string.IsNullOrWhiteSpace(settings.InstanceId))
        {
            return false;
        }

        try
        {
            var baseUrl = settings.ApiUrl.TrimEnd('/');
            using var req = CreateAuthorizedRequest(HttpMethod.Post, $"{baseUrl}/api/sessions/{settings.InstanceId}/start", settings.ApiToken);
            using var resp = await _httpClient.SendAsync(req, cancellationToken);
            return resp.IsSuccessStatusCode;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to start WhatsApp session.");
            return false;
        }
    }

    public async Task<WhatsAppPairingResult> RequestPairingCodeAsync(string phoneNumber, CancellationToken cancellationToken = default)
    {
        var settings = await GetEffectiveSettingsAsync(cancellationToken);
        if (string.IsNullOrWhiteSpace(settings.ApiUrl) || string.IsNullOrWhiteSpace(settings.InstanceId))
        {
            return new WhatsAppPairingResult { Success = false, ErrorMessage = "Gateway URL or Instance ID is missing." };
        }

        try
        {
            var cleaned = NormalizePhone(phoneNumber);
            var baseUrl = settings.ApiUrl.TrimEnd('/');
            using var req = CreateAuthorizedRequest(HttpMethod.Post, $"{baseUrl}/api/sessions/{settings.InstanceId}/pairing-code", settings.ApiToken);
            req.Content = new StringContent(JsonSerializer.Serialize(new { phone = cleaned }), Encoding.UTF8, "application/json");
            using var resp = await _httpClient.SendAsync(req, cancellationToken);
            if (!resp.IsSuccessStatusCode)
            {
                return new WhatsAppPairingResult { Success = false, ErrorMessage = $"HTTP {(int)resp.StatusCode}" };
            }

            var content = await resp.Content.ReadAsStringAsync(cancellationToken);
            using var doc = JsonDocument.Parse(content);
            var code = doc.RootElement.TryGetProperty("code", out var c) ? c.GetString() : null;
            return new WhatsAppPairingResult { Success = !string.IsNullOrEmpty(code), PairingCode = code };
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Pairing code request failed.");
            return new WhatsAppPairingResult { Success = false, ErrorMessage = "Gateway unreachable." };
        }
    }

    public async Task<WhatsAppSendResult> SendTextMessageAsync(string toPhone, string message, CancellationToken cancellationToken = default)
    {
        var settings = await GetEffectiveSettingsAsync(cancellationToken);
        if (!settings.Enabled || string.IsNullOrWhiteSpace(settings.InstanceId) || string.IsNullOrWhiteSpace(settings.ApiToken))
        {
            return new WhatsAppSendResult { Success = false, ErrorMessage = "WhatsApp integration is disabled or unconfigured." };
        }

        var cleanedPhone = NormalizePhone(toPhone);
        if (string.IsNullOrWhiteSpace(cleanedPhone))
        {
            return new WhatsAppSendResult { Success = false, ErrorMessage = "Recipient phone number is empty." };
        }

        try
        {
            if (settings.Provider.Equals("GreenApi", StringComparison.OrdinalIgnoreCase))
            {
                var url = $"https://api.green-api.com/waInstance{settings.InstanceId}/sendMessage/{settings.ApiToken}";
                var payload = JsonSerializer.Serialize(new { chatId = $"{cleanedPhone}@c.us", message });
                using var resp = await _httpClient.PostAsync(url, new StringContent(payload, Encoding.UTF8, "application/json"), cancellationToken);
                return new WhatsAppSendResult
                {
                    Success = resp.IsSuccessStatusCode,
                    ErrorMessage = resp.IsSuccessStatusCode ? null : $"HTTP {(int)resp.StatusCode}"
                };
            }

            if (settings.Provider.Equals("UltraMsg", StringComparison.OrdinalIgnoreCase))
            {
                var url = $"https://api.ultramsg.com/{settings.InstanceId}/messages/chat";
                var form = new FormUrlEncodedContent(new Dictionary<string, string>
                {
                    ["token"] = settings.ApiToken,
                    ["to"] = cleanedPhone,
                    ["body"] = message
                });
                using var resp = await _httpClient.PostAsync(url, form, cancellationToken);
                return new WhatsAppSendResult
                {
                    Success = resp.IsSuccessStatusCode,
                    ErrorMessage = resp.IsSuccessStatusCode ? null : $"HTTP {(int)resp.StatusCode}"
                };
            }

            if (string.IsNullOrWhiteSpace(settings.ApiUrl))
            {
                return new WhatsAppSendResult { Success = false, ErrorMessage = "Gateway URL is missing." };
            }

            var baseUrl = settings.ApiUrl.TrimEnd('/');
            using var req = CreateAuthorizedRequest(HttpMethod.Post, $"{baseUrl}/api/sessions/{settings.InstanceId}/send", settings.ApiToken);
            req.Content = new StringContent(
                JsonSerializer.Serialize(new { to = cleanedPhone, message }),
                Encoding.UTF8,
                "application/json");
            using var gwResp = await _httpClient.SendAsync(req, cancellationToken);
            return new WhatsAppSendResult
            {
                Success = gwResp.IsSuccessStatusCode,
                ErrorMessage = gwResp.IsSuccessStatusCode ? null : $"HTTP {(int)gwResp.StatusCode}"
            };
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "WhatsApp send failed for recipient.");
            return new WhatsAppSendResult { Success = false, ErrorMessage = "Gateway unreachable." };
        }
    }

    public async Task<bool> SendAppointmentConfirmationAsync(Appointment appointment, CancellationToken cancellationToken = default)
    {
        var settings = await GetEffectiveSettingsAsync(cancellationToken);
        if (!settings.Enabled || !settings.AutoSendOnBooking || string.IsNullOrWhiteSpace(appointment.Client?.Phone))
        {
            return false;
        }

        var message = $"تأكيد موعد — {settings.ClinicName}\n" +
                      $"المريض: {appointment.Client.FullName}\n" +
                      $"الأخصائي: {appointment.Therapist?.FullName}\n" +
                      $"التاريخ: {appointment.AppointmentDate:yyyy-MM-dd}\n" +
                      $"الوقت: {appointment.StartTime} - {appointment.EndTime}";

        var result = await SendTextMessageAsync(appointment.Client.Phone, message, cancellationToken);
        return result.Success;
    }

    public async Task<bool> SendAppointmentCancellationAsync(Appointment appointment, CancellationToken cancellationToken = default)
    {
        var settings = await GetEffectiveSettingsAsync(cancellationToken);
        if (!settings.Enabled || !settings.AutoSendOnCancel || string.IsNullOrWhiteSpace(appointment.Client?.Phone))
        {
            return false;
        }

        var message = $"إشعار إلغاء موعد — {settings.ClinicName}\n" +
                      $"تم إلغاء موعد الجلسة بتاريخ {appointment.AppointmentDate:yyyy-MM-dd} الساعة {appointment.StartTime}.";

        var result = await SendTextMessageAsync(appointment.Client.Phone, message, cancellationToken);
        return result.Success;
    }

    public async Task<bool> SendAppointmentReminderAsync(Appointment appointment, CancellationToken cancellationToken = default)
    {
        var settings = await GetEffectiveSettingsAsync(cancellationToken);
        if (!settings.Enabled || string.IsNullOrWhiteSpace(appointment.Client?.Phone))
        {
            return false;
        }

        var message = $"تذكير بموعد الجلسة — {settings.ClinicName}\n" +
                      $"مرحباً {appointment.Client.FullName}، نذكرك بموعد جلستك مع {appointment.Therapist?.FullName} بتاريخ {appointment.AppointmentDate:yyyy-MM-dd} الساعة {appointment.StartTime}.";

        var result = await SendTextMessageAsync(appointment.Client.Phone, message, cancellationToken);
        return result.Success;
    }

    private async Task<WhatsAppSessionStatus> GetGreenApiStatusAsync(WhatsAppSettings settings, CancellationToken cancellationToken)
    {
        try
        {
            var url = $"https://api.green-api.com/waInstance{settings.InstanceId}/getStateInstance/{settings.ApiToken}";
            using var resp = await _httpClient.GetAsync(url, cancellationToken);
            if (!resp.IsSuccessStatusCode)
            {
                return new WhatsAppSessionStatus { IsServerReachable = false, Status = "error" };
            }

            var content = await resp.Content.ReadAsStringAsync(cancellationToken);
            using var doc = JsonDocument.Parse(content);
            var state = doc.RootElement.TryGetProperty("stateInstance", out var s) ? s.GetString() : "disconnected";
            return new WhatsAppSessionStatus
            {
                IsServerReachable = true,
                Status = state == "notAuthorized" ? "qr_ready" : (state ?? "disconnected"),
                Phone = state == "authorized" ? settings.SenderNumber : null,
                EngineLoaded = state == "authorized"
            };
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Green-API status check failed.");
            return new WhatsAppSessionStatus { IsServerReachable = false, Status = "error" };
        }
    }

    private async Task<WhatsAppSessionStatus> GetUltraMsgStatusAsync(WhatsAppSettings settings, CancellationToken cancellationToken)
    {
        try
        {
            var url = $"https://api.ultramsg.com/{settings.InstanceId}/instance/status?token={settings.ApiToken}";
            using var resp = await _httpClient.GetAsync(url, cancellationToken);
            if (!resp.IsSuccessStatusCode)
            {
                return new WhatsAppSessionStatus { IsServerReachable = false, Status = "error" };
            }

            var content = await resp.Content.ReadAsStringAsync(cancellationToken);
            using var doc = JsonDocument.Parse(content);
            var authenticated = content.Contains("authenticated", StringComparison.OrdinalIgnoreCase);
            return new WhatsAppSessionStatus
            {
                IsServerReachable = true,
                Status = authenticated ? "ready" : "qr_ready",
                Phone = authenticated ? settings.SenderNumber : null,
                EngineLoaded = authenticated
            };
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "UltraMsg status check failed.");
            return new WhatsAppSessionStatus { IsServerReachable = false, Status = "error" };
        }
    }

    private async Task<WhatsAppSessionStatus> GetGatewayStatusAsync(WhatsAppSettings settings, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(settings.ApiUrl))
        {
            return new WhatsAppSessionStatus { IsServerReachable = false, Status = "not_configured" };
        }

        try
        {
            var baseUrl = settings.ApiUrl.TrimEnd('/');
            using var req = CreateAuthorizedRequest(HttpMethod.Get, $"{baseUrl}/api/sessions/{settings.InstanceId}", settings.ApiToken);
            using var resp = await _httpClient.SendAsync(req, cancellationToken);
            if (!resp.IsSuccessStatusCode)
            {
                return new WhatsAppSessionStatus { IsServerReachable = false, Status = "error" };
            }

            var content = await resp.Content.ReadAsStringAsync(cancellationToken);
            var parsed = JsonSerializer.Deserialize<WhatsAppSessionStatus>(content, JsonOptions);
            if (parsed is null)
            {
                return new WhatsAppSessionStatus { IsServerReachable = true, Status = "disconnected" };
            }
            parsed.IsServerReachable = true;
            return parsed;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "WhatsApp gateway status check failed.");
            return new WhatsAppSessionStatus { IsServerReachable = false, Status = "error" };
        }
    }

    private static HttpRequestMessage CreateAuthorizedRequest(HttpMethod method, string url, string apiToken)
    {
        var req = new HttpRequestMessage(method, url);
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiToken);
        req.Headers.Add("X-Api-Key", apiToken);
        return req;
    }

    private static string NormalizePhone(string? phone)
    {
        if (string.IsNullOrWhiteSpace(phone))
        {
            return string.Empty;
        }
        var digits = Regex.Replace(phone, "[^0-9]", string.Empty);
        if (digits.StartsWith("07") && digits.Length == 10)
        {
            return "962" + digits[1..];
        }
        return digits;
    }

    private static string ReadString(Dictionary<string, string> map, string key, string fallback) =>
        map.TryGetValue(key, out var val) && !string.IsNullOrWhiteSpace(val) ? val : fallback;

    private static bool ReadBool(Dictionary<string, string> map, string key, bool fallback) =>
        map.TryGetValue(key, out var val) && bool.TryParse(val, out var parsed) ? parsed : fallback;
}

using Microsoft.AspNetCore.Identity;
using PhysioFlow.Domain.Common;
using PhysioFlow.Domain.Entities;

namespace PhysioFlow.Infrastructure.Identity;

public class ApplicationUser : IdentityUser, ISoftDelete
{
    public string FullName { get; set; } = string.Empty;
    public string? RoleTitle { get; set; }
    public int? TherapistId { get; set; }
    public Therapist? Therapist { get; set; }

    public string PreferredLanguage { get; set; } = "ar";
    public string TimeZoneId { get; set; } = "Asia/Amman";
    public Guid? AvatarFileId { get; set; }
    public StoredFile? AvatarFile { get; set; }
    public bool EmailNotificationsEnabled { get; set; } = true;

    public bool IsActive { get; set; } = true;
    public bool IsDeleted { get; set; }
    public DateTimeOffset? DeletedAtUtc { get; set; }
    public string? DeletedBy { get; set; }

    public string? PendingEmail { get; set; }
    public string? PendingEmailTokenHash { get; set; }
    public DateTimeOffset? PendingEmailExpiresAtUtc { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

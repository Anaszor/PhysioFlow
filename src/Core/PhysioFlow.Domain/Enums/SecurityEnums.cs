namespace PhysioFlow.Domain.Enums;

public static class ClinicRoles
{
    public const string Admin = "Admin";
    public const string Doctor = "Doctor";
    public const string Receptionist = "Receptionist";

    public static readonly IReadOnlyList<string> All = [Admin, Doctor, Receptionist];
}

public static class Permissions
{
    public const string ClaimType = "permission";

    public static class Dashboard
    {
        public const string View = "Permissions.Dashboard.View";
    }

    public static class Patients
    {
        public const string Read = "Permissions.Patients.Read";
        public const string Write = "Permissions.Patients.Write";
        public const string Delete = "Permissions.Patients.Delete";
    }

    public static class Appointments
    {
        public const string Read = "Permissions.Appointments.Read";
        public const string Book = "Permissions.Appointments.Book";
        public const string Document = "Permissions.Appointments.Document";
        public const string ManageAll = "Permissions.Appointments.ManageAll";
        public const string Delete = "Permissions.Appointments.Delete";
    }

    public static class Intake
    {
        public const string Write = "Permissions.Intake.Write";
    }

    public static class Consultations
    {
        public const string Read = "Permissions.Consultations.Read";
        public const string Write = "Permissions.Consultations.Write";
    }

    public static class TreatmentPlans
    {
        public const string Read = "Permissions.TreatmentPlans.Read";
        public const string Write = "Permissions.TreatmentPlans.Write";
    }

    public static class Therapists
    {
        public const string Read = "Permissions.Therapists.Read";
        public const string Manage = "Permissions.Therapists.Manage";
    }

    public static class WhatsApp
    {
        public const string View = "Permissions.WhatsApp.View";
        public const string Operate = "Permissions.WhatsApp.Operate";
        public const string Manage = "Permissions.WhatsApp.Manage";
    }

    public static class Users
    {
        public const string Manage = "Permissions.Users.Manage";
    }

    public static class AuditLogs
    {
        public const string View = "Permissions.AuditLogs.View";
    }

    public static readonly IReadOnlyList<string> All =
    [
        Dashboard.View,
        Patients.Read,
        Patients.Write,
        Patients.Delete,
        Appointments.Read,
        Appointments.Book,
        Appointments.Document,
        Appointments.ManageAll,
        Appointments.Delete,
        Intake.Write,
        Consultations.Read,
        Consultations.Write,
        TreatmentPlans.Read,
        TreatmentPlans.Write,
        Therapists.Read,
        Therapists.Manage,
        WhatsApp.View,
        WhatsApp.Operate,
        WhatsApp.Manage,
        Users.Manage,
        AuditLogs.View
    ];

    public static IReadOnlyList<string> GetDefaultPermissionsForRole(string role) => role switch
    {
        ClinicRoles.Admin => All,
        ClinicRoles.Doctor =>
        [
            Dashboard.View,
            Patients.Read,
            Appointments.Read,
            Appointments.Document,
            Consultations.Read,
            Consultations.Write,
            TreatmentPlans.Read,
            TreatmentPlans.Write,
            Therapists.Read,
            WhatsApp.View
        ],
        ClinicRoles.Receptionist =>
        [
            Dashboard.View,
            Patients.Read,
            Patients.Write,
            Appointments.Read,
            Appointments.Book,
            Intake.Write,
            TreatmentPlans.Read,
            Therapists.Read,
            WhatsApp.View,
            WhatsApp.Operate
        ],
        _ => []
    };
}

public static class AppointmentStatus
{
    public const string Scheduled = "Scheduled";
    public const string Confirmed = "Confirmed";
    public const string Completed = "Completed";
    public const string Cancelled = "Cancelled";
    public const string NoShow = "NoShow";
}

public static class OutboxStatus
{
    public const string Pending = "Pending";
    public const string Processing = "Processing";
    public const string Processed = "Processed";
    public const string DeadLettered = "DeadLettered";
}

public static class FileScanStatus
{
    public const string Pending = "Pending";
    public const string Clean = "Clean";
    public const string Quarantined = "Quarantined";
}

public static class FileVisibility
{
    public const string Private = "Private";
    public const string PublicCdn = "PublicCdn";
}

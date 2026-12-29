using System.ComponentModel.DataAnnotations;
using NextIT.Middleware.Core.Entities;
using NextIT.Middleware.Infrastructure.Users;

using static NextIT.Middleware.Web.Localization.Texts;

namespace NextIT.Middleware.Web.Models;

public sealed record UserListRow(BridgeUser User, int Fingers, bool Face, bool Palm, int OnDevices);

public sealed class UserListViewModel
{
    public string? Q { get; set; }
    public List<UserListRow> Items { get; set; } = [];
    public int PendingEnrollments { get; set; }
}

public sealed class UserForm
{
    [Required, StringLength(24), RegularExpression("^[0-9A-Za-z]+$", ErrorMessage = "Use letters and digits only (this is the user ID on devices).")]
    public string EmployeeNo { get; set; } = "";

    [Required, StringLength(100)]
    public string Name { get; set; } = "";

    [StringLength(100)]
    public string? NameAr { get; set; }

    [StringLength(100)]
    public string? Department { get; set; }

    [StringLength(100)]
    public string? DepartmentAr { get; set; }

    [StringLength(32), RegularExpression("^[0-9]*$", ErrorMessage = "Card number: digits only.")]
    public string? CardNo { get; set; }

    /// <summary>New device password (keypad PIN); empty keeps the current one.</summary>
    [StringLength(8), RegularExpression("^[0-9]*$", ErrorMessage = "Device password: up to 8 digits.")]
    public string? Password { get; set; }

    public bool ClearPassword { get; set; }

    public string Privilege { get; set; } = "User";
    public UserStatus Status { get; set; } = UserStatus.Active;
    public bool HasPassword { get; set; }

    public static UserForm From(BridgeUser u) => new()
    {
        EmployeeNo = u.EmployeeNo, Name = u.Name, NameAr = u.NameAr, Department = u.Department, DepartmentAr = u.DepartmentAr, CardNo = u.CardNo, Privilege = u.Privilege,
        Status = u.Status, HasPassword = u.PasswordProtected is not null
    };
}

public sealed record DeviceSyncRow(Device Device, UserDeviceSync? Sync);

public sealed class UserDetailViewModel
{
    public BridgeUser User { get; set; } = new();
    public UserForm Form { get; set; } = new();
    public List<UserCredential> Credentials { get; set; } = [];
    public List<DeviceSyncRow> Devices { get; set; } = [];
    public List<PunchRow> Punches { get; set; } = [];
    public int TotalPunches { get; set; }
}

public sealed record EnrollmentRow(EnrollmentRequest Request, string DeviceName, int Credentials);

public sealed class EnrollmentListViewModel
{
    public string Status { get; set; } = "pending";
    public List<EnrollmentRow> Items { get; set; } = [];
}

public sealed class EnrollmentDetailViewModel
{
    public EnrollmentRequest Request { get; set; } = new();
    public Device Device { get; set; } = new();
    public List<CredentialDto> Credentials { get; set; } = [];
    public BridgeUser? ExistingUser { get; set; }
    public BridgeUser? LinkedUser { get; set; }
    public List<PunchRow> Punches { get; set; } = [];
}

public static class UserDisplay
{
    public static string SyncBadge(UserSyncState? s) => s switch
    {
        UserSyncState.Confirmed => "bg-light-success",
        UserSyncState.Failed => "bg-light-danger",
        UserSyncState.Sent or UserSyncState.Waiting or UserSyncState.Removing => "bg-light-info",
        _ => "bg-light-secondary"
    };

    public static string SyncText(UserSyncState? s) => s switch
    {
        UserSyncState.Waiting => T("Waiting for device"),
        UserSyncState.Sent => T("Sent, waiting for answer"),
        UserSyncState.Confirmed => T("On device"),
        UserSyncState.Failed => T("Failed"),
        UserSyncState.Removing => T("Removing…"),
        UserSyncState.Removed => T("Removed"),
        _ => T("Not on device")
    };

    public static string CredentialText(string type, int index) => type == "Finger" ? T("Finger {0}", index) : T(type);
}

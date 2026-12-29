namespace NextIT.Middleware.Core.Entities;

public enum UserStatus { Active = 0, Disabled = 1 }

/// <summary>Where a user was first created.</summary>
public enum UserSource { Bridge = 0, Device = 1, Tms = 2 }

/// <summary>A person in Bridge's master user list; devices hold copies. Table USR_Users.</summary>
public class BridgeUser
{
    public long Id { get; set; }

    /// <summary>Employee number = the user ID (PIN) on every device.</summary>
    public string EmployeeNo { get; set; } = "";

    public string Name { get; set; } = "";
    /// <summary>Arabic name, shown when the page is in Arabic (empty = the English name).</summary>
    public string? NameAr { get; set; }
    public string? Department { get; set; }
    /// <summary>Arabic department, shown when the page is in Arabic.</summary>
    public string? DepartmentAr { get; set; }
    public string? CardNo { get; set; }

    /// <summary>Device password (keypad PIN), encrypted.</summary>
    public string? PasswordProtected { get; set; }

    /// <summary>"User" or "Admin" (device administrator).</summary>
    public string Privilege { get; set; } = "User";

    public UserStatus Status { get; set; } = UserStatus.Active;
    public UserSource Source { get; set; } = UserSource.Bridge;
    public string? CreatedBy { get; set; }
    public DateTime CreatedUtc { get; set; } = DateTime.UtcNow;
    public DateTime? UpdatedUtc { get; set; }
}

/// <summary>A fingerprint, face or palm template of a user. Table USR_Credentials.</summary>
public class UserCredential
{
    public long Id { get; set; }
    public long UserId { get; set; }
    public BridgeUser? User { get; set; }

    /// <summary>"Finger", "Face" or "Palm".</summary>
    public string Type { get; set; } = "Finger";

    /// <summary>Finger number 0–9; 0 for face and palm.</summary>
    public int Index { get; set; }

    /// <summary>Template format, e.g. "ZKTeco" (templates only work on devices with the same format).</summary>
    public string Format { get; set; } = "ZKTeco";

    /// <summary>The template as the device sent it (Base64).</summary>
    public string Template { get; set; } = "";

    public long? SourceDeviceId { get; set; }
    public DateTime EnrolledUtc { get; set; } = DateTime.UtcNow;
}

public enum EnrollmentStatus { Pending = 0, Approved = 1, Merged = 2, Rejected = 3 }

/// <summary>A user enrolled on a device, waiting for an Admin. Table USR_EnrollmentRequests.</summary>
public class EnrollmentRequest
{
    public long Id { get; set; }
    public long DeviceId { get; set; }
    public Device? Device { get; set; }

    /// <summary>User ID on the device.</summary>
    public string Pin { get; set; } = "";
    public string? Name { get; set; }
    public string? CardNo { get; set; }
    public string? PasswordProtected { get; set; }
    public string Privilege { get; set; } = "User";

    /// <summary>Templates received (JSON list of type, index, template).</summary>
    public string CredentialsJson { get; set; } = "[]";

    public EnrollmentStatus Status { get; set; }
    public long? LinkedUserId { get; set; }
    public string? ReviewedBy { get; set; }
    public DateTime? ReviewedUtc { get; set; }
    public DateTime CreatedUtc { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedUtc { get; set; } = DateTime.UtcNow;
}

public enum UserSyncState { Waiting = 0, Sent = 1, Confirmed = 2, Failed = 3, Removing = 4, Removed = 5 }

/// <summary>Whether a user is on a device, and the state of the last push or removal. Table USR_DeviceSync.</summary>
public class UserDeviceSync
{
    public long Id { get; set; }
    public long UserId { get; set; }
    public long DeviceId { get; set; }
    public UserSyncState State { get; set; }

    /// <summary>The command whose result decides the state (the user-info or delete command).</summary>
    public long? LastCommandId { get; set; }

    public string? LastError { get; set; }
    public DateTime UpdatedUtc { get; set; } = DateTime.UtcNow;
}

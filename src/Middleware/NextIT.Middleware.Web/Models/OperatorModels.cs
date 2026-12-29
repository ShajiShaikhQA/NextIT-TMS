using System.ComponentModel.DataAnnotations;
using NextIT.Middleware.Core.Entities;

namespace NextIT.Middleware.Web.Models;

public sealed class OperatorListViewModel
{
    public List<AppUser> Items { get; set; } = [];
    public string? Q { get; set; }
    public string Status { get; set; } = "all";
}

/// <summary>A security user (operator or admin) – the fields of ASIS Agent's SecurityUsers.</summary>
public sealed class OperatorForm
{
    public int? Id { get; set; }

    [Required, StringLength(64, MinimumLength = 3), RegularExpression(@"^[A-Za-z0-9._@-]+$", ErrorMessage = "Use letters, digits and . _ @ - only.")]
    [Display(Name = "User name")]
    public string UserName { get; set; } = "";

    [Required, StringLength(100), Display(Name = "Name")]
    public string DisplayName { get; set; } = "";

    [StringLength(100), Display(Name = "Name (Arabic)")]
    public string? DisplayNameAr { get; set; }

    [EmailAddress, StringLength(250)]
    public string? Email { get; set; }

    [StringLength(50)]
    public string? Phone { get; set; }

    [StringLength(50), Display(Name = "QID")]
    public string? Qid { get; set; }

    [Required]
    public string Role { get; set; } = Roles.Operator;

    [Display(Name = "Active")]
    public bool IsActive { get; set; } = true;

    /// <summary>New account: required. Existing account: empty keeps the current password.</summary>
    [DataType(DataType.Password)]
    public string? Password { get; set; }

    [DataType(DataType.Password), Display(Name = "Confirm password")]
    public string? ConfirmPassword { get; set; }

    // shown on edit
    public DateTime? CreatedUtc { get; set; }
    public string? CreatedBy { get; set; }
    public DateTime? UpdatedUtc { get; set; }
    public string? UpdatedBy { get; set; }
    public DateTime? LastLoginUtc { get; set; }
}

public sealed class ChangePasswordForm
{
    [Required, DataType(DataType.Password), Display(Name = "Current password")]
    public string CurrentPassword { get; set; } = "";

    [Required, DataType(DataType.Password), Display(Name = "New password")]
    public string NewPassword { get; set; } = "";

    [Required, DataType(DataType.Password), Display(Name = "Confirm new password")]
    public string ConfirmPassword { get; set; } = "";
}

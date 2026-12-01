namespace NextIT.Middleware.Core.Entities;

/// <summary>A setting edited in the Configuration UI. Secret values are stored encrypted.</summary>
public class AppSetting
{
    public string Key { get; set; } = "";
    public string? Value { get; set; }
    public bool IsSecret { get; set; }
    public DateTime UpdatedUtc { get; set; } = DateTime.UtcNow;
    public string? UpdatedBy { get; set; }
}

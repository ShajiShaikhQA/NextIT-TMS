namespace NextIT.Middleware.Core.Entities;

/// <summary>
/// A page text (title, label, button, message) changed in Settings → Languages. Table SYS_UiTexts.
/// It overrides the texts shipped in Resources/i18n/en.json and ar.json; an empty value keeps the shipped one.
/// </summary>
public class UiText
{
    /// <summary>The English text the code looks up, e.g. "Devices" or "{0} device(s) waiting for approval.".</summary>
    public string Key { get; set; } = "";

    /// <summary>English wording shown instead of the key (empty = the key / en.json).</summary>
    public string? English { get; set; }

    /// <summary>Arabic text (empty = ar.json).</summary>
    public string? Arabic { get; set; }

    public DateTime UpdatedUtc { get; set; } = DateTime.UtcNow;
    public string? UpdatedBy { get; set; }
}

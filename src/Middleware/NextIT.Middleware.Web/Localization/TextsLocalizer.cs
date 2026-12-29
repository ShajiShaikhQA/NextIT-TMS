using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc.ModelBinding.Metadata;
using Microsoft.Extensions.Localization;

namespace NextIT.Middleware.Web.Localization;

/// <summary>Lets MVC (form labels from [Display], validation messages) read the same en.json / ar.json texts.</summary>
public sealed class TextsLocalizer : IStringLocalizer, IStringLocalizerFactory
{
    public static readonly TextsLocalizer Instance = new();

    public LocalizedString this[string name] => new(name, Texts.T(name), resourceNotFound: false);

    public LocalizedString this[string name, params object[] arguments] => new(name, Texts.T(name, arguments), resourceNotFound: false);

    public IEnumerable<LocalizedString> GetAllStrings(bool includeParentCultures) =>
        Texts.All(Texts.Current).Select(kv => new LocalizedString(kv.Key, kv.Value));

    public IStringLocalizer Create(Type resourceSource) => this;

    public IStringLocalizer Create(string baseName, string location) => this;
}

/// <summary>
/// Gives [Required], [StringLength], [Range] and [RegularExpression] without an ErrorMessage a short
/// message, so it goes through the texts files too (MVC only translates messages that are set).
/// </summary>
public sealed class DefaultValidationMessages : IValidationMetadataProvider
{
    public void CreateValidationMetadata(ValidationMetadataProviderContext context)
    {
        foreach (var a in context.ValidationMetadata.ValidatorMetadata.OfType<ValidationAttribute>())
        {
            if (a.ErrorMessage is not null || a.ErrorMessageResourceName is not null) continue;
            a.ErrorMessage = a switch
            {
                RequiredAttribute => "{0} is required.",
                StringLengthAttribute { MinimumLength: > 0 } => "{0} must be {2} to {1} characters.",
                StringLengthAttribute => "{0} must be at most {1} characters.",
                RangeAttribute => "{0} must be between {1} and {2}.",
                RegularExpressionAttribute => "{0} is not valid.",
                CompareAttribute => "{0} and {1} do not match.",
                _ => a.ErrorMessage
            };
        }
    }
}

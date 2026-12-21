using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc.ModelBinding.Metadata;

namespace Landas.Web.Localization;

/// <summary>
/// Gives [Required], [StringLength] and the other common rules a plain LANDAS message in the language of the page.
/// A rule with its own <c>ErrorMessage = "key"</c> keeps it.
/// </summary>
public class DefaultValidationMessages : IValidationMetadataProvider
{
    public void CreateValidationMetadata(ValidationMetadataProviderContext context)
    {
        foreach (var rule in context.ValidationMetadata.ValidatorMetadata.OfType<ValidationAttribute>())
        {
            var hasOwnMessage = rule.ErrorMessage is not null || rule.ErrorMessageResourceName is not null;
            if (!hasOwnMessage && KeyFor(rule) is { } key)
            {
                rule.ErrorMessage = key;
            }
        }
    }

    private static string? KeyFor(ValidationAttribute rule) => rule switch
    {
        RequiredAttribute => "form_error_required",
        StringLengthAttribute { MinimumLength: > 0 } => "form_error_length_between",
        StringLengthAttribute or MaxLengthAttribute => "form_error_length_max",
        MinLengthAttribute => "form_error_length_min",
        RangeAttribute => "form_error_range",
        CompareAttribute => "form_error_compare",
        RegularExpressionAttribute or EmailAddressAttribute or UrlAttribute or PhoneAttribute => "form_error_format",
        _ => null,
    };
}

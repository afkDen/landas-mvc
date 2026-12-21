using Landas.Web.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.Extensions.Localization;

namespace Landas.Web.Controllers;

/// <summary>Turns what a service said into messages on a form, or into an API answer.</summary>
public static class ServiceResultExtensions
{
    /// <summary>Puts each message beside its field, or at the top of the form when it belongs to no field.</summary>
    public static void AddErrors(this ModelStateDictionary form, ServiceResult result, IStringLocalizer text)
    {
        foreach (var (field, key) in result.FieldErrors)
        {
            form.AddModelError(field, text[key]);
        }

        if (result.FieldErrors.Count == 0 && result.MessageKey is not null)
        {
            form.AddModelError("", text[result.MessageKey]);
        }
    }

    /// <summary>Problem details with the matching status code, for API controllers.</summary>
    public static ObjectResult ToProblem(this ControllerBase controller, ServiceResult result, IStringLocalizer text) =>
        controller.Problem(
            detail: result.MessageKey is null ? null : text[result.MessageKey].Value,
            statusCode: result.Error switch
            {
                ServiceError.NotFound => StatusCodes.Status404NotFound,
                ServiceError.Forbidden => StatusCodes.Status403Forbidden,
                ServiceError.Conflict => StatusCodes.Status409Conflict,
                _ => StatusCodes.Status400BadRequest
            });

    /// <summary>The "not found" or "you can't open this" page for something a person may not see.</summary>
    public static IActionResult ToErrorPage(this Controller controller, ServiceResult result) =>
        controller.StatusCode(result.Error == ServiceError.Forbidden ? StatusCodes.Status403Forbidden : StatusCodes.Status404NotFound);
}

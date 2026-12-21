using Landas.Web.Services.Accounts;
using Landas.Web.Services.Admin;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace Landas.Web.Areas.Admin.Controllers;

/// <summary>Asks the stored role grants before any admin page opens, the same question every admin change asks.</summary>
public class AdminsNowFilter(AdminCheck admins, ICurrentUser currentUser) : IAsyncActionFilter
{
    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        if (currentUser.Id is not { } userId || !await admins.IsAdminAsync(userId, context.HttpContext.RequestAborted))
        {
            context.Result = new ForbidResult();
            return;
        }

        await next();
    }
}

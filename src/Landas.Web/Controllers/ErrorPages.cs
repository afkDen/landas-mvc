namespace Landas.Web.Controllers;

/// <summary>Shows a friendly page for 403, 404 and other errors. Called from Program.cs.</summary>
public static class ErrorPages
{
    /// <summary>JSON calls under /api keep their own plain error answers.</summary>
    public static IApplicationBuilder UseLandasErrorPages(this IApplicationBuilder app) =>
        app.UseWhen(
            context => !context.Request.Path.StartsWithSegments("/api"),
            pages => pages.UseStatusCodePagesWithReExecute("/error/{0}"));
}

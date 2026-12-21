using Landas.Web.Controllers;
using Landas.Web.Data;
using Landas.Web.Localization;
using Landas.Web.Services;
using Landas.Web.Services.Map;
using Landas.Web.Services.Security;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddLandasData();
builder.Services.AddLandasServices(builder.Environment);
builder.Services.AddLandasAccounts(builder.Environment, builder.Configuration);
builder.Services.AddLandasRateLimits(builder.Configuration);
builder.Services.AddLandasLocalization();
builder.Services.AddLandasMap();

var app = builder.Build();

if (await app.PrepareDatabaseAsync(args))
{
    return;
}

app.UseKnownProxies(app.Configuration);
if (app.Environment.IsDevelopment())
{
    app.UseMigrationsEndPoint();
}
else
{
    app.UseExceptionHandler("/error");
    app.UseHsts();
}

app.UseLandasErrorPages();
app.UseHttpsRedirection();
app.UseSecurityHeaders();
app.UseLocalMapData();
app.UseRouting();
app.UseLandasLocalization();
app.UseAuthentication();
app.UseRateLimiter();
app.UseAuthorization();

app.MapStaticAssets();
app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}")
    .WithStaticAssets();

await app.RunAsync();

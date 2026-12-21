using Landas.Web.Data;
using Landas.Web.Services;
using Landas.Web.Services.Security;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddLandasData();
builder.Services.AddLandasServices(builder.Environment);
builder.Services.AddLandasAccounts(builder.Environment);
builder.Services.AddLandasRateLimits(builder.Configuration);

var app = builder.Build();

if (await app.PrepareDatabaseAsync(args))
{
    return;
}

if (app.Environment.IsDevelopment())
{
    app.UseMigrationsEndPoint();
}
else
{
    app.UseExceptionHandler("/Home/Error");
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseSecurityHeaders();
app.UseRouting();
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();

app.MapStaticAssets();
app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}")
    .WithStaticAssets();

await app.RunAsync();

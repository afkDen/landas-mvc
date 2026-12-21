using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Landas.Tests.Support;

/// <summary>The whole app in memory, with its own database and a clock the test controls.</summary>
public class LandasApp : WebApplicationFactory<Program>
{
    private const string LocalDb = @"Server=(localdb)\mssqllocaldb;Database=LandasTest;Trusted_Connection=True";

    public TestClock Clock { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        var connection = new SqlConnectionStringBuilder(
            Environment.GetEnvironmentVariable("ConnectionStrings__DefaultConnection") ?? LocalDb);
        connection.InitialCatalog += $"_{Guid.NewGuid():N}"[..9];

        builder.UseEnvironment("Testing");
        builder.UseSetting("ConnectionStrings:DefaultConnection", connection.ConnectionString);

        // The published map data, also on a computer that has its own copy.
        builder.UseSetting("MapData:Folder", "");

        // Tests send many requests from one address.
        builder.UseSetting("RateLimits:SignIn", "1000");
        builder.UseSetting("RateLimits:Register", "1000");
        builder.UseSetting("RateLimits:PasswordCheck", "1000");
        builder.UseSetting("RateLimits:Write", "1000");
        builder.UseSetting("RateLimits:Read", "10000");
        builder.ConfigureTestServices(services => services.Replace(ServiceDescriptor.Singleton<TimeProvider>(Clock)));
    }

    /// <summary>A browser that keeps cookies and shows redirects instead of following them.</summary>
    public HttpClient CreateBrowser() => CreateClient(new WebApplicationFactoryClientOptions
    {
        BaseAddress = new Uri("https://localhost"),
        AllowAutoRedirect = false
    });
}

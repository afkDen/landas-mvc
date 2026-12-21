using Landas.Web.Data;
using Landas.Web.Data.Seed;
using Landas.Web.Models.Entities;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Landas.Tests.Support;

/// <summary>
/// Base for tests that use the database. Each test class gets its own seeded SQL Server database, dropped at the end.
/// Tests in one class share it, so make users with <see cref="AddUserAsync"/> and do not count whole tables.
/// </summary>
public abstract class DatabaseTest
{
    protected const string Password = "correct horse battery";

    private AsyncServiceScope _scope;

    protected LandasApp App { get; private set; } = null!;

    /// <summary>Fresh for every test, like the services of one web request.</summary>
    protected IServiceProvider Services => _scope.ServiceProvider;

    protected ApplicationDbContext Db => Services.GetRequiredService<ApplicationDbContext>();

    [OneTimeSetUp]
    public async Task CreateDatabaseAsync()
    {
        App = new LandasApp();
        await using var scope = App.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Database.MigrateAsync();
        await scope.ServiceProvider.GetRequiredService<DatabaseSeeder>().SeedAsync();
    }

    [OneTimeTearDown]
    public async Task DropDatabaseAsync()
    {
        await using (var scope = App.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Database.EnsureDeletedAsync();
        }

        await App.DisposeAsync();
    }

    [SetUp]
    public void OpenScope() => _scope = App.Services.CreateAsyncScope();

    [TearDown]
    public async Task CloseScopeAsync() => await _scope.DisposeAsync();

    protected T Get<T>() where T : notnull => Services.GetRequiredService<T>();

    /// <summary>Forgets tracked rows, so the next query shows what is really stored.</summary>
    protected ApplicationDbContext Reload()
    {
        Db.ChangeTracker.Clear();
        return Db;
    }

    /// <summary>Adds an account whose password is <see cref="Password"/>.</summary>
    protected async Task<ApplicationUser> AddUserAsync(string? userName = null)
    {
        userName ??= $"user_{Guid.NewGuid():N}"[..20];
        var user = new ApplicationUser { UserName = userName, DisplayName = userName, CreatedAt = App.Clock.GetUtcNow() };
        var result = await Get<UserManager<ApplicationUser>>().CreateAsync(user, Password);
        Assert.That(result.Succeeded, Is.True, string.Join(", ", result.Errors.Select(e => e.Code)));
        return user;
    }
}

using Landas.Tests.Support;
using Landas.Web.Data;
using Landas.Web.Data.Seed;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;

namespace Landas.Tests.Journeys;

/// <summary>An empty SQL Server database becomes the whole LANDAS schema, step by step, and seeding is safe to repeat.</summary>
[TestFixture, Category("Journey")]
public class DatabaseJourneyTests
{
    [Test]
    public async Task Every_migration_applies_to_an_empty_database_and_seeding_twice_changes_nothing()
    {
        // Arrange
        await using var app = new LandasApp();
        await using var scope = app.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var migrator = db.GetService<IMigrator>();
        var all = db.Database.GetMigrations().ToList();

        try
        {
            // Act: the database does not exist yet; apply the migrations one at a time.
            var existedBefore = await db.Database.CanConnectAsync();
            var applied = new List<IReadOnlyList<string>>();
            foreach (var migration in all)
            {
                await migrator.MigrateAsync(migration);
                applied.Add([.. await db.Database.GetAppliedMigrationsAsync()]);
            }

            // Assert
            Assert.That(all, Is.Not.Empty);
            Assert.That(existedBefore, Is.False, "the test starts from nothing");
            for (var step = 0; step < all.Count; step++)
            {
                Assert.That(applied[step], Is.EqualTo(all.Take(step + 1)), $"after step {step + 1} exactly the first {step + 1} migrations are applied");
            }

            Assert.That(await db.Database.GetPendingMigrationsAsync(), Is.Empty);
            Assert.That(db.Database.HasPendingModelChanges(), Is.False, "the migrations describe the model exactly");
            Assert.That(await CountRowsAsync(db), Is.All.EqualTo(0L), "migrations alone put no rows in");

            // Act: seed, then seed again.
            var seeder = scope.ServiceProvider.GetRequiredService<DatabaseSeeder>();
            await seeder.SeedAsync();
            var afterFirst = await CountRowsAsync(db);
            db.ChangeTracker.Clear();
            await seeder.SeedAsync();
            var afterSecond = await CountRowsAsync(db);

            // Assert
            Assert.That(afterSecond, Is.EqualTo(afterFirst), "no table changed");
            Assert.That(await db.ProblemKinds.CountAsync(), Is.GreaterThan(0));
            Assert.That(await db.Areas.CountAsync(), Is.GreaterThan(0));
            Assert.That(await db.Stations.CountAsync(), Is.GreaterThan(0));
            Assert.That(await db.Facilities.CountAsync(), Is.GreaterThan(0));
            Assert.That(await db.Roles.CountAsync(), Is.EqualTo(Enum.GetValues<Landas.Web.Models.Entities.StaffRole>().Length));
            Assert.That(await db.Users.CountAsync(), Is.EqualTo(0), "no account is made by seeding");
        }
        finally
        {
            await db.Database.EnsureDeletedAsync();
        }
    }

    /// <summary>The number of rows in every table, in a fixed order.</summary>
    private static async Task<List<long>> CountRowsAsync(ApplicationDbContext db)
    {
        var counts = new List<long>();
        var connection = db.Database.GetDbConnection();
        if (connection.State != System.Data.ConnectionState.Open)
        {
            await connection.OpenAsync();
        }

        foreach (var entity in db.Model.GetEntityTypes().Where(e => e.GetTableName() is not null).OrderBy(e => e.GetTableName()).DistinctBy(e => e.GetTableName()))
        {
            await using var command = connection.CreateCommand();
            command.CommandText = $"SELECT COUNT_BIG(*) FROM [{entity.GetSchema() ?? "dbo"}].[{entity.GetTableName()}]";
            counts.Add((long)(await command.ExecuteScalarAsync())!);
        }

        return counts;
    }
}

using Landas.Web.Models.Entities;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace Landas.Web.Data;

/// <summary>The LANDAS database. Table rules are in <c>Data/Configurations</c>.</summary>
public class ApplicationDbContext(DbContextOptions<ApplicationDbContext> options)
    : IdentityDbContext<ApplicationUser, ApplicationRole, Guid>(options)
{
    public DbSet<RoleGrant> RoleGrants => Set<RoleGrant>();
    public DbSet<RecoveryCode> RecoveryCodes => Set<RecoveryCode>();
    public DbSet<Area> Areas => Set<Area>();
    public DbSet<Station> Stations => Set<Station>();
    public DbSet<Facility> Facilities => Set<Facility>();
    public DbSet<Venue> Venues => Set<Venue>();
    public DbSet<ProblemKind> ProblemKinds => Set<ProblemKind>();
    public DbSet<Report> Reports => Set<Report>();
    public DbSet<ReportVote> ReportVotes => Set<ReportVote>();
    public DbSet<ReportPhoto> ReportPhotos => Set<ReportPhoto>();
    public DbSet<PhotoFlag> PhotoFlags => Set<PhotoFlag>();
    public DbSet<Repair> Repairs => Set<Repair>();
    public DbSet<RepairUpdate> RepairUpdates => Set<RepairUpdate>();
    public DbSet<SavedPlace> SavedPlaces => Set<SavedPlace>();
    public DbSet<WalkingProfile> WalkingProfiles => Set<WalkingProfile>();
    public DbSet<UserSetting> UserSettings => Set<UserSetting>();
    public DbSet<Mapathon> Mapathons => Set<Mapathon>();
    public DbSet<StreetTask> StreetTasks => Set<StreetTask>();
    public DbSet<StreetCheck> StreetChecks => Set<StreetCheck>();
    public DbSet<HatidShare> HatidShares => Set<HatidShare>();
    public DbSet<HatidSubscriber> HatidSubscribers => Set<HatidSubscriber>();
    public DbSet<HatidEnded> HatidEnded => Set<HatidEnded>();
    public DbSet<WeatherNotice> WeatherNotices => Set<WeatherNotice>();
    public DbSet<ActivityLog> ActivityLogs => Set<ActivityLog>();

    /// <summary>Version 3 of the Identity tables includes passkeys.</summary>
    protected override Version SchemaVersion => IdentitySchemaVersions.Version3;

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        // Enums are stored as text, so the tables can be read without the code.
        configurationBuilder.Properties<Enum>().HaveConversion<string>().HaveMaxLength(20);
    }

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);
        builder.ApplyConfigurationsFromAssembly(typeof(ApplicationDbContext).Assembly);
    }

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        KeepActivityLogUnchanged();
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        KeepActivityLogUnchanged();
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    private void KeepActivityLogUnchanged()
    {
        if (ChangeTracker.Entries<ActivityLog>().Any(e => e.State is EntityState.Modified or EntityState.Deleted))
        {
            throw new InvalidOperationException("Activity log rows can only be added.");
        }
    }
}

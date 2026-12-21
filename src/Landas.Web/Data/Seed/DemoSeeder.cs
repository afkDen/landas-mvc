using Landas.Web.Models.Entities;
using Landas.Web.Services;
using Landas.Web.Services.Accounts;
using Landas.Web.Services.Geo;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using NetTopologySuite.Geometries;

namespace Landas.Web.Data.Seed;

/// <summary>
/// Adds made-up rows for showing the app in Development: a demo area with reports, repairs and a mapathon, and one demo
/// account per role. Every row says it is a demo. Accounts need a password in <c>Demo:Password</c>.
/// </summary>
public class DemoSeeder(
    ApplicationDbContext db,
    UserManager<ApplicationUser> users,
    IRoleGrantService roleGrants,
    IConfiguration configuration,
    TimeProvider time,
    ILogger<DemoSeeder> logger)
{
    /// <summary>Real area codes never start with 99.</summary>
    public const string AreaCode = "9900000001";

    /// <summary>Real streets around the demo reports, with the line each one runs along, so the street check opens on the map.</summary>
    private static readonly (string Key, string Name, double[][] Line)[] Streets =
    [
        ("w914968159:5-6", "A. Mabini Street", [[120.983904, 14.572015], [120.983635, 14.572658]]),
        ("w904270302:0-2", "General Malvar Street", [[120.983904, 14.572015], [120.984569, 14.572354], [120.984837, 14.57249]]),
        ("w923243107:0-1", "M. Adriatico Street", [[120.984837, 14.57249], [120.985132, 14.571956]]),
        ("w154835590:0-3", "Jorge Bocobo Street", [[120.986648, 14.570644], [120.986002, 14.571813], [120.985733, 14.572295], [120.985575, 14.572585]]),
        ("w914968158:8-9", "M. H. del Pilar Street", [[120.983383, 14.571009], [120.983755, 14.570184]]),
        ("w128403262:0-1", "Sinagoga Street", [[120.984167, 14.571364], [120.983371, 14.571036]]),
        ("w38744087:0-3", "Alonzo Street", [[120.985733, 14.572295], [120.985132, 14.571956], [120.984632, 14.571702], [120.984115, 14.571497]]),
        ("w920644270:4-6", "Nakpil Street", [[120.986288, 14.571961], [120.986002, 14.571813], [120.985388, 14.571491]]),
        ("w1288477959:0-2", "Remedios Street", [[120.985905, 14.570702], [120.985211, 14.570396], [120.984562, 14.570118]])
    ];

    public async Task SeedAsync(CancellationToken cancellationToken = default)
    {
        await SeedAreaAsync(cancellationToken);
        await SeedAccountsAsync(cancellationToken);
        await SeedReportsAsync(cancellationToken);
        await SeedMapathonAsync(cancellationToken);
        await SeedStationAsync(cancellationToken);
        await GiveOwnersAsync(cancellationToken);
    }

    private async Task SeedAreaAsync(CancellationToken cancellationToken)
    {
        if (await db.Areas.AnyAsync(a => a.Code == AreaCode, cancellationToken))
        {
            return;
        }

        db.Areas.Add(new Area
        {
            Code = AreaCode,
            Name = "Demo City",
            Level = AreaLevel.City,
            Boundary = Square(120.981, 14.568, 120.991, 14.578),
            IsDemo = true
        });
        await db.SaveChangesAsync(cancellationToken);
    }

    private async Task SeedAccountsAsync(CancellationToken cancellationToken)
    {
        var password = configuration["Demo:Password"];
        if (string.IsNullOrEmpty(password))
        {
            logger.LogWarning("Demo accounts were skipped. Set Demo:Password in user-secrets to make them.");
            return;
        }

        await SeedAccountAsync("demo_walker", null, password, cancellationToken);
        await SeedAccountAsync("demo_helper", null, password, cancellationToken);
        await SeedAccountAsync("demo_moderator", StaffRole.Moderator, password, cancellationToken);
        await SeedAccountAsync("demo_venue", StaffRole.VenueManager, password, cancellationToken);
        await SeedAccountAsync("demo_officer", StaffRole.Officer, password, cancellationToken);
        await SeedAccountAsync("demo_organizer", StaffRole.Organizer, password, cancellationToken);
        await SeedAccountAsync("demo_admin", StaffRole.Admin, password, cancellationToken);
    }

    private async Task SeedAccountAsync(string userName, StaffRole? role, string password, CancellationToken cancellationToken)
    {
        if (await users.FindByNameAsync(userName) is not null)
        {
            return;
        }

        var user = new ApplicationUser
        {
            UserName = userName,
            DisplayName = userName,
            IsDemo = true,
            Trust = 10,
            CreatedAt = time.GetUtcNow().AddDays(-30)
        };
        var created = await users.CreateAsync(user, password);
        if (!created.Succeeded)
        {
            logger.LogWarning("Demo account {UserName} was skipped. Demo:Password breaks the password rules.", userName);
            return;
        }

        if (role is not null)
        {
            await roleGrants.GrantAsync(null, user.Id, role.Value, AreaCode, cancellationToken);
        }
    }

    private async Task SeedReportsAsync(CancellationToken cancellationToken)
    {
        if (await db.Reports.AnyAsync(r => r.IsDemo, cancellationToken))
        {
            return;
        }

        var reporterId = await FindUserIdAsync("demo_walker", cancellationToken);
        var officerId = await FindUserIdAsync("demo_officer", cancellationToken);

        var noRamp = Lasting("no_curb_ramp", ReportStatus.Verified, 120.9842, 14.5722, 16, "high curb at the corner");
        var broken = Lasting("broken_surface", ReportStatus.Verified, 120.9875, 14.5741, 12, "missing cover on the sidewalk");
        var repaired = Lasting("broken_surface", ReportStatus.Cleared, 120.9861, 14.5698, 40, "cracked sidewalk, now repaired");
        repaired.ClosedAt = time.GetUtcNow().AddHours(-1);
        List<Report> reports =
        [
            noRamp,
            broken,
            repaired,
            Lasting("broken_surface", ReportStatus.Verified, 120.9849, 14.5706, 7, "deep hole beside the curb"),
            Lasting("no_curb_ramp", ReportStatus.Pending, 120.9889, 14.5712, 1, "no ramp down to the road"),
            Passing("blocked_sidewalk", ReportStatus.Open, 120.9853, 14.5735, "parked car on the sidewalk"),
            Passing("construction", ReportStatus.Open, 120.9868, 14.5752, "road work"),
            Passing("light_out", ReportStatus.Unconfirmed, 120.9835, 14.5746, "dark corner")
        ];
        reports.ForEach(r => r.ReporterId = reporterId);
        noRamp.Votes = await DemoAnswersAsync(cancellationToken);
        db.Reports.AddRange(reports);
        db.Repairs.AddRange(
            DemoRepair(noRamp, RepairStatus.Registered, officerId),
            DemoRepair(broken, RepairStatus.Scheduled, officerId),
            DemoRepair(repaired, RepairStatus.Resolved, officerId));
        await db.SaveChangesAsync(cancellationToken);
    }

    /// <summary>Four people who say a problem is still there. With its reporter that is enough for a busy area.</summary>
    private async Task<List<ReportVote>> DemoAnswersAsync(CancellationToken cancellationToken)
    {
        string[] names = ["demo_helper", "demo_moderator", "demo_venue", "demo_organizer"];
        var people = await db.Users.Where(u => names.Contains(u.UserName)).Select(u => u.Id).ToListAsync(cancellationToken);
        return [.. people.Select(id => new ReportVote
        {
            UserId = id, Kind = VoteKind.StillThere, Weight = 1, CreatedAt = time.GetUtcNow().AddDays(-15)
        })];
    }

    /// <summary>A permanent problem, first seen some days ago.</summary>
    private Report Lasting(string kind, ReportStatus status, double longitude, double latitude, int daysAgo, string note)
    {
        var seen = time.GetUtcNow().AddDays(-daysAgo);
        return new Report
        {
            KindCode = kind,
            Tier = ProblemTier.Permanent,
            Status = status,
            Location = GeoShapes.Point(longitude, latitude),
            AreaCode = AreaCode,
            Note = $"Demo: {note}",
            CreatedAt = seen,
            VerifiedAt = status == ReportStatus.Pending ? null : seen.AddDays(1),
            IsDemo = true
        };
    }

    /// <summary>A temporary problem seen two hours ago that stays live for three days, so a demo does not run dry.</summary>
    private Report Passing(string kind, ReportStatus status, double longitude, double latitude, string note) => new()
    {
        KindCode = kind,
        Tier = ProblemTier.Temporary,
        Status = status,
        Location = GeoShapes.Point(longitude, latitude),
        AreaCode = AreaCode,
        Note = $"Demo: {note}",
        CreatedAt = time.GetUtcNow().AddHours(-2),
        ExpiresAt = time.GetUtcNow().AddDays(3),
        IsDemo = true
    };

    /// <summary>A repair with one history line for each step it has reached.</summary>
    private Repair DemoRepair(Report report, RepairStatus status, Guid? officerId)
    {
        var now = time.GetUtcNow();
        var steps = Enum.GetValues<RepairStatus>().Where(step => step <= status);
        return new Repair
        {
            Report = report,
            AreaCode = AreaCode,
            Status = status,
            OfficerId = officerId,
            PlannedFor = status == RepairStatus.Scheduled ? PhilippineTime.Today(time).AddDays(14) : null,
            Note = "Demo repair",
            CreatedAt = now.AddDays(-4),
            UpdatedAt = now.AddDays(-4 + (int)status),
            Updates = [.. steps.Select(step => new RepairUpdate
            {
                Status = step,
                OfficerId = officerId,
                Note = "Demo update",
                CreatedAt = now.AddDays(-4 + (int)step)
            })]
        };
    }

    private async Task SeedMapathonAsync(CancellationToken cancellationToken)
    {
        if (await db.Mapathons.AnyAsync(m => m.IsDemo, cancellationToken))
        {
            return;
        }

        var now = time.GetUtcNow();
        db.Mapathons.Add(new Mapathon
        {
            Name = "Demo mapathon",
            Description = "A made-up event for trying the street check.",
            Boundary = Square(120.9835, 14.57, 120.9865, 14.5725),
            AreaCode = AreaCode,
            OrganizerId = await FindUserIdAsync("demo_organizer", cancellationToken),
            StartsAt = now.AddDays(-1),
            EndsAt = now.AddDays(30),
            CreatedAt = now.AddDays(-2),
            IsDemo = true,
            Tasks = [.. Streets.Select(street => new StreetTask { StreetKey = street.Key, StreetName = street.Name, Line = GeoShapes.Line(street.Line) })]
        });
        await db.SaveChangesAsync(cancellationToken);
    }

    /// <summary>A made-up station and building, so the demo venue manager has something to look after.</summary>
    private async Task SeedStationAsync(CancellationToken cancellationToken)
    {
        if (await db.Stations.AnyAsync(s => s.Slug == "demo-station", cancellationToken))
        {
            return;
        }

        var now = time.GetUtcNow();
        db.Stations.Add(new Station
        {
            Slug = "demo-station",
            Line = "demo",
            LineName = "Demo line",
            Name = "Demo station",
            Location = GeoShapes.Point(120.986, 14.573),
            AreaCode = AreaCode,
            Order = 1,
            StepFree = StepFreeAccess.Partly,
            Facilities =
            [
                DemoFacility("elevator-1", FacilityKind.Elevator, "Demo: north side", FacilityStatus.Working, now.AddHours(-1)),
                DemoFacility("elevator-2", FacilityKind.Elevator, "Demo: south side", FacilityStatus.OutOfOrder, now.AddHours(-3)),
                DemoFacility("escalator-1", FacilityKind.Escalator, "Demo: south side", FacilityStatus.Working, now.AddDays(-2)),
                DemoFacility("ramp-1", FacilityKind.Ramp, "Demo: main entrance", FacilityStatus.Unknown, null)
            ]
        });
        db.Venues.Add(new Venue
        {
            OsmRef = "w0",
            Name = "Demo mall",
            HoursOverride = "10 AM to 9 PM",
            AccessibleEntrance = GeoShapes.Point(120.9865, 14.5735),
            AreaCode = AreaCode,
            UpdatedAt = now
        });
        await db.SaveChangesAsync(cancellationToken);
    }

    private static Facility DemoFacility(
        string id, FacilityKind kind, string label, FacilityStatus status, DateTimeOffset? updatedAt) => new()
    {
        Key = $"demo-station/{id}",
        Kind = kind,
        Label = label,
        Status = status,
        Source = updatedAt is null ? null : FacilitySource.Walker,
        UpdatedAt = updatedAt
    };

    /// <summary>Gives the demo rows an owner when the demo password was set only after the first start.</summary>
    private async Task GiveOwnersAsync(CancellationToken cancellationToken)
    {
        if (await FindUserIdAsync("demo_walker", cancellationToken) is { } walkerId)
        {
            await db.Reports.Where(r => r.IsDemo && r.ReporterId == null)
                .ExecuteUpdateAsync(set => set.SetProperty(r => r.ReporterId, walkerId), cancellationToken);
        }

        if (await FindUserIdAsync("demo_organizer", cancellationToken) is { } organizerId)
        {
            await db.Mapathons.Where(m => m.IsDemo && m.OrganizerId == null)
                .ExecuteUpdateAsync(set => set.SetProperty(m => m.OrganizerId, organizerId), cancellationToken);
        }
    }

    private Task<Guid?> FindUserIdAsync(string userName, CancellationToken cancellationToken) =>
        db.Users.Where(u => u.UserName == userName).Select(u => (Guid?)u.Id).SingleOrDefaultAsync(cancellationToken);

    private static MultiPolygon Square(double west, double south, double east, double north) => GeoShapes.MultiPolygon(
    [
        [[[west, south], [east, south], [east, north], [west, north], [west, south]]]
    ]);
}

using Landas.Tests.Support;
using Landas.Web.Models.Entities;
using Landas.Web.Models.ViewModels;
using Landas.Web.Services.Geo;
using Landas.Web.Services.Accounts;
using Microsoft.AspNetCore.Http;
using SkiaSharp;

namespace Landas.Tests.Reports;

/// <summary>People, spots, reports and pictures for the report tests. Every spot is in Manila and far from the others.</summary>
public abstract class ReportDatabaseTest : DatabaseTest
{
    protected const string Manila = "1380600000";
    protected const string Makati = "1380300000";
    /// <summary>One meter north, in degrees.</summary>
    protected const double Meter = 0.000009;

    private static int _spots;

    /// <summary>A new spot at least 200 m from every other one, so reports of different tests never meet.</summary>
    protected static (double Latitude, double Longitude) NewSpot()
    {
        var number = Interlocked.Increment(ref _spots);
        return (14.58 + number % 10 * 0.002, 120.985 + number / 10 * 0.002);
    }

    /// <summary>A person whose account is old enough to have a say.</summary>
    protected async Task<ApplicationUser> AddWalkerAsync(int trust = 10, double accountDays = 30)
    {
        var user = await AddUserAsync();
        (user.Trust, user.CreatedAt) = (trust, App.Clock.GetUtcNow().AddDays(-accountDays));
        await Db.SaveChangesAsync();
        return user;
    }

    protected async Task<ApplicationUser> AddModeratorAsync(string areaCode = Manila)
    {
        var user = await AddWalkerAsync();
        var result = await Get<IRoleGrantService>().GrantAsync(null, user.Id, StaffRole.Moderator, areaCode);
        Assert.That(result.Succeeded, Is.True);
        return user;
    }

    protected async Task<Report> AddReportAsync(
        Guid? reporterId, ReportStatus status = ReportStatus.Open, string kind = "blocked_sidewalk",
        (double Latitude, double Longitude)? spot = null, string areaCode = Manila)
    {
        var (latitude, longitude) = spot ?? NewSpot();
        var now = App.Clock.GetUtcNow();
        var isPermanent = kind is "no_curb_ramp" or "broken_surface";
        var report = new Report
        {
            ReporterId = reporterId,
            KindCode = kind,
            Tier = isPermanent ? ProblemTier.Permanent : ProblemTier.Temporary,
            Status = status,
            Location = GeoShapes.Point(longitude, latitude),
            AreaCode = areaCode,
            CreatedAt = now.AddHours(-1),
            ExpiresAt = isPermanent ? null : now.AddHours(5),
            Note = "a note"
        };
        Db.Reports.Add(report);
        await Db.SaveChangesAsync();
        return report;
    }

    protected async Task<ReportPhoto> AddPhotoAsync(Report report, PhotoStatus status = PhotoStatus.Pending, Guid? uploadedBy = null)
    {
        var photo = new ReportPhoto
        {
            ReportId = report.Id, Content = MakePicture(80, 80), ContentType = "image/jpeg", Width = 80, Height = 80,
            Status = status, CreatedAt = App.Clock.GetUtcNow(), UploadedById = uploadedBy ?? report.ReporterId
        };
        Db.ReportPhotos.Add(photo);
        await Db.SaveChangesAsync();
        return photo;
    }

    protected static ReportForm Form((double Latitude, double Longitude) spot, string kind = "blocked_sidewalk") => new()
    {
        KindCode = kind, Latitude = spot.Latitude, Longitude = spot.Longitude, SubmissionKey = Guid.NewGuid()
    };

    internal static byte[] MakePicture(int width, int height, SKEncodedImageFormat format = SKEncodedImageFormat.Jpeg)
    {
        using var surface = SKSurface.Create(new SKImageInfo(width, height));
        surface.Canvas.Clear(SKColors.DarkOrange);
        using var image = surface.Snapshot();
        using var data = image.Encode(format, 90);
        return data.ToArray();
    }

    internal static IFormFile Upload(byte[] content, string name = "photo.jpg") =>
        new FormFile(new MemoryStream(content), 0, content.Length, "Photo", name);
}

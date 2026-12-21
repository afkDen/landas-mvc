using Landas.Web.Models.Entities;
using Landas.Web.Services.Reports;
using SkiaSharp;

namespace Landas.Tests.Reports;

[TestFixture]
public class PhotoCleanerTests
{
    private readonly PhotoCleaner _cleaner = new();

    [TestCase(SKEncodedImageFormat.Jpeg)]
    [TestCase(SKEncodedImageFormat.Png)]
    [TestCase(SKEncodedImageFormat.Webp)]
    public async Task Picture_InAKnownFormat_BecomesAJpeg(SKEncodedImageFormat format)
    {
        var upload = ReportDatabaseTest.Upload(ReportDatabaseTest.MakePicture(300, 200, format));

        var result = await _cleaner.CleanAsync(upload);

        Assert.That(result.Succeeded, Is.True);
        Assert.That(result.Value.Content.Take(3), Is.EqualTo(new byte[] { 0xFF, 0xD8, 0xFF }));
        Assert.That((result.Value.Width, result.Value.Height), Is.EqualTo((300, 200)));
    }

    [Test]
    public async Task Picture_LosesWhereAndWhenItWasTaken_AndIsTurnedUpright()
    {
        // Arrange: "GPS secret" and the note "turn me a quarter" are in the file next to the picture.
        var upload = WithExif(ReportDatabaseTest.MakePicture(300, 200), quarterTurn: true);
        Assert.That(System.Text.Encoding.ASCII.GetString(upload), Does.Contain("GPS secret"));

        // Act
        var result = await _cleaner.CleanAsync(ReportDatabaseTest.Upload(upload));

        // Assert
        var stored = System.Text.Encoding.ASCII.GetString(result.Value.Content);
        Assert.That(stored, Does.Not.Contain("GPS secret").And.Not.Contain("Exif"));
        Assert.That((result.Value.Width, result.Value.Height), Is.EqualTo((200, 300)));
    }

    [Test]
    public async Task Picture_ThatIsVeryLarge_IsMadeSmaller()
    {
        var upload = ReportDatabaseTest.Upload(MakeNoise(3000, 2000));

        var result = await _cleaner.CleanAsync(upload);

        Assert.That(Math.Max(result.Value.Width, result.Value.Height), Is.LessThanOrEqualTo(1600));
        Assert.That(result.Value.Content, Has.Length.LessThanOrEqualTo(ReportPhoto.MaxBytes));
    }

    [Test]
    public async Task File_ThatOnlySaysItIsAPicture_IsRefused()
    {
        var script = ReportDatabaseTest.Upload("<script>alert(1)</script>"u8.ToArray(), "photo.jpg");

        var result = await _cleaner.CleanAsync(script);

        Assert.That(result.FieldErrors["Photo"], Is.EqualTo("report_photo_error_unreadable"));
    }

    [Test]
    public async Task File_ThatIsEmpty_IsRefused()
    {
        var result = await _cleaner.CleanAsync(ReportDatabaseTest.Upload([]));

        Assert.That(result.Succeeded, Is.False);
    }

    [TestCase(63, 200, false)]
    [TestCase(64, 200, true)]
    public async Task Picture_NeedsAtLeast64PixelsOnEachSide(int width, int height, bool accepted)
    {
        var result = await _cleaner.CleanAsync(ReportDatabaseTest.Upload(ReportDatabaseTest.MakePicture(width, height)));

        Assert.That(result.Succeeded, Is.EqualTo(accepted));
    }

    [Test]
    public async Task File_OverTenMegabytes_IsRefusedBeforeItIsOpened()
    {
        var result = await _cleaner.CleanAsync(ReportDatabaseTest.Upload(new byte[PhotoCleaner.MaxUploadBytes + 1]));

        Assert.That(result.FieldErrors["Photo"], Is.EqualTo("report_photo_error_large"));
    }

    [Test]
    public async Task Picture_OfMoreThan25MillionPixels_IsRefused()
    {
        var result = await _cleaner.CleanAsync(ReportDatabaseTest.Upload(ReportDatabaseTest.MakePicture(5100, 5000)));

        Assert.That(result.FieldErrors["Photo"], Is.EqualTo("report_photo_error_unreadable"));
    }

    /// <summary>Puts an EXIF block after the first two bytes of a JPEG, the way a phone does.</summary>
    private static byte[] WithExif(byte[] jpeg, bool quarterTurn)
    {
        byte[] block =
        [
            .. "Exif\0\0"u8, .. "MM\0*"u8, 0, 0, 0, 8,       // big-endian, first list at byte 8
            0, 1,                                             // one entry
            0x01, 0x12, 0, 3, 0, 0, 0, 1, 0, (byte)(quarterTurn ? 6 : 1), 0, 0, // orientation
            0, 0, 0, 0, .. "GPS secret"u8
        ];
        var length = block.Length + 2;
        return [jpeg[0], jpeg[1], 0xFF, 0xE1, (byte)(length >> 8), (byte)length, .. block, .. jpeg.Skip(2)];
    }

    /// <summary>Random dots do not compress, so this is the hardest picture to fit.</summary>
    private static byte[] MakeNoise(int width, int height)
    {
        var random = new Random(1);
        using var bitmap = new SKBitmap(width, height);
        var pixels = new SKColor[width * height];
        for (var i = 0; i < pixels.Length; i++)
        {
            pixels[i] = new SKColor((uint)random.Next() | 0xFF000000);
        }

        bitmap.Pixels = pixels;
        using var image = SKImage.FromBitmap(bitmap);
        using var data = image.Encode(SKEncodedImageFormat.Jpeg, 80);
        return data.ToArray();
    }
}

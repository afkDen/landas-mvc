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
    public async Task Picture_in_a_known_format_becomes_a_jpeg(SKEncodedImageFormat format)
    {
        // Arrange
        var upload = ReportDatabaseTest.Upload(ReportDatabaseTest.MakePicture(300, 200, format));

        // Act
        var result = await _cleaner.CleanAsync(upload);

        // Assert
        Assert.That(result.Succeeded, Is.True);
        Assert.That(result.Value.Content.Take(3), Is.EqualTo(new byte[] { 0xFF, 0xD8, 0xFF }));
        Assert.That((result.Value.Width, result.Value.Height), Is.EqualTo((300, 200)));
    }

    [Test]
    public async Task Picture_loses_where_and_when_it_was_taken_and_is_turned_upright()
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
    public async Task Picture_that_is_very_large_is_made_smaller()
    {
        // Arrange
        var upload = ReportDatabaseTest.Upload(MakeNoise(3000, 2000));

        // Act
        var result = await _cleaner.CleanAsync(upload);

        // Assert
        Assert.That(Math.Max(result.Value.Width, result.Value.Height), Is.LessThanOrEqualTo(1600));
        Assert.That(result.Value.Content, Has.Length.LessThanOrEqualTo(ReportPhoto.MaxBytes));
    }

    [Test]
    public async Task File_that_only_says_it_is_a_picture_is_refused()
    {
        // Arrange
        var script = ReportDatabaseTest.Upload("<script>alert(1)</script>"u8.ToArray(), "photo.jpg");

        // Act
        var result = await _cleaner.CleanAsync(script);

        // Assert
        Assert.That(result.FieldErrors["Photo"], Is.EqualTo("report_photo_error_unreadable"));
    }

    [Test]
    public async Task File_that_is_empty_is_refused()
    {
        // Act
        var result = await _cleaner.CleanAsync(ReportDatabaseTest.Upload([]));

        // Assert
        Assert.That(result.Succeeded, Is.False);
    }

    [TestCase(63, 200, false)]
    [TestCase(64, 200, true)]
    public async Task Picture_needs_at_least_64_pixels_on_each_side(int width, int height, bool accepted)
    {
        // Act
        var result = await _cleaner.CleanAsync(ReportDatabaseTest.Upload(ReportDatabaseTest.MakePicture(width, height)));

        // Assert
        Assert.That(result.Succeeded, Is.EqualTo(accepted));
    }

    [Test]
    public async Task File_over_ten_megabytes_is_refused_before_it_is_opened()
    {
        // Act
        var result = await _cleaner.CleanAsync(ReportDatabaseTest.Upload(new byte[PhotoCleaner.MaxUploadBytes + 1]));

        // Assert
        Assert.That(result.FieldErrors["Photo"], Is.EqualTo("report_photo_error_large"));
    }

    [Test]
    public async Task Picture_of_more_than_25_million_pixels_is_refused()
    {
        // Act
        var result = await _cleaner.CleanAsync(ReportDatabaseTest.Upload(ReportDatabaseTest.MakePicture(5100, 5000)));

        // Assert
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

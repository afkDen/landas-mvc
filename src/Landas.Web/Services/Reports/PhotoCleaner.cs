using Landas.Web.Models.Entities;
using SkiaSharp;

namespace Landas.Web.Services.Reports;

/// <summary>A picture that is safe to store.</summary>
public sealed record CleanPhoto(byte[] Content, string ContentType, int Width, int Height);

/// <summary>Turns an uploaded file into a small JPEG that holds only the picture.</summary>
public interface IPhotoCleaner
{
    Task<ServiceResult<CleanPhoto>> CleanAsync(IFormFile file, CancellationToken cancellationToken = default);
}

/// <summary>
/// The file name and type an upload claims are ignored: only bytes that open as a JPEG, PNG or WebP picture are taken.
/// Drawing the picture again drops everything else in the file, such as where and when it was taken.
/// </summary>
public class PhotoCleaner : IPhotoCleaner
{
    public const int MaxUploadBytes = 10 * 1024 * 1024;
    private const int MaxEdge = 1600;
    private const int MinEdge = 64;

    /// <summary>
    /// A small file can unpack into a huge picture, so the size is checked before opening it. Phones make photos of 12 to
    /// 24 million pixels, and each million takes 4 MB of memory once opened.
    /// </summary>
    private const long MaxPixels = 25_000_000;

    /// <summary>Two pictures open at a time. The next one waits, so a burst of uploads cannot use up the memory.</summary>
    private static readonly SemaphoreSlim Places = new(2, 2);

    private static readonly int[] Qualities = [85, 75, 60, 45];

    public async Task<ServiceResult<CleanPhoto>> CleanAsync(IFormFile file, CancellationToken cancellationToken = default)
    {
        if (file.Length > MaxUploadBytes)
        {
            return Refuse("report_photo_error_large");
        }

        await Places.WaitAsync(cancellationToken);
        try
        {
            using var upload = new MemoryStream((int)file.Length);
            await file.CopyToAsync(upload, cancellationToken);
            upload.Position = 0;
            return Clean(upload);
        }
        finally
        {
            Places.Release();
        }
    }

    private static ServiceResult<CleanPhoto> Clean(MemoryStream upload)
    {
        using var codec = SKCodec.Create(upload);
        if (codec is null
            || codec.EncodedFormat is not (SKEncodedImageFormat.Jpeg or SKEncodedImageFormat.Png or SKEncodedImageFormat.Webp)
            || (long)codec.Info.Width * codec.Info.Height > MaxPixels)
        {
            return Refuse("report_photo_error_unreadable");
        }

        if (Math.Min(codec.Info.Width, codec.Info.Height) < MinEdge)
        {
            return Refuse("report_photo_error_small");
        }

        using var picture = SKBitmap.Decode(codec);
        return picture is null
            ? Refuse("report_photo_error_unreadable")
            : ServiceResult<CleanPhoto>.Ok(Redraw(picture, codec.EncodedOrigin));
    }

    /// <summary>Tries smaller pictures and lower quality until it fits in the database.</summary>
    private static CleanPhoto Redraw(SKBitmap picture, SKEncodedOrigin turn)
    {
        for (var edge = MaxEdge; ; edge /= 2)
        {
            using var drawn = Draw(picture, turn, edge);
            foreach (var quality in Qualities)
            {
                using var output = drawn.Encode(SKEncodedImageFormat.Jpeg, quality);
                if (output.Size <= ReportPhoto.MaxBytes)
                {
                    return new CleanPhoto(output.ToArray(), "image/jpeg", drawn.Width, drawn.Height);
                }
            }
        }
    }

    /// <summary>
    /// Draws the picture upright on a new white sheet. Phones store the turn of a photo beside the picture, and that
    /// note does not survive the redraw.
    /// </summary>
    private static SKImage Draw(SKBitmap picture, SKEncodedOrigin turn, int maxEdge)
    {
        var scale = Math.Min(1f, maxEdge / (float)Math.Max(picture.Width, picture.Height));
        var width = Math.Max(1, (int)Math.Round(picture.Width * scale));
        var height = Math.Max(1, (int)Math.Round(picture.Height * scale));
        var isOnItsSide = turn is SKEncodedOrigin.RightTop or SKEncodedOrigin.LeftBottom
            or SKEncodedOrigin.LeftTop or SKEncodedOrigin.RightBottom;
        using var sheet = SKSurface.Create(new SKImageInfo(isOnItsSide ? height : width, isOnItsSide ? width : height));
        sheet.Canvas.Clear(SKColors.White);
        sheet.Canvas.Concat(Upright(turn, width, height));
        using var image = SKImage.FromBitmap(picture);
        sheet.Canvas.DrawImage(image, new SKRect(0, 0, width, height), new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear));
        return sheet.Snapshot();
    }

    /// <summary>The move that sets a photo upright, one for each of the turns a camera can store.</summary>
    private static SKMatrix Upright(SKEncodedOrigin turn, int width, int height) => turn switch
    {
        SKEncodedOrigin.TopRight => new SKMatrix(-1, 0, width, 0, 1, 0, 0, 0, 1),
        SKEncodedOrigin.BottomRight => new SKMatrix(-1, 0, width, 0, -1, height, 0, 0, 1),
        SKEncodedOrigin.BottomLeft => new SKMatrix(1, 0, 0, 0, -1, height, 0, 0, 1),
        SKEncodedOrigin.LeftTop => new SKMatrix(0, 1, 0, 1, 0, 0, 0, 0, 1),
        SKEncodedOrigin.RightTop => new SKMatrix(0, -1, height, 1, 0, 0, 0, 0, 1),
        SKEncodedOrigin.RightBottom => new SKMatrix(0, -1, height, -1, 0, width, 0, 0, 1),
        SKEncodedOrigin.LeftBottom => new SKMatrix(0, 1, 0, -1, 0, width, 0, 0, 1),
        _ => SKMatrix.Identity
    };

    private static ServiceResult<CleanPhoto> Refuse(string messageKey) => ServiceResult<CleanPhoto>.Invalid("Photo", messageKey);
}

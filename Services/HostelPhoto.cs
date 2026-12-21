using SkiaSharp;

namespace RoomIQ.Services;

public static class HostelPhoto
{
    public static async Task<byte[]?> EncodeAsync(IFormFile upload, CancellationToken cancellation)
    {
        if (upload.Length is <= 0 or > 4 * 1024 * 1024) return null;
        using var stream = new MemoryStream();
        await upload.CopyToAsync(stream, cancellation);
        stream.Position = 0;
        using var codec = SKCodec.Create(stream);
        if (codec == null || codec.EncodedFormat is not
            (SKEncodedImageFormat.Jpeg or SKEncodedImageFormat.Png or SKEncodedImageFormat.Webp)) return null;
        int w = codec.Info.Width, h = codec.Info.Height;
        if (w <= 0 || h <= 0 || w > 12000 || h > 12000 || (long)w * h > 24_000_000) return null;

        using var pixels = new SKBitmap(w, h, SKColorType.Bgra8888, SKAlphaType.Premul);
        if (codec.GetPixels(pixels.Info, pixels.GetPixels()) != SKCodecResult.Success) return null;

        // Apply phone rotation before encoding a bounded, metadata-free JPEG.
        var scale = Math.Min(1f, 1600f / Math.Max(w, h));
        bool rotate = (int)codec.EncodedOrigin >= 5;
        int width = Math.Max(1, (int)((rotate ? h : w) * scale));
        int height = Math.Max(1, (int)((rotate ? w : h) * scale));
        using var output = new SKBitmap(width, height);
        using var canvas = new SKCanvas(output);
        canvas.Clear(SKColors.White);
        canvas.Translate(width / 2f, height / 2f);
        canvas.Scale(scale);
        switch (codec.EncodedOrigin)
        {
            case SKEncodedOrigin.TopRight: canvas.Scale(-1, 1); break;
            case SKEncodedOrigin.BottomRight: canvas.RotateDegrees(180); break;
            case SKEncodedOrigin.BottomLeft: canvas.Scale(1, -1); break;
            case SKEncodedOrigin.LeftTop: canvas.RotateDegrees(90); canvas.Scale(1, -1); break;
            case SKEncodedOrigin.RightTop: canvas.RotateDegrees(90); break;
            case SKEncodedOrigin.RightBottom: canvas.RotateDegrees(90); canvas.Scale(-1, 1); break;
            case SKEncodedOrigin.LeftBottom: canvas.RotateDegrees(-90); break;
        }
        using var source = SKImage.FromBitmap(pixels);
        canvas.DrawImage(source, -w / 2f, -h / 2f, new SKSamplingOptions(SKFilterMode.Linear));
        using var encoded = output.Encode(SKEncodedImageFormat.Jpeg, 86);
        return encoded?.ToArray();
    }
}

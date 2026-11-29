using SkiaSharp;

namespace Booth.Core;

/// <summary>Renders a session's photos into its layout as a print-ready JPEG at the layout's dpi.</summary>
public sealed class Compositor
{
    public sealed record Result(byte[] Jpeg, int WidthPx, int HeightPx);

    /// <param name="photoPathsBySlot">The current take for each slot, 1-based.</param>
    /// <param name="mirror">Flip every photo left-right (the "mirror saved photo" setting).</param>
    public Result Compose(Layout layout, IReadOnlyDictionary<int, string> photoPathsBySlot, bool mirror, int jpegQuality = 92)
    {
        int pageW = Px(layout.WidthIn, layout.Dpi), pageH = Px(layout.HeightIn, layout.Dpi);
        var (areaWIn, areaHIn) = layout.DesignArea;
        int areaW = Px(areaWIn, layout.Dpi), areaH = Px(areaHIn, layout.Dpi);
        var background = ParseColor(layout.BackgroundColor);

        using var areaImage = RenderArea(layout, photoPathsBySlot, mirror, areaW, areaH, background);

        using var page = SKSurface.Create(new SKImageInfo(pageW, pageH, SKColorType.Rgba8888, SKAlphaType.Premul))
            ?? throw new InvalidOperationException("Could not allocate the print surface.");
        var canvas = page.Canvas;
        canvas.Clear(background);
        canvas.DrawImage(areaImage, 0, 0, SKSamplingOptions.Default, null);
        if (layout.CutMode == CutMode.Strip2x6)
        {
            // The second strip sits next to the first, across the cut line.
            if (layout.WidthIn < layout.HeightIn) canvas.DrawImage(areaImage, pageW - areaW, 0, SKSamplingOptions.Default, null);
            else canvas.DrawImage(areaImage, 0, pageH - areaH, SKSamplingOptions.Default, null);
        }
        canvas.Flush();

        using var snapshot = page.Snapshot();
        using var data = snapshot.Encode(SKEncodedImageFormat.Jpeg, jpegQuality)
            ?? throw new InvalidOperationException("Could not encode the print.");
        return new Result(data.ToArray(), pageW, pageH);
    }

    private static SKImage RenderArea(Layout layout, IReadOnlyDictionary<int, string> photos, bool mirror,
        int areaW, int areaH, SKColor background)
    {
        using var surface = SKSurface.Create(new SKImageInfo(areaW, areaH, SKColorType.Rgba8888, SKAlphaType.Premul))
            ?? throw new InvalidOperationException("Could not allocate the layout surface.");
        var canvas = surface.Canvas;
        canvas.Clear(background);
        var sampling = new SKSamplingOptions(SKCubicResampler.Mitchell);

        foreach (var ph in layout.Placeholders.OrderBy(p => p.ZIndex).ThenBy(p => p.Slot))
        {
            if (!photos.TryGetValue(ph.Slot, out var path)) continue;
            using var bitmap = LoadOriented(path);
            using var image = SKImage.FromBitmap(bitmap);

            float w = (float)(ph.WidthIn * layout.Dpi), h = (float)(ph.HeightIn * layout.Dpi);
            float cx = (float)(ph.XIn * layout.Dpi) + w / 2, cy = (float)(ph.YIn * layout.Dpi) + h / 2;

            canvas.Save();
            canvas.Translate(cx, cy);
            if (ph.RotationDeg != 0) canvas.RotateDegrees((float)ph.RotationDeg);
            if (mirror) canvas.Scale(-1, 1);
            canvas.DrawImage(image, CoverCrop(image.Width, image.Height, w, h),
                new SKRect(-w / 2, -h / 2, w / 2, h / 2), sampling);
            canvas.Restore();
        }

        if (!string.IsNullOrEmpty(layout.OverlayPath) && File.Exists(layout.OverlayPath))
        {
            using var overlay = SKImage.FromEncodedData(layout.OverlayPath);
            if (overlay != null)
                canvas.DrawImage(overlay, new SKRect(0, 0, overlay.Width, overlay.Height), new SKRect(0, 0, areaW, areaH), sampling);
        }

        canvas.Flush();
        return surface.Snapshot();
    }

    /// <summary>The centred part of the source with the destination's aspect ratio (fill, no bars).</summary>
    public static SKRect CoverCrop(int srcW, int srcH, float dstW, float dstH)
    {
        float srcAspect = (float)srcW / srcH, dstAspect = dstW / dstH;
        if (srcAspect > dstAspect)
        {
            float cropW = srcH * dstAspect;
            float x = (srcW - cropW) / 2;
            return new SKRect(x, 0, x + cropW, srcH);
        }
        float cropH = srcW / dstAspect;
        float y = (srcH - cropH) / 2;
        return new SKRect(0, y, srcW, y + cropH);
    }

    /// <summary>Decodes a photo and applies its EXIF orientation, so portrait shots come out upright.</summary>
    public static SKBitmap LoadOriented(string path)
    {
        using var codec = SKCodec.Create(path) ?? throw new InvalidDataException($"Not an image: {path}");
        var decoded = SKBitmap.Decode(codec) ?? throw new InvalidDataException($"Could not decode: {path}");
        var origin = codec.EncodedOrigin;
        if (origin == SKEncodedOrigin.TopLeft) return decoded;

        int w = decoded.Width, h = decoded.Height;
        bool swap = origin is SKEncodedOrigin.LeftTop or SKEncodedOrigin.RightTop
            or SKEncodedOrigin.RightBottom or SKEncodedOrigin.LeftBottom;
        // x' = a*x + b*y + c ; y' = d*x + e*y + f
        SKMatrix m = origin switch
        {
            SKEncodedOrigin.TopRight => new SKMatrix(-1, 0, w, 0, 1, 0, 0, 0, 1),
            SKEncodedOrigin.BottomRight => new SKMatrix(-1, 0, w, 0, -1, h, 0, 0, 1),
            SKEncodedOrigin.BottomLeft => new SKMatrix(1, 0, 0, 0, -1, h, 0, 0, 1),
            SKEncodedOrigin.LeftTop => new SKMatrix(0, 1, 0, 1, 0, 0, 0, 0, 1),
            SKEncodedOrigin.RightTop => new SKMatrix(0, -1, h, 1, 0, 0, 0, 0, 1),
            SKEncodedOrigin.RightBottom => new SKMatrix(0, -1, h, -1, 0, w, 0, 0, 1),
            SKEncodedOrigin.LeftBottom => new SKMatrix(0, 1, 0, -1, 0, w, 0, 0, 1),
            _ => SKMatrix.Identity,
        };
        var oriented = new SKBitmap(swap ? h : w, swap ? w : h, decoded.ColorType, decoded.AlphaType);
        using (var canvas = new SKCanvas(oriented))
        {
            canvas.SetMatrix(m);
            using var decodedImage = SKImage.FromBitmap(decoded);
            canvas.DrawImage(decodedImage, 0, 0, SKSamplingOptions.Default, null);
        }
        decoded.Dispose();
        return oriented;
    }

    public static int Px(double inches, int dpi) => (int)Math.Round(inches * dpi);

    private static SKColor ParseColor(string hex) =>
        SKColor.TryParse(hex, out var c) ? c : SKColors.White;
}

using Booth.Core;
using SkiaSharp;

namespace Booth.Devices;

/// <summary>
/// A camera with no hardware: draws a numbered test card for each shot and a moving live view.
/// For development, tests and demos. <see cref="FailNextCaptures"/> simulates a camera that drops shots.
/// </summary>
public sealed class FakeCamera(int widthPx = 1800, int heightPx = 1200) : ICamera
{
    private static readonly SKColor[] Palette =
    [
        new(0x3B, 0x5B, 0x8C), new(0x8C, 0x4A, 0x3B), new(0x3B, 0x8C, 0x6A), new(0x7A, 0x3B, 0x8C),
    ];

    private int _shot;
    private CancellationTokenSource? _live;

    public string Name => "Test camera (no hardware)";
    public CameraStatus Status { get; private set; } = CameraStatus.Disconnected;
    public event EventHandler<CameraStatus>? StatusChanged;
    public event EventHandler<LiveFrame>? LiveFrameArrived;

    /// <summary>The next N captures throw, like a camera that failed to focus or lost USB.</summary>
    public int FailNextCaptures { get; set; }

    /// <summary>How long a capture takes. Real cameras take roughly 0.3-1.5 s.</summary>
    public TimeSpan CaptureDelay { get; set; } = TimeSpan.Zero;

    /// <summary>The next N connection attempts fail, like a camera that's still switched off.</summary>
    public int FailNextConnects { get; set; }

    public int ConnectCalls { get; private set; }

    public Task ConnectAsync(CancellationToken ct = default)
    {
        ConnectCalls++;
        if (FailNextConnects > 0)
        {
            FailNextConnects--;
            SetStatus(CameraStatus.Disconnected);
            throw new IOException("Test camera: simulated connection failure.");
        }
        SetStatus(CameraStatus.Ready);
        return Task.CompletedTask;
    }

    /// <summary>Simulates the USB cable being pulled.</summary>
    public void SimulateDisconnect()
    {
        _live?.Cancel();
        SetStatus(CameraStatus.Disconnected);
    }

    public Task StartLiveViewAsync(CancellationToken ct = default)
    {
        _live?.Cancel();
        _live = new CancellationTokenSource();
        var token = _live.Token;
        _ = Task.Run(async () =>
        {
            int frame = 0;
            while (!token.IsCancellationRequested)
            {
                var jpeg = Render(640, 427, frame++, null, 70);
                LiveFrameArrived?.Invoke(this, new LiveFrame(jpeg, DateTimeOffset.UtcNow));
                try { await Task.Delay(66, token); } catch (OperationCanceledException) { }
            }
        }, token);
        return Task.CompletedTask;
    }

    public Task StopLiveViewAsync()
    {
        _live?.Cancel();
        return Task.CompletedTask;
    }

    public async Task<CapturedImage> CaptureAsync(CancellationToken ct = default)
    {
        if (Status is CameraStatus.Disconnected or CameraStatus.Error) throw new IOException("Test camera: not connected.");
        if (CaptureDelay > TimeSpan.Zero) await Task.Delay(CaptureDelay, ct);
        if (FailNextCaptures > 0)
        {
            FailNextCaptures--;
            throw new IOException("Test camera: simulated capture failure.");
        }
        int n = Interlocked.Increment(ref _shot);
        return new CapturedImage(Render(widthPx, heightPx, n * 37, n, 90));
    }

    public ValueTask DisposeAsync()
    {
        _live?.Cancel();
        SetStatus(CameraStatus.Disconnected);
        return ValueTask.CompletedTask;
    }

    private void SetStatus(CameraStatus s)
    {
        Status = s;
        StatusChanged?.Invoke(this, s);
    }

    /// <summary>A gradient card with circles and, for shots, the shot number. No text-rendering dependencies.</summary>
    private static byte[] Render(int w, int h, int phase, int? shotNumber, int quality)
    {
        using var surface = SKSurface.Create(new SKImageInfo(w, h));
        var c = surface.Canvas;
        var baseColor = Palette[(shotNumber ?? 1) % Palette.Length];
        using (var bg = new SKPaint())
        {
            bg.Shader = SKShader.CreateLinearGradient(new SKPoint(0, 0), new SKPoint(w, h),
                [baseColor, new SKColor(0x1A, 0x1C, 0x20)], SKShaderTileMode.Clamp);
            c.DrawRect(0, 0, w, h, bg);
        }
        using var paint = new SKPaint { IsAntialias = true, Color = new SKColor(255, 255, 255, 60) };
        float t = phase / 15f;
        for (int i = 0; i < 5; i++)
        {
            float x = w * (0.2f + 0.15f * i) + (float)Math.Sin(t + i) * w * 0.05f;
            float y = h * 0.5f + (float)Math.Cos(t * 0.7 + i) * h * 0.2f;
            c.DrawCircle(x, y, h * 0.12f, paint);
        }
        if (shotNumber is int n) DrawDigits(c, n, w, h);
        using var image = surface.Snapshot();
        using var data = image.Encode(SKEncodedImageFormat.Jpeg, quality);
        return data.ToArray();
    }

    // Seven-segment digits, so the test card needs no fonts.
    private static readonly bool[][] Segments =
    [
        [true, true, true, false, true, true, true], [false, false, true, false, false, true, false],
        [true, false, true, true, true, false, true], [true, false, true, true, false, true, true],
        [false, true, true, true, false, true, false], [true, true, false, true, false, true, true],
        [true, true, false, true, true, true, true], [true, false, true, false, false, true, false],
        [true, true, true, true, true, true, true], [true, true, true, true, false, true, true],
    ];

    private static void DrawDigits(SKCanvas c, int number, int w, int h)
    {
        var digits = number.ToString(System.Globalization.CultureInfo.InvariantCulture);
        float dh = h * 0.4f, dw = dh * 0.55f, th = dh * 0.12f, gap = dw * 0.35f;
        float total = digits.Length * dw + (digits.Length - 1) * gap;
        float x0 = (w - total) / 2, y0 = (h - dh) / 2;
        using var p = new SKPaint { IsAntialias = true, Color = SKColors.White };
        foreach (var ch in digits)
        {
            var s = Segments[ch - '0'];
            float half = dh / 2;
            // top, top-left, top-right, middle, bottom-left, bottom-right, bottom
            if (s[0]) c.DrawRect(x0, y0, dw, th, p);
            if (s[1]) c.DrawRect(x0, y0, th, half, p);
            if (s[2]) c.DrawRect(x0 + dw - th, y0, th, half, p);
            if (s[3]) c.DrawRect(x0, y0 + half - th / 2, dw, th, p);
            if (s[4]) c.DrawRect(x0, y0 + half, th, half, p);
            if (s[5]) c.DrawRect(x0 + dw - th, y0 + half, th, half, p);
            if (s[6]) c.DrawRect(x0, y0 + dh - th, dw, th, p);
            x0 += dw + gap;
        }
    }
}

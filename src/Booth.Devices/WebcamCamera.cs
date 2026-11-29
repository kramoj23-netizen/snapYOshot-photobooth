using Booth.Core;
using FlashCap;
using SkiaSharp;

namespace Booth.Devices;

/// <summary>
/// Any webcam Windows sees (Media Foundation / DirectShow via FlashCap). Live view streams continuously;
/// a capture saves the newest frame as a JPEG. Lower quality than a DSLR, but needs no SDK.
/// </summary>
public sealed class WebcamCamera : ICamera
{
    private readonly string? _deviceName;
    private CaptureDevice? _device;
    private byte[]? _latest;
    private bool _liveView;

    /// <param name="deviceName">Part of the device name to pick; null picks the first webcam.</param>
    public WebcamCamera(string? deviceName = null) => _deviceName = deviceName;

    public string Name { get; private set; } = "Webcam";
    public CameraStatus Status { get; private set; } = CameraStatus.Disconnected;
    public event EventHandler<CameraStatus>? StatusChanged;
    public event EventHandler<LiveFrame>? LiveFrameArrived;

    public static IReadOnlyList<string> ListDevices() =>
        new CaptureDevices().EnumerateDescriptors()
            .Where(d => d.Characteristics.Length > 0)
            .Select(d => d.Name)
            .ToList();

    public async Task ConnectAsync(CancellationToken ct = default)
    {
        SetStatus(CameraStatus.Connecting);
        var descriptor = new CaptureDevices().EnumerateDescriptors()
            .Where(d => d.Characteristics.Length > 0)
            .FirstOrDefault(d => _deviceName == null || d.Name.Contains(_deviceName, StringComparison.OrdinalIgnoreCase));
        if (descriptor == null)
        {
            SetStatus(CameraStatus.Error);
            throw new IOException(_deviceName == null ? "No webcam found." : $"No webcam named like \"{_deviceName}\".");
        }

        // Biggest frame up to 1920x1080 at 15 fps or better; fall back to whatever the device offers.
        var characteristics = descriptor.Characteristics
            .Where(c => c.PixelFormat != PixelFormats.Unknown && c.Width <= 1920 && c.Height <= 1080
                        && c.FramesPerSecond.Numerator >= 15 * c.FramesPerSecond.Denominator)
            .OrderByDescending(c => c.Width * c.Height)
            .FirstOrDefault()
            ?? descriptor.Characteristics.First(c => c.PixelFormat != PixelFormats.Unknown);

        Name = descriptor.Name;
        _device = await descriptor.OpenAsync(characteristics, OnFrame, ct);
        await _device.StartAsync(ct);
        SetStatus(CameraStatus.Ready);
    }

    private void OnFrame(PixelBufferScope scope)
    {
        var image = scope.Buffer.ExtractImage(); // BMP or JPEG bytes, owned by us
        Volatile.Write(ref _latest, image);
        if (_liveView) LiveFrameArrived?.Invoke(this, new LiveFrame(image, DateTimeOffset.UtcNow));
    }

    public Task StartLiveViewAsync(CancellationToken ct = default)
    {
        _liveView = true;
        return Task.CompletedTask;
    }

    public Task StopLiveViewAsync()
    {
        _liveView = false;
        return Task.CompletedTask;
    }

    public async Task<CapturedImage> CaptureAsync(CancellationToken ct = default)
    {
        if (_device == null) throw new InvalidOperationException("Webcam not connected.");
        SetStatus(CameraStatus.Busy);
        try
        {
            // Wait briefly for a frame if the stream just started.
            for (int i = 0; i < 50 && Volatile.Read(ref _latest) == null; i++) await Task.Delay(20, ct);
            var frame = Volatile.Read(ref _latest) ?? throw new IOException("The webcam sent no picture.");
            using var bitmap = SKBitmap.Decode(frame) ?? throw new IOException("Could not read the webcam picture.");
            using var image = SKImage.FromBitmap(bitmap);
            using var jpeg = image.Encode(SKEncodedImageFormat.Jpeg, 92);
            return new CapturedImage(jpeg.ToArray());
        }
        finally
        {
            SetStatus(CameraStatus.Ready);
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_device != null)
        {
            await _device.StopAsync();
            await _device.DisposeAsync();
            _device = null;
        }
        SetStatus(CameraStatus.Disconnected);
    }

    private void SetStatus(CameraStatus s)
    {
        Status = s;
        StatusChanged?.Invoke(this, s);
    }
}

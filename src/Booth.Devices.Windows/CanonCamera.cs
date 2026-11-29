using System.Windows.Threading;
using Booth.Core;

namespace Booth.Devices.Windows;

/// <summary>
/// Canon EOS DSLR or mirrorless over USB through Canon's EDSDK: remote shutter, live view, photo downloaded to the PC
/// (never saved to the card). All SDK calls run on one dedicated thread with a message loop, which EDSDK requires
/// to deliver its events. The <see cref="CameraWatchdog"/> calls <see cref="ConnectAsync"/> again after a disconnect.
///
/// UNTESTED: written without EDSDK or a camera. See <see cref="Edsdk"/> for what to check first.
/// Camera setup that helps: photo mode (not movie), JPEG Large Fine (not RAW), auto power off disabled,
/// a lens with autofocus switched to AF, and an AC power adapter rather than a battery.
/// </summary>
public sealed class CanonCamera : ICamera
{
    private static readonly TimeSpan LiveViewInterval = TimeSpan.FromMilliseconds(50);
    private static readonly object SdkGate = new();
    private static int _sdkUsers;

    private readonly string? _nameFilter;
    private readonly Thread _thread;
    private readonly Dispatcher _sdk;
    private IntPtr _camera;
    private Edsdk.EdsObjectEventHandler? _objectHandler; // kept in fields so the GC never collects them
    private Edsdk.EdsStateEventHandler? _stateHandler;
    private TaskCompletionSource<CapturedImage>? _pendingCapture;
    private DispatcherTimer? _liveTimer;
    private bool _capturing;

    /// <param name="nameFilter">Part of the camera's name (e.g. "EOS R8"); null takes the first Canon camera found.</param>
    public CanonCamera(string? nameFilter = null)
    {
        _nameFilter = nameFilter;
        Dispatcher? dispatcher = null;
        using var ready = new ManualResetEventSlim();
        _thread = new Thread(() =>
        {
            dispatcher = Dispatcher.CurrentDispatcher;
            ready.Set();
            Dispatcher.Run(); // pumps Windows messages, which carries EDSDK's events
        })
        {
            IsBackground = true,
            Name = "Canon EDSDK",
        };
        _thread.SetApartmentState(ApartmentState.STA);
        _thread.Start();
        ready.Wait();
        _sdk = dispatcher!;
    }

    public string Name { get; private set; } = "Canon camera";
    public CameraStatus Status { get; private set; } = CameraStatus.Disconnected;
    public event EventHandler<CameraStatus>? StatusChanged;
    public event EventHandler<LiveFrame>? LiveFrameArrived;

    public Task ConnectAsync(CancellationToken ct = default) => OnSdk(() =>
    {
        SetStatus(CameraStatus.Connecting);
        try
        {
            EnsureSdk();
            CloseSessionQuietly();

            Edsdk.Check(Edsdk.EdsGetCameraList(out var list), "listing cameras");
            try
            {
                Edsdk.Check(Edsdk.EdsGetChildCount(list, out int count), "counting cameras");
                IntPtr chosen = IntPtr.Zero;
                string chosenName = "";
                for (int i = 0; i < count && chosen == IntPtr.Zero; i++)
                {
                    Edsdk.Check(Edsdk.EdsGetChildAtIndex(list, i, out var cam), "reading the camera list");
                    Edsdk.Check(Edsdk.EdsGetDeviceInfo(cam, out var info), "reading camera details");
                    if (_nameFilter == null || info.szDeviceDescription.Contains(_nameFilter, StringComparison.OrdinalIgnoreCase))
                    {
                        chosen = cam;
                        chosenName = info.szDeviceDescription;
                    }
                    else Edsdk.EdsRelease(cam);
                }
                if (chosen == IntPtr.Zero)
                    throw new IOException(count == 0
                        ? "No Canon camera found. Check it's switched on, in photo mode, and connected by USB."
                        : $"No Canon camera named like \"{_nameFilter}\".");
                _camera = chosen;
                Name = chosenName;
            }
            finally
            {
                Edsdk.EdsRelease(list);
            }

            Edsdk.Check(Edsdk.EdsOpenSession(_camera), "opening the camera");
            _objectHandler = OnObjectEvent;
            _stateHandler = OnStateEvent;
            Edsdk.Check(Edsdk.EdsSetObjectEventHandler(_camera, Edsdk.ObjectEvent_All, _objectHandler, IntPtr.Zero), "listening for photos");
            Edsdk.Check(Edsdk.EdsSetCameraStateEventHandler(_camera, Edsdk.StateEvent_All, _stateHandler, IntPtr.Zero), "listening for disconnects");

            // Send photos to this PC, not the card. EDSDK needs a (fake) free-space figure for that.
            uint saveTo = Edsdk.SaveTo_Host;
            Edsdk.Check(Edsdk.EdsSetPropertyData(_camera, Edsdk.PropID_SaveTo, 0, sizeof(uint), ref saveTo), "setting save-to-PC");
            Edsdk.Check(Edsdk.EdsSetCapacity(_camera, new Edsdk.EdsCapacity { NumberOfFreeClusters = 0x7FFFFFFF, BytesPerSector = 0x1000, Reset = 1 }),
                "setting capacity");
            SetStatus(CameraStatus.Ready);
        }
        catch (DllNotFoundException)
        {
            SetStatus(CameraStatus.Error);
            throw new IOException("Canon's EDSDK isn't installed: copy EDSDK.dll and EdsImage.dll next to snapYOshot.exe.");
        }
        catch
        {
            CloseSessionQuietly();
            SetStatus(CameraStatus.Disconnected);
            throw;
        }
    }, ct);

    public Task StartLiveViewAsync(CancellationToken ct = default) => OnSdk(() =>
    {
        if (_camera == IntPtr.Zero) throw new InvalidOperationException("Canon camera not connected.");
        uint device = Edsdk.EvfOutputDevice_PC;
        Edsdk.Check(Edsdk.EdsSetPropertyData(_camera, Edsdk.PropID_Evf_OutputDevice, 0, sizeof(uint), ref device), "starting live view");
        _liveTimer ??= new DispatcherTimer(LiveViewInterval, DispatcherPriority.Background, (_, _) => PullLiveFrame(), _sdk);
        _liveTimer.Start();
    }, ct);

    public Task StopLiveViewAsync() => OnSdk(() =>
    {
        _liveTimer?.Stop();
        if (_camera == IntPtr.Zero) return;
        uint device = Edsdk.EvfOutputDevice_TFT;
        Edsdk.EdsSetPropertyData(_camera, Edsdk.PropID_Evf_OutputDevice, 0, sizeof(uint), ref device);
    }, CancellationToken.None);

    public async Task<CapturedImage> CaptureAsync(CancellationToken ct = default)
    {
        var tcs = new TaskCompletionSource<CapturedImage>(TaskCreationOptions.RunContinuationsAsynchronously);
        await OnSdk(() =>
        {
            if (_camera == IntPtr.Zero) throw new IOException("Canon camera not connected.");
            _pendingCapture = tcs;
            _capturing = true;
            SetStatus(CameraStatus.Busy);
            // Full press with autofocus, then release. More reliable than TakePicture on recent bodies.
            uint err = Edsdk.EdsSendCommand(_camera, Edsdk.CameraCommand_PressShutterButton, Edsdk.ShutterButton_Completely);
            Edsdk.EdsSendCommand(_camera, Edsdk.CameraCommand_PressShutterButton, Edsdk.ShutterButton_OFF);
            if (err != Edsdk.EDS_ERR_OK)
            {
                _capturing = false;
                _pendingCapture = null;
                SetStatus(CameraStatus.Ready);
                throw new IOException(err == Edsdk.EDS_ERR_DEVICE_BUSY
                    ? "Canon camera busy (still saving the last photo?)."
                    : $"Canon camera: shutter failed (EDSDK error 0x{err:X8}). Is autofocus finding something to focus on?");
            }
        }, ct);

        using var reg = ct.Register(() => tcs.TrySetCanceled(ct));
        try
        {
            return await tcs.Task;
        }
        finally
        {
            await OnSdk(() =>
            {
                _capturing = false;
                if (ReferenceEquals(_pendingCapture, tcs)) _pendingCapture = null;
                if (Status == CameraStatus.Busy) SetStatus(CameraStatus.Ready);
            }, CancellationToken.None);
        }
    }

    // ---------- SDK thread ----------

    private uint OnObjectEvent(uint inEvent, IntPtr inRef, IntPtr inContext)
    {
        if (inEvent == Edsdk.ObjectEvent_DirItemRequestTransfer)
        {
            var pending = _pendingCapture;
            try
            {
                Edsdk.Check(Edsdk.EdsGetDirectoryItemInfo(inRef, out var info), "reading the new photo");
                Edsdk.Check(Edsdk.EdsCreateMemoryStream(info.Size, out var stream), "making room for the photo");
                try
                {
                    Edsdk.Check(Edsdk.EdsDownload(inRef, info.Size, stream), "downloading the photo");
                    Edsdk.Check(Edsdk.EdsDownloadComplete(inRef), "finishing the download");
                    var bytes = Edsdk.ReadStream(stream);
                    pending?.TrySetResult(new CapturedImage(bytes));
                }
                finally
                {
                    Edsdk.EdsRelease(stream);
                }
            }
            catch (Exception ex)
            {
                pending?.TrySetException(ex);
            }
        }
        if (inRef != IntPtr.Zero) Edsdk.EdsRelease(inRef);
        return Edsdk.EDS_ERR_OK;
    }

    private uint OnStateEvent(uint inEvent, uint inParameter, IntPtr inContext)
    {
        if (inEvent == Edsdk.StateEvent_Shutdown)
        {
            // USB pulled or camera switched off. The watchdog will reconnect.
            _liveTimer?.Stop();
            _pendingCapture?.TrySetException(new IOException("The Canon camera disconnected."));
            CloseSessionQuietly();
            SetStatus(CameraStatus.Disconnected);
        }
        else if (inEvent == Edsdk.StateEvent_WillSoonShutDown && _camera != IntPtr.Zero)
        {
            Edsdk.EdsSendCommand(_camera, Edsdk.CameraCommand_ExtendShutDownTimer, 0);
        }
        return Edsdk.EDS_ERR_OK;
    }

    private void PullLiveFrame()
    {
        if (_camera == IntPtr.Zero || _capturing || LiveFrameArrived == null) return;
        IntPtr stream = IntPtr.Zero, evf = IntPtr.Zero;
        try
        {
            if (Edsdk.EdsCreateMemoryStream(0, out stream) != Edsdk.EDS_ERR_OK) return;
            if (Edsdk.EdsCreateEvfImageRef(stream, out evf) != Edsdk.EDS_ERR_OK) return;
            uint err = Edsdk.EdsDownloadEvfImage(_camera, evf);
            if (err == Edsdk.EDS_ERR_OBJECT_NOTREADY) return; // live view still starting
            if (err != Edsdk.EDS_ERR_OK) return;
            LiveFrameArrived?.Invoke(this, new LiveFrame(Edsdk.ReadStream(stream), DateTimeOffset.UtcNow));
        }
        catch (IOException)
        {
            // A dropped frame is fine; the next tick tries again.
        }
        finally
        {
            if (evf != IntPtr.Zero) Edsdk.EdsRelease(evf);
            if (stream != IntPtr.Zero) Edsdk.EdsRelease(stream);
        }
    }

    private void CloseSessionQuietly()
    {
        if (_camera == IntPtr.Zero) return;
        try
        {
            Edsdk.EdsSetObjectEventHandler(_camera, Edsdk.ObjectEvent_All, null, IntPtr.Zero);
            Edsdk.EdsSetCameraStateEventHandler(_camera, Edsdk.StateEvent_All, null, IntPtr.Zero);
            Edsdk.EdsCloseSession(_camera);
            Edsdk.EdsRelease(_camera);
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException or IOException) { }
        _camera = IntPtr.Zero;
    }

    private static void EnsureSdk()
    {
        lock (SdkGate)
        {
            if (_sdkUsers == 0) Edsdk.Check(Edsdk.EdsInitializeSDK(), "starting the Canon SDK");
            _sdkUsers = 1;
        }
    }

    private Task OnSdk(Action action, CancellationToken ct) => _sdk.InvokeAsync(action, DispatcherPriority.Normal, ct).Task;

    private void SetStatus(CameraStatus s)
    {
        if (Status == s) return;
        Status = s;
        StatusChanged?.Invoke(this, s);
    }

    public async ValueTask DisposeAsync()
    {
        try
        {
            await OnSdk(() =>
            {
                _liveTimer?.Stop();
                CloseSessionQuietly();
                lock (SdkGate)
                {
                    if (_sdkUsers > 0) { try { Edsdk.EdsTerminateSDK(); } catch (DllNotFoundException) { } }
                    _sdkUsers = 0;
                }
            }, CancellationToken.None);
        }
        finally
        {
            _sdk.InvokeShutdown();
            SetStatus(CameraStatus.Disconnected);
        }
    }
}

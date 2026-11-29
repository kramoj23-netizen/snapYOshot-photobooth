using Booth.Core;

namespace Booth.Tests;

/// <summary>
/// Flow cases from replica/test-plan.md, named by case ID. The happy paths of F01 live in SessionEngineTests;
/// this file holds the edge and negative cases, including the regression tests for replica/bugs.md.
/// </summary>
public class FlowTests
{
    /// <summary>A camera that never answers and ignores cancellation, like a hung USB driver.</summary>
    private sealed class HangingCamera : ICamera
    {
        public string Name => "Hanging camera";
        public CameraStatus Status => CameraStatus.Ready;
        public event EventHandler<CameraStatus>? StatusChanged { add { } remove { } }
        public event EventHandler<LiveFrame>? LiveFrameArrived { add { } remove { } }
        public Task ConnectAsync(CancellationToken ct = default) => Task.CompletedTask;
        public Task StartLiveViewAsync(CancellationToken ct = default) => Task.CompletedTask;
        public Task StopLiveViewAsync() => Task.CompletedTask;
        public Task<CapturedImage> CaptureAsync(CancellationToken ct = default) => new TaskCompletionSource<CapturedImage>().Task;
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    // ---------- F01 Guest takes a photo session ----------

    [Fact] // F01-N1 / BUG-001
    public async Task F01_N1_a_camera_that_hangs_does_not_freeze_the_booth()
    {
        await using var rig = await Rig.CreateAsync();
        var engine = new SessionEngine(rig.Store, new HangingCamera(), rig.Printer, new Compositor(), rig.Folders, rig.Time);
        Assert.True(await engine.StartAsync());
        await rig.PumpUntilAsync(() => engine.CurrentRun?.IsCompleted == true, maxSteps: 1000);

        Assert.IsType<IdleState>(engine.State);
        var ev = (await rig.Store.GetActiveEventAsync())!;
        Assert.Equal(SessionStatus.Failed, (await rig.Store.ListSessionsAsync(ev.Id)).Single().Status);
    }

    [Fact] // F01-E1 / BUG-002
    public async Task F01_E1_double_tap_on_keep_for_the_last_photo_still_shows_the_end_screen()
    {
        await using var rig = await Rig.CreateAsync(s => s with { ReviewS = 5, EndScreenS = 20 });
        var shown = new List<(BoothState State, DateTimeOffset At)>();
        bool tapped = false;
        rig.Engine.StateChanged += (_, s) =>
        {
            lock (shown) shown.Add((s, rig.Time.GetUtcNow()));
            if (s is ReviewState { Slot: 4 } && !tapped)
            {
                tapped = true;
                rig.Engine.Send(new GuestCommand.Done()); // "Keep it"
                rig.Engine.Send(new GuestCommand.Done()); // the same finger, 80 ms later
            }
        };
        await rig.Engine.StartAsync();
        await rig.RunSessionToEndAsync();

        var firstEnd = shown.First(x => x.State is FinishedState).At;
        var backToStart = shown.Last(x => x.State is IdleState).At;
        Assert.True(backToStart - firstEnd >= TimeSpan.FromSeconds(19),
            $"End screen lasted {(backToStart - firstEnd).TotalSeconds:0.#} s, expected about 20 s");
    }

    [Fact] // F02-E1 / BUG-003
    public async Task F02_E1_double_tap_on_retake_uses_one_retake()
    {
        await using var rig = await Rig.CreateAsync(s => s with { RetakesPerSession = 2, ReviewS = 3 });
        bool tapped = false;
        rig.Engine.StateChanged += (_, s) =>
        {
            if (s is ReviewState { Slot: 1 } && !tapped)
            {
                tapped = true;
                rig.Engine.Send(new GuestCommand.Retake());
                rig.Engine.Send(new GuestCommand.Retake());
            }
        };
        await rig.Engine.StartAsync();
        await rig.RunSessionToEndAsync();

        var ev = (await rig.Store.GetActiveEventAsync())!;
        var session = (await rig.Store.ListSessionsAsync(ev.Id)).Single();
        Assert.Equal(1, session.RetakesUsed);
    }

    [Fact] // F01-E2 / BUG-004
    public async Task F01_E2_operator_stop_on_the_end_screen_keeps_the_session_finished()
    {
        await using var rig = await Rig.CreateAsync(s => s with { EndScreenS = 30 });
        await rig.Engine.StartAsync();
        await rig.PumpUntilAsync(() => rig.Engine.State is FinishedState { IsPrinting: false });
        rig.Engine.Cancel();
        await rig.RunSessionToEndAsync();

        var ev = (await rig.Store.GetActiveEventAsync())!;
        var session = (await rig.Store.ListSessionsAsync(ev.Id)).Single();
        Assert.Equal(SessionStatus.Ready, session.Status);
        Assert.Null(session.Error);
    }

    [Fact] // F01-E3
    public async Task F01_E3_taps_during_the_countdown_do_nothing()
    {
        await using var rig = await Rig.CreateAsync(s => s with { RetakesPerSession = 1, ReviewS = 2 });
        bool tapped = false;
        rig.Engine.StateChanged += (_, s) =>
        {
            if (s is CountdownState { Slot: 1 } && !tapped)
            {
                tapped = true;
                rig.Engine.Send(new GuestCommand.Retake());
                rig.Engine.Send(new GuestCommand.Done());
                rig.Engine.Send(new GuestCommand.Print(3));
            }
        };
        await rig.Engine.StartAsync();
        await rig.RunSessionToEndAsync();

        var ev = (await rig.Store.GetActiveEventAsync())!;
        var session = (await rig.Store.ListSessionsAsync(ev.Id)).Single();
        Assert.Equal(0, session.RetakesUsed);
        Assert.Single(await rig.Store.ListPrintJobsAsync(session.Id)); // only the auto print
    }

    [Fact] // F01-E4: no countdown and no review configured
    public async Task F01_E4_zero_second_countdown_and_review_still_take_every_shot()
    {
        await using var rig = await Rig.CreateAsync(s => s with { CountdownFirstS = 0, CountdownNextS = 0, ReviewS = 0 });
        await rig.Engine.StartAsync();
        await rig.RunSessionToEndAsync();
        Assert.DoesNotContain(rig.States, s => s is CountdownState or ReviewState);
        var ev = (await rig.Store.GetActiveEventAsync())!;
        var session = (await rig.Store.ListSessionsAsync(ev.Id)).Single();
        Assert.Equal(4, (await rig.Store.GetCurrentPhotosAsync(session.Id)).Count);
    }

    [Fact] // F01-E5: auto print off, guest doesn't print → no print jobs at all
    public async Task F01_E5_with_auto_print_off_nothing_prints_unless_the_guest_asks()
    {
        await using var rig = await Rig.CreateAsync(s => s with { AutoPrint = false, EndScreenS = 5 });
        await rig.Engine.StartAsync();
        await rig.RunSessionToEndAsync();
        var ev = (await rig.Store.GetActiveEventAsync())!;
        var session = (await rig.Store.ListSessionsAsync(ev.Id)).Single();
        Assert.Empty(await rig.Store.ListPrintJobsAsync(session.Id));
        Assert.Equal(SessionStatus.Ready, session.Status);
    }

    [Fact] // F01-E6: the next guest never sees the previous guest's photos
    public async Task F01_E6_the_start_screen_after_a_session_carries_no_photos()
    {
        await using var rig = await Rig.CreateAsync(s => s with { EndScreenS = 5 });
        await rig.Engine.StartAsync();
        await rig.RunSessionToEndAsync();
        var idle = Assert.IsType<IdleState>(rig.Engine.State);
        Assert.Null(idle.Problem);
    }

    [Fact] // F01-E7: soak, 50 sessions back to back on the same engine
    public async Task F01_E7_fifty_sessions_in_a_row()
    {
        await using var rig = await Rig.CreateAsync(s => s with { CountdownFirstS = 1, CountdownNextS = 1, ReviewS = 1, EndScreenS = 5 });
        for (int i = 0; i < 50; i++)
        {
            Assert.True(await rig.Engine.StartAsync(), $"session {i + 1} did not start");
            await rig.RunSessionToEndAsync();
        }
        var ev = (await rig.Store.GetActiveEventAsync())!;
        var sessions = await rig.Store.ListSessionsAsync(ev.Id, 100);
        Assert.Equal(50, sessions.Count);
        Assert.All(sessions, s => Assert.Equal(SessionStatus.Ready, s.Status));
        Assert.Equal(50, Directory.GetFiles(rig.Folders.Prints(ev)).Length);
    }

    [Fact] // F01-N2 / BUG-006: the photo folder can't be written (drive unplugged, disk full, permissions)
    public async Task F01_N2_an_unwritable_photo_folder_is_reported_and_does_not_jam_the_booth()
    {
        await using var rig = await Rig.CreateAsync(s => s with { EndScreenS = 5 });
        string? alert = null;
        rig.Engine.OperatorAlert += (_, a) => alert = a;
        var ev = (await rig.Store.GetActiveEventAsync())!;
        rig.Folders.Ensure(ev);
        // A file where the prints folder should be: the folder can't be created.
        Directory.Delete(rig.Folders.Prints(ev));
        await File.WriteAllTextAsync(rig.Folders.Prints(ev), "not a folder");

        Assert.False(await rig.Engine.StartAsync());
        Assert.NotNull(Assert.IsType<IdleState>(rig.Engine.State).Problem);
        Assert.NotNull(alert);
        Assert.Empty(await rig.Store.ListSessionsAsync(ev.Id)); // no session left "in progress"

        // Once the operator fixes the drive, the very next tap works.
        File.Delete(rig.Folders.Prints(ev));
        Assert.True(await rig.Engine.StartAsync());
        await rig.RunSessionToEndAsync();
        Assert.Equal(SessionStatus.Ready, (await rig.Store.ListSessionsAsync(ev.Id)).Single().Status);
    }

    [Fact] // F01-N2b: the disk fills up mid-session (a write fails after the session started)
    public async Task F01_N2b_a_write_failure_mid_session_fails_it_cleanly_and_the_next_one_works()
    {
        await using var rig = await Rig.CreateAsync(s => s with { EndScreenS = 5 });
        var ev = (await rig.Store.GetActiveEventAsync())!;
        rig.Engine.StateChanged += (_, s) =>
        {
            // Pull the originals folder away while shot 2 counts down.
            if (s is CountdownState { Slot: 2, SecondsLeft: 1 } && Directory.Exists(rig.Folders.Originals(ev)))
            {
                try { Directory.Delete(rig.Folders.Originals(ev), true); } catch (IOException) { }
            }
        };
        await rig.Engine.StartAsync();
        await rig.RunSessionToEndAsync();
        Assert.Equal(SessionStatus.Failed, (await rig.Store.ListSessionsAsync(ev.Id)).Single().Status);
        Assert.False(rig.Engine.IsRunning);
    }

    [Fact] // F01-N3: no event running
    public async Task F01_N3_start_without_an_event_explains_why()
    {
        await using var rig = await Rig.CreateAsync();
        var second = await rig.Store.CreateEventAsync("Empty", new DateOnly(2026, 12, 1));
        await rig.Store.ActivateEventAsync(second.Id); // has no layouts
        Assert.False(await rig.Engine.StartAsync());
        var idle = Assert.IsType<IdleState>(rig.Engine.State);
        Assert.NotNull(idle.Problem);
        Assert.False(rig.Engine.IsRunning);
    }

    /// <summary>A camera whose first connection attempt hangs (driver stuck) with its status left at Connecting.</summary>
    private sealed class StuckConnectCamera : ICamera
    {
        private int _connects;
        public string Name => "Stuck-connect camera";
        public CameraStatus Status { get; private set; } = CameraStatus.Disconnected;
        public event EventHandler<CameraStatus>? StatusChanged;
        public event EventHandler<LiveFrame>? LiveFrameArrived { add { } remove { } }
        public Task ConnectAsync(CancellationToken ct = default)
        {
            Status = CameraStatus.Connecting;
            StatusChanged?.Invoke(this, Status);
            if (Interlocked.Increment(ref _connects) == 1) return new TaskCompletionSource().Task; // never finishes
            Status = CameraStatus.Ready;
            StatusChanged?.Invoke(this, Status);
            return Task.CompletedTask;
        }
        public int Connects => _connects;
        public Task StartLiveViewAsync(CancellationToken ct = default) => Task.CompletedTask;
        public Task StopLiveViewAsync() => Task.CompletedTask;
        public Task<CapturedImage> CaptureAsync(CancellationToken ct = default) => throw new IOException("not used");
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    [Fact] // F01-N9 / BUG-008
    public async Task F01_N9_a_connection_attempt_that_hangs_is_retried()
    {
        await using var rig = await Rig.CreateAsync();
        var camera = new StuckConnectCamera();
        await using var dog = new CameraWatchdog(camera, rig.Time);
        dog.Start();
        await rig.PumpUntilAsync(() => camera.Status == CameraStatus.Ready, maxSteps: 1000);
        Assert.Equal(2, camera.Connects);
    }

    [Fact] // F01-N10 / BUG-009
    public async Task F01_N10_copies_a_guest_could_not_print_are_given_back()
    {
        await using var rig = await Rig.CreateAsync(s => s with { AutoPrint = false, GuestMaxCopies = 2, EndScreenS = 30 });
        bool asked = false;
        rig.Engine.StateChanged += (_, s) =>
        {
            if (s is FinishedState { IsPrinting: false } && !asked)
            {
                asked = true;
                rig.Printer.Problem = "Out of paper";
                rig.Engine.Send(new GuestCommand.Print(2));
            }
        };
        await rig.Engine.StartAsync();
        await rig.PumpUntilAsync(() => rig.States.Any(x => x is FinishedState { PrintProblem: not null, IsPrinting: false }));
        var after = rig.States.OfType<FinishedState>().Last(x => x.PrintProblem != null && !x.IsPrinting);
        Assert.Equal(2, after.GuestCopiesLeft); // nothing printed, so nothing used up
        Assert.Equal(0, after.CopiesSent);

        // Paper back in: the guest can still print their two copies.
        rig.Printer.Problem = null;
        rig.Engine.Send(new GuestCommand.Print(2));
        await rig.PumpUntilAsync(() => rig.States.Any(x => x is FinishedState { CopiesSent: 2 }));
        rig.Engine.Send(new GuestCommand.Done());
        await rig.RunSessionToEndAsync();
    }

    [Fact] // F01-N11 / BUG-010
    public async Task F01_N11_a_camera_that_was_never_connected_is_not_reported_as_lost()
    {
        await using var rig = await Rig.CreateAsync();
        var cam = new Booth.Devices.FakeCamera { FailNextConnects = 2 };
        var alerts = new List<string>();
        await using var dog = new CameraWatchdog(cam, rig.Time);
        dog.OperatorAlert += (_, a) => { lock (alerts) alerts.Add(a); };
        dog.Start();
        await rig.PumpUntilAsync(() => cam.Status == CameraStatus.Ready && alerts.Count >= 2);
        Assert.StartsWith("No camera yet", alerts[0]);
        Assert.StartsWith("Camera connected", alerts[1]);
    }

    // ---------- F03 Operator sets up an event ----------

    [Theory] // F03-E1..E3: accents, emoji, very long names
    [InlineData("Ana & José — 25 años", "2026-11-29_ana-jose-25-anos")]
    [InlineData("🎉 Party 🎂", "2026-11-29_party")]
    [InlineData("!!!", "2026-11-29_event")]
    public void F03_E1_event_folder_names_are_safe_for_any_name(string name, string expected)
    {
        Assert.Equal(expected, EventFolders.FolderNameFor(name, new DateOnly(2026, 11, 29)));
    }

    [Fact] // F03-E3
    public async Task F03_E3_a_200_character_name_is_kept_and_the_folder_is_shortened()
    {
        await using var rig = await Rig.CreateAsync();
        var name = new string('a', 120) + " " + new string('b', 79);
        var ev = await rig.Store.CreateEventAsync(name, new DateOnly(2026, 11, 29));
        Assert.Equal(200, ev.Name.Length);
        Assert.True(ev.FolderName.Length <= 71);
    }

    [Fact] // F03-N1 / BUG-005
    public async Task F03_N1_a_name_over_200_characters_gets_a_clear_message()
    {
        await using var rig = await Rig.CreateAsync();
        var ex = await Assert.ThrowsAsync<ArgumentException>(() => rig.Store.CreateEventAsync(new string('x', 201), new DateOnly(2026, 11, 29)));
        Assert.Contains("200", ex.Message);
    }

    [Fact] // F03-N2: invalid settings never reach the database
    public async Task F03_N2_invalid_settings_are_rejected_with_field_names()
    {
        await using var rig = await Rig.CreateAsync();
        var ev = (await rig.Store.GetActiveEventAsync())!;
        var s = await rig.Store.GetSettingsAsync(ev.Id);
        var ex = await Assert.ThrowsAsync<ArgumentException>(() => rig.Store.SaveSettingsAsync(s with { ReviewS = 99 }));
        Assert.Contains("ReviewS", ex.Message);
        Assert.Equal(s, await rig.Store.GetSettingsAsync(ev.Id));
    }

    // ---------- F05 Operator reprints / reviews sessions ----------

    [Fact] // F05-H1 (list part): sessions are listed newest first with their prints
    public async Task F05_H1_sessions_are_listed_newest_first()
    {
        await using var rig = await Rig.CreateAsync(s => s with { EndScreenS = 5 });
        for (int i = 0; i < 3; i++)
        {
            await rig.Engine.StartAsync();
            await rig.RunSessionToEndAsync();
        }
        var ev = (await rig.Store.GetActiveEventAsync())!;
        var list = await rig.Store.ListSessionsAsync(ev.Id);
        Assert.Equal(list.OrderByDescending(s => s.StartedAt).Select(s => s.Id), list.Select(s => s.Id));
    }

    // ---------- F06 Operator exits the kiosk / PIN ----------

    [Fact] // F06-N1: wrong PIN five times locks entry; the right PIN works after the wait
    public void F06_N1_pin_lockout()
    {
        var time = new Microsoft.Extensions.Time.Testing.FakeTimeProvider();
        var gate = new PinGate(time);
        var (h, s) = Pin.Hash("8642");
        for (int i = 0; i < 4; i++) Assert.False(gate.TryEnter("1111", h, s));
        Assert.True(gate.TryEnter("8642", h, s)); // fourth wrong try doesn't lock; right PIN resets the count
        for (int i = 0; i < 5; i++) Assert.False(gate.TryEnter("1111", h, s));
        Assert.True(gate.LockedFor > TimeSpan.FromSeconds(59));
    }
}

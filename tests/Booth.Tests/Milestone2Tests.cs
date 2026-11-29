using Booth.Core;
using Booth.Data;
using Microsoft.Data.Sqlite;

namespace Booth.Tests;

public class CameraWatchdogTests
{
    [Fact]
    public async Task Reconnects_a_dropped_camera_with_backoff_and_tells_the_operator_once_each_way()
    {
        await using var rig = await Rig.CreateAsync();
        var alerts = new List<string>();
        await using var dog = new CameraWatchdog(rig.Camera, rig.Time);
        dog.OperatorAlert += (_, a) => { lock (alerts) alerts.Add(a); };
        dog.Start();

        rig.Camera.FailNextConnects = 3; // still unplugged for three tries
        rig.Camera.SimulateDisconnect();
        await rig.PumpUntilAsync(() => rig.Camera.Status == CameraStatus.Ready && alerts.Count >= 2);

        Assert.Equal(4, dog.ReconnectAttempts);
        Assert.StartsWith("Camera lost", alerts[0]);
        Assert.StartsWith("Camera back", alerts[1]);
        Assert.Equal(2, alerts.Count);
    }

    [Fact]
    public async Task Start_is_refused_while_the_camera_is_gone_and_the_start_screen_says_why()
    {
        await using var rig = await Rig.CreateAsync();
        rig.Camera.SimulateDisconnect();
        await rig.PumpUntilAsync(() => rig.Engine.State is IdleState { Problem: SessionEngine.CameraProblem });
        Assert.False(await rig.Engine.StartAsync());

        await rig.Camera.ConnectAsync();
        await rig.PumpUntilAsync(() => rig.Engine.State is IdleState { Problem: null });
        Assert.True(await rig.Engine.StartAsync());
        await rig.RunSessionToEndAsync();
    }

    [Fact]
    public async Task A_camera_that_drops_during_a_countdown_is_back_before_the_shot_and_the_session_finishes()
    {
        await using var rig = await Rig.CreateAsync(s => s with { CountdownNextS = 3 });
        var alerts = new List<string>();
        await using var dog = new CameraWatchdog(rig.Camera, rig.Time);
        dog.OperatorAlert += (_, a) => { lock (alerts) alerts.Add(a); };
        dog.Start();
        bool pulled = false;
        rig.Engine.StateChanged += (_, s) =>
        {
            if (s is CountdownState { Slot: 2, SecondsLeft: 3 } && !pulled) { pulled = true; rig.Camera.SimulateDisconnect(); }
        };
        await rig.Engine.StartAsync();
        await rig.RunSessionToEndAsync();

        var ev = (await rig.Store.GetActiveEventAsync())!;
        Assert.Equal(SessionStatus.Ready, (await rig.Store.ListSessionsAsync(ev.Id)).Single().Status);
        Assert.Contains(alerts, a => a.StartsWith("Camera lost", StringComparison.Ordinal));
        Assert.Contains(alerts, a => a.StartsWith("Camera back", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_camera_still_gone_at_the_shot_fails_that_session_and_the_booth_recovers_when_it_returns()
    {
        await using var rig = await Rig.CreateAsync();
        await using var dog = new CameraWatchdog(rig.Camera, rig.Time);
        dog.Start();
        bool pulled = false;
        rig.Engine.StateChanged += (_, s) =>
        {
            if (s is CountdownState { Slot: 2, SecondsLeft: 1 } && !pulled)
            {
                pulled = true;
                rig.Camera.FailNextConnects = 100; // stays unplugged
                rig.Camera.SimulateDisconnect();
            }
        };
        await rig.Engine.StartAsync();
        await rig.RunSessionToEndAsync();
        var ev = (await rig.Store.GetActiveEventAsync())!;
        Assert.Equal(SessionStatus.Failed, (await rig.Store.ListSessionsAsync(ev.Id)).Single().Status);
        Assert.IsType<IdleState>(rig.Engine.State);
        Assert.Equal(SessionEngine.CameraProblem, ((IdleState)rig.Engine.State).Problem);

        rig.Camera.FailNextConnects = 0; // plugged back in
        await rig.PumpUntilAsync(() => rig.Engine.State is IdleState { Problem: null });
        Assert.True(await rig.Engine.StartAsync());
        await rig.RunSessionToEndAsync();
    }
}

public class LockTests
{
    [Fact]
    public async Task Locked_booth_shows_the_message_and_refuses_to_start_until_unlocked()
    {
        await using var rig = await Rig.CreateAsync();
        Assert.True(rig.Engine.Lock("Back soon", "We're changing the paper."));
        var locked = Assert.IsType<LockedState>(rig.Engine.State);
        Assert.Equal("Back soon", locked.Heading);
        Assert.Null(locked.UnlockAt);
        Assert.False(await rig.Engine.StartAsync());

        await rig.Engine.RefreshIdleAsync(); // e.g. camera status change: stays locked
        Assert.IsType<LockedState>(rig.Engine.State);

        await rig.Engine.UnlockAsync();
        Assert.IsType<IdleState>(rig.Engine.State);
        Assert.True(await rig.Engine.StartAsync());
        await rig.RunSessionToEndAsync();
    }

    [Fact]
    public async Task Auto_unlock_reopens_the_booth_after_the_chosen_time()
    {
        await using var rig = await Rig.CreateAsync();
        rig.Engine.Lock("Dinner break", "Back at 8:30", TimeSpan.FromMinutes(10));
        var at = Assert.IsType<LockedState>(rig.Engine.State).UnlockAt;
        Assert.Equal(rig.Time.GetUtcNow() + TimeSpan.FromMinutes(10), at);
        rig.Time.Advance(TimeSpan.FromMinutes(9));
        await Task.Delay(50);
        Assert.IsType<LockedState>(rig.Engine.State);
        await rig.PumpUntilAsync(() => rig.Engine.State is IdleState);
    }

    [Fact]
    public async Task An_early_manual_unlock_cancels_the_auto_unlock_of_that_lock()
    {
        await using var rig = await Rig.CreateAsync();
        rig.Engine.Lock("A", "first", TimeSpan.FromMinutes(5));
        await rig.Engine.UnlockAsync();
        rig.Engine.Lock("B", "second, no timer");
        rig.Time.Advance(TimeSpan.FromMinutes(6));
        await Task.Delay(100);
        Assert.Equal("B", Assert.IsType<LockedState>(rig.Engine.State).Heading);
    }

    [Fact]
    public async Task Cannot_lock_in_the_middle_of_a_session()
    {
        await using var rig = await Rig.CreateAsync();
        await rig.Engine.StartAsync();
        Assert.False(rig.Engine.Lock("x", "y"));
        await rig.RunSessionToEndAsync();
        Assert.True(rig.Engine.Lock("x", "y"));
    }
}

public class PrinterAndRecoveryTests
{
    [Fact]
    public async Task The_layouts_paper_size_is_sent_to_the_printer()
    {
        await using var rig = await Rig.CreateAsync();
        var ev = (await rig.Store.GetActiveEventAsync())!;
        var strip = (await rig.Store.GetLayoutsAsync(ev.Id)).Single(l => l.CutMode == CutMode.Strip2x6);
        await rig.Store.SaveLayoutAsync(strip with { PaperSizeName = "PC_4x6 (2inch cut)" });
        await rig.Engine.StartAsync(strip.Id);
        await rig.RunSessionToEndAsync();
        Assert.Equal("PC_4x6 (2inch cut)", rig.Printer.LastRequest?.PaperSizeName);
    }

    [Fact]
    public async Task A_printer_that_reports_a_problem_gets_no_job_and_the_operator_is_told()
    {
        await using var rig = await Rig.CreateAsync();
        string? alert = null;
        rig.Engine.OperatorAlert += (_, a) => alert = a;
        rig.Printer.Problem = "Out of paper";
        await rig.Engine.StartAsync();
        await rig.RunSessionToEndAsync();
        Assert.Null(rig.Printer.LastRequest);
        Assert.Contains("Out of paper", alert);
        var ev = (await rig.Store.GetActiveEventAsync())!;
        var session = (await rig.Store.ListSessionsAsync(ev.Id)).Single();
        var job = Assert.Single(await rig.Store.ListPrintJobsAsync(session.Id));
        Assert.Equal(PrintStatus.Error, job.Status);
        Assert.Equal("Out of paper", job.Error);
    }

    [Fact]
    public async Task Recovery_rebuilds_a_session_that_had_every_photo_and_marks_the_rest_incomplete()
    {
        await using var rig = await Rig.CreateAsync();
        var ev = (await rig.Store.GetActiveEventAsync())!;
        var layout = (await rig.Store.GetLayoutsAsync(ev.Id)).Single(l => l.CutMode == CutMode.None);
        rig.Folders.Ensure(ev);

        // Session A: all four photos were taken, then the app closed while composing.
        var a = await rig.Store.StartSessionAsync(ev.Id, layout.Id, 4);
        for (int slot = 1; slot <= 4; slot++)
        {
            var path = rig.Folders.OriginalPath(ev, a.Id, slot, 1);
            await File.WriteAllBytesAsync(path, (await rig.Camera.CaptureAsync()).Jpeg);
            await rig.Store.AddPhotoAsync(new PhotoRecord(Guid.NewGuid().ToString(), a.Id, slot, 1, true, path, 600, 400, rig.Time.GetUtcNow()));
        }
        await rig.Store.SetSessionStatusAsync(a.Id, SessionStatus.Composing);
        var result1 = await Recovery.RunAsync(rig.Store, new Compositor(), rig.Folders);
        Assert.Equal(new Recovery.Result(1, 0), result1);
        var rebuilt = (await rig.Store.GetSessionAsync(a.Id))!;
        Assert.Equal(SessionStatus.Ready, rebuilt.Status);
        Assert.True(File.Exists(rebuilt.CompositePath));
        Assert.Equal(Recovery.RebuiltNote, rebuilt.Error);

        // Session B: only one photo, then the app closed.
        var b = await rig.Store.StartSessionAsync(ev.Id, layout.Id, 4);
        var p1 = rig.Folders.OriginalPath(ev, b.Id, 1, 1);
        await File.WriteAllBytesAsync(p1, (await rig.Camera.CaptureAsync()).Jpeg);
        await rig.Store.AddPhotoAsync(new PhotoRecord(Guid.NewGuid().ToString(), b.Id, 1, 1, true, p1, 600, 400, rig.Time.GetUtcNow()));
        var result2 = await Recovery.RunAsync(rig.Store, new Compositor(), rig.Folders);
        Assert.Equal(new Recovery.Result(0, 1), result2);
        Assert.Equal(SessionStatus.Abandoned, (await rig.Store.GetSessionAsync(b.Id))!.Status);
    }
}

public class EventAndMigrationTests
{
    [Fact]
    public async Task Deleting_an_event_removes_its_records_but_never_the_running_one()
    {
        await using var rig = await Rig.CreateAsync(s => s with { EndScreenS = 5 });
        var demo = (await rig.Store.GetActiveEventAsync())!;
        await rig.Engine.StartAsync();
        await rig.RunSessionToEndAsync();
        await Assert.ThrowsAsync<InvalidOperationException>(() => rig.Store.DeleteEventAsync(demo.Id));

        var other = await rig.Store.CreateEventAsync("Other", new DateOnly(2026, 12, 2));
        await rig.Store.ActivateEventAsync(other.Id);
        var deleted = await rig.Store.DeleteEventAsync(demo.Id);
        Assert.Equal(demo.FolderName, deleted.FolderName);
        Assert.Equal([other.Id], (await rig.Store.ListEventsAsync()).Select(e => e.Id));
        Assert.Empty(await rig.Store.ListSessionsAsync(demo.Id));
        Assert.Empty(await rig.Store.GetLayoutsAsync(demo.Id));
    }

    [Fact]
    public async Task A_milestone_1_database_upgrades_in_place_and_keeps_its_data()
    {
        var dir = Path.Combine(Path.GetTempPath(), "booth-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        var db = Path.Combine(dir, "booth.db");
        // Build a version-1 database exactly as milestone 1 left it.
        var schemaV1 = await File.ReadAllTextAsync(Path.Combine(RepoRoot(), "replica", "schema.sql"));
        await using (var c = new SqliteConnection($"Data Source={db}"))
        {
            await c.OpenAsync();
            var cmd = c.CreateCommand();
            cmd.CommandText = schemaV1 + "\nPRAGMA user_version = 1;\n" +
                "insert into app_settings (id, data_root, updated_at) values (1, 'x', '2026-11-29T00:00:00.000Z');" +
                "insert into events values ('e','Old','2026-11-29_old',1,'2026-11-29T00:00:00.000Z','2026-11-29T00:00:00.000Z');" +
                "insert into event_settings (event_id, updated_at) values ('e','2026-11-29T00:00:00.000Z');" +
                "insert into layouts (id, event_id, name, width_in, height_in, created_at, updated_at) values ('l','e','Old layout',6,4,'2026-11-29T00:00:00.000Z','2026-11-29T00:00:00.000Z');";
            await cmd.ExecuteNonQueryAsync();
        }
        SqliteConnection.ClearAllPools();

        var store = new SqliteBoothStore(db);
        await store.MigrateAsync(dir);
        var layout = Assert.Single(await store.GetLayoutsAsync("e"));
        Assert.Equal("Old layout", layout.Name);
        Assert.Null(layout.PaperSizeName);
        await store.SaveLayoutAsync(layout with { PaperSizeName = "6x4" });
        Assert.Equal("6x4", (await store.GetLayoutsAsync("e")).Single().PaperSizeName);
        SqliteConnection.ClearAllPools();
    }

    private static string RepoRoot()
    {
        var d = new DirectoryInfo(AppContext.BaseDirectory);
        while (d != null && !File.Exists(Path.Combine(d.FullName, "Booth.slnx"))) d = d.Parent;
        return d?.FullName ?? throw new DirectoryNotFoundException("Booth.slnx not found above the test folder.");
    }
}

public class LayoutDraftTests
{
    private static LayoutDraft New() => new("l", "e");

    [Fact]
    public void Adds_up_to_four_slots_numbered_in_order()
    {
        var d = New();
        for (int i = 0; i < 4; i++) Assert.NotNull(d.AddSlot());
        Assert.False(d.CanAdd);
        Assert.Null(d.AddSlot());
        Assert.Equal([1, 2, 3, 4], d.Slots.Select(s => s.Number));
        Assert.Empty(d.Validate());
    }

    [Fact]
    public void Removing_a_slot_renumbers_the_rest_without_gaps()
    {
        var d = New();
        var a = d.AddSlot()!; var b = d.AddSlot()!; var c = d.AddSlot()!;
        d.Remove(b.Id);
        Assert.Equal([1, 2], d.Slots.Select(s => s.Number));
        Assert.Equal(c.Id, d.Slots[1].Id);
        Assert.Equal(2, d.ToLayout().ShotsNeeded);
    }

    [Fact]
    public void Moving_snaps_to_the_centre_and_edges_and_never_leaves_the_page()
    {
        var d = New(); // 6x4
        var s = d.AddSlot()!;
        s.Width = 2; s.Height = 1;
        d.MoveTo(s.Id, 1.97, 0.03);  // centre x would be 2.97 → snaps to 3 (page centre); top snaps to 0
        Assert.Equal(2, s.X, 6);
        Assert.Equal(0, s.Y, 6);
        d.MoveTo(s.Id, 10, -5);
        Assert.Equal(4, s.X, 6);      // 6 - 2
        Assert.Equal(0, s.Y, 6);
        d.MoveTo(s.Id, 1.234, 1.5, snap: false);
        Assert.Equal(1.234, s.X, 6);
    }

    [Fact]
    public void Rotation_is_normalised_and_a_rotated_slot_off_the_page_is_reported()
    {
        var d = New();
        var s = d.AddSlot()!;
        d.Rotate(s.Id, 370);
        Assert.Equal(10, s.Rotation, 6);
        d.Rotate(s.Id, -190);
        Assert.Equal(170, s.Rotation, 6);
        d.Resize(s.Id, 3.9, 3.9);
        d.MoveTo(s.Id, 0, 0, snap: false);
        d.Rotate(s.Id, 45);
        Assert.Contains(d.Validate(), p => p.Contains("past the edge"));
    }

    [Fact]
    public void Flip_orientation_swaps_width_and_height_around_the_centre()
    {
        var d = New();
        var s = d.AddSlot()!;
        d.Resize(s.Id, 1.5, 1);
        d.MoveTo(s.Id, 2, 1, snap: false);
        d.FlipOrientation(s.Id);
        Assert.Equal((1.0, 1.5), (s.Width, s.Height));
        Assert.Equal(2.75, s.X + s.Width / 2, 6);
        Assert.Equal(1.5, s.Y + s.Height / 2, 6);
    }

    [Fact]
    public void Layer_order_and_shot_order_change_independently()
    {
        var d = New();
        var a = d.AddSlot()!; var b = d.AddSlot()!;
        d.SendBackward(b.Id);
        Assert.Equal([b.Id, a.Id], d.SlotsByZ.Select(s => s.Id));
        Assert.Equal([a.Id, b.Id], d.Slots.Select(s => s.Id)); // shot order unchanged
        d.SetShotNumber(b.Id, 1);
        Assert.Equal([b.Id, a.Id], d.Slots.Select(s => s.Id));
    }

    [Fact]
    public void Switching_to_the_strip_cut_rescales_slots_into_the_strip()
    {
        var d = New(); // 6x4 landscape
        var s = d.AddSlot()!;
        d.MoveTo(s.Id, 5, 3, snap: false);
        d.ApplyPreset(LayoutDraft.Presets.Single(p => p.Cut == CutMode.Strip2x6)); // 4x6 → 2x6 strip
        Assert.Equal((2.0, 6.0), d.Area);
        Assert.True(s.X + s.Width <= 2 + 1e-9 && s.Y + s.Height <= 6 + 1e-9);
        Assert.Throws<ArgumentException>(() => d.SetPage(5, 7, CutMode.Strip2x6));
    }

    [Fact]
    public void Overlay_size_check_warns_on_wrong_shape_or_low_resolution()
    {
        var d = New(); // 6x4 at 300 dpi → 1800x1200
        Assert.Null(d.CheckOverlay(1800, 1200));
        Assert.Contains("stretched", d.CheckOverlay(1800, 1800));
        Assert.Contains("soft", d.CheckOverlay(900, 600));
    }

    [Fact]
    public void Round_trips_through_the_stored_layout()
    {
        var d = New();
        d.Name = "  Wedding four-up  ";
        d.AddSlot(); d.AddSlot();
        d.PaperSizeName = "6x4";
        var layout = d.ToLayout();
        Assert.Equal("Wedding four-up", layout.Name);
        var back = LayoutDraft.From(layout);
        Assert.Equal(layout, back.ToLayout() with { Placeholders = layout.Placeholders });
        Assert.Equal(layout.Placeholders, back.ToLayout().Placeholders);
    }

    [Fact]
    public void Empty_name_no_slots_and_bad_colour_are_reported()
    {
        var d = New();
        d.Name = " ";
        d.BackgroundColor = "white";
        var problems = d.Validate();
        Assert.Equal(3, problems.Count);
    }
}

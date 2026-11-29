using Booth.Core;

namespace Booth.Tests;

public class SessionEngineTests
{
    [Fact]
    public async Task Full_session_captures_every_slot_composes_and_auto_prints_once()
    {
        await using var rig = await Rig.CreateAsync();
        Assert.True(await rig.Engine.StartAsync());
        await rig.RunSessionToEndAsync();

        var ev = (await rig.Store.GetActiveEventAsync())!;
        var session = (await rig.Store.ListSessionsAsync(ev.Id)).Single();
        Assert.Equal(SessionStatus.Ready, session.Status);
        Assert.True(File.Exists(session.CompositePath));

        var photos = await rig.Store.GetCurrentPhotosAsync(session.Id);
        Assert.Equal(new[] { 1, 2, 3, 4 }, photos.Select(p => p.Slot));

        var jobs = await rig.Store.ListPrintJobsAsync(session.Id);
        var auto = Assert.Single(jobs);
        Assert.Equal(PrintReason.Auto, auto.Reason);
        Assert.Equal(PrintStatus.Done, auto.Status);
        Assert.Single(Directory.GetFiles(Path.Combine(rig.Root, "printed")));

        // Screens in order: countdown, capture, review for each slot, then composing, finished, idle.
        var kinds = rig.States.Select(s => s.GetType().Name).Distinct().ToList();
        Assert.Equal(["CountdownState", "CapturingState", "ReviewState", "ComposingState", "FinishedState", "IdleState"], kinds);
        Assert.IsType<IdleState>(rig.Engine.State);
        Assert.False(rig.Engine.IsRunning);
    }

    [Fact]
    public async Task First_countdown_uses_its_own_length_and_later_ones_the_shorter_one()
    {
        await using var rig = await Rig.CreateAsync(s => s with { CountdownFirstS = 5, CountdownNextS = 2 });
        await rig.Engine.StartAsync();
        await rig.RunSessionToEndAsync();

        var firstSlot = rig.States.OfType<CountdownState>().Where(c => c.Slot == 1).Select(c => c.SecondsLeft).Distinct();
        var secondSlot = rig.States.OfType<CountdownState>().Where(c => c.Slot == 2).Select(c => c.SecondsLeft).Distinct();
        Assert.Equal([5, 4, 3, 2, 1], firstSlot);
        Assert.Equal([2, 1], secondSlot);
    }

    [Fact]
    public async Task Retake_replaces_the_shot_keeps_the_old_file_and_respects_the_limit()
    {
        await using var rig = await Rig.CreateAsync(s => s with { RetakesPerSession = 1, ReviewS = 3 });
        int retakesSent = 0;
        rig.Engine.StateChanged += (_, s) =>
        {
            // Ask for a retake on every review of slot 2; only the first may be honoured.
            if (s is ReviewState { Slot: 2 } r && retakesSent < 3 && r.SecondsLeft == 3)
            {
                retakesSent++;
                rig.Engine.Send(new GuestCommand.Retake());
            }
        };
        await rig.Engine.StartAsync();
        await rig.RunSessionToEndAsync();

        var ev = (await rig.Store.GetActiveEventAsync())!;
        var session = (await rig.Store.ListSessionsAsync(ev.Id)).Single();
        Assert.Equal(1, session.RetakesUsed);
        var current = await rig.Store.GetCurrentPhotosAsync(session.Id);
        Assert.Equal(2, current.Single(p => p.Slot == 2).Take);
        Assert.Equal(5, Directory.GetFiles(rig.Folders.Originals(ev)).Length); // 4 slots + the replaced take
        Assert.Contains(rig.States, s => s is CountdownState { Slot: 2, IsRetake: true });
        Assert.Contains(rig.States, s => s is ReviewState { Slot: 2, CanRetake: false });
    }

    [Fact]
    public async Task Camera_that_fails_twice_ends_the_session_as_failed_and_returns_to_idle()
    {
        await using var rig = await Rig.CreateAsync();
        string? alert = null;
        rig.Engine.OperatorAlert += (_, a) => alert = a;
        rig.Camera.FailNextCaptures = 2; // the first shot and its one retry
        await rig.Engine.StartAsync();
        await rig.RunSessionToEndAsync();

        var ev = (await rig.Store.GetActiveEventAsync())!;
        var session = (await rig.Store.ListSessionsAsync(ev.Id)).Single();
        Assert.Equal(SessionStatus.Failed, session.Status);
        Assert.Contains(rig.States, s => s is FailedState);
        Assert.NotNull(alert);
        Assert.IsType<IdleState>(rig.Engine.State);
    }

    [Fact]
    public async Task One_dropped_capture_is_retried_and_the_session_still_succeeds()
    {
        await using var rig = await Rig.CreateAsync();
        rig.Camera.FailNextCaptures = 1;
        await rig.Engine.StartAsync();
        await rig.RunSessionToEndAsync();
        var ev = (await rig.Store.GetActiveEventAsync())!;
        Assert.Equal(SessionStatus.Ready, (await rig.Store.ListSessionsAsync(ev.Id)).Single().Status);
    }

    [Fact]
    public async Task A_second_tap_on_start_does_not_start_a_second_session()
    {
        await using var rig = await Rig.CreateAsync();
        var first = rig.Engine.StartAsync();
        var second = rig.Engine.StartAsync();
        var results = await Task.WhenAll(first, second);
        Assert.Equal(1, results.Count(r => r));
        await rig.RunSessionToEndAsync();
        var ev = (await rig.Store.GetActiveEventAsync())!;
        Assert.Single(await rig.Store.ListSessionsAsync(ev.Id));
    }

    [Fact]
    public async Task Guest_can_print_extra_copies_up_to_the_limit_then_finish_early()
    {
        await using var rig = await Rig.CreateAsync(s => s with { GuestMaxCopies = 2, AutoPrintCopies = 1, EndScreenS = 30 });
        bool asked = false, done = false;
        rig.Engine.StateChanged += (_, s) =>
        {
            if (s is FinishedState { IsPrinting: false } f)
            {
                if (!asked) { asked = true; rig.Engine.Send(new GuestCommand.Print(5)); }
                else if (f.GuestCopiesLeft == 0 && !done) { done = true; rig.Engine.Send(new GuestCommand.Done()); }
            }
        };
        await rig.Engine.StartAsync();
        await rig.RunSessionToEndAsync();

        var ev = (await rig.Store.GetActiveEventAsync())!;
        var session = (await rig.Store.ListSessionsAsync(ev.Id)).Single();
        var jobs = await rig.Store.ListPrintJobsAsync(session.Id);
        Assert.Equal(2, jobs.Count);
        Assert.Equal(2, jobs.Single(j => j.Reason == PrintReason.Guest).Copies); // asked for 5, capped at 2
        Assert.True(done);
    }

    [Fact]
    public async Task Printer_error_is_shown_to_the_guest_gently_and_raised_to_the_operator()
    {
        await using var rig = await Rig.CreateAsync();
        string? alert = null;
        rig.Engine.OperatorAlert += (_, a) => alert = a;
        rig.Printer.FailNextWith = "Out of ribbon";
        await rig.Engine.StartAsync();
        await rig.RunSessionToEndAsync();

        Assert.Contains("Out of ribbon", alert);
        Assert.Contains(rig.States, s => s is FinishedState { PrintProblem: not null });
        var ev = (await rig.Store.GetActiveEventAsync())!;
        var session = (await rig.Store.ListSessionsAsync(ev.Id)).Single();
        Assert.Equal(SessionStatus.Ready, session.Status); // the photos are safe even if printing failed
        Assert.Equal(PrintStatus.Error, (await rig.Store.ListPrintJobsAsync(session.Id)).Single().Status);
    }

    [Fact]
    public async Task Operator_cancel_marks_the_session_abandoned()
    {
        await using var rig = await Rig.CreateAsync(s => s with { CountdownFirstS = 10 });
        await rig.Engine.StartAsync();
        await rig.PumpUntilAsync(() => rig.Engine.State is CountdownState);
        rig.Engine.Cancel();
        await rig.RunSessionToEndAsync();
        var ev = (await rig.Store.GetActiveEventAsync())!;
        Assert.Equal(SessionStatus.Abandoned, (await rig.Store.ListSessionsAsync(ev.Id)).Single().Status);
    }

    [Fact]
    public async Task Strip_layout_uses_three_shots()
    {
        await using var rig = await Rig.CreateAsync();
        var ev = (await rig.Store.GetActiveEventAsync())!;
        var strip = (await rig.Store.GetLayoutsAsync(ev.Id)).Single(l => l.CutMode == CutMode.Strip2x6);
        await rig.Engine.StartAsync(strip.Id);
        await rig.RunSessionToEndAsync();
        var session = (await rig.Store.ListSessionsAsync(ev.Id)).Single();
        Assert.Equal(3, session.ShotsNeeded);
        Assert.Equal(3, (await rig.Store.GetCurrentPhotosAsync(session.Id)).Count);
    }
}

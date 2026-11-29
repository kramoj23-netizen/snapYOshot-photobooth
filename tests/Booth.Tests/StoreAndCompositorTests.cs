using Booth.Core;
using Microsoft.Extensions.Time.Testing;
using SkiaSharp;

namespace Booth.Tests;

public class StoreTests
{
    [Fact]
    public async Task Seed_creates_one_active_event_with_two_layouts()
    {
        await using var rig = await Rig.CreateAsync();
        var events = await rig.Store.ListEventsAsync();
        var ev = Assert.Single(events);
        Assert.True(ev.IsActive);
        var layouts = await rig.Store.GetLayoutsAsync(ev.Id);
        Assert.Equal([4, 3], layouts.Select(l => l.ShotsNeeded));
        Assert.False(await rig.Store.SeedDemoIfEmptyAsync()); // second run does nothing
    }

    [Fact]
    public async Task Migrating_twice_is_harmless()
    {
        await using var rig = await Rig.CreateAsync();
        await rig.Store.MigrateAsync(rig.Folders.DataRoot);
        Assert.Single(await rig.Store.ListEventsAsync());
    }

    [Fact]
    public async Task Only_one_session_can_be_live()
    {
        await using var rig = await Rig.CreateAsync();
        var ev = (await rig.Store.GetActiveEventAsync())!;
        var layout = (await rig.Store.GetLayoutsAsync(ev.Id))[0];
        await rig.Store.StartSessionAsync(ev.Id, layout.Id, 4);
        await Assert.ThrowsAsync<SessionAlreadyLiveException>(() => rig.Store.StartSessionAsync(ev.Id, layout.Id, 4));
    }

    [Fact]
    public async Task Auto_print_is_recorded_once_per_session()
    {
        await using var rig = await Rig.CreateAsync();
        var ev = (await rig.Store.GetActiveEventAsync())!;
        var layout = (await rig.Store.GetLayoutsAsync(ev.Id))[0];
        var s = await rig.Store.StartSessionAsync(ev.Id, layout.Id, 4);
        PrintJobRecord Job() => new(Guid.NewGuid().ToString(), s.Id, PrintReason.Auto, 1, "p", PrintStatus.Queued, null, null, DateTimeOffset.UtcNow);
        Assert.NotNull(await rig.Store.TryAddPrintJobAsync(Job()));
        Assert.Null(await rig.Store.TryAddPrintJobAsync(Job()));
        Assert.NotNull(await rig.Store.TryAddPrintJobAsync(Job() with { Reason = PrintReason.Guest }));
    }

    [Fact]
    public async Task Recovery_marks_interrupted_sessions_abandoned()
    {
        await using var rig = await Rig.CreateAsync();
        var ev = (await rig.Store.GetActiveEventAsync())!;
        var layout = (await rig.Store.GetLayoutsAsync(ev.Id))[0];
        var s = await rig.Store.StartSessionAsync(ev.Id, layout.Id, 4);
        Assert.Equal(1, await rig.Store.RecoverAsync());
        Assert.Equal(SessionStatus.Abandoned, (await rig.Store.GetSessionAsync(s.Id))!.Status);
        await rig.Store.StartSessionAsync(ev.Id, layout.Id, 4); // the booth is usable again
    }

    [Fact]
    public async Task Activating_an_event_deactivates_the_previous_one()
    {
        await using var rig = await Rig.CreateAsync();
        var second = await rig.Store.CreateEventAsync("Smith wedding: 11/29 — Ana & José", new DateOnly(2026, 11, 29));
        Assert.Equal("2026-11-29_smith-wedding-11-29-ana-jose", second.FolderName);
        await rig.Store.ActivateEventAsync(second.Id);
        Assert.Equal(second.Id, (await rig.Store.GetActiveEventAsync())!.Id);
        Assert.Single(await rig.Store.ListEventsAsync(), e => e.IsActive);
    }

    [Fact]
    public async Task Same_event_name_on_the_same_day_gets_a_distinct_folder()
    {
        await using var rig = await Rig.CreateAsync();
        var a = await rig.Store.CreateEventAsync("Party", new DateOnly(2026, 12, 1));
        var b = await rig.Store.CreateEventAsync("Party", new DateOnly(2026, 12, 1));
        Assert.NotEqual(a.FolderName, b.FolderName);
    }

    [Fact]
    public void Settings_validation_matches_the_database_limits()
    {
        var bad = new EventSettings("e", CountdownFirstS: 31, ReviewS: 40, GuestMaxCopies: -1);
        var errors = bad.Validate();
        Assert.Equal(new HashSet<string> { "CountdownFirstS", "ReviewS", "GuestMaxCopies" }, errors.Keys.ToHashSet());
        Assert.Empty(new EventSettings("e").Validate());
    }
}

public class CompositorTests
{
    private static string WriteJpeg(string dir, int w, int h, SKColor color)
    {
        Directory.CreateDirectory(dir);
        var path = Path.Combine(dir, $"{Guid.NewGuid():N}.jpg");
        using var surface = SKSurface.Create(new SKImageInfo(w, h));
        surface.Canvas.Clear(color);
        using var img = surface.Snapshot();
        using var data = img.Encode(SKEncodedImageFormat.Jpeg, 95);
        File.WriteAllBytes(path, data.ToArray());
        return path;
    }

    private static readonly string Tmp = Path.Combine(Path.GetTempPath(), "booth-tests", "compositor");

    [Fact]
    public void Four_up_6x4_at_300_dpi_is_1800_by_1200_and_puts_photos_in_their_slots()
    {
        var layout = new Layout("l", "e", "four", 6, 4, 300, CutMode.None, "#FFFFFF", null,
        [
            new Placeholder("a", 1, 0.5, 0.5, 2, 1.333),
            new Placeholder("b", 2, 3.5, 0.5, 2, 1.333),
        ]);
        var photos = new Dictionary<int, string>
        {
            [1] = WriteJpeg(Tmp, 600, 400, SKColors.Red),
            [2] = WriteJpeg(Tmp, 600, 400, SKColors.Blue),
        };
        var result = new Compositor().Compose(layout, photos, mirror: false);
        Assert.Equal((1800, 1200), (result.WidthPx, result.HeightPx));

        using var bmp = SKBitmap.Decode(result.Jpeg);
        Assert.True(bmp.GetPixel(450, 350).Red > 200);   // inside slot 1
        Assert.True(bmp.GetPixel(1350, 350).Blue > 200); // inside slot 2
        var white = bmp.GetPixel(900, 1100);             // outside both
        Assert.True(white.Red > 240 && white.Green > 240 && white.Blue > 240);
    }

    [Fact]
    public void Strip_mode_prints_the_same_strip_twice_side_by_side()
    {
        var layout = new Layout("l", "e", "strip", 4, 6, 300, CutMode.Strip2x6, "#202020", null,
            [new Placeholder("a", 1, 0.2, 0.2, 1.6, 1.067), new Placeholder("b", 2, 0.2, 1.5, 1.6, 1.067)]);
        var photos = new Dictionary<int, string>
        {
            [1] = WriteJpeg(Tmp, 600, 400, SKColors.Orange),
            [2] = WriteJpeg(Tmp, 600, 400, SKColors.Green),
        };
        var result = new Compositor().Compose(layout, photos, mirror: false);
        Assert.Equal((1200, 1800), (result.WidthPx, result.HeightPx));
        using var bmp = SKBitmap.Decode(result.Jpeg);
        foreach (var (x, y) in new[] { (300, 300), (300, 650), (100, 1700) })
        {
            var left = bmp.GetPixel(x, y);
            var right = bmp.GetPixel(x + 600, y);
            Assert.InRange(Math.Abs(left.Red - right.Red) + Math.Abs(left.Green - right.Green) + Math.Abs(left.Blue - right.Blue), 0, 12);
        }
    }

    [Fact]
    public void Cover_crop_takes_the_centre_without_distorting()
    {
        var wide = Compositor.CoverCrop(3000, 2000, 100, 100); // 3:2 into a square
        Assert.Equal(new SKRect(500, 0, 2500, 2000), wide);
        var tall = Compositor.CoverCrop(2000, 3000, 300, 200); // portrait into 3:2
        Assert.Equal(2000, tall.Width, 1);
        Assert.Equal(2000 / 1.5f, tall.Height, 1);
    }

    [Fact]
    public void Mirror_flips_photos_left_to_right()
    {
        var dir = Path.Combine(Tmp, "mirror");
        Directory.CreateDirectory(dir);
        var path = Path.Combine(dir, "half.jpg");
        using (var surface = SKSurface.Create(new SKImageInfo(600, 400)))
        {
            surface.Canvas.Clear(SKColors.Black);
            using var p = new SKPaint { Color = SKColors.White };
            surface.Canvas.DrawRect(0, 0, 300, 400, p); // white on the left half
            using var img = surface.Snapshot();
            using var data = img.Encode(SKEncodedImageFormat.Jpeg, 95);
            File.WriteAllBytes(path, data.ToArray());
        }
        var layout = new Layout("l", "e", "one", 6, 4, 100, CutMode.None, "#808080", null, [new Placeholder("a", 1, 0, 0, 6, 4)]);
        using var normal = SKBitmap.Decode(new Compositor().Compose(layout, new Dictionary<int, string> { [1] = path }, false).Jpeg);
        using var mirrored = SKBitmap.Decode(new Compositor().Compose(layout, new Dictionary<int, string> { [1] = path }, true).Jpeg);
        Assert.True(normal.GetPixel(100, 200).Red > 200);
        Assert.True(mirrored.GetPixel(100, 200).Red < 50);
    }
}

public class PinTests
{
    [Fact]
    public void Pin_round_trips_and_rejects_wrong_or_badly_formed_pins()
    {
        var (hash, salt) = Pin.Hash("2468");
        Assert.True(Pin.Verify("2468", hash, salt));
        Assert.False(Pin.Verify("2469", hash, salt));
        Assert.False(Pin.Verify("abcd", hash, salt));
        Assert.Throws<ArgumentException>(() => Pin.Hash("12"));
    }

    [Fact]
    public void Five_wrong_pins_lock_entry_for_a_minute()
    {
        var time = new FakeTimeProvider();
        var gate = new PinGate(time);
        var (hash, salt) = Pin.Hash("1357");
        for (int i = 0; i < 5; i++) Assert.False(gate.TryEnter("0000", hash, salt));
        Assert.False(gate.TryEnter("1357", hash, salt)); // right PIN, but locked
        time.Advance(TimeSpan.FromSeconds(61));
        Assert.True(gate.TryEnter("1357", hash, salt));
    }
}

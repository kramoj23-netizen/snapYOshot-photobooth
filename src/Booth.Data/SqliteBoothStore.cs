using System.Globalization;
using System.Reflection;
using Booth.Core;
using Microsoft.Data.Sqlite;
using EventInfo = Booth.Core.EventInfo;

namespace Booth.Data;

public sealed record AppSettings(string? PinHash, string? PinSalt, string CameraKind, string? CameraId, string? PrinterName, string DataRoot);

/// <summary>SQLite implementation of <see cref="IBoothStore"/>. One file, WAL mode, foreign keys on for every connection.</summary>
public sealed class SqliteBoothStore : IBoothStore
{
    private const int SqliteConstraint = 19;
    private readonly string _connectionString;
    private readonly TimeProvider _time;

    public SqliteBoothStore(string databasePath, TimeProvider? time = null)
    {
        _connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = databasePath,
            Mode = SqliteOpenMode.ReadWriteCreate,
            Pooling = true,
            ForeignKeys = true,
        }.ToString();
        _time = time ?? TimeProvider.System;
    }

    // ---------- setup ----------

    /// <summary>Applies embedded migrations in order (tracked with PRAGMA user_version) and makes sure app_settings exists.</summary>
    public async Task MigrateAsync(string dataRoot, CancellationToken ct = default)
    {
        await using var c = await OpenAsync(ct);
        await ExecAsync(c, "PRAGMA journal_mode = WAL;", ct);
        var version = Convert.ToInt32(await ScalarAsync(c, "PRAGMA user_version;", ct), CultureInfo.InvariantCulture);
        var asm = typeof(SqliteBoothStore).Assembly;
        var scripts = asm.GetManifestResourceNames().Where(n => n.EndsWith(".sql", StringComparison.Ordinal)).Order(StringComparer.Ordinal).ToList();
        for (int i = version; i < scripts.Count; i++)
        {
            using var stream = asm.GetManifestResourceStream(scripts[i])!;
            using var reader = new StreamReader(stream);
            var sql = await reader.ReadToEndAsync(ct);
            await using var tx = (SqliteTransaction)await c.BeginTransactionAsync(ct);
            await ExecAsync(c, sql, ct, tx);
            await ExecAsync(c, $"PRAGMA user_version = {i + 1};", ct, tx);
            await tx.CommitAsync(ct);
        }
        await ExecAsync(c, "insert or ignore into app_settings (id, data_root, updated_at) values (1, $root, $now);", ct, null,
            ("$root", dataRoot), ("$now", Now()));
    }

    /// <summary>First run: a demo event with a four-up 6x4 layout and a 2x6 strip layout, so the booth works out of the box.</summary>
    public async Task<bool> SeedDemoIfEmptyAsync(CancellationToken ct = default)
    {
        if ((await ListEventsAsync(ct)).Count > 0) return false;
        var ev = await CreateEventAsync("Demo event", DateOnly.FromDateTime(_time.GetLocalNow().DateTime), ct);
        await ActivateEventAsync(ev.Id, ct);

        // Four-up on 6x4 landscape: 3:2 slots in a 2x2 grid, a band at the bottom for an overlay.
        const double m = 0.2, g = 0.15, band = 0.5;
        double h = (4 - 2 * m - g - band) / 2, w = h * 1.5, x0 = (6 - (2 * w + g)) / 2;
        var four = new List<Placeholder>();
        for (int i = 0; i < 4; i++)
            four.Add(new Placeholder(Guid.NewGuid().ToString(), i + 1, x0 + (i % 2) * (w + g), m + (i / 2) * (h + g), w, h));
        await SaveLayoutAsync(new Layout(Guid.NewGuid().ToString(), ev.Id, "Four-up 6x4", 6, 4, 300, CutMode.None, "#FFFFFF", null, four, 0), ct);

        // Classic strip: three 3:2 photos down a 2x6 strip, two strips per 4x6 sheet.
        const double sm = 0.15, sg = 0.12;
        double sw = 2 - 2 * sm, sh = sw / 1.5;
        var strip = new List<Placeholder>();
        for (int i = 0; i < 3; i++)
            strip.Add(new Placeholder(Guid.NewGuid().ToString(), i + 1, sm, sm + i * (sh + sg), sw, sh));
        await SaveLayoutAsync(new Layout(Guid.NewGuid().ToString(), ev.Id, "Classic strip 2x6", 4, 6, 300, CutMode.Strip2x6, "#FFFFFF", null, strip, 1), ct);
        return true;
    }

    // ---------- app settings ----------

    public async Task<AppSettings> GetAppSettingsAsync(CancellationToken ct = default)
    {
        await using var c = await OpenAsync(ct);
        await using var r = await ReaderAsync(c, "select pin_hash, pin_salt, camera_kind, camera_id, printer_name, data_root from app_settings where id = 1;", ct);
        if (!await r.ReadAsync(ct)) throw new InvalidOperationException("Run MigrateAsync first.");
        return new AppSettings(Str(r, 0), Str(r, 1), r.GetString(2), Str(r, 3), Str(r, 4), r.GetString(5));
    }

    public async Task SetPinAsync(string pin, CancellationToken ct = default)
    {
        var (hash, salt) = Pin.Hash(pin);
        await using var c = await OpenAsync(ct);
        await ExecAsync(c, "update app_settings set pin_hash = $h, pin_salt = $s, updated_at = $now where id = 1;", ct, null,
            ("$h", hash), ("$s", salt), ("$now", Now()));
    }

    public async Task SetDevicesAsync(string cameraKind, string? cameraId, string? printerName, CancellationToken ct = default)
    {
        await using var c = await OpenAsync(ct);
        await ExecAsync(c, "update app_settings set camera_kind = $k, camera_id = $id, printer_name = $p, updated_at = $now where id = 1;", ct, null,
            ("$k", cameraKind), ("$id", cameraId), ("$p", printerName), ("$now", Now()));
    }

    // ---------- events ----------

    public const int MaxEventNameLength = 200;

    private static string CheckEventName(string name)
    {
        if (string.IsNullOrWhiteSpace(name)) throw new ArgumentException("An event needs a name.", nameof(name));
        name = name.Trim();
        if (name.Length > MaxEventNameLength)
            throw new ArgumentException($"An event name can be at most {MaxEventNameLength} characters.", nameof(name));
        return name;
    }

    public async Task<EventInfo> CreateEventAsync(string name, DateOnly localDate, CancellationToken ct = default)
    {
        name = CheckEventName(name);
        await using var c = await OpenAsync(ct);
        var baseFolder = EventFolders.FolderNameFor(name, localDate);
        var folder = baseFolder;
        for (int n = 2; await ScalarAsync(c, "select 1 from events where folder_name = $f;", ct, null, ("$f", folder)) != null; n++)
            folder = $"{baseFolder}-{n}";

        var id = Guid.NewGuid().ToString();
        var now = Now();
        await using var tx = (SqliteTransaction)await c.BeginTransactionAsync(ct);
        await ExecAsync(c, "insert into events (id, name, folder_name, is_active, created_at, updated_at) values ($id, $n, $f, 0, $now, $now);", ct, tx,
            ("$id", id), ("$n", name.Trim()), ("$f", folder), ("$now", now));
        await ExecAsync(c, "insert into event_settings (event_id, updated_at) values ($id, $now);", ct, tx, ("$id", id), ("$now", now));
        await tx.CommitAsync(ct);
        return new EventInfo(id, name.Trim(), folder, false, ParseTime(now));
    }

    public async Task ActivateEventAsync(string eventId, CancellationToken ct = default)
    {
        await using var c = await OpenAsync(ct);
        await using var tx = (SqliteTransaction)await c.BeginTransactionAsync(ct);
        await ExecAsync(c, "update events set is_active = 0, updated_at = $now where is_active = 1;", ct, tx, ("$now", Now()));
        var n = await ExecAsync(c, "update events set is_active = 1, updated_at = $now where id = $id;", ct, tx, ("$id", eventId), ("$now", Now()));
        if (n != 1) throw new KeyNotFoundException("No such event.");
        await tx.CommitAsync(ct);
    }

    public async Task RenameEventAsync(string eventId, string name, CancellationToken ct = default)
    {
        name = CheckEventName(name);
        await using var c = await OpenAsync(ct);
        await ExecAsync(c, "update events set name = $n, updated_at = $now where id = $id;", ct, null, ("$id", eventId), ("$n", name.Trim()), ("$now", Now()));
    }

    public async Task<EventInfo?> GetActiveEventAsync(CancellationToken ct = default)
    {
        await using var c = await OpenAsync(ct);
        await using var r = await ReaderAsync(c, "select id, name, folder_name, is_active, created_at from events where is_active = 1;", ct);
        return await r.ReadAsync(ct) ? ReadEvent(r) : null;
    }

    public async Task<IReadOnlyList<EventInfo>> ListEventsAsync(CancellationToken ct = default)
    {
        await using var c = await OpenAsync(ct);
        await using var r = await ReaderAsync(c, "select id, name, folder_name, is_active, created_at from events order by created_at desc;", ct);
        var list = new List<EventInfo>();
        while (await r.ReadAsync(ct)) list.Add(ReadEvent(r));
        return list;
    }

    public async Task<EventSettings> GetSettingsAsync(string eventId, CancellationToken ct = default)
    {
        await using var c = await OpenAsync(ct);
        await using var r = await ReaderAsync(c, """
            select countdown_first_s, countdown_next_s, review_s, retakes_per_session, mirror_live_view, mirror_saved_photo,
                   auto_print, auto_print_copies, guest_max_copies, idle_timeout_s, end_screen_s, theme_json
            from event_settings where event_id = $id;
            """, ct, ("$id", eventId));
        if (!await r.ReadAsync(ct)) throw new KeyNotFoundException("No settings for that event.");
        return new EventSettings(eventId, r.GetInt32(0), r.GetInt32(1), r.GetInt32(2), r.GetInt32(3), r.GetInt32(4) == 1, r.GetInt32(5) == 1,
            r.GetInt32(6) == 1, r.GetInt32(7), r.GetInt32(8), r.GetInt32(9), r.GetInt32(10), r.GetString(11));
    }

    public async Task SaveSettingsAsync(EventSettings s, CancellationToken ct = default)
    {
        var errors = s.Validate();
        if (errors.Count > 0) throw new ArgumentException(string.Join("; ", errors.Select(e => $"{e.Key}: {e.Value}")));
        await using var c = await OpenAsync(ct);
        await ExecAsync(c, """
            update event_settings set countdown_first_s = $a, countdown_next_s = $b, review_s = $c, retakes_per_session = $d,
              mirror_live_view = $e, mirror_saved_photo = $f, auto_print = $g, auto_print_copies = $h, guest_max_copies = $i,
              idle_timeout_s = $j, end_screen_s = $k, theme_json = $l, updated_at = $now
            where event_id = $id;
            """, ct, null, ("$id", s.EventId), ("$a", s.CountdownFirstS), ("$b", s.CountdownNextS), ("$c", s.ReviewS),
            ("$d", s.RetakesPerSession), ("$e", s.MirrorLiveView ? 1 : 0), ("$f", s.MirrorSavedPhoto ? 1 : 0), ("$g", s.AutoPrint ? 1 : 0),
            ("$h", s.AutoPrintCopies), ("$i", s.GuestMaxCopies), ("$j", s.IdleTimeoutS), ("$k", s.EndScreenS), ("$l", s.ThemeJson), ("$now", Now()));
    }

    // ---------- layouts ----------

    public async Task<IReadOnlyList<Layout>> GetLayoutsAsync(string eventId, CancellationToken ct = default)
    {
        await using var c = await OpenAsync(ct);
        var phs = new Dictionary<string, List<Placeholder>>();
        await using (var r = await ReaderAsync(c, """
            select p.layout_id, p.id, p.slot, p.x_in, p.y_in, p.width_in, p.height_in, p.rotation_deg, p.z_index
            from placeholders p join layouts l on l.id = p.layout_id where l.event_id = $id order by p.slot;
            """, ct, ("$id", eventId)))
        {
            while (await r.ReadAsync(ct))
            {
                var key = r.GetString(0);
                if (!phs.TryGetValue(key, out var list)) phs[key] = list = [];
                list.Add(new Placeholder(r.GetString(1), r.GetInt32(2), r.GetDouble(3), r.GetDouble(4), r.GetDouble(5), r.GetDouble(6), r.GetDouble(7), r.GetInt32(8)));
            }
        }
        var layouts = new List<Layout>();
        await using (var r = await ReaderAsync(c, """
            select id, name, width_in, height_in, dpi, cut_mode, background_color, overlay_path, sort_order, is_enabled, paper_size_name
            from layouts where event_id = $id order by sort_order, created_at;
            """, ct, ("$id", eventId)))
        {
            while (await r.ReadAsync(ct))
            {
                var id = r.GetString(0);
                layouts.Add(new Layout(id, eventId, r.GetString(1), r.GetDouble(2), r.GetDouble(3), r.GetInt32(4), ParseCut(r.GetString(5)),
                    r.GetString(6), Str(r, 7), phs.TryGetValue(id, out var p) ? p : [], r.GetInt32(8), r.GetInt32(9) == 1, Str(r, 10)));
            }
        }
        return layouts;
    }

    /// <summary>Inserts or updates a layout and replaces all its placeholders, in one transaction.</summary>
    public async Task SaveLayoutAsync(Layout l, CancellationToken ct = default)
    {
        await using var c = await OpenAsync(ct);
        await using var tx = (SqliteTransaction)await c.BeginTransactionAsync(ct);
        var now = Now();
        await ExecAsync(c, """
            insert into layouts (id, event_id, name, width_in, height_in, dpi, cut_mode, background_color, overlay_path, sort_order, is_enabled, paper_size_name, created_at, updated_at)
            values ($id, $ev, $name, $w, $h, $dpi, $cut, $bg, $ov, $sort, $en, $paper, $now, $now)
            on conflict(id) do update set name = excluded.name, width_in = excluded.width_in, height_in = excluded.height_in,
              dpi = excluded.dpi, cut_mode = excluded.cut_mode, background_color = excluded.background_color,
              overlay_path = excluded.overlay_path, sort_order = excluded.sort_order, is_enabled = excluded.is_enabled,
              paper_size_name = excluded.paper_size_name, updated_at = excluded.updated_at;
            """, ct, tx, ("$id", l.Id), ("$ev", l.EventId), ("$name", l.Name), ("$w", l.WidthIn), ("$h", l.HeightIn), ("$dpi", l.Dpi),
            ("$cut", CutText(l.CutMode)), ("$bg", l.BackgroundColor), ("$ov", l.OverlayPath), ("$sort", l.SortOrder), ("$en", l.IsEnabled ? 1 : 0),
            ("$paper", l.PaperSizeName), ("$now", now));
        await ExecAsync(c, "delete from placeholders where layout_id = $id;", ct, tx, ("$id", l.Id));
        foreach (var p in l.Placeholders)
            await ExecAsync(c, """
                insert into placeholders (id, layout_id, slot, x_in, y_in, width_in, height_in, rotation_deg, z_index)
                values ($id, $l, $slot, $x, $y, $w, $h, $r, $z);
                """, ct, tx, ("$id", p.Id), ("$l", l.Id), ("$slot", p.Slot), ("$x", p.XIn), ("$y", p.YIn), ("$w", p.WidthIn),
                ("$h", p.HeightIn), ("$r", p.RotationDeg), ("$z", p.ZIndex));
        await tx.CommitAsync(ct);
    }

    // ---------- sessions & photos ----------

    public async Task<SessionRecord> StartSessionAsync(string eventId, string layoutId, int shotsNeeded, CancellationToken ct = default)
    {
        await using var c = await OpenAsync(ct);
        var id = Guid.NewGuid().ToString();
        var now = Now();
        try
        {
            await ExecAsync(c, """
                insert into sessions (id, event_id, layout_id, status, shots_needed, started_at)
                values ($id, $ev, $l, 'capturing', $n, $now);
                """, ct, null, ("$id", id), ("$ev", eventId), ("$l", layoutId), ("$n", shotsNeeded), ("$now", now));
        }
        catch (SqliteException ex) when (ex.SqliteErrorCode == SqliteConstraint && ex.Message.Contains("sessions_one_live", StringComparison.Ordinal))
        {
            throw new SessionAlreadyLiveException("A session is already in progress.");
        }
        return new SessionRecord(id, eventId, layoutId, SessionStatus.Capturing, shotsNeeded, 0, null, ParseTime(now), null, null);
    }

    public async Task AddPhotoAsync(PhotoRecord p, CancellationToken ct = default)
    {
        await using var c = await OpenAsync(ct);
        await using var tx = (SqliteTransaction)await c.BeginTransactionAsync(ct);
        await ExecAsync(c, "update photos set is_current = 0 where session_id = $s and slot = $slot and is_current = 1;", ct, tx,
            ("$s", p.SessionId), ("$slot", p.Slot));
        await ExecAsync(c, """
            insert into photos (id, session_id, slot, take, is_current, original_path, width_px, height_px, captured_at)
            values ($id, $s, $slot, $take, 1, $path, $w, $h, $at);
            """, ct, tx, ("$id", p.Id), ("$s", p.SessionId), ("$slot", p.Slot), ("$take", p.Take), ("$path", p.OriginalPath),
            ("$w", p.WidthPx), ("$h", p.HeightPx), ("$at", Iso(p.CapturedAt)));
        await tx.CommitAsync(ct);
    }

    public async Task<IReadOnlyList<PhotoRecord>> GetCurrentPhotosAsync(string sessionId, CancellationToken ct = default)
    {
        await using var c = await OpenAsync(ct);
        await using var r = await ReaderAsync(c, """
            select id, session_id, slot, take, is_current, original_path, width_px, height_px, captured_at
            from photos where session_id = $s and is_current = 1 order by slot;
            """, ct, ("$s", sessionId));
        var list = new List<PhotoRecord>();
        while (await r.ReadAsync(ct))
            list.Add(new PhotoRecord(r.GetString(0), r.GetString(1), r.GetInt32(2), r.GetInt32(3), r.GetInt32(4) == 1, r.GetString(5),
                r.GetInt32(6), r.GetInt32(7), ParseTime(r.GetString(8))));
        return list;
    }

    public async Task IncrementRetakesAsync(string sessionId, CancellationToken ct = default)
    {
        await using var c = await OpenAsync(ct);
        await ExecAsync(c, "update sessions set retakes_used = retakes_used + 1 where id = $s;", ct, null, ("$s", sessionId));
    }

    public async Task SetSessionStatusAsync(string sessionId, SessionStatus status, string? compositePath = null, string? error = null, CancellationToken ct = default)
    {
        bool final = status is SessionStatus.Ready or SessionStatus.Abandoned or SessionStatus.Failed;
        await using var c = await OpenAsync(ct);
        await ExecAsync(c, """
            update sessions set status = $st, composite_path = coalesce($cp, composite_path), error = coalesce($err, error),
              finished_at = case when $final = 1 then $now else finished_at end
            where id = $s;
            """, ct, null, ("$s", sessionId), ("$st", status.ToString().ToLowerInvariant()), ("$cp", compositePath), ("$err", error),
            ("$final", final ? 1 : 0), ("$now", Now()));
    }

    public async Task<SessionRecord?> GetSessionAsync(string sessionId, CancellationToken ct = default)
    {
        await using var c = await OpenAsync(ct);
        await using var r = await ReaderAsync(c, SessionSelect + " where id = $s;", ct, ("$s", sessionId));
        return await r.ReadAsync(ct) ? ReadSession(r) : null;
    }

    public async Task<IReadOnlyList<SessionRecord>> ListSessionsAsync(string eventId, int limit = 50, int offset = 0, CancellationToken ct = default)
    {
        await using var c = await OpenAsync(ct);
        await using var r = await ReaderAsync(c, SessionSelect + " where event_id = $e order by started_at desc limit $lim offset $off;", ct,
            ("$e", eventId), ("$lim", limit), ("$off", offset));
        var list = new List<SessionRecord>();
        while (await r.ReadAsync(ct)) list.Add(ReadSession(r));
        return list;
    }

    public async Task<IReadOnlyList<SessionRecord>> ListInterruptedSessionsAsync(CancellationToken ct = default)
    {
        await using var c = await OpenAsync(ct);
        await using var r = await ReaderAsync(c, SessionSelect + " where status in ('capturing', 'composing') order by started_at;", ct);
        var list = new List<SessionRecord>();
        while (await r.ReadAsync(ct)) list.Add(ReadSession(r));
        return list;
    }

    public async Task DeleteLayoutAsync(string layoutId, CancellationToken ct = default)
    {
        await using var c = await OpenAsync(ct);
        await ExecAsync(c, "delete from layouts where id = $id;", ct, null, ("$id", layoutId));
    }

    /// <summary>
    /// Deletes an event and everything recorded for it. Refuses the running event and an event with a session in progress.
    /// Returns the event so the caller can remove its folder.
    /// </summary>
    public async Task<EventInfo> DeleteEventAsync(string eventId, CancellationToken ct = default)
    {
        await using var c = await OpenAsync(ct);
        EventInfo? ev;
        await using (var r = await ReaderAsync(c, "select id, name, folder_name, is_active, created_at from events where id = $id;", ct, ("$id", eventId)))
            ev = await r.ReadAsync(ct) ? ReadEvent(r) : null;
        if (ev == null) throw new KeyNotFoundException("No such event.");
        if (ev.IsActive) throw new InvalidOperationException("This event is running. Run a different event first, then delete this one.");

        await using var tx = (SqliteTransaction)await c.BeginTransactionAsync(ct);
        var live = await ScalarAsync(c, "select 1 from sessions where event_id = $id and status in ('capturing','composing');", ct, tx, ("$id", eventId));
        if (live != null) throw new InvalidOperationException("A session for this event is still in progress.");
        await ExecAsync(c, "delete from sessions where event_id = $id;", ct, tx, ("$id", eventId)); // photos and print jobs cascade
        await ExecAsync(c, "delete from events where id = $id;", ct, tx, ("$id", eventId));        // settings, layouts, placeholders cascade
        await tx.CommitAsync(ct);
        return ev;
    }

    public async Task<int> RecoverAsync(CancellationToken ct = default)
    {
        await using var c = await OpenAsync(ct);
        return await ExecAsync(c, """
            update sessions set status = 'abandoned', finished_at = $now, error = coalesce(error, 'The app closed during this session')
            where status in ('capturing', 'composing');
            """, ct, null, ("$now", Now()));
    }

    // ---------- printing ----------

    public async Task<PrintJobRecord?> TryAddPrintJobAsync(PrintJobRecord job, CancellationToken ct = default)
    {
        await using var c = await OpenAsync(ct);
        try
        {
            await ExecAsync(c, """
                insert into print_jobs (id, session_id, reason, copies, printer_name, status, created_at, updated_at)
                values ($id, $s, $r, $n, $p, 'queued', $now, $now);
                """, ct, null, ("$id", job.Id), ("$s", job.SessionId), ("$r", job.Reason.ToString().ToLowerInvariant()), ("$n", job.Copies),
                ("$p", job.PrinterName), ("$now", Iso(job.CreatedAt)));
        }
        catch (SqliteException ex) when (ex.SqliteErrorCode == SqliteConstraint && ex.Message.Contains("print_jobs.session_id", StringComparison.Ordinal))
        {
            return null;
        }
        return job with { Status = PrintStatus.Queued };
    }

    public async Task UpdatePrintJobAsync(string jobId, PrintStatus status, int? windowsJobId = null, string? error = null, CancellationToken ct = default)
    {
        await using var c = await OpenAsync(ct);
        await ExecAsync(c, """
            update print_jobs set status = $st, windows_job_id = coalesce($wj, windows_job_id), error = $err, updated_at = $now where id = $id;
            """, ct, null, ("$id", jobId), ("$st", status.ToString().ToLowerInvariant()), ("$wj", windowsJobId), ("$err", error), ("$now", Now()));
    }

    public async Task<IReadOnlyList<PrintJobRecord>> ListPrintJobsAsync(string sessionId, CancellationToken ct = default)
    {
        await using var c = await OpenAsync(ct);
        await using var r = await ReaderAsync(c, """
            select id, session_id, reason, copies, printer_name, status, windows_job_id, error, created_at
            from print_jobs where session_id = $s order by created_at;
            """, ct, ("$s", sessionId));
        var list = new List<PrintJobRecord>();
        while (await r.ReadAsync(ct))
            list.Add(new PrintJobRecord(r.GetString(0), r.GetString(1), Enum.Parse<PrintReason>(r.GetString(2), true), r.GetInt32(3), r.GetString(4),
                Enum.Parse<PrintStatus>(r.GetString(5), true), r.IsDBNull(6) ? null : r.GetInt32(6), Str(r, 7), ParseTime(r.GetString(8))));
        return list;
    }

    // ---------- helpers ----------

    private const string SessionSelect =
        "select id, event_id, layout_id, status, shots_needed, retakes_used, composite_path, started_at, finished_at, error from sessions";

    private static SessionRecord ReadSession(SqliteDataReader r) => new(
        r.GetString(0), r.GetString(1), Str(r, 2), Enum.Parse<SessionStatus>(r.GetString(3), true), r.GetInt32(4), r.GetInt32(5),
        Str(r, 6), ParseTime(r.GetString(7)), r.IsDBNull(8) ? null : ParseTime(r.GetString(8)), Str(r, 9));

    private static EventInfo ReadEvent(SqliteDataReader r) =>
        new(r.GetString(0), r.GetString(1), r.GetString(2), r.GetInt32(3) == 1, ParseTime(r.GetString(4)));

    private static string? Str(SqliteDataReader r, int i) => r.IsDBNull(i) ? null : r.GetString(i);

    private static string CutText(CutMode m) => m == CutMode.Strip2x6 ? "strip_2x6" : "none";
    private static CutMode ParseCut(string s) => s == "strip_2x6" ? CutMode.Strip2x6 : CutMode.None;

    private string Now() => Iso(_time.GetUtcNow());
    private static string Iso(DateTimeOffset t) => t.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture);
    private static DateTimeOffset ParseTime(string s) =>
        DateTimeOffset.Parse(s, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal);

    private async Task<SqliteConnection> OpenAsync(CancellationToken ct)
    {
        var c = new SqliteConnection(_connectionString);
        await c.OpenAsync(ct);
        return c;
    }

    private static SqliteCommand Command(SqliteConnection c, string sql, SqliteTransaction? tx, (string, object?)[] args)
    {
        var cmd = c.CreateCommand();
        cmd.CommandText = sql;
        cmd.Transaction = tx;
        foreach (var (name, value) in args) cmd.Parameters.AddWithValue(name, value ?? DBNull.Value);
        return cmd;
    }

    private static async Task<int> ExecAsync(SqliteConnection c, string sql, CancellationToken ct, SqliteTransaction? tx = null, params (string, object?)[] args)
    {
        await using var cmd = Command(c, sql, tx, args);
        return await cmd.ExecuteNonQueryAsync(ct);
    }

    private static async Task<object?> ScalarAsync(SqliteConnection c, string sql, CancellationToken ct, SqliteTransaction? tx = null, params (string, object?)[] args)
    {
        await using var cmd = Command(c, sql, tx, args);
        return await cmd.ExecuteScalarAsync(ct);
    }

    private static async Task<SqliteDataReader> ReaderAsync(SqliteConnection c, string sql, CancellationToken ct, params (string, object?)[] args)
    {
        var cmd = Command(c, sql, null, args);
        return await cmd.ExecuteReaderAsync(ct);
    }
}

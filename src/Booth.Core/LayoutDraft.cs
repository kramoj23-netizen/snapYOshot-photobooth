namespace Booth.Core;

/// <summary>
/// The editable state behind the layout editor (S11). All the rules live here so they're tested once,
/// and the WPF canvas only draws and forwards gestures. Units are inches in the design area
/// (the whole page, or one strip for a 2x6 cut layout).
/// </summary>
public sealed class LayoutDraft
{
    public const int MaxSlots = 4;
    public const double MinSizeIn = 0.25;
    public const double SnapToleranceIn = 0.06;
    public const double MinPageIn = 2, MaxPageIn = 10;

    public sealed class Slot
    {
        public required string Id { get; init; }
        public int Number { get; set; }
        public double X { get; set; }
        public double Y { get; set; }
        public double Width { get; set; }
        public double Height { get; set; }
        public double Rotation { get; set; }
        public int Z { get; set; }
    }

    public sealed record Preset(string Name, double WidthIn, double HeightIn, CutMode Cut);

    public static readonly IReadOnlyList<Preset> Presets =
    [
        new("6x4 landscape", 6, 4, CutMode.None),
        new("4x6 portrait", 4, 6, CutMode.None),
        new("2x6 strips (two on 4x6)", 4, 6, CutMode.Strip2x6),
        new("5x7 portrait", 5, 7, CutMode.None),
        new("7x5 landscape", 7, 5, CutMode.None),
        new("8x10 portrait", 8, 10, CutMode.None),
    ];

    private readonly List<Slot> _slots = [];
    private readonly Func<string> _newId;

    public LayoutDraft(string id, string eventId, Func<string>? newId = null)
    {
        Id = id;
        EventId = eventId;
        _newId = newId ?? (() => Guid.NewGuid().ToString());
    }

    public string Id { get; }
    public string EventId { get; }
    public string Name { get; set; } = "New layout";
    public double WidthIn { get; private set; } = 6;
    public double HeightIn { get; private set; } = 4;
    public int Dpi { get; set; } = 300;
    public CutMode Cut { get; private set; } = CutMode.None;
    public string BackgroundColor { get; set; } = "#FFFFFF";
    public string? OverlayPath { get; set; }
    public string? PaperSizeName { get; set; }
    public int SortOrder { get; set; }
    public bool IsEnabled { get; set; } = true;

    /// <summary>Slots in shot order (1 is taken first).</summary>
    public IReadOnlyList<Slot> Slots => _slots.OrderBy(s => s.Number).ToList();

    /// <summary>Drawing order, bottom first.</summary>
    public IReadOnlyList<Slot> SlotsByZ => _slots.OrderBy(s => s.Z).ThenBy(s => s.Number).ToList();

    public (double Width, double Height) Area => Cut == CutMode.Strip2x6
        ? (WidthIn < HeightIn ? (WidthIn / 2, HeightIn) : (WidthIn, HeightIn / 2))
        : (WidthIn, HeightIn);

    public bool CanAdd => _slots.Count < MaxSlots;

    // ---------- page ----------

    /// <summary>Changes the page. Slots are scaled into the new design area so nothing ends up off the page.</summary>
    public void SetPage(double widthIn, double heightIn, CutMode cut)
    {
        if (widthIn < MinPageIn || widthIn > MaxPageIn || heightIn < MinPageIn || heightIn > MaxPageIn)
            throw new ArgumentOutOfRangeException(nameof(widthIn), $"Pages are {MinPageIn} to {MaxPageIn} inches on each side.");
        if (cut == CutMode.Strip2x6 && !((widthIn == 4 && heightIn == 6) || (widthIn == 6 && heightIn == 4)))
            throw new ArgumentException("The 2x6 strip cut needs 4x6 paper.", nameof(cut));
        var (oldW, oldH) = Area;
        WidthIn = widthIn;
        HeightIn = heightIn;
        Cut = cut;
        var (newW, newH) = Area;
        double sx = newW / oldW, sy = newH / oldH, s = Math.Min(sx, sy);
        foreach (var slot in _slots)
        {
            slot.X *= sx;
            slot.Y *= sy;
            slot.Width = Math.Max(MinSizeIn, slot.Width * s);
            slot.Height = Math.Max(MinSizeIn, slot.Height * s);
            ClampInside(slot);
        }
    }

    public void ApplyPreset(Preset p) => SetPage(p.WidthIn, p.HeightIn, p.Cut);

    // ---------- slots ----------

    /// <summary>Adds a 3:2 slot, centred and a little offset from the last one. Null when there are already four.</summary>
    public Slot? AddSlot()
    {
        if (!CanAdd) return null;
        var (aw, ah) = Area;
        double w = Math.Min(aw * 0.45, (ah * 0.45) * 1.5), h = w / 1.5;
        double offset = 0.15 * _slots.Count;
        var slot = new Slot
        {
            Id = _newId(),
            Number = _slots.Count + 1,
            Width = w,
            Height = h,
            X = (aw - w) / 2 + offset,
            Y = (ah - h) / 2 + offset,
            Z = _slots.Count == 0 ? 0 : _slots.Max(s => s.Z) + 1,
        };
        ClampInside(slot);
        _slots.Add(slot);
        return slot;
    }

    public Slot? Duplicate(string id)
    {
        var src = Find(id);
        if (!CanAdd) return null;
        var copy = new Slot
        {
            Id = _newId(),
            Number = _slots.Count + 1,
            X = src.X + 0.1,
            Y = src.Y + 0.1,
            Width = src.Width,
            Height = src.Height,
            Rotation = src.Rotation,
            Z = _slots.Max(s => s.Z) + 1,
        };
        ClampInside(copy);
        _slots.Add(copy);
        return copy;
    }

    /// <summary>Removes a slot; the others keep their order and are renumbered 1..n so no shot is skipped.</summary>
    public void Remove(string id)
    {
        _slots.Remove(Find(id));
        int n = 1;
        foreach (var s in _slots.OrderBy(s => s.Number)) s.Number = n++;
    }

    /// <summary>Moves a slot to a position (top-left), snapping its edges and centre to the area's edges and centre.</summary>
    public void MoveTo(string id, double x, double y, bool snap = true)
    {
        var s = Find(id);
        var (aw, ah) = Area;
        if (snap)
        {
            x = SnapAxis(x, s.Width, aw);
            y = SnapAxis(y, s.Height, ah);
        }
        s.X = x;
        s.Y = y;
        ClampInside(s);
    }

    public void Nudge(string id, double dx, double dy)
    {
        var s = Find(id);
        MoveTo(id, s.X + dx, s.Y + dy, snap: false);
    }

    /// <summary>Resizes from the top-left corner. With <paramref name="keepAspect"/>, the height follows the width.</summary>
    public void Resize(string id, double width, double height, bool keepAspect = false)
    {
        var s = Find(id);
        if (keepAspect) height = width * s.Height / s.Width;
        var (aw, ah) = Area;
        s.Width = Math.Clamp(width, MinSizeIn, aw);
        s.Height = Math.Clamp(height, MinSizeIn, ah);
        ClampInside(s);
    }

    /// <summary>Sets the slot to a common photo shape, keeping its width and centre.</summary>
    public void SetAspect(string id, double aspect)
    {
        var s = Find(id);
        double cx = s.X + s.Width / 2, cy = s.Y + s.Height / 2;
        Resize(id, s.Width, s.Width / aspect);
        s.X = cx - s.Width / 2;
        s.Y = cy - s.Height / 2;
        ClampInside(s);
    }

    /// <summary>Swaps width and height around the centre (horizontal ↔ vertical photo).</summary>
    public void FlipOrientation(string id)
    {
        var s = Find(id);
        double cx = s.X + s.Width / 2, cy = s.Y + s.Height / 2;
        var (aw, ah) = Area;
        (s.Width, s.Height) = (Math.Min(s.Height, aw), Math.Min(s.Width, ah));
        s.X = cx - s.Width / 2;
        s.Y = cy - s.Height / 2;
        ClampInside(s);
    }

    /// <summary>Angle in degrees, kept in (-180, 180].</summary>
    public void Rotate(string id, double degrees)
    {
        var s = Find(id);
        double a = degrees % 360;
        if (a <= -180) a += 360;
        if (a > 180) a -= 360;
        s.Rotation = Math.Abs(a) < 0.0001 ? 0 : a;
    }

    public void BringForward(string id) => SwapZ(id, +1);
    public void SendBackward(string id) => SwapZ(id, -1);

    /// <summary>Changes which shot fills the slot, swapping with the slot that had that number.</summary>
    public void SetShotNumber(string id, int number)
    {
        if (number < 1 || number > _slots.Count) throw new ArgumentOutOfRangeException(nameof(number));
        var s = Find(id);
        var other = _slots.First(o => o.Number == number);
        (other.Number, s.Number) = (s.Number, number);
    }

    // ---------- checks ----------

    /// <summary>Problems that stop a save. Empty means the layout can be used.</summary>
    public IReadOnlyList<string> Validate()
    {
        var problems = new List<string>();
        if (string.IsNullOrWhiteSpace(Name)) problems.Add("Give the layout a name.");
        if (_slots.Count == 0) problems.Add("Add at least one photo slot.");
        var (aw, ah) = Area;
        foreach (var s in Slots)
        {
            var (l, t, r, b) = Bounds(s);
            if (l < -0.01 || t < -0.01 || r > aw + 0.01 || b > ah + 0.01)
                problems.Add($"Photo {s.Number} goes past the edge of the {(Cut == CutMode.Strip2x6 ? "strip" : "page")}.");
        }
        if (!System.Text.RegularExpressions.Regex.IsMatch(BackgroundColor, "^#[0-9A-Fa-f]{6}$"))
            problems.Add("The background colour must look like #RRGGBB.");
        return problems;
    }

    /// <summary>
    /// Compares an overlay image with the design area at this layout's dpi. Returns null when it fits,
    /// otherwise a warning for the operator (the overlay is still stretched to fit when printing).
    /// </summary>
    public string? CheckOverlay(int widthPx, int heightPx)
    {
        var (aw, ah) = Area;
        int needW = (int)Math.Round(aw * Dpi), needH = (int)Math.Round(ah * Dpi);
        double aspectOff = Math.Abs((double)widthPx / heightPx - (double)needW / needH) / ((double)needW / needH);
        if (aspectOff > 0.01)
            return $"The overlay is {widthPx}×{heightPx} px but the {(Cut == CutMode.Strip2x6 ? "strip" : "page")} is {needW}×{needH} px. It will be stretched; make it {needW}×{needH}.";
        if (widthPx < needW * 0.9)
            return $"The overlay is {widthPx}×{heightPx} px; at {Dpi} dpi it should be {needW}×{needH}. It may print soft.";
        return null;
    }

    // ---------- conversion ----------

    public static LayoutDraft From(Layout l)
    {
        var d = new LayoutDraft(l.Id, l.EventId)
        {
            Name = l.Name,
            Dpi = l.Dpi,
            BackgroundColor = l.BackgroundColor,
            OverlayPath = l.OverlayPath,
            PaperSizeName = l.PaperSizeName,
            SortOrder = l.SortOrder,
            IsEnabled = l.IsEnabled,
        };
        d.WidthIn = l.WidthIn;
        d.HeightIn = l.HeightIn;
        d.Cut = l.CutMode;
        foreach (var p in l.Placeholders)
            d._slots.Add(new Slot { Id = p.Id, Number = p.Slot, X = p.XIn, Y = p.YIn, Width = p.WidthIn, Height = p.HeightIn, Rotation = p.RotationDeg, Z = p.ZIndex });
        return d;
    }

    public Layout ToLayout() => new(Id, EventId, Name.Trim(), WidthIn, HeightIn, Dpi, Cut, BackgroundColor.ToUpperInvariant(), OverlayPath,
        Slots.Select(s => new Placeholder(s.Id, s.Number, Math.Round(s.X, 4), Math.Round(s.Y, 4), Math.Round(s.Width, 4), Math.Round(s.Height, 4),
            Math.Round(s.Rotation, 2), s.Z)).ToList(),
        SortOrder, IsEnabled, PaperSizeName);

    // ---------- helpers ----------

    private Slot Find(string id) => _slots.FirstOrDefault(s => s.Id == id) ?? throw new KeyNotFoundException("No such photo slot.");

    private void SwapZ(string id, int direction)
    {
        var ordered = SlotsByZ.ToList();
        int i = ordered.FindIndex(s => s.Id == id);
        int j = i + direction;
        if (i < 0 || j < 0 || j >= ordered.Count) return;
        // Normalise to 0..n-1 first so swapping is always a real change.
        for (int k = 0; k < ordered.Count; k++) ordered[k].Z = k;
        (ordered[i].Z, ordered[j].Z) = (ordered[j].Z, ordered[i].Z);
    }

    private static double SnapAxis(double pos, double size, double area)
    {
        // Candidate edges: area start, centre, end. The slot's start, centre and end can snap to each.
        double[] targets = [0, area / 2, area];
        double[] offsets = [0, size / 2, size];
        double best = pos, bestDist = SnapToleranceIn;
        foreach (var t in targets)
            foreach (var o in offsets)
            {
                double candidate = t - o;
                double dist = Math.Abs(candidate - pos);
                if (dist < bestDist) { best = candidate; bestDist = dist; }
            }
        return best;
    }

    /// <summary>Axis-aligned bounds of the (possibly rotated) slot.</summary>
    public static (double Left, double Top, double Right, double Bottom) Bounds(Slot s)
    {
        double rad = s.Rotation * Math.PI / 180, c = Math.Abs(Math.Cos(rad)), sn = Math.Abs(Math.Sin(rad));
        double bw = s.Width * c + s.Height * sn, bh = s.Width * sn + s.Height * c;
        double cx = s.X + s.Width / 2, cy = s.Y + s.Height / 2;
        return (cx - bw / 2, cy - bh / 2, cx + bw / 2, cy + bh / 2);
    }

    private void ClampInside(Slot s)
    {
        var (aw, ah) = Area;
        s.Width = Math.Min(s.Width, aw);
        s.Height = Math.Min(s.Height, ah);
        s.X = Math.Clamp(s.X, 0, aw - s.Width);
        s.Y = Math.Clamp(s.Y, 0, ah - s.Height);
    }
}

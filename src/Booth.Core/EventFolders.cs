using System.Globalization;
using System.Text;

namespace Booth.Core;

/// <summary>Where an event's files live: {root}\{folder}\originals | prints | layouts.</summary>
public sealed class EventFolders(string dataRoot)
{
    public string DataRoot { get; } = dataRoot;

    public string EventRoot(EventInfo ev) => Path.Combine(DataRoot, ev.FolderName);
    public string Originals(EventInfo ev) => Path.Combine(EventRoot(ev), "originals");
    public string Prints(EventInfo ev) => Path.Combine(EventRoot(ev), "prints");
    public string Layouts(EventInfo ev) => Path.Combine(EventRoot(ev), "layouts");

    public string OriginalPath(EventInfo ev, string sessionId, int slot, int take) =>
        Path.Combine(Originals(ev), $"{sessionId}_{slot}_{take}.jpg");

    public string PrintPath(EventInfo ev, string sessionId) =>
        Path.Combine(Prints(ev), $"{sessionId}.jpg");

    public void Ensure(EventInfo ev)
    {
        Directory.CreateDirectory(Originals(ev));
        Directory.CreateDirectory(Prints(ev));
        Directory.CreateDirectory(Layouts(ev));
    }

    /// <summary>"Smith wedding: 11/29" on 2026-11-29 → "2026-11-29_smith-wedding-11-29". Any characters in, safe folder name out.</summary>
    public static string FolderNameFor(string eventName, DateOnly localDate)
    {
        var sb = new StringBuilder();
        var normalized = eventName.Normalize(NormalizationForm.FormD);
        bool dash = false;
        foreach (var ch in normalized)
        {
            var cat = CharUnicodeInfo.GetUnicodeCategory(ch);
            if (cat == UnicodeCategory.NonSpacingMark) continue;
            if (ch < 128 && char.IsLetterOrDigit(ch))
            {
                sb.Append(char.ToLowerInvariant(ch));
                dash = false;
            }
            else if (!dash && sb.Length > 0)
            {
                sb.Append('-');
                dash = true;
            }
        }
        var slug = sb.ToString().Trim('-');
        if (slug.Length > 60) slug = slug[..60].TrimEnd('-');
        if (slug.Length == 0) slug = "event";
        return $"{localDate:yyyy-MM-dd}_{slug}";
    }
}

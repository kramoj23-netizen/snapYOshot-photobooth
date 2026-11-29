using System.Drawing;
using System.Drawing.Printing;
using Booth.Core;

namespace Booth.Devices.Windows;

/// <summary>
/// Prints through the Windows driver (DNP, Citizen, any photo printer). No dialog.
/// The paper size is picked by its driver name (for example the 2-inch-cut size on a DNP),
/// chosen once on the operator's print settings screen.
/// UNTESTED ON HARDWARE: written on Linux. Test with your printer and "Microsoft Print to PDF" first.
/// </summary>
public sealed class WindowsPrinter(string printerName, string? defaultPaperSizeName = null) : IPrinter, IPrinterHealth
{
    public string Name => printerName;

    /// <summary>
    /// Asks the Windows print queue whether the printer can print right now. Dye-sub drivers vary in what they report
    /// (many report "offline" and "out of paper" but not ribbon). Returns null when ready or when the queue can't be read,
    /// so a printer that reports nothing is never blocked.
    /// </summary>
    public Task<string?> GetProblemAsync(CancellationToken ct = default) => Task.Run(() =>
    {
        try
        {
            using var server = new System.Printing.LocalPrintServer();
            using var queue = server.GetPrintQueue(printerName);
            queue.Refresh();
            if (queue.IsOffline || queue.IsNotAvailable) return "The printer is off or unplugged.";
            if (queue.IsOutOfPaper) return "The printer is out of paper.";
            if (queue.IsPaperJammed) return "Paper jam.";
            if (queue.IsDoorOpened) return "The printer door is open.";
            if (queue.HasPaperProblem) return "The printer has a paper problem.";
            if (queue.IsOutOfMemory) return "The printer is out of memory.";
            if (queue.NeedUserIntervention || queue.IsInError) return "The printer needs attention (check the ribbon and paper).";
            return (string?)null;
        }
        catch (Exception ex) when (ex is System.Printing.PrintQueueException or System.Printing.PrintServerException or InvalidOperationException)
        {
            return null;
        }
    }, ct);

    public static IReadOnlyList<string> ListPrinters() => PrinterSettings.InstalledPrinters.Cast<string>().ToList();

    public static IReadOnlyList<string> ListPaperSizes(string printerName)
    {
        var s = new PrinterSettings { PrinterName = printerName };
        return s.PaperSizes.Cast<PaperSize>().Select(p => p.PaperName).ToList();
    }

    public Task<PrintSubmitResult> SubmitAsync(PrintRequest request, CancellationToken ct = default) =>
        Task.Run(() => Submit(request), ct);

    private PrintSubmitResult Submit(PrintRequest request)
    {
        try
        {
            using var image = Image.FromFile(request.ImagePath);
            using var doc = new PrintDocument();
            doc.PrinterSettings.PrinterName = printerName;
            if (!doc.PrinterSettings.IsValid)
                return new PrintSubmitResult(PrintStatus.Error, null, $"Printer \"{printerName}\" isn't installed or is offline.");

            doc.DocumentName = Path.GetFileName(request.ImagePath);
            doc.PrintController = new StandardPrintController(); // no "Printing…" dialog
            doc.PrinterSettings.Copies = (short)Math.Clamp(request.Copies, 1, 10);
            doc.OriginAtMargins = false;

            var paperName = request.PaperSizeName ?? defaultPaperSizeName;
            if (paperName != null)
            {
                var size = doc.PrinterSettings.PaperSizes.Cast<PaperSize>()
                    .FirstOrDefault(p => string.Equals(p.PaperName, paperName, StringComparison.OrdinalIgnoreCase));
                if (size == null)
                    return new PrintSubmitResult(PrintStatus.Error, null, $"The printer has no paper size called \"{paperName}\".");
                doc.DefaultPageSettings.PaperSize = size;
            }
            doc.DefaultPageSettings.Margins = new Margins(0, 0, 0, 0);
            doc.DefaultPageSettings.Landscape = image.Width > image.Height;

            doc.PrintPage += (_, e) =>
            {
                // Fill the printable page edge to edge, cropping the overflow evenly (dye-sub printers bleed slightly).
                var page = e.PageBounds;
                if (e.Graphics == null) return;
                e.Graphics.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                float scale = Math.Max((float)page.Width / image.Width, (float)page.Height / image.Height);
                float w = image.Width * scale, h = image.Height * scale;
                e.Graphics.DrawImage(image, page.X + (page.Width - w) / 2, page.Y + (page.Height - h) / 2, w, h);
                e.HasMorePages = false;
            };
            doc.Print();
            return new PrintSubmitResult(PrintStatus.Spooled, null);
        }
        catch (Exception ex) when (ex is InvalidPrinterException or IOException or OutOfMemoryException or System.Runtime.InteropServices.ExternalException)
        {
            return new PrintSubmitResult(PrintStatus.Error, null, ex.Message);
        }
    }
}

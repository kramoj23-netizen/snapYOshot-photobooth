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
public sealed class WindowsPrinter(string printerName, string? defaultPaperSizeName = null) : IPrinter
{
    public string Name => printerName;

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

using Booth.Core;

namespace Booth.Devices;

/// <summary>"Prints" by copying the file into a folder, one copy per requested copy. For development and dry runs.</summary>
public sealed class FolderPrinter(string folder) : IPrinter
{
    private int _job;

    public string Name => $"Folder: {folder}";

    /// <summary>Simulates the printer reporting a problem (out of paper, offline) on the next submit.</summary>
    public string? FailNextWith { get; set; }

    public async Task<PrintSubmitResult> SubmitAsync(PrintRequest request, CancellationToken ct = default)
    {
        if (FailNextWith is { } err)
        {
            FailNextWith = null;
            return new PrintSubmitResult(PrintStatus.Error, null, err);
        }
        Directory.CreateDirectory(folder);
        int id = Interlocked.Increment(ref _job);
        var name = Path.GetFileNameWithoutExtension(request.ImagePath);
        for (int i = 1; i <= request.Copies; i++)
        {
            await using var src = File.OpenRead(request.ImagePath);
            await using var dst = File.Create(Path.Combine(folder, $"{name}_job{id}_copy{i}.jpg"));
            await src.CopyToAsync(dst, ct);
        }
        return new PrintSubmitResult(PrintStatus.Done, id);
    }
}

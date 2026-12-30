using System.Runtime.InteropServices;
using System.Security.Cryptography;

namespace LabWork.Models;

public record Match(string Path, long Bytes, string? Sha256 = null);
public record SearchResult(List<Match> Files, List<string> Warnings);

public static class FileSearch
{
    public static async Task<SearchResult> RunAsync(string directory, string name,
        bool duplicates, CancellationToken token)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(directory);
        var root = new DirectoryInfo(directory);
        if (root.Parent is null)
            throw new ArgumentException("Укажите отдельную папку, а не корень диска.");
        CheckPath(root);
        if (!root.Exists)
            throw new DirectoryNotFoundException(directory);

        var files = new List<Match>();
        var warnings = new List<string>();
        var pending = new Stack<DirectoryInfo>();
        pending.Push(root);
        while (pending.TryPop(out var folder))
        {
            token.ThrowIfCancellationRequested();
            try
            {
                CheckPath(folder);
                foreach (var item in folder.EnumerateFileSystemInfos())
                {
                    token.ThrowIfCancellationRequested();
                    try
                    {
                        if (item.Attributes.HasFlag(FileAttributes.ReparsePoint))
                            continue;
                        if (item is DirectoryInfo child)
                            pending.Push(child);
                        else if (item is FileInfo file &&
                                 file.Name.Contains(name, StringComparison.OrdinalIgnoreCase) &&
                                 IsRegular(file.FullName))
                            files.Add(new(file.FullName, file.Length));
                    }
                    catch (Exception e) when (IsReadError(e))
                    {
                        warnings.Add($"{item.FullName} — {e.Message}");
                    }
                }
            }
            catch (Exception e) when (folder != root && IsReadError(e))
            {
                warnings.Add($"{folder.FullName} — {e.Message}");
            }
        }

        if (!duplicates)
            return new(files, warnings);

        var result = new List<Match>();
        foreach (var group in files.GroupBy(f => f.Bytes))
        {
            token.ThrowIfCancellationRequested();
            if (group.Count() < 2) continue;
            var hashed = new List<Match>();
            foreach (var file in group)
            {
                token.ThrowIfCancellationRequested();
                try
                {
                    var info = new FileInfo(file.Path);
                    CheckPath(info);
                    if (!IsRegular(file.Path)) continue;
                    var modified = info.LastWriteTimeUtc;
                    await using var stream = new FileStream(file.Path, FileMode.Open,
                        FileAccess.Read, FileShare.Read, 65536, FileOptions.Asynchronous | FileOptions.SequentialScan);
                    var hash = await SHA256.HashDataAsync(stream, token);
                    info.Refresh();
                    if (stream.Position != file.Bytes || info.Length != file.Bytes ||
                        info.LastWriteTimeUtc != modified)
                        throw new IOException("Файл изменился во время чтения.");
                    hashed.Add(file with { Sha256 = Convert.ToHexString(hash) });
                }
                catch (Exception e) when (IsReadError(e))
                {
                    warnings.Add($"{file.Path} — {e.Message}");
                }
            }
            foreach (var copies in hashed.GroupBy(f => f.Sha256))
                if (copies.Count() > 1) result.AddRange(copies);
        }
        return new(result, warnings);
    }

    public static bool IsReadError(Exception error) => error is IOException or UnauthorizedAccessException;

    private static void CheckPath(FileSystemInfo entry)
    {
        for (FileSystemInfo? part = entry; part != null;
             part = part is FileInfo file ? file.Directory : ((DirectoryInfo)part).Parent)
        {
            if (File.GetAttributes(part.FullName).HasFlag(FileAttributes.ReparsePoint))
                throw new IOException($"Ссылка в пути: {part.FullName}");
        }
    }

    // Linux exposes FIFOs and sockets as FileInfo. Opening a FIFO can block forever.
    [StructLayout(LayoutKind.Explicit, Size = 256)]
    private struct Statx
    {
        [FieldOffset(28)] public ushort Mode;
    }

    [DllImport("libc", EntryPoint = "statx", SetLastError = true)]
    private static extern int Stat(int dir, string path, int flags, uint mask, out Statx stat);

    private static bool IsRegular(string path)
    {
        if (!OperatingSystem.IsLinux()) return true;
        // AT_FDCWD, AT_SYMLINK_NOFOLLOW, STATX_TYPE
        if (Stat(-100, path, 0x100, 1, out var stat) != 0)
            throw new IOException(Marshal.GetLastPInvokeErrorMessage());
        return (stat.Mode & 0xF000) == 0x8000;
    }
}

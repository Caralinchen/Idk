using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using SharpCompress.Archives;

namespace Jellyfin.Plugin.Buecher.Reading;

/// <summary>
/// Liest Comics in RAR- und 7z-Archiven (CBR, CB7). Die Bibliothek dafür bringt Jellyfin mit.
/// Manche Archive sind als ein Block gepackt. Sie werden einmal in den Zwischenspeicher entpackt, sonst dauerte jede Seite länger.
/// </summary>
public sealed class RarBook
{
    private readonly string _cache;
    private readonly ConcurrentDictionary<string, Task> _running = new(StringComparer.Ordinal);

    public RarBook(string cache)
    {
        _cache = cache;
        Delete(_cache);
    }

    public static bool IsArchive(ReadOnlySpan<byte> head)
        => head.StartsWith("Rar!"u8) || head.StartsWith((ReadOnlySpan<byte>)[(byte)'7', (byte)'z', 0xBC, 0xAF, 0x27, 0x1C]);

    public static IReadOnlyList<BookEntry> List(string path, Func<string, bool> isPicture)
    {
        using var archive = ArchiveFactory.OpenArchive(path);
        return archive.Entries.Where(e => !e.IsDirectory && !e.IsEncrypted && e.Key is not null && isPicture(e.Key))
            .Select(e => new BookEntry(e.Key!.Replace('\\', '/'), e.Size)).ToList();
    }

    public byte[]? Read(string path, string ticket, string name)
    {
        var folder = Path.Combine(_cache, ticket);
        if (!_running.ContainsKey(ticket))
        {
            using var archive = ArchiveFactory.OpenArchive(path);
            if (!archive.IsSolid)
            {
                var entry = archive.Entries.FirstOrDefault(e => !e.IsDirectory && e.Key?.Replace('\\', '/') == name);
                if (entry is null || entry.Size > 200_000_000)
                {
                    return null;
                }

                using var stream = entry.OpenEntryStream();
                using var memory = new MemoryStream();
                stream.CopyTo(memory);
                return memory.ToArray();
            }
        }

        var task = _running.GetOrAdd(ticket, _ => Task.Run(() => Unpack(path, folder)));
        var file = Path.Combine(folder, FileName(name));
        for (var i = 0; i < 1200 && !File.Exists(file) && !task.IsCompleted; i++)
        {
            Thread.Sleep(50);
        }

        return File.Exists(file) ? File.ReadAllBytes(file) : null;
    }

    /// <summary>Räumt den Zwischenspeicher eines abgelaufenen Tickets weg.</summary>
    public void Forget(string ticket)
    {
        if (_running.TryRemove(ticket, out _))
        {
            Delete(Path.Combine(_cache, ticket));
        }
    }

    private static void Unpack(string path, string folder)
    {
        Directory.CreateDirectory(folder);
        using var archive = ArchiveFactory.OpenArchive(path);
        using var reader = archive.ExtractAllEntries();
        long total = 0;
        while (reader.MoveToNextEntry() && total < 4_000_000_000)
        {
            if (reader.Entry.IsDirectory || reader.Entry.Key is null)
            {
                continue;
            }

            // Eigene Dateinamen, damit Namen aus dem Archiv nirgends anders hin zeigen können.
            var file = Path.Combine(folder, FileName(reader.Entry.Key.Replace('\\', '/')));
            using (var output = File.Create(file + ".neu"))
            {
                reader.WriteEntryTo(output);
                total += output.Length;
            }

            File.Move(file + ".neu", file, true);
        }
    }

    private static string FileName(string name) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(name)))[..32];

    private static void Delete(string folder)
    {
        try
        {
            if (Directory.Exists(folder))
            {
                Directory.Delete(folder, true);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Beim nächsten Start noch einmal.
        }
    }
}

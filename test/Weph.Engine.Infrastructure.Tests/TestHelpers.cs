using System.IO.Compression;
using System.Text;
using Weph.Engine.Application.Ports;
using Weph.Engine.Domain.Checkpoints;
using Weph.Engine.Domain.Packages;
using Weph.Engine.Infrastructure.Packaging;

namespace Weph.Engine.Infrastructure.Tests;

internal static class TestHelpers
{
    public static byte[] Utf8(string text) => Encoding.UTF8.GetBytes(text);

    /// <summary>Builds a zip package. Names ending in '/' become directory entries.</summary>
    public static byte[] Zip(params (string Name, string Content)[] entries)
    {
        using var stream = new MemoryStream();
        using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (name, content) in entries)
            {
                var entry = archive.CreateEntry(name);
                using var entryStream = entry.Open();
                entryStream.Write(Utf8(content));
            }
        }

        return stream.ToArray();
    }

    public static IReadOnlyList<string> EntryNames(byte[] zip)
    {
        using var stream = new MemoryStream(zip);
        using var archive = new ZipArchive(stream, ZipArchiveMode.Read);
        return [.. archive.Entries.Select(e => e.FullName)];
    }

    public static IReadOnlyDictionary<string, byte[]> EntryContents(byte[] zip)
    {
        using var stream = new MemoryStream(zip);
        using var archive = new ZipArchive(stream, ZipArchiveMode.Read);
        var result = new Dictionary<string, byte[]>();
        foreach (var entry in archive.Entries)
        {
            using var entryStream = entry.Open();
            using var buffer = new MemoryStream();
            entryStream.CopyTo(buffer);
            result[entry.FullName] = buffer.ToArray();
        }

        return result;
    }

    public static string EntryText(byte[] zip, string name) => Encoding.UTF8.GetString(EntryContents(zip)[name]);

    public static BlobStore Blobs(CapturedPackage captured)
    {
        var blobs = new BlobStore();
        foreach (var (hash, bytes) in captured.Content)
        {
            blobs.Add(hash, bytes);
        }

        return blobs;
    }

    /// <summary>Commits each package (in order) into a fresh history.</summary>
    public static CheckpointHistory HistoryOf(params byte[][] packages)
    {
        var snapshotter = new ZipPackageSnapshotter();
        var history = new CheckpointHistory();
        var time = new DateTimeOffset(2026, 1, 1, 9, 0, 0, TimeSpan.Zero);
        var number = 0;
        foreach (var package in packages)
        {
            var captured = snapshotter.Capture(package);
            history.Commit(captured.Snapshot, captured.Content, $"Version {++number}", "tester", time.AddMinutes(number));
        }

        return history;
    }
}

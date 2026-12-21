using System.IO.Compression;
using Weph.Engine.Domain.Exceptions;
using Weph.Engine.Domain.Packages;
using Weph.Engine.Infrastructure.Packaging;
using Weph.Engine.TestSupport;
using static Weph.Engine.Infrastructure.Tests.TestHelpers;

namespace Weph.Engine.Infrastructure.Tests;

public sealed class ZipPackageSnapshotterTests
{
    private readonly ZipPackageSnapshotter _snapshotter = new();

    public static TheoryData<string> Extensions => [".docx", ".xlsx", ".pptx"];

    private static byte[] Create(string extension) => extension switch
    {
        ".docx" => OfficeDocuments.Word("hello"),
        ".xlsx" => OfficeDocuments.Excel("hello"),
        ".pptx" => OfficeDocuments.PowerPoint("hello"),
        _ => throw new ArgumentOutOfRangeException(nameof(extension)),
    };

    [Theory]
    [MemberData(nameof(Extensions))]
    public void Capture_lists_every_zip_entry_in_original_order(string extension)
    {
        var package = Create(extension);

        var captured = _snapshotter.Capture(package);

        Assert.Equal(EntryNames(package), captured.Snapshot.Entries.Select(e => e.Path));
    }

    [Theory]
    [MemberData(nameof(Extensions))]
    public void Capture_stores_each_entry_under_its_content_hash(string extension)
    {
        var package = Create(extension);
        var contents = EntryContents(package);

        var captured = _snapshotter.Capture(package);

        foreach (var entry in captured.Snapshot.Entries)
        {
            Assert.Equal(ContentHash.Compute(contents[entry.Path]), entry.Hash);
            Assert.Equal(contents[entry.Path], captured.Content[entry.Hash]);
            Assert.Equal(contents[entry.Path].Length, entry.Length);
        }
    }

    [Theory]
    [MemberData(nameof(Extensions))]
    public void Capture_is_stable_for_the_same_package(string extension)
    {
        var package = Create(extension);

        var first = _snapshotter.Capture(package);
        var second = _snapshotter.Capture(package);

        Assert.True(first.Snapshot.HasSameContentAs(second.Snapshot));
    }

    [Theory]
    [MemberData(nameof(Extensions))]
    public void Restore_roundtrips_entry_order_and_content(string extension)
    {
        var package = Create(extension);
        var captured = _snapshotter.Capture(package);

        var restored = _snapshotter.Restore(captured.Snapshot, Blobs(captured));

        Assert.Equal(EntryNames(package), EntryNames(restored));
        var original = EntryContents(package);
        var roundtripped = EntryContents(restored);
        Assert.Equal(original.Keys, roundtripped.Keys);
        Assert.All(original, pair => Assert.Equal(pair.Value, roundtripped[pair.Key]));
    }

    [Fact]
    public void Restored_word_document_opens_with_the_same_text()
    {
        var captured = _snapshotter.Capture(OfficeDocuments.Word("restore me"));

        var restored = _snapshotter.Restore(captured.Snapshot, Blobs(captured));

        Assert.Equal("restore me", OfficeDocuments.ReadWord(restored));
    }

    [Fact]
    public void Restored_excel_document_opens_with_the_same_text()
    {
        var captured = _snapshotter.Capture(OfficeDocuments.Excel("cell"));

        var restored = _snapshotter.Restore(captured.Snapshot, Blobs(captured));

        Assert.Equal("cell", OfficeDocuments.ReadExcel(restored));
    }

    [Fact]
    public void Restored_powerpoint_document_opens_with_the_same_text()
    {
        var captured = _snapshotter.Capture(OfficeDocuments.PowerPoint("slide"));

        var restored = _snapshotter.Restore(captured.Snapshot, Blobs(captured));

        Assert.Equal("slide", OfficeDocuments.ReadPowerPoint(restored));
    }

    [Theory]
    [MemberData(nameof(Extensions))]
    public void Recapturing_a_restored_package_gives_the_same_snapshot(string extension)
    {
        var captured = _snapshotter.Capture(Create(extension));
        var restored = _snapshotter.Restore(captured.Snapshot, Blobs(captured));

        var again = _snapshotter.Capture(restored);

        Assert.True(captured.Snapshot.HasSameContentAs(again.Snapshot));
        Assert.Equal(captured.Snapshot.Entries.Select(e => e.Hash), again.Snapshot.Entries.Select(e => e.Hash));
    }

    [Fact]
    public void Restore_is_deterministic()
    {
        var captured = _snapshotter.Capture(OfficeDocuments.Word("x"));
        var blobs = Blobs(captured);

        var first = _snapshotter.Restore(captured.Snapshot, blobs);
        var second = _snapshotter.Restore(captured.Snapshot, blobs);

        Assert.Equal(first, second);
    }

    [Fact]
    public void Restore_uses_a_fixed_entry_timestamp()
    {
        var captured = _snapshotter.Capture(Zip(("a.xml", "<a/>"), ("b.xml", "<b/>")));

        var restored = _snapshotter.Restore(captured.Snapshot, Blobs(captured));

        using var archive = new ZipArchive(new MemoryStream(restored));
        // DOS timestamps carry no offset; the wall-clock value is what is stored.
        Assert.All(archive.Entries, e => Assert.Equal(new DateTime(1980, 1, 1, 0, 0, 0), e.LastWriteTime.DateTime));
    }

    [Fact]
    public void Capture_deduplicates_identical_entries_in_the_content_dictionary()
    {
        var package = Zip(("a.xml", "same"), ("b.xml", "same"), ("c.xml", "other"));

        var captured = _snapshotter.Capture(package);

        Assert.Equal(3, captured.Snapshot.Entries.Count);
        Assert.Equal(2, captured.Content.Count);
        Assert.Equal(captured.Snapshot.Entries[0].Hash, captured.Snapshot.Entries[1].Hash);
    }

    [Fact]
    public void Restore_of_deduplicated_entries_writes_each_entry()
    {
        var package = Zip(("a.xml", "same"), ("b.xml", "same"));
        var captured = _snapshotter.Capture(package);

        var restored = _snapshotter.Restore(captured.Snapshot, Blobs(captured));

        Assert.Equal(["a.xml", "b.xml"], EntryNames(restored));
        Assert.Equal("same", EntryText(restored, "b.xml"));
    }

    [Fact]
    public void Capture_skips_directory_entries()
    {
        var package = Zip(("dir/", string.Empty), ("dir/a.xml", "<a/>"), ("empty/", string.Empty));

        var captured = _snapshotter.Capture(package);

        Assert.Equal(["dir/a.xml"], captured.Snapshot.Entries.Select(e => e.Path));
    }

    [Fact]
    public void Capture_of_an_empty_zip_gives_an_empty_snapshot()
    {
        var captured = _snapshotter.Capture(Zip());

        Assert.Empty(captured.Snapshot.Entries);
        Assert.Empty(captured.Content);
    }

    [Fact]
    public void Capture_handles_empty_and_binary_entries()
    {
        var binary = Enumerable.Range(0, 256).Select(i => (byte)i).ToArray();
        using var stream = new MemoryStream();
        using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            archive.CreateEntry("empty.bin").Open().Dispose();
            using var entryStream = archive.CreateEntry("blob.bin").Open();
            entryStream.Write(binary);
        }

        var captured = _snapshotter.Capture(stream.ToArray());
        var restored = _snapshotter.Restore(captured.Snapshot, Blobs(captured));

        Assert.Equal(0, captured.Snapshot.Entries[0].Length);
        Assert.Equal(binary, EntryContents(restored)["blob.bin"]);
        Assert.Empty(EntryContents(restored)["empty.bin"]);
    }

    [Fact]
    public void Capture_preserves_unicode_and_nested_entry_names()
    {
        var package = Zip(("word/ünï/中文.xml", "<a/>"));

        var captured = _snapshotter.Capture(package);
        var restored = _snapshotter.Restore(captured.Snapshot, Blobs(captured));

        Assert.Equal(["word/ünï/中文.xml"], captured.Snapshot.Entries.Select(e => e.Path));
        Assert.Equal(["word/ünï/中文.xml"], EntryNames(restored));
    }

    [Fact]
    public void Plain_parts_have_a_signature_equal_to_their_hash()
    {
        var captured = _snapshotter.Capture(Zip(("word/document.xml", "<doc/>")));

        var entry = Assert.Single(captured.Snapshot.Entries);

        Assert.Equal(entry.Hash, entry.Signature);
    }

    [Fact]
    public void Reformatted_relationship_parts_keep_their_signature_but_change_their_hash()
    {
        var one = Zip(("_rels/.rels", """<Relationships xmlns="x"><Relationship Id="rId1" Type="t" Target="a"/></Relationships>"""));
        var two = Zip(("_rels/.rels", """<?xml version="1.0"?><Relationships xmlns="x">  <Relationship Target="a" Type="t" Id="rId1" /></Relationships>"""));

        var first = _snapshotter.Capture(one).Snapshot.Entries.Single();
        var second = _snapshotter.Capture(two).Snapshot.Entries.Single();

        Assert.NotEqual(first.Hash, second.Hash);
        Assert.Equal(first.Signature, second.Signature);
        Assert.NotEqual(first.Hash, first.Signature);
    }

    [Fact]
    public void Content_types_signature_ignores_unused_defaults()
    {
        const string root = "[Content_Types].xml";
        var one = Zip((root, """<Types xmlns="x"><Default Extension="xml" ContentType="application/xml"/></Types>"""), ("a.xml", "<a/>"));
        var two = Zip((root, """<Types xmlns="x"><Default Extension="png" ContentType="image/png"/><Default Extension="xml" ContentType="application/xml"/></Types>"""), ("a.xml", "<a/>"));

        var first = _snapshotter.Capture(one).Snapshot;
        var second = _snapshotter.Capture(two).Snapshot;

        Assert.True(first.HasSameContentAs(second));
    }

    [Fact]
    public void Restore_throws_MissingBlobException_when_a_blob_is_missing()
    {
        var captured = _snapshotter.Capture(Zip(("a.xml", "<a/>")));

        Assert.Throws<MissingBlobException>(() => _snapshotter.Restore(captured.Snapshot, new Weph.Engine.Domain.Checkpoints.BlobStore()));
    }

    [Fact]
    public void Capture_of_something_that_is_not_a_zip_throws_InvalidDataException()
    {
        Assert.Throws<InvalidDataException>(() => _snapshotter.Capture(Utf8("this is not a zip file at all")));
    }

    [Fact]
    public void Capture_rejects_null()
    {
        Assert.Throws<ArgumentNullException>(() => _snapshotter.Capture(null!));
    }

    [Fact]
    public void Restore_rejects_null_arguments()
    {
        var captured = _snapshotter.Capture(Zip(("a.xml", "<a/>")));

        Assert.Throws<ArgumentNullException>(() => _snapshotter.Restore(null!, Blobs(captured)));
        Assert.Throws<ArgumentNullException>(() => _snapshotter.Restore(captured.Snapshot, null!));
    }
}

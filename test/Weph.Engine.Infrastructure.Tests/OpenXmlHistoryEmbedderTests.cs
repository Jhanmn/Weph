using System.Text.RegularExpressions;
using DocumentFormat.OpenXml.Packaging;
using Weph.Engine.Application.Ports;
using Weph.Engine.Domain.Checkpoints;
using Weph.Engine.Domain.Documents;
using Weph.Engine.Domain.Exceptions;
using Weph.Engine.Infrastructure.Embedding;
using Weph.Engine.Infrastructure.Packaging;
using Weph.Engine.TestSupport;
using static Weph.Engine.Infrastructure.Tests.TestHelpers;

namespace Weph.Engine.Infrastructure.Tests;

public sealed class OpenXmlHistoryEmbedderTests
{
    private readonly HistoryXmlSerializer _serializer = new();
    private readonly ZipPackageSnapshotter _snapshotter = new();
    private readonly OpenXmlHistoryEmbedder _embedder;

    public OpenXmlHistoryEmbedderTests()
    {
        _embedder = new OpenXmlHistoryEmbedder(_serializer);
    }

    public static TheoryData<DocumentKind> Kinds => [DocumentKind.Word, DocumentKind.Excel, DocumentKind.PowerPoint];

    private static byte[] Create(DocumentKind kind, string text = "v1") => kind switch
    {
        DocumentKind.Word => OfficeDocuments.Word(text),
        DocumentKind.Excel => OfficeDocuments.Excel(text),
        DocumentKind.PowerPoint => OfficeDocuments.PowerPoint(text),
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };

    private static string Read(DocumentKind kind, byte[] package) => kind switch
    {
        DocumentKind.Word => OfficeDocuments.ReadWord(package),
        DocumentKind.Excel => OfficeDocuments.ReadExcel(package),
        DocumentKind.PowerPoint => OfficeDocuments.ReadPowerPoint(package),
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };

    private static int HistoryPartCount(byte[] package) =>
        OfficeDocuments.CustomXmlPartUris(package).Count(n => Regex.IsMatch(n, @"^customXml/item\d*\.xml$"));

    // ---------- Extract without history

    [Theory]
    [MemberData(nameof(Kinds))]
    public void Extract_without_history_returns_the_identical_byte_array(DocumentKind kind)
    {
        var package = Create(kind);

        var extracted = _embedder.Extract(package, kind);

        Assert.Same(package, extracted.Content);
        Assert.True(extracted.History.IsEmpty);
        Assert.Equal(0, extracted.EmbeddedLength);
    }

    [Fact]
    public void Extract_does_not_modify_its_input()
    {
        var package = Create(DocumentKind.Word);
        var copy = package.ToArray();
        var embedded = _embedder.Embed(package, DocumentKind.Word, HistoryOf(package));
        var embeddedCopy = embedded.ToArray();

        _embedder.Extract(embedded, DocumentKind.Word);

        Assert.Equal(copy, package);
        Assert.Equal(embeddedCopy, embedded);
    }

    // ---------- Embed → Extract

    [Theory]
    [MemberData(nameof(Kinds))]
    public void Embed_then_extract_roundtrips_the_history(DocumentKind kind)
    {
        var v1 = Create(kind, "first");
        var history = HistoryOf(v1);

        var embedded = _embedder.Embed(v1, kind, history);
        var extracted = _embedder.Extract(embedded, kind);

        Assert.Equal(history.Checkpoints.Select(c => c.Id), extracted.History.Checkpoints.Select(c => c.Id));
        Assert.Equal(history.HeadId, extracted.History.HeadId);
        Assert.Equal(history.Blobs.Count, extracted.History.Blobs.Count);
        Assert.All(history.Blobs.Hashes, h => Assert.Equal(history.Blobs.Get(h), extracted.History.Blobs.Get(h)));
    }

    [Theory]
    [MemberData(nameof(Kinds))]
    public void Embed_then_extract_roundtrips_multiple_checkpoints(DocumentKind kind)
    {
        var history = HistoryOf(Create(kind, "one"), Create(kind, "two"), Create(kind, "three"));

        var embedded = _embedder.Embed(Create(kind, "three"), kind, history);
        var extracted = _embedder.Extract(embedded, kind);

        Assert.Equal(["Version 1", "Version 2", "Version 3"], extracted.History.Checkpoints.Select(c => c.Message));
        Assert.Equal(history.Checkpoints[2].Id, extracted.History.HeadId);
    }

    [Theory]
    [MemberData(nameof(Kinds))]
    public void Extracted_content_keeps_the_document_readable(DocumentKind kind)
    {
        var package = Create(kind, "hello world");

        var embedded = _embedder.Embed(package, kind, HistoryOf(package));
        var content = _embedder.Extract(embedded, kind).Content;

        Assert.Equal("hello world", Read(kind, embedded));
        Assert.Equal("hello world", Read(kind, content));
    }

    [Theory]
    [MemberData(nameof(Kinds))]
    public void Extracted_content_has_no_custom_xml_part(DocumentKind kind)
    {
        var package = Create(kind);
        var embedded = _embedder.Embed(package, kind, HistoryOf(package));

        var content = _embedder.Extract(embedded, kind).Content;

        Assert.NotEmpty(OfficeDocuments.CustomXmlPartUris(embedded));
        Assert.Empty(OfficeDocuments.CustomXmlPartUris(content));
    }

    [Theory]
    [MemberData(nameof(Kinds))]
    public void Extracted_content_is_semantically_identical_to_the_original(DocumentKind kind)
    {
        var package = Create(kind);
        var original = _snapshotter.Capture(package).Snapshot;

        var embedded = _embedder.Embed(package, kind, HistoryOf(package));
        var content = _embedder.Extract(embedded, kind).Content;

        Assert.True(original.HasSameContentAs(_snapshotter.Capture(content).Snapshot));
    }

    [Theory]
    [MemberData(nameof(Kinds))]
    public void Embedding_only_adds_custom_xml_parts_to_the_package(DocumentKind kind)
    {
        var package = Create(kind);

        var embedded = _embedder.Embed(package, kind, HistoryOf(package));

        var before = EntryNames(package);
        var added = EntryNames(embedded).Except(before).ToList();
        Assert.Contains(added, n => Regex.IsMatch(n, @"^customXml/item\d*\.xml$"));
        Assert.Contains(added, n => Regex.IsMatch(n, @"^customXml/itemProps\d*\.xml$"));
        Assert.All(added, name => Assert.StartsWith("customXml/", name));
    }

    [Theory]
    [MemberData(nameof(Kinds))]
    public void Embedded_document_is_a_valid_office_package(DocumentKind kind)
    {
        var package = Create(kind);

        var embedded = _embedder.Embed(package, kind, HistoryOf(package));

        var extension = kind switch
        {
            DocumentKind.Word => ".docx",
            DocumentKind.Excel => ".xlsx",
            _ => ".pptx",
        };
        using var document = OfficeDocuments.Open(embedded, extension);
        Assert.NotNull(document);
    }

    [Fact]
    public void Extract_reports_the_size_of_the_embedded_history()
    {
        var package = Create(DocumentKind.Word);
        var history = HistoryOf(package);
        var embedded = _embedder.Embed(package, DocumentKind.Word, history);

        var extracted = _embedder.Extract(embedded, DocumentKind.Word);

        Assert.Equal(_serializer.Serialize(history).Length, extracted.EmbeddedLength);
    }

    [Fact]
    public void Item_properties_part_references_the_history_namespace()
    {
        var package = Create(DocumentKind.Word);

        var embedded = _embedder.Embed(package, DocumentKind.Word, HistoryOf(package));

        var props = EntryText(embedded, EntryNames(embedded).Single(n => Regex.IsMatch(n, @"^customXml/itemProps\d*\.xml$")));
        Assert.Contains("datastoreItem", props);
        Assert.Contains(HistoryXmlSerializer.Namespace, props);
        Assert.Contains("itemID", props);
    }

    [Fact]
    public void Embedding_an_empty_history_roundtrips()
    {
        var package = Create(DocumentKind.Word);

        var embedded = _embedder.Embed(package, DocumentKind.Word, new CheckpointHistory());
        var extracted = _embedder.Extract(embedded, DocumentKind.Word);

        Assert.True(extracted.History.IsEmpty);
        Assert.True(extracted.EmbeddedLength > 0);
        Assert.Empty(OfficeDocuments.CustomXmlPartUris(extracted.Content));
    }

    [Fact]
    public void Embed_does_not_modify_its_input()
    {
        var package = Create(DocumentKind.Excel);
        var copy = package.ToArray();

        _embedder.Embed(package, DocumentKind.Excel, HistoryOf(package));

        Assert.Equal(copy, package);
    }

    // ---------- Re-embedding

    [Theory]
    [MemberData(nameof(Kinds))]
    public void Embedding_twice_keeps_exactly_one_history_part(DocumentKind kind)
    {
        var package = Create(kind);
        var first = _embedder.Embed(package, kind, HistoryOf(package));

        var second = _embedder.Embed(first, kind, HistoryOf(package, Create(kind, "v2")));

        Assert.Equal(1, HistoryPartCount(second));
        var extracted = _embedder.Extract(second, kind);
        Assert.Equal(2, extracted.History.Checkpoints.Count);
    }

    [Theory]
    [MemberData(nameof(Kinds))]
    public void Embedding_repeatedly_never_accumulates_parts(DocumentKind kind)
    {
        var package = Create(kind);
        var current = package;
        for (var i = 0; i < 4; i++)
        {
            current = _embedder.Embed(current, kind, HistoryOf(package));
        }

        Assert.Equal(1, HistoryPartCount(current));
        Assert.Equal(
            1,
            EntryNames(current).Count(n => n.StartsWith("customXml/itemProps", StringComparison.Ordinal)));
    }

    [Fact]
    public void Extract_and_embed_cycle_keeps_working_content_stable()
    {
        var package = Create(DocumentKind.Word, "stable");
        var snapshot = _snapshotter.Capture(package).Snapshot;
        var current = _embedder.Embed(package, DocumentKind.Word, HistoryOf(package));

        for (var i = 0; i < 3; i++)
        {
            var extracted = _embedder.Extract(current, DocumentKind.Word);
            Assert.True(snapshot.HasSameContentAs(_snapshotter.Capture(extracted.Content).Snapshot));
            current = _embedder.Embed(extracted.Content, DocumentKind.Word, extracted.History);
        }

        Assert.Equal("stable", OfficeDocuments.ReadWord(current));
    }

    [Fact]
    public void Embedded_content_can_be_edited_and_still_yields_the_history()
    {
        var package = Create(DocumentKind.Word, "v1");
        var history = HistoryOf(package);
        var embedded = _embedder.Embed(package, DocumentKind.Word, history);

        var edited = OfficeDocuments.EditWord(embedded, "v2");
        var extracted = _embedder.Extract(edited, DocumentKind.Word);

        Assert.Equal(history.HeadId, extracted.History.HeadId);
        Assert.Equal("v2", OfficeDocuments.ReadWord(extracted.Content));
    }

    // ---------- Foreign custom XML parts

    private static byte[] AddForeignCustomXml(byte[] package, string xml)
    {
        using var stream = new MemoryStream();
        stream.Write(package);
        using (var document = WordprocessingDocument.Open(stream, true))
        {
            var part = document.MainDocumentPart!.AddNewPart<CustomXmlPart>("application/xml");
            using var partStream = part.GetStream(FileMode.Create, FileAccess.Write);
            partStream.Write(Utf8(xml));
        }

        return stream.ToArray();
    }

    private static IReadOnlyList<string> CustomXmlPayloads(byte[] package)
    {
        using var stream = new MemoryStream(package);
        using var document = WordprocessingDocument.Open(stream, false);
        return [.. document.MainDocumentPart!.GetPartsOfType<CustomXmlPart>().Select(p =>
        {
            using var reader = new StreamReader(p.GetStream());
            return reader.ReadToEnd();
        })];
    }

    [Fact]
    public void Foreign_custom_xml_parts_survive_embedding()
    {
        var withForeign = AddForeignCustomXml(Create(DocumentKind.Word), "<crm xmlns=\"urn:crm\"><id>42</id></crm>");

        var embedded = _embedder.Embed(withForeign, DocumentKind.Word, HistoryOf(withForeign));

        Assert.Equal(2, HistoryPartCount(embedded));
        Assert.Contains(CustomXmlPayloads(embedded), p => p.Contains("<id>42</id>", StringComparison.Ordinal));
    }

    [Fact]
    public void Foreign_custom_xml_parts_are_not_taken_for_the_history()
    {
        var withForeign = AddForeignCustomXml(Create(DocumentKind.Word), "<crm xmlns=\"urn:crm\"/>");

        var extracted = _embedder.Extract(withForeign, DocumentKind.Word);

        Assert.Same(withForeign, extracted.Content);
        Assert.True(extracted.History.IsEmpty);
    }

    [Fact]
    public void Foreign_custom_xml_parts_survive_extraction_and_repeated_embedding()
    {
        var withForeign = AddForeignCustomXml(Create(DocumentKind.Word), "<crm xmlns=\"urn:crm\"><id>42</id></crm>");
        var history = HistoryOf(withForeign);
        var embedded = _embedder.Embed(withForeign, DocumentKind.Word, history);

        var extracted = _embedder.Extract(embedded, DocumentKind.Word);
        var again = _embedder.Embed(extracted.Content, DocumentKind.Word, extracted.History);
        var again2 = _embedder.Embed(again, DocumentKind.Word, extracted.History);

        Assert.Equal(1, HistoryPartCount(extracted.Content));
        Assert.Contains(CustomXmlPayloads(extracted.Content), p => p.Contains("<id>42</id>", StringComparison.Ordinal));
        Assert.Equal(2, HistoryPartCount(again2));
        Assert.Single(CustomXmlPayloads(again2), p => p.Contains("<id>42</id>", StringComparison.Ordinal));
        Assert.Equal(history.HeadId, _embedder.Extract(again2, DocumentKind.Word).History.HeadId);
    }

    // ---------- Failure modes

    [Fact]
    public void Extract_of_a_history_from_a_newer_weph_throws_CorruptHistoryException()
    {
        var package = Create(DocumentKind.Word);
        var newer = AddForeignCustomXml(package, $"<history xmlns=\"{HistoryXmlSerializer.Namespace}\" formatVersion=\"99\"/>");

        Assert.Throws<CorruptHistoryException>(() => _embedder.Extract(newer, DocumentKind.Word));
    }

    [Fact]
    public void Extract_of_a_damaged_history_throws_CorruptHistoryException()
    {
        var package = Create(DocumentKind.Word);
        var damaged = AddForeignCustomXml(package, $"<history xmlns=\"{HistoryXmlSerializer.Namespace}\" formatVersion=\"1\"><blobs><blob hash=\"nope\"/></blobs></history>");

        Assert.Throws<CorruptHistoryException>(() => _embedder.Extract(damaged, DocumentKind.Word));
    }

    [Fact]
    public void Extract_of_bytes_that_are_not_a_package_throws_a_non_weph_exception()
    {
        var exception = Record.Exception(() => _embedder.Extract(Utf8("not a zip"), DocumentKind.Word));

        Assert.NotNull(exception);
        Assert.IsNotAssignableFrom<WephException>(exception);
    }

    [Fact]
    public void Null_arguments_are_rejected()
    {
        var package = Create(DocumentKind.Word);

        Assert.Throws<ArgumentNullException>(() => _embedder.Extract(null!, DocumentKind.Word));
        Assert.Throws<ArgumentNullException>(() => _embedder.Embed(null!, DocumentKind.Word, new CheckpointHistory()));
        Assert.Throws<ArgumentNullException>(() => _embedder.Embed(package, DocumentKind.Word, null!));
    }

    [Fact]
    public void Embedder_implements_the_application_port()
    {
        Assert.IsAssignableFrom<IHistoryEmbedder>(_embedder);
    }
}

using System.Text;
using Weph.Engine.Domain.Checkpoints;
using Weph.Engine.Domain.Exceptions;
using Weph.Engine.Domain.Packages;
using Weph.Engine.Infrastructure.Embedding;
using static Weph.Engine.Infrastructure.Tests.TestHelpers;

namespace Weph.Engine.Infrastructure.Tests;

public sealed class HistoryXmlSerializerTests
{
    private static readonly DateTimeOffset T0 = new(2026, 4, 5, 6, 7, 8, TimeSpan.FromHours(2));

    private readonly HistoryXmlSerializer _serializer = new();

    private static MemoryStream Stream(byte[] bytes) => new(bytes);

    private static MemoryStream Stream(string text) => new(Utf8(text));

    private CheckpointHistory Roundtrip(CheckpointHistory history) => _serializer.Deserialize(Stream(_serializer.Serialize(history)));

    private static string Text(byte[] xml) => Encoding.UTF8.GetString(xml);

    private static CheckpointHistory Commit(
        CheckpointHistory history,
        string message,
        DateTimeOffset at,
        params (string Path, byte[] Content)[] parts)
    {
        var entries = parts.Select(p =>
        {
            var hash = ContentHash.Compute(p.Content);
            return new PackageEntry(p.Path, hash, hash, p.Content.Length);
        });
        var content = parts.Select(p => p.Content).DistinctBy(c => ContentHash.Compute(c))
            .ToDictionary(c => ContentHash.Compute(c));
        history.Commit(new Snapshot(entries), content, message, "tester", at);
        return history;
    }

    private static CheckpointHistory SimpleHistory(string message = "First")
    {
        var history = new CheckpointHistory();
        return Commit(history, message, T0, ("a.xml", Utf8("<a/>")));
    }

    // ---------- Roundtrip

    [Fact]
    public void Empty_history_roundtrips()
    {
        var copy = Roundtrip(new CheckpointHistory());

        Assert.True(copy.IsEmpty);
        Assert.Null(copy.HeadId);
        Assert.Equal(0, copy.Blobs.Count);
    }

    [Fact]
    public void Checkpoints_roundtrip_with_all_fields_and_parent_links()
    {
        var history = new CheckpointHistory();
        Commit(history, "First", T0, ("a.xml", Utf8("1")), ("b.xml", Utf8("2")));
        Commit(history, "Second", T0.AddMinutes(1), ("a.xml", Utf8("1")), ("b.xml", Utf8("22")));
        Commit(history, "Third", T0.AddMinutes(2), ("a.xml", Utf8("11")), ("b.xml", Utf8("22")), ("c.xml", Utf8("3")));

        var copy = Roundtrip(history);

        Assert.Equal(3, copy.Checkpoints.Count);
        for (var i = 0; i < 3; i++)
        {
            var expected = history.Checkpoints[i];
            var actual = copy.Checkpoints[i];
            Assert.Equal(expected.Id, actual.Id);
            Assert.Equal(expected.ParentId, actual.ParentId);
            Assert.Equal(expected.Message, actual.Message);
            Assert.Equal(expected.Author, actual.Author);
            Assert.Equal(expected.CreatedAt, actual.CreatedAt);
            Assert.Equal(expected.CreatedAt.Offset, actual.CreatedAt.Offset);
            Assert.Equal(expected.Snapshot.Entries, actual.Snapshot.Entries);
            Assert.True(expected.Snapshot.HasSameContentAs(actual.Snapshot));
        }

        Assert.Null(copy.Checkpoints[0].ParentId);
        Assert.Equal(history.Checkpoints[0].Id, copy.Checkpoints[1].ParentId);
        Assert.Equal(history.Checkpoints[1].Id, copy.Checkpoints[2].ParentId);
    }

    [Fact]
    public void Head_roundtrips_even_when_it_is_not_the_newest_checkpoint()
    {
        var history = new CheckpointHistory();
        Commit(history, "First", T0, ("a.xml", Utf8("1")));
        Commit(history, "Second", T0.AddMinutes(1), ("a.xml", Utf8("2")));
        history.MoveHead(history.Checkpoints[0].Id);

        var copy = Roundtrip(history);

        Assert.Equal(history.Checkpoints[0].Id, copy.HeadId);
    }

    [Fact]
    public void Blobs_roundtrip_byte_for_byte()
    {
        var history = SimpleHistory();

        var copy = Roundtrip(history);

        Assert.Equal(history.Blobs.Hashes.Order(), copy.Blobs.Hashes.Order());
        Assert.All(history.Blobs.Hashes, h => Assert.Equal(history.Blobs.Get(h), copy.Blobs.Get(h)));
    }

    [Fact]
    public void Signature_that_differs_from_the_hash_roundtrips()
    {
        var content = Utf8("<rels/>");
        var hash = ContentHash.Compute(content);
        var signature = ContentHash.Compute(Utf8("canonical"));
        var history = new CheckpointHistory();
        history.Commit(
            new Snapshot([new PackageEntry("_rels/.rels", hash, signature, content.Length)]),
            new Dictionary<ContentHash, byte[]> { [hash] = content },
            "m",
            "a",
            T0);

        var copy = Roundtrip(history);

        var entry = Assert.Single(copy.Checkpoints[0].Snapshot.Entries);
        Assert.Equal(hash, entry.Hash);
        Assert.Equal(signature, entry.Signature);
    }

    [Fact]
    public void Signature_is_only_written_when_it_differs_from_the_hash()
    {
        var xml = Text(_serializer.Serialize(SimpleHistory()));

        Assert.DoesNotContain("signature=", xml);
    }

    [Fact]
    public void Signature_attribute_is_written_when_it_differs()
    {
        var content = Utf8("<rels/>");
        var hash = ContentHash.Compute(content);
        var history = new CheckpointHistory();
        history.Commit(
            new Snapshot([new PackageEntry("_rels/.rels", hash, ContentHash.Compute(Utf8("x")), content.Length)]),
            new Dictionary<ContentHash, byte[]> { [hash] = content },
            "m",
            "a",
            T0);

        Assert.Contains("signature=", Text(_serializer.Serialize(history)));
    }

    [Theory]
    [InlineData("Plain message")]
    [InlineData("Zeile 1\nZeile 2\n\nZeile 4")]
    [InlineData("Umlaute äöüß – 日本語 – 😀 – ñ")]
    [InlineData("Markup <b>&amp; \"quotes\" 'single' ]]> <![CDATA[x]]>")]
    [InlineData("Tabs\tinside")]
    public void Messages_roundtrip(string message)
    {
        var copy = Roundtrip(SimpleHistory(message));

        Assert.Equal(message, copy.Checkpoints[0].Message);
    }

    [Fact]
    public void Message_with_xml_illegal_control_characters_can_still_be_serialized()
    {
        var copy = Roundtrip(SimpleHistory("bad \u0001 char"));

        Assert.Contains("bad", copy.Checkpoints[0].Message);
    }

    [Fact]
    public void Windows_line_endings_in_messages_survive_up_to_newline_normalization()
    {
        var copy = Roundtrip(SimpleHistory("one\r\ntwo"));

        // XML normalizes line endings, so CRLF may come back as LF; the text itself must be intact.
        Assert.Equal("onetwo", copy.Checkpoints[0].Message.Replace("\r", string.Empty).Replace("\n", string.Empty));
        Assert.Equal(2, copy.Checkpoints[0].Message.Split('\n').Length);
    }

    [Fact]
    public void Author_with_special_characters_roundtrips()
    {
        var history = new CheckpointHistory();
        history.Commit(
            new Snapshot([new PackageEntry("a.xml", ContentHash.Compute(Utf8("1")), ContentHash.Compute(Utf8("1")), 1)]),
            new Dictionary<ContentHash, byte[]> { [ContentHash.Compute(Utf8("1"))] = Utf8("1") },
            "m",
            "Jürgen \"JB\" <b@x.de> & Co",
            T0);

        Assert.Equal("Jürgen \"JB\" <b@x.de> & Co", Roundtrip(history).Checkpoints[0].Author);
    }

    [Fact]
    public void Entry_paths_with_unicode_and_spaces_roundtrip()
    {
        var history = new CheckpointHistory();
        Commit(history, "m", T0, ("word/media/bild mit leerzeichen & äö.png", Utf8("png")));

        Assert.Equal("word/media/bild mit leerzeichen & äö.png", Roundtrip(history).Checkpoints[0].Snapshot.Entries[0].Path);
    }

    [Fact]
    public void Entry_order_is_preserved()
    {
        var history = new CheckpointHistory();
        Commit(history, "m", T0, ("z.xml", Utf8("1")), ("a.xml", Utf8("2")), ("m.xml", Utf8("3")));

        var copy = Roundtrip(history);

        Assert.Equal(["z.xml", "a.xml", "m.xml"], copy.Checkpoints[0].Snapshot.Entries.Select(e => e.Path));
    }

    [Fact]
    public void Shared_blobs_are_serialized_once()
    {
        var history = new CheckpointHistory();
        Commit(history, "First", T0, ("a.xml", Utf8("shared")), ("b.xml", Utf8("v1")));
        Commit(history, "Second", T0.AddMinutes(1), ("a.xml", Utf8("shared")), ("b.xml", Utf8("v2")));

        var xml = Text(_serializer.Serialize(history));

        Assert.Equal(3, xml.Split("<blob ", StringSplitOptions.None).Length - 1);
        Assert.Equal(3, Roundtrip(history).Blobs.Count);
    }

    // ---------- Compression

    [Fact]
    public void Compressible_blobs_are_brotli_compressed()
    {
        var content = Encoding.ASCII.GetBytes(new string('a', 20_000));
        var history = new CheckpointHistory();
        Commit(history, "m", T0, ("big.xml", content));

        var xml = _serializer.Serialize(history);

        Assert.Contains("encoding=\"brotli\"", Text(xml));
        Assert.True(xml.Length < content.Length / 10, $"serialized size {xml.Length} should be far below {content.Length}");
        Assert.Equal(content, Roundtrip(history).Blobs.Get(ContentHash.Compute(content)));
    }

    [Fact]
    public void Incompressible_blobs_are_stored_raw()
    {
        var content = new byte[4096];
        new Random(42).NextBytes(content);
        var history = new CheckpointHistory();
        Commit(history, "m", T0, ("random.bin", content));

        var xml = _serializer.Serialize(history);

        Assert.Contains("encoding=\"raw\"", Text(xml));
        Assert.DoesNotContain("brotli", Text(xml));
        Assert.Equal(content, Roundtrip(history).Blobs.Get(ContentHash.Compute(content)));
    }

    [Fact]
    public void Empty_blobs_roundtrip()
    {
        var history = new CheckpointHistory();
        Commit(history, "m", T0, ("empty.xml", []));

        var copy = Roundtrip(history);

        Assert.Empty(copy.Blobs.Get(ContentHash.Compute([])));
        Assert.Equal(0, copy.Checkpoints[0].Snapshot.Entries[0].Length);
    }

    [Fact]
    public void Mixed_compressible_and_incompressible_blobs_roundtrip()
    {
        var random = new byte[2048];
        new Random(7).NextBytes(random);
        var text = Utf8(string.Concat(Enumerable.Repeat("<w:p>hello world</w:p>", 500)));
        var history = new CheckpointHistory();
        Commit(history, "m", T0, ("a.xml", text), ("b.bin", random), ("c.xml", Utf8("tiny")));

        var copy = Roundtrip(history);

        Assert.Equal(text, copy.Blobs.Get(ContentHash.Compute(text)));
        Assert.Equal(random, copy.Blobs.Get(ContentHash.Compute(random)));
        Assert.Equal(Utf8("tiny"), copy.Blobs.Get(ContentHash.Compute(Utf8("tiny"))));
    }

    // ---------- Format

    [Fact]
    public void Output_is_utf8_xml_without_a_byte_order_mark()
    {
        var bytes = _serializer.Serialize(SimpleHistory());

        Assert.Equal((byte)'<', bytes[0]);
        Assert.StartsWith("<?xml", Text(bytes));
    }

    [Fact]
    public void Root_element_has_namespace_format_version_and_head()
    {
        var history = SimpleHistory();

        var xml = Text(_serializer.Serialize(history));

        Assert.Contains($"xmlns=\"{HistoryXmlSerializer.Namespace}\"", xml);
        Assert.Contains("formatVersion=\"1\"", xml);
        Assert.Contains($"head=\"{history.HeadId}\"", xml);
        Assert.Contains("generator=\"Weph\"", xml);
    }

    [Fact]
    public void Empty_history_has_no_head_attribute()
    {
        Assert.DoesNotContain("head=", Text(_serializer.Serialize(new CheckpointHistory())));
    }

    [Fact]
    public void Serialization_is_deterministic()
    {
        var history = new CheckpointHistory();
        Commit(history, "First", T0, ("a.xml", Utf8("1")), ("b.xml", Utf8("2")), ("c.xml", Utf8("3")));

        Assert.Equal(_serializer.Serialize(history), _serializer.Serialize(history));
    }

    [Fact]
    public void Serialize_rejects_null()
    {
        Assert.Throws<ArgumentNullException>(() => _serializer.Serialize(null!));
    }

    [Fact]
    public void Deserialize_rejects_null()
    {
        Assert.Throws<ArgumentNullException>(() => _serializer.Deserialize(null!));
    }

    // ---------- IsHistory

    [Fact]
    public void IsHistory_recognizes_serialized_histories()
    {
        using var stream = Stream(_serializer.Serialize(SimpleHistory()));

        Assert.True(HistoryXmlSerializer.IsHistory(stream));
    }

    [Fact]
    public void IsHistory_recognizes_an_empty_history()
    {
        using var stream = Stream(_serializer.Serialize(new CheckpointHistory()));

        Assert.True(HistoryXmlSerializer.IsHistory(stream));
    }

    [Theory]
    [InlineData("<history xmlns=\"urn:other\"/>")]
    [InlineData("<history/>")]
    [InlineData("<other xmlns=\"urn:weph:history:v1\"/>")]
    [InlineData("<customer><history xmlns=\"urn:weph:history:v1\"/></customer>")]
    [InlineData("not xml at all")]
    [InlineData("<history xmlns=\"urn:weph:history:v1\"")]
    [InlineData("")]
    public void IsHistory_is_false_for_everything_else(string content)
    {
        using var stream = Stream(content);

        Assert.False(HistoryXmlSerializer.IsHistory(stream));
    }

    [Fact]
    public void IsHistory_is_true_for_a_root_with_the_right_name_even_if_the_rest_is_broken()
    {
        // It is only a cheap root-element check.
        using var stream = Stream("<history xmlns=\"urn:weph:history:v1\" formatVersion=\"99\"><junk/></history>");

        Assert.True(HistoryXmlSerializer.IsHistory(stream));
    }

    [Fact]
    public void IsHistory_rejects_null()
    {
        Assert.Throws<ArgumentNullException>(() => HistoryXmlSerializer.IsHistory(null!));
    }

    // ---------- Rejecting bad input

    private const string Ns = "urn:weph:history:v1";

    private CorruptHistoryException Corrupt(string xml) =>
        Assert.Throws<CorruptHistoryException>(() => _serializer.Deserialize(Stream(xml)));

    [Fact]
    public void Newer_format_version_is_rejected()
    {
        var exception = Corrupt($"<history xmlns=\"{Ns}\" formatVersion=\"2\"/>");

        Assert.Contains("newer version", exception.Message);
    }

    [Fact]
    public void Current_and_older_format_versions_are_accepted()
    {
        Assert.True(_serializer.Deserialize(Stream($"<history xmlns=\"{Ns}\" formatVersion=\"1\"/>")).IsEmpty);
        Assert.True(_serializer.Deserialize(Stream($"<history xmlns=\"{Ns}\" formatVersion=\"0\"/>")).IsEmpty);
        Assert.True(_serializer.Deserialize(Stream($"<history xmlns=\"{Ns}\"/>")).IsEmpty);
    }

    [Fact]
    public void Garbage_is_rejected_as_corrupt()
    {
        Corrupt("this is definitely not xml");
        Corrupt(string.Empty);
        Corrupt($"<history xmlns=\"{Ns}\"");
    }

    [Fact]
    public void Binary_garbage_is_rejected_as_corrupt()
    {
        var bytes = new byte[512];
        new Random(1).NextBytes(bytes);

        Assert.Throws<CorruptHistoryException>(() => _serializer.Deserialize(Stream(bytes)));
    }

    [Fact]
    public void Xml_that_is_not_a_history_is_rejected()
    {
        Corrupt("<other/>");
        Corrupt("<history/>");
        Corrupt("<history xmlns=\"urn:something:else\"/>");
    }

    [Fact]
    public void Dtd_is_prohibited()
    {
        Corrupt($"<!DOCTYPE history [<!ENTITY x \"y\">]><history xmlns=\"{Ns}\"/>");
    }

    [Fact]
    public void Blob_with_a_mismatching_hash_is_rejected()
    {
        var history = SimpleHistory();
        var xml = Text(_serializer.Serialize(history));
        var hash = history.Blobs.Hashes.Single().Value;
        var tampered = xml.Replace($"<blob hash=\"{hash}\"", $"<blob hash=\"{new string('0', 64)}\"", StringComparison.Ordinal);

        Corrupt(tampered);
    }

    [Fact]
    public void Blob_with_a_wrong_length_is_rejected()
    {
        var xml = Text(_serializer.Serialize(SimpleHistory()));
        var tampered = xml.Replace("<blob ", "<blob zzz=\"1\" ", StringComparison.Ordinal)
            .Replace("length=\"4\" encoding=\"raw\"", "length=\"999\" encoding=\"raw\"", StringComparison.Ordinal);

        Assert.NotEqual(xml, tampered);
        Corrupt(tampered);
    }

    [Fact]
    public void Blob_with_an_unknown_encoding_is_rejected()
    {
        var xml = Text(_serializer.Serialize(SimpleHistory())).Replace("encoding=\"raw\"", "encoding=\"rot13\"", StringComparison.Ordinal);

        Corrupt(xml);
    }

    [Fact]
    public void Blob_with_invalid_base64_is_rejected()
    {
        var content = Utf8("<a/>");
        var hash = ContentHash.Compute(content);

        Corrupt($"<history xmlns=\"{Ns}\" formatVersion=\"1\"><blobs><blob hash=\"{hash}\" length=\"4\" encoding=\"raw\">***not base64***</blob></blobs></history>");
    }

    [Fact]
    public void Blob_with_corrupt_brotli_data_is_rejected()
    {
        var content = Utf8("<a/>");
        var hash = ContentHash.Compute(content);
        var payload = Convert.ToBase64String(new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 });

        Corrupt($"<history xmlns=\"{Ns}\" formatVersion=\"1\"><blobs><blob hash=\"{hash}\" length=\"4\" encoding=\"brotli\">{payload}</blob></blobs></history>");
    }

    [Fact]
    public void Blob_with_an_invalid_hash_is_rejected()
    {
        Corrupt($"<history xmlns=\"{Ns}\" formatVersion=\"1\"><blobs><blob hash=\"xyz\" length=\"0\" encoding=\"raw\"></blob></blobs></history>");
    }

    [Fact]
    public void Blob_without_a_hash_is_rejected()
    {
        Corrupt($"<history xmlns=\"{Ns}\" formatVersion=\"1\"><blobs><blob length=\"0\"/></blobs></history>");
    }

    [Fact]
    public void Checkpoint_without_an_id_is_rejected()
    {
        Corrupt($"<history xmlns=\"{Ns}\" formatVersion=\"1\"><checkpoints><checkpoint createdAt=\"2026-01-01T00:00:00Z\"><message>m</message></checkpoint></checkpoints></history>");
    }

    [Fact]
    public void Checkpoint_with_an_invalid_id_or_date_is_rejected()
    {
        Corrupt($"<history xmlns=\"{Ns}\" formatVersion=\"1\"><checkpoints><checkpoint id=\"nope\" createdAt=\"2026-01-01T00:00:00Z\"><message>m</message></checkpoint></checkpoints></history>");
        Corrupt($"<history xmlns=\"{Ns}\" formatVersion=\"1\"><checkpoints><checkpoint id=\"{Guid.NewGuid()}\" createdAt=\"yesterday\"><message>m</message></checkpoint></checkpoints></history>");
    }

    [Fact]
    public void Checkpoint_with_an_empty_message_is_rejected()
    {
        Corrupt($"<history xmlns=\"{Ns}\" formatVersion=\"1\"><checkpoints><checkpoint id=\"{Guid.NewGuid()}\" createdAt=\"2026-01-01T00:00:00Z\"><message> </message></checkpoint></checkpoints></history>");
    }

    [Fact]
    public void Unknown_head_is_rejected()
    {
        var xml = Text(_serializer.Serialize(SimpleHistory()));
        var head = xml.Split("head=\"")[1][..36];

        var tampered = xml.Replace($"head=\"{head}\"", $"head=\"{Guid.NewGuid()}\"", StringComparison.Ordinal);

        Assert.NotEqual(xml, tampered);
        Corrupt(tampered);
    }

    [Fact]
    public void Checkpoints_without_a_head_are_rejected()
    {
        var xml = Text(_serializer.Serialize(SimpleHistory()));
        var headAttribute = xml.Split("head=\"")[1][..36];
        var tampered = xml.Replace($" head=\"{headAttribute}\"", string.Empty, StringComparison.Ordinal);

        Assert.NotEqual(xml, tampered);
        Corrupt(tampered);
    }

    [Fact]
    public void Duplicate_checkpoint_ids_are_rejected()
    {
        var id = Guid.NewGuid();
        var checkpoint = $"<checkpoint id=\"{id}\" createdAt=\"2026-01-01T00:00:00Z\"><message>m</message><entries/></checkpoint>";

        Corrupt($"<history xmlns=\"{Ns}\" formatVersion=\"1\" head=\"{id}\"><checkpoints>{checkpoint}{checkpoint}</checkpoints></history>");
    }

    [Fact]
    public void Checkpoint_referencing_a_missing_blob_is_rejected_as_missing_blob()
    {
        var hash = ContentHash.Compute(Utf8("not stored"));
        var id = Guid.NewGuid();
        var xml = $"<history xmlns=\"{Ns}\" formatVersion=\"1\" head=\"{id}\"><checkpoints>" +
                  $"<checkpoint id=\"{id}\" createdAt=\"2026-01-01T00:00:00Z\"><message>m</message><entries><entry path=\"a.xml\" hash=\"{hash}\" length=\"10\"/></entries></checkpoint>" +
                  "</checkpoints></history>";

        Assert.Throws<MissingBlobException>(() => _serializer.Deserialize(Stream(xml)));
    }

    [Fact]
    public void Entry_with_a_non_numeric_length_is_rejected()
    {
        var hash = ContentHash.Compute(Utf8("x"));
        var id = Guid.NewGuid();
        var xml = $"<history xmlns=\"{Ns}\" formatVersion=\"1\" head=\"{id}\"><checkpoints>" +
                  $"<checkpoint id=\"{id}\" createdAt=\"2026-01-01T00:00:00Z\"><message>m</message><entries><entry path=\"a.xml\" hash=\"{hash}\" length=\"many\"/></entries></checkpoint>" +
                  "</checkpoints></history>";

        Corrupt(xml);
    }

    [Fact]
    public void Non_numeric_format_version_is_reported_as_corrupt_history()
    {
        Corrupt($"<history xmlns=\"{Ns}\" formatVersion=\"one\"/>");
    }

    [Fact]
    public void Unknown_elements_and_attributes_are_ignored()
    {
        var xml = Text(_serializer.Serialize(SimpleHistory()))
            .Replace("<blobs>", "<extra a=\"b\"/><blobs>", StringComparison.Ordinal)
            .Replace("generator=\"Weph\"", "generator=\"Weph\" future=\"yes\"", StringComparison.Ordinal);

        var copy = _serializer.Deserialize(Stream(xml));

        Assert.Single(copy.Checkpoints);
    }
}

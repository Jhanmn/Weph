using Weph.Engine.Domain.Packages;
using Weph.Engine.Infrastructure.Packaging;
using static Weph.Engine.Infrastructure.Tests.TestHelpers;

namespace Weph.Engine.Infrastructure.Tests;

public sealed class PackageCanonicalizerTests
{
    private const string RelsNs = "http://schemas.openxmlformats.org/package/2006/relationships";
    private const string TypesNs = "http://schemas.openxmlformats.org/package/2006/content-types";

    private static ContentHash Rels(string xml) => PackageCanonicalizer.RelationshipSignature(Utf8(xml));

    private static ContentHash Types(string xml, params string[] parts) =>
        PackageCanonicalizer.ContentTypesSignature(Utf8(xml), parts);

    private static string RelsDoc(params string[] relationships) =>
        $"""<Relationships xmlns="{RelsNs}">{string.Concat(relationships)}</Relationships>""";

    private static string TypesDoc(params string[] children) =>
        $"""<Types xmlns="{TypesNs}">{string.Concat(children)}</Types>""";

    // ---------- IsRelationshipPart

    [Theory]
    [InlineData("_rels/.rels", true)]
    [InlineData("word/_rels/document.xml.rels", true)]
    [InlineData("ppt/slides/_rels/slide1.xml.rels", true)]
    [InlineData("WORD/_RELS/DOCUMENT.XML.RELS", true)]
    [InlineData("word/document.xml", false)]
    [InlineData("_rels/readme.txt", false)]
    [InlineData("word/rels/document.xml.rels", false)]
    [InlineData("document.xml.rels", false)]
    [InlineData("[Content_Types].xml", false)]
    public void IsRelationshipPart_recognizes_relationship_parts(string path, bool expected)
    {
        Assert.Equal(expected, PackageCanonicalizer.IsRelationshipPart(path));
    }

    // ---------- Relationship signatures

    [Fact]
    public void Relationship_order_does_not_matter()
    {
        var one = RelsDoc("""<Relationship Id="rId1" Type="t1" Target="a.xml"/>""", """<Relationship Id="rId2" Type="t2" Target="b.xml"/>""");
        var two = RelsDoc("""<Relationship Id="rId2" Type="t2" Target="b.xml"/>""", """<Relationship Id="rId1" Type="t1" Target="a.xml"/>""");

        Assert.Equal(Rels(one), Rels(two));
    }

    [Fact]
    public void Reformatting_does_not_change_the_relationship_signature()
    {
        var compact = RelsDoc("""<Relationship Id="rId1" Type="t1" Target="a.xml"/>""");
        var pretty = $"""
            <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
            <Relationships xmlns="{RelsNs}">
                <!-- a comment -->
                <Relationship   Target="a.xml"
                                Type="t1"
                                Id="rId1"   ></Relationship>
            </Relationships>
            """;

        Assert.Equal(Rels(compact), Rels(pretty));
    }

    [Fact]
    public void Namespace_prefixes_do_not_matter_for_relationships()
    {
        var prefixed = $"""<r:Relationships xmlns:r="{RelsNs}"><r:Relationship Id="rId1" Type="t" Target="a"/></r:Relationships>""";

        Assert.Equal(Rels(RelsDoc("""<Relationship Id="rId1" Type="t" Target="a"/>""")), Rels(prefixed));
    }

    [Fact]
    public void Changed_target_changes_the_relationship_signature()
    {
        var one = RelsDoc("""<Relationship Id="rId1" Type="t" Target="a.xml"/>""");
        var two = RelsDoc("""<Relationship Id="rId1" Type="t" Target="b.xml"/>""");

        Assert.NotEqual(Rels(one), Rels(two));
    }

    [Fact]
    public void Changed_id_or_type_changes_the_relationship_signature()
    {
        var baseline = Rels(RelsDoc("""<Relationship Id="rId1" Type="t" Target="a"/>"""));

        Assert.NotEqual(baseline, Rels(RelsDoc("""<Relationship Id="rId9" Type="t" Target="a"/>""")));
        Assert.NotEqual(baseline, Rels(RelsDoc("""<Relationship Id="rId1" Type="other" Target="a"/>""")));
    }

    [Fact]
    public void Added_or_removed_relationship_changes_the_signature()
    {
        var one = RelsDoc("""<Relationship Id="rId1" Type="t" Target="a"/>""");
        var two = RelsDoc("""<Relationship Id="rId1" Type="t" Target="a"/>""", """<Relationship Id="rId2" Type="t" Target="b"/>""");

        Assert.NotEqual(Rels(one), Rels(two));
        Assert.NotEqual(Rels(two), Rels(RelsDoc()));
    }

    [Fact]
    public void Explicit_internal_target_mode_equals_the_default()
    {
        var implicitMode = RelsDoc("""<Relationship Id="rId1" Type="t" Target="a"/>""");
        var explicitMode = RelsDoc("""<Relationship Id="rId1" Type="t" Target="a" TargetMode="Internal"/>""");

        Assert.Equal(Rels(implicitMode), Rels(explicitMode));
    }

    [Fact]
    public void External_target_mode_changes_the_signature()
    {
        var internalLink = RelsDoc("""<Relationship Id="rId1" Type="t" Target="a"/>""");
        var externalLink = RelsDoc("""<Relationship Id="rId1" Type="t" Target="a" TargetMode="External"/>""");

        Assert.NotEqual(Rels(internalLink), Rels(externalLink));
    }

    [Fact]
    public void Non_relationship_children_of_the_root_are_ignored()
    {
        var plain = RelsDoc("""<Relationship Id="rId1" Type="t" Target="a"/>""");
        var noisy = RelsDoc("""<Something Id="x"/>""", """<Relationship Id="rId1" Type="t" Target="a"/>""");

        Assert.Equal(Rels(plain), Rels(noisy));
    }

    [Fact]
    public void Relationship_signature_differs_from_the_raw_hash()
    {
        var xml = RelsDoc("""<Relationship Id="rId1" Type="t" Target="a"/>""");

        Assert.NotEqual(ContentHash.Compute(Utf8(xml)), Rels(xml));
    }

    [Theory]
    [InlineData("this is not xml")]
    [InlineData("<Relationships><Relationship")]
    [InlineData("")]
    public void Invalid_relationship_xml_falls_back_to_the_raw_hash(string content)
    {
        Assert.Equal(ContentHash.Compute(Utf8(content)), Rels(content));
    }

    [Fact]
    public void Invalid_relationship_xml_that_differs_gives_different_signatures()
    {
        Assert.NotEqual(Rels("broken one"), Rels("broken two"));
    }

    // ---------- Content type signatures

    [Fact]
    public void Unused_defaults_do_not_matter()
    {
        var used = TypesDoc("""<Default Extension="xml" ContentType="application/xml"/>""");
        var withUnused = TypesDoc(
            """<Default Extension="png" ContentType="image/png"/>""",
            """<Default Extension="xml" ContentType="application/xml"/>""",
            """<Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/>""");

        Assert.Equal(Types(used, "[Content_Types].xml", "a.xml"), Types(withUnused, "[Content_Types].xml", "a.xml"));
    }

    [Fact]
    public void Override_order_does_not_matter()
    {
        var one = TypesDoc("""<Override PartName="/a.xml" ContentType="t1"/>""", """<Override PartName="/b.xml" ContentType="t2"/>""");
        var two = TypesDoc("""<Override PartName="/b.xml" ContentType="t2"/>""", """<Override PartName="/a.xml" ContentType="t1"/>""");

        Assert.Equal(Types(one, "a.xml", "b.xml"), Types(two, "a.xml", "b.xml"));
    }

    [Fact]
    public void Part_enumeration_order_does_not_matter()
    {
        var xml = TypesDoc("""<Default Extension="xml" ContentType="application/xml"/>""");

        Assert.Equal(Types(xml, "a.xml", "b.xml", "c.xml"), Types(xml, "c.xml", "a.xml", "b.xml"));
    }

    [Fact]
    public void Overrides_for_parts_that_do_not_exist_do_not_matter()
    {
        var plain = TypesDoc("""<Default Extension="xml" ContentType="application/xml"/>""");
        var withGhost = TypesDoc(
            """<Default Extension="xml" ContentType="application/xml"/>""",
            """<Override PartName="/ghost.xml" ContentType="application/ghost"/>""");

        Assert.Equal(Types(plain, "a.xml"), Types(withGhost, "a.xml"));
    }

    [Fact]
    public void Changed_override_changes_the_signature()
    {
        var one = TypesDoc("""<Override PartName="/a.xml" ContentType="t1"/>""");
        var two = TypesDoc("""<Override PartName="/a.xml" ContentType="t2"/>""");

        Assert.NotEqual(Types(one, "a.xml"), Types(two, "a.xml"));
    }

    [Fact]
    public void Changed_default_of_a_used_extension_changes_the_signature()
    {
        var one = TypesDoc("""<Default Extension="png" ContentType="image/png"/>""");
        var two = TypesDoc("""<Default Extension="png" ContentType="image/x-other"/>""");

        Assert.NotEqual(Types(one, "img.png"), Types(two, "img.png"));
    }

    [Fact]
    public void Moving_a_type_from_default_to_an_equivalent_override_does_not_matter()
    {
        var byDefault = TypesDoc("""<Default Extension="xml" ContentType="application/xml"/>""");
        var byOverride = TypesDoc("""<Override PartName="/a.xml" ContentType="application/xml"/>""");

        Assert.Equal(Types(byDefault, "a.xml"), Types(byOverride, "a.xml"));
    }

    [Fact]
    public void An_override_that_changes_the_effective_type_matters()
    {
        var plain = TypesDoc("""<Default Extension="xml" ContentType="application/xml"/>""");
        var overridden = TypesDoc(
            """<Default Extension="xml" ContentType="application/xml"/>""",
            """<Override PartName="/a.xml" ContentType="application/special+xml"/>""");

        Assert.NotEqual(Types(plain, "a.xml"), Types(overridden, "a.xml"));
    }

    [Fact]
    public void Adding_a_part_changes_the_signature()
    {
        var xml = TypesDoc("""<Default Extension="xml" ContentType="application/xml"/>""");

        Assert.NotEqual(Types(xml, "a.xml"), Types(xml, "a.xml", "b.xml"));
    }

    [Fact]
    public void Content_types_part_itself_is_not_one_of_the_parts()
    {
        var xml = TypesDoc("""<Default Extension="xml" ContentType="application/xml"/>""");

        Assert.Equal(Types(xml, "a.xml"), Types(xml, "[Content_Types].xml", "a.xml"));
    }

    [Fact]
    public void Part_names_extensions_and_content_types_are_compared_case_insensitively()
    {
        var one = TypesDoc("""<Default Extension="XML" ContentType="Application/XML"/>""");
        var two = TypesDoc("""<Default Extension="xml" ContentType="application/xml"/>""");

        Assert.Equal(Types(one, "a.xml"), Types(two, "a.xml"));
    }

    [Fact]
    public void Parts_without_a_known_type_are_still_part_of_the_signature()
    {
        var xml = TypesDoc("""<Default Extension="xml" ContentType="application/xml"/>""");

        Assert.NotEqual(Types(xml, "a.xml"), Types(xml, "a.xml", "unknown.bin"));
    }

    [Fact]
    public void Reformatting_does_not_change_the_content_types_signature()
    {
        var compact = TypesDoc("""<Default Extension="xml" ContentType="application/xml"/>""");
        var pretty = $"""
            <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
            <Types xmlns="{TypesNs}">
                <Default ContentType="application/xml"   Extension="xml" />
            </Types>
            """;

        Assert.Equal(Types(compact, "a.xml"), Types(pretty, "a.xml"));
    }

    [Theory]
    [InlineData("this is not xml")]
    [InlineData("<Types><Default")]
    [InlineData("")]
    public void Invalid_content_types_xml_falls_back_to_the_raw_hash(string content)
    {
        Assert.Equal(ContentHash.Compute(Utf8(content)), Types(content, "a.xml"));
    }

    [Fact]
    public void Relationship_and_content_type_signatures_of_the_same_logical_input_do_not_collide()
    {
        // Both are domain-separated by their kind prefix.
        Assert.NotEqual(Rels(RelsDoc()), Types(TypesDoc()));
    }
}

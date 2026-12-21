using System.Reflection;
using Weph.Engine.Application.Documents;
using Weph.Engine.Domain.Checkpoints;
using Weph.Engine.Infrastructure.Embedding;

namespace Weph.Engine.Tests;

/// <summary>Guards the onion: dependencies may only point inwards.</summary>
public sealed class ArchitectureTests
{
    private static readonly Assembly Domain = typeof(CheckpointHistory).Assembly;
    private static readonly Assembly Application = typeof(DocumentHistoryService).Assembly;
    private static readonly Assembly Infrastructure = typeof(OpenXmlHistoryEmbedder).Assembly;
    private static readonly Assembly Composition = typeof(WephEngineExtension).Assembly;

    [Fact]
    public void Domain_depends_on_nothing_but_the_runtime()
    {
        Assert.DoesNotContain(References(Domain), r => !IsRuntime(r));
    }

    [Fact]
    public void Application_depends_only_on_the_domain()
    {
        Assert.Equal(["Weph.Engine.Domain"], References(Application).Where(r => !IsRuntime(r)));
    }

    [Fact]
    public void Infrastructure_does_not_depend_on_the_composition_or_ui()
    {
        var references = References(Infrastructure).ToList();

        Assert.Contains("Weph.Engine.Application", references);
        Assert.Contains("Weph.Engine.Domain", references);
        Assert.DoesNotContain("Weph.Engine", references);
        Assert.DoesNotContain("Weph", references);
        Assert.DoesNotContain(references, r => r.StartsWith("Unity", StringComparison.Ordinal));
    }

    [Fact]
    public void Only_the_composition_layer_knows_the_container()
    {
        Assert.Contains(References(Composition), r => r.StartsWith("Unity", StringComparison.Ordinal));
        foreach (var assembly in new[] { Domain, Application, Infrastructure })
        {
            Assert.DoesNotContain(References(assembly), r => r.StartsWith("Unity", StringComparison.Ordinal));
        }
    }

    [Fact]
    public void Open_xml_sdk_is_an_infrastructure_detail()
    {
        Assert.DoesNotContain("DocumentFormat.OpenXml", References(Domain));
        Assert.DoesNotContain("DocumentFormat.OpenXml", References(Application));
        Assert.Contains("DocumentFormat.OpenXml", References(Infrastructure));
    }

    [Fact]
    public void Application_services_are_exposed_through_interfaces()
    {
        var services = Application.GetExportedTypes().Where(t => t is { IsClass: true, IsAbstract: false } && t.Name.EndsWith("Service", StringComparison.Ordinal));

        Assert.All(services, s => Assert.Contains(s.GetInterfaces(), i => i.Name == "I" + s.Name));
    }

    private static IEnumerable<string> References(Assembly assembly) =>
        assembly.GetReferencedAssemblies().Select(a => a.Name!).Order(StringComparer.Ordinal);

    private static bool IsRuntime(string name) =>
        name is "netstandard" or "mscorlib" || name.StartsWith("System", StringComparison.Ordinal) || name.StartsWith("Microsoft.", StringComparison.Ordinal);
}

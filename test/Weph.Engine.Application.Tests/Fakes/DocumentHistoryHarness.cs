using Weph.Engine.Application.Documents;

namespace Weph.Engine.Application.Tests.Fakes;

/// <summary>The service under test wired to in-memory fakes.</summary>
internal sealed class DocumentHistoryHarness
{
    public const string DocPath = "/docs/report.docx";

    public DocumentHistoryHarness()
    {
        Service = new DocumentHistoryService(FileSystem, Embedder, new FakeSnapshotter(), Clock, Identity);
    }

    public InMemoryFileSystem FileSystem { get; } = new();

    public FakeEmbedder Embedder { get; } = new();

    public FakeClock Clock { get; } = new();

    public FakeIdentity Identity { get; } = new();

    public DocumentHistoryService Service { get; }

    public CancellationToken Ct => TestContext.Current.CancellationToken;

    public string Create(params string[] parts)
    {
        FileSystem.Put(DocPath, FakePackage.Of(parts));
        return DocPath;
    }

    /// <summary>Edits the working content of the document but keeps its embedded history.</summary>
    public void Edit(string path, params string[] parts)
    {
        var history = Embedder.HistoryOf(FileSystem.Get(path));
        var content = FakePackage.Of(parts);
        FileSystem.Put(path, history is null ? content : Embedder.Embed(content, Weph.Engine.Domain.Documents.DocumentKind.Word, history));
    }

    public Task<DocumentOverview> Overview(string path = DocPath) => Service.GetOverviewAsync(path, Ct);
}

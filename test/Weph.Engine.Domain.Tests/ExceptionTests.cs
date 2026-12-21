using Weph.Engine.Domain.Exceptions;

namespace Weph.Engine.Domain.Tests;

public sealed class ExceptionTests
{
    [Fact]
    public void All_expected_failures_derive_from_WephException()
    {
        var inner = new InvalidOperationException("inner");
        WephException[] all =
        [
            new UnsupportedDocumentException("a.txt"),
            new CheckpointNotFoundException("id"),
            new NothingToCommitException(),
            new MissingBlobException("hash"),
            new CorruptHistoryException("bad"),
            new CorruptHistoryException("bad", inner),
            new DocumentNotFoundException("a.docx"),
            new DocumentLockedException("a.docx", inner),
            new InvalidDocumentException("a.docx", inner),
        ];

        Assert.All(all, e => Assert.False(string.IsNullOrWhiteSpace(e.Message)));
    }

    [Fact]
    public void Wrapping_exceptions_keep_their_inner_exception()
    {
        var inner = new InvalidOperationException("inner");

        Assert.Same(inner, new DocumentLockedException("/x/a.docx", inner).InnerException);
        Assert.Same(inner, new InvalidDocumentException("/x/a.docx", inner).InnerException);
        Assert.Same(inner, new CorruptHistoryException("bad", inner).InnerException);
        Assert.Same(inner, new WephException("bad", inner).InnerException);
    }

    [Fact]
    public void Messages_for_locked_and_invalid_documents_show_only_the_file_name()
    {
        var inner = new InvalidOperationException();

        Assert.Contains("a.docx", new DocumentLockedException("/x/y/a.docx", inner).Message);
        Assert.DoesNotContain("/x/y", new DocumentLockedException("/x/y/a.docx", inner).Message);
        Assert.Contains("a.docx", new InvalidDocumentException("/x/y/a.docx", inner).Message);
        Assert.DoesNotContain("/x/y", new InvalidDocumentException("/x/y/a.docx", inner).Message);
    }

    [Fact]
    public void Exceptions_expose_the_values_they_were_created_with()
    {
        var inner = new InvalidOperationException();

        Assert.Equal("/x/a.docx", new DocumentNotFoundException("/x/a.docx").Path);
        Assert.Equal("/x/a.docx", new DocumentLockedException("/x/a.docx", inner).Path);
        Assert.Equal("/x/a.docx", new InvalidDocumentException("/x/a.docx", inner).Path);
        Assert.Equal("abc", new MissingBlobException("abc").Hash);
        Assert.Equal("abc", new CheckpointNotFoundException("abc").CheckpointId);
    }
}

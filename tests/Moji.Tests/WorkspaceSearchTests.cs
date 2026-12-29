using Moji.Core;
using Xunit;

namespace Moji.Tests;

public class WorkspaceSearchTests
{
    [Fact]
    public void NotebookAndTitleMatchesPrecedeBodyAndIndirectResults()
    {
        var book = new Notebook { Name = "行程" };
        var state = new Workspace { Notebooks = [book], Notes = [
            new() { NotebookId = book.Id, Title = "清单", UpdatedAt = 5 },
            new() { NotebookId = book.Id, Title = "出发", Content = "具体行程", UpdatedAt = 4 },
            new() { NotebookId = book.Id, Title = "行程安排", UpdatedAt = 3 },
            new() { NotebookId = book.Id, Title = "行程", UpdatedAt = 2 },
            new() { NotebookId = book.Id, Title = "行程已删", DeletedAt = 4 }
        ] };
        var results = WorkspaceSearch.Find(state, " 行程 ").ToList();
        Assert.Null(results[0].NoteId);
        Assert.Equal(new[] { "行程", "行程安排", "出发", "清单" }, results.Skip(1).Select(x => x.Title));
    }

    [Fact]
    public void RecentResultsAreBoundedAndPasswordContentIsExcluded()
    {
        var book = new Notebook { Mode = NoteMode.Password };
        var state = new Workspace { Notebooks = [book], Notes = Enumerable.Range(1, 10)
            .Select(i => new Note { NotebookId = book.Id, UpdatedAt = i, Content = "仅限正文", Password = "仅限密码" }).ToList() };
        Assert.Equal(Enumerable.Range(3, 8).Reverse().Select(i => (long)i), WorkspaceSearch.Find(state, "").Select(x => x.UpdatedAt));
        Assert.Empty(WorkspaceSearch.Find(state, "仅限"));
        var notesOnly = new Note { NotebookId = book.Id, Content = "私密备注" };
        Assert.Equal("账号密码", RecordPreview.ForList(notesOnly, book.Mode));
        Assert.Throws<OperationCanceledException>(() => WorkspaceSearch.Find(state, "搜索", new CancellationToken(true)).ToList());
    }
}

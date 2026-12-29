namespace Moji.Core;

public static class WorkspaceSearch
{
    // Keep result objects free of the body, custom fields and credential values.
    public sealed record Match(Notebook Book, string? NoteId, string Title, long UpdatedAt, bool Archived);

    public static IEnumerable<Match> Find(Workspace state, string input, CancellationToken token = default)
    {
        var query = input.Trim();
        var books = state.LiveBooks.ToDictionary(b => b.Id);
        var notes = state.Notes.Where(n =>
        {
            token.ThrowIfCancellationRequested();
            return n.DeletedAt == null && n.PurgedAt == null && books.ContainsKey(n.NotebookId);
        });

        Match NoteMatch(Note n) => new(books[n.NotebookId], n.Id,
            string.IsNullOrWhiteSpace(n.Title) ? "未命名记录" : n.Title, n.UpdatedAt, n.Archived);
        if (query.Length == 0)
            return notes.OrderByDescending(n => n.UpdatedAt).Take(8).Select(NoteMatch);

        int Rank(string name) => name.Equals(query, StringComparison.OrdinalIgnoreCase) ? 0 :
            name.StartsWith(query, StringComparison.OrdinalIgnoreCase) ? 1 :
            name.Contains(query, StringComparison.OrdinalIgnoreCase) ? 2 : 3;

        // Matching a notebook still shows its records, after direct matches.
        var bookHits = books.Values.Where(b => Rank(b.Name) < 3)
            .Select(b => (Rank: Rank(b.Name), Result: new Match(b, null, b.Name, long.MaxValue, false)));
        var noteHits = notes.Select(n =>
        {
            var rank = Rank(n.Title);
            var book = books[n.NotebookId];
            if (rank == 3 && !RecordTools.Matches(n, query, book.Mode))
                rank = Rank(book.Name) < 3 ? 4 : 5;
            return (Rank: rank, Note: n);
        }).Where(x => x.Rank < 5).Select(x => (x.Rank, Result: NoteMatch(x.Note)));
        return bookHits.Concat(noteHits).OrderBy(x => x.Rank).ThenByDescending(x => x.Result.UpdatedAt)
            .Take(80).Select(x => x.Result);
    }
}

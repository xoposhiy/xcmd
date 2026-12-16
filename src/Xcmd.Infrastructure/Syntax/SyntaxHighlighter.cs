// @implements highlight-source, syntax-spans
using System.Diagnostics;
using System.Text;
using TextMateSharp.Grammars;
using TextMateSharp.Registry;
using Xcmd.Core.Reader;
using Xcmd.Infrastructure.Text;

namespace Xcmd.Infrastructure.Syntax;

public sealed record SyntaxReadRequest
{
    public required IViewerFiles Files
    {
        get; init;
    }
    public required string Path
    {
        get; init;
    }
    public required FileSlice Page
    {
        get; init;
    }
    public required Encoding Encoding
    {
        get; init;
    }
    public string? LanguageId
    {
        get; init;
    }
    public CancellationToken CancellationToken
    {
        get; init;
    }
}

public sealed class SyntaxHighlighter
{
    public const int MaximumContextBytes = 1024 * 1024;
    public const int MaximumLineLength = 8192;
    private static readonly TimeSpan DocumentTimeLimit = TimeSpan.FromMilliseconds(1500);
    private static readonly TimeSpan LineTimeLimit = TimeSpan.FromMilliseconds(250);
    private static readonly Lazy<SyntaxGrammarCatalog> Catalog = new(() => new());
    private readonly object grammarLock = new();
    private Registry? registry;
    public static IReadOnlyList<SyntaxLanguage> Languages => Catalog.Value.Languages;

    public static SyntaxLanguage? Detect(string path, string text) => Catalog.Value.Detect(path, text);

    public async Task<SyntaxDocument> ReadAsync(SyntaxReadRequest request)
    {
        var source = new ViewedPage(request.Files, request.Path, request.Page, request.Encoding);
        var text = ViewerText.Decode(request.Page, request.Encoding);
        if (request.LanguageId == "plain")
            return new(text, null, []);
        var first = await source.ReadFirstPageAsync(request.CancellationToken);
        var language = request.LanguageId == null ? Detect(request.Path, ViewerText.Decode(first, request.Encoding)) : Catalog.Value.Find(request.LanguageId);
        if (language == null)
            return new(text, null, []);
        if (request.Page.Offset + request.Page.Count > MaximumContextBytes)
            return new(text, language, [], "Plain text: syntax context exceeds 1 MiB");
        var prefix = await source.ReadPrefixAsync(first, request.CancellationToken);
        return await Task.Run(() => Highlight(prefix + text, language, request.CancellationToken).Select(prefix.Length, text.Length), request.CancellationToken);
    }

    private sealed record ViewedPage(IViewerFiles Files, string Path, FileSlice Page, Encoding Encoding)
    {
        public async Task<FileSlice> ReadFirstPageAsync(CancellationToken cancellationToken) =>
            Page.Offset == 0 ? Page : await Files.ReadAsync(Path, 0, cancellationToken);

        // The text before the page gives the grammar the state in which the page starts.
        public async Task<string> ReadPrefixAsync(FileSlice first, CancellationToken cancellationToken)
        {
            if (Page.Offset == 0)
                return "";
            var bytes = new byte[(int)ViewerText.ByteOffset(Page, Encoding, 0)];
            var offset = 0;
            while (offset < bytes.Length)
            {
                var part = offset == 0 ? first : await Files.ReadAsync(Path, offset, cancellationToken);
                if (part.Length != Page.Length || part.Offset != offset || part.Count == 0)
                    throw new IOException("The file changed while reading syntax context. Reload the file.");
                var count = Math.Min(part.Count, bytes.Length - offset);
                part.Bytes.AsSpan(0, count).CopyTo(bytes.AsSpan(offset));
                offset += count;
            }
            return ViewerText.Decode(new(0, bytes.Length, bytes), Encoding);
        }
    }

    public SyntaxDocument Highlight(string text, SyntaxLanguage language, CancellationToken cancellationToken)
    {
        try
        {
            lock (grammarLock)
            {
                cancellationToken.ThrowIfCancellationRequested();
                registry ??= new Registry(Catalog.Value);
                return Tokenize(text, language, registry, cancellationToken);
            }
        }
        catch (Exception failure) when (failure is not OperationCanceledException and not OutOfMemoryException)
        {
            return new(text, language, [], "Plain text: syntax highlighting failed (" + failure.GetType().Name + ")");
        }
    }

    private static SyntaxDocument Tokenize(string text, SyntaxLanguage language, Registry registry, CancellationToken cancellationToken)
    {
        var grammar = registry.LoadGrammar(language.Scope);
        if (grammar == null)
            return new(text, language, [], "Plain text: grammar is unavailable");
        // Compile the bundled grammar before applying the source-text time budget.
        grammar.TokenizeLine("", null, TimeSpan.MaxValue);
        cancellationToken.ThrowIfCancellationRequested();
        var timer = Stopwatch.StartNew();
        IStateStack? state = null;
        var spans = new List<SyntaxSpan>();
        var offset = 0;
        foreach (var line in text.Split('\n'))
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (line.Length > MaximumLineLength)
                return new(text, language, [], "Plain text: syntax line exceeds 8,192 characters");
            if (timer.Elapsed > DocumentTimeLimit)
                return new(text, language, [], "Plain text: syntax time limit reached");
            var lineStart = timer.Elapsed;
            var result = grammar.TokenizeLine(line, state, LineTimeLimit);
            if (timer.Elapsed - lineStart >= LineTimeLimit)
                return new(text, language, [], "Plain text: syntax line time limit reached");
            state = result.RuleStack;
            AddLineSpans(spans, result.Tokens, line, offset);
            offset += line.Length + 1;
        }
        return new(text, language, spans.ToArray());
    }

    private static void AddLineSpans(List<SyntaxSpan> spans, IEnumerable<IToken> tokens, string line, int lineOffset)
    {
        foreach (var token in tokens)
        {
            var start = Math.Clamp(token.StartIndex, 0, line.Length);
            var end = Math.Clamp(token.EndIndex, start, line.Length);
            if (end > start)
                spans.Add(new(lineOffset + start, end - start, SyntaxScopes.Classify(token.Scopes), string.Join(' ', token.Scopes)));
        }
    }
}

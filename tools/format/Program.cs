using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

var changes = new List<(string Path, string Text)>();
foreach (var directory in args)
{
    foreach (var path in Directory.EnumerateFiles(directory, "*.cs"))
    {
        var original = File.ReadAllText(path);
        var before = CSharpSyntaxTree.ParseText(original).GetRoot();
        var eol = original.Contains("\r\n") ? "\r\n" : "\n";
        var formatted = before.NormalizeWhitespace(indentation: "    ", eol: eol).ToFullString() + eol;
        var after = CSharpSyntaxTree.ParseText(formatted).GetRoot();
        if (before.GetDiagnostics().Any(d => d.Severity == DiagnosticSeverity.Error) ||
            after.GetDiagnostics().Any(d => d.Severity == DiagnosticSeverity.Error) ||
            !Shape(before).SequenceEqual(Shape(after)) ||
            !before.DescendantTokens().Select(t => (t.RawKind, t.Text, t.ValueText))
                .SequenceEqual(after.DescendantTokens().Select(t => (t.RawKind, t.Text, t.ValueText))) ||
            !MeaningfulTrivia(before).SequenceEqual(MeaningfulTrivia(after)))
            {
            Console.WriteLine($"Syntax tree structure identical: {Shape(before).SequenceEqual(Shape(after))}");
            Console.WriteLine($"Tokens identical: {before.DescendantTokens().Select(t => (t.RawKind, t.Text, t.ValueText)).SequenceEqual(after.DescendantTokens().Select(t => (t.RawKind, t.Text, t.ValueText)))}");
            Console.WriteLine($"Trivia identical: {MeaningfulTrivia(before).SequenceEqual(MeaningfulTrivia(after))}");
            Console.WriteLine($"Skipped: formatting would change syntax, literal text or comments: {path}");
            continue;
        }
        if (original != formatted) changes.Add((path, formatted));
    }
}
foreach (var change in changes)
{
    File.WriteAllText(change.Path, change.Text);
    Console.WriteLine($"Formatted {change.Path}");
}
Console.WriteLine($"Verified syntax, tokens, literal values, and comments for {changes.Count} reformatted files.");

static IEnumerable<(int Kind, string Text)> MeaningfulTrivia(SyntaxNode node) =>
    node.DescendantTrivia().Where(t => !t.IsKind(SyntaxKind.WhitespaceTrivia) && !t.IsKind(SyntaxKind.EndOfLineTrivia))
        .Select(t => (t.RawKind, t.ToFullString().Replace("\r\n", "\n")));

// Compare the full parsed tree shape, not only the tokens. A flat token
// comparison alone cannot detect a different parse of contextual syntax.
static IEnumerable<(int Kind, bool IsToken, int Children, bool Missing)> Shape(SyntaxNode root) =>
    root.DescendantNodesAndTokensAndSelf().Select(n => (n.RawKind, n.IsToken, n.ChildNodesAndTokens().Count, n.IsMissing));

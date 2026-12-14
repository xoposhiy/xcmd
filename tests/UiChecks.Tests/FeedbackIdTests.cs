// @tests feedback-identity, quality-checks
using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;

using Xunit;

namespace UiChecks.Tests;

public sealed class FeedbackIdTests
{
    private const string Prelude = """
        using Xcmd.Desktop.Shared.Ui;
        namespace Avalonia.Controls {
            public class Control { }
            public class Button : Control { }
            public class TextBlock : Control { }
        }
        namespace Xcmd.Desktop.Shared.Ui {
            [System.AttributeUsage(System.AttributeTargets.Parameter)]
            internal sealed class FeedbackIdAttribute : System.Attribute { }
            public static class FeedbackTarget {
                public static T WithFeedbackId<T>(this T value, [FeedbackId] string id) where T : Avalonia.Controls.Control => value;
            }
        }
        """;

    public static IEnumerable<object[]> Cases()
    {
        var cases = new (string Source, string[] Expected)[]
        {
            ("class C { object value = new Avalonia.Controls.Button(); }", ["XCMDUI001"]),
            ("class C { Avalonia.Controls.Button value = new(); }", ["XCMDUI001"]),
            ("class Custom : Avalonia.Controls.Control {} class C { object value = new Custom(); }", ["XCMDUI001"]),
            ("class C { object value = new object(); }", []),
            ("class C { object value = new Avalonia.Controls.Button().WithFeedbackId(\"button\"); }", []),
            ("class C { object value = new Avalonia.Controls.Button().WithFeedbackId(\"\"); }", ["XCMDUI003"]),
            ("class C { string id = \"dynamic\"; object Make() => new Avalonia.Controls.Button().WithFeedbackId(id); }", ["XCMDUI003"]),
            ("class C { object one = new Avalonia.Controls.Button().WithFeedbackId(\"duplicate\"); object two = new Avalonia.Controls.TextBlock().WithFeedbackId(\"duplicate\"); }", ["XCMDUI002", "XCMDUI002"]),
            ("class C { object Make() => new Avalonia.Controls.Button().WithFeedbackId(\"same\"); void Mark(Avalonia.Controls.Button b) => b.WithFeedbackId(\"same\"); }", ["XCMDUI002", "XCMDUI002"]),
            ("class C { object Make([FeedbackId] string id) => new Avalonia.Controls.Button().WithFeedbackId(id); object First() => Make(\"first\"); object Second() => Make(id: \"second\"); }", []),
            ("class C { object Make([FeedbackId] string id) => new Avalonia.Controls.Button().WithFeedbackId(id); object Forward([FeedbackId] string id) => Make(id); object Use() => Forward(\"first\"); }", []),
            ("class C { object Make([FeedbackId] string id) => new Avalonia.Controls.Button().WithFeedbackId(id); object Use(string id) => Make(id); }", ["XCMDUI003"]),
            ("class C { object Make([FeedbackId] string id = \"default\") => new Avalonia.Controls.Button().WithFeedbackId(id); object Use() => Make(); }", ["XCMDUI003"]),
            ("class C { object Make([FeedbackId] string id) => new Avalonia.Controls.Button().WithFeedbackId(id); object Use() => Make(\"same\"); object Other = new Avalonia.Controls.TextBlock().WithFeedbackId(\"same\"); }", ["XCMDUI002", "XCMDUI002"]),
            ("class C { object Make([FeedbackId] string id) => new[] { new Avalonia.Controls.Button().WithFeedbackId(id), new Avalonia.Controls.Button().WithFeedbackId(id) }; }", ["XCMDUI002", "XCMDUI002"])
        };
        return cases.Select(item => new object[] { item.Source, item.Expected });
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public async Task ReportsFeedbackIdDiagnostics(string source, string[] expected)
    {
        var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
            .Select(path => MetadataReference.CreateFromFile(path)).ToArray();
        var compilation = CSharpCompilation.Create("UiChecksFixture", [CSharpSyntaxTree.ParseText(Prelude + source)], references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        Assert.DoesNotContain(compilation.GetDiagnostics(), item => item.Severity == DiagnosticSeverity.Error);
        var diagnostics = await compilation.WithAnalyzers(ImmutableArray.Create<DiagnosticAnalyzer>(new FeedbackIdAnalyzer())).GetAnalyzerDiagnosticsAsync();
        Assert.Equal(expected.Order(), diagnostics.Select(diagnostic => diagnostic.Id).Order());
    }
}

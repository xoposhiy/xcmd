// @tests quality-checks
using ArchitectureRadar.Core;
using Xunit;
using static ArchitectureRadar.Tests.SampleSources;

namespace ArchitectureRadar.Tests;

public sealed class RuleTests
{
    [Fact]
    public void ForbiddenDependencyUsesTheResolvedAliasAndTypeArgument()
    {
        var model = Model(
            ("First.cs", "using Chosen = App.Adapters.Widget; namespace App.Core; class First { App.Core.Wrapper<Chosen>? field; } class Wrapper<T> {}", true),
            ("Widget.cs", "namespace App.Adapters; public class Widget {}", false));
        var report = Measurement.Run(model, Policy(new Rule(Forbid: new("App.Core.**", ["App.Adapters.**"]))), []);

        var violation = Assert.Single(Readings(report, Metrics.Rules));
        Assert.Equal("First.cs:1", violation.Module.Location!.ToString());
        Assert.Equal("App.Core -> App.Adapters", violation.Module.Name);
        Assert.Empty(report.Problems);
        Assert.True(report.Failed);
        Assert.DoesNotContain(Readings(report, Metrics.Sloc), item => item.Module.Name == "Widget.cs");
    }

    [Fact]
    public void AllowOnlyChecksChildNamespacesWithinTheOwnershipBoundary()
    {
        var model = Model(
            ("Screen.cs", "namespace App.Ui.Screen; class Screen {}", true),
            ("Part.cs", "namespace App.Ui.Screen.Part; class Part { App.Ui.Shared.Helper? good; App.Ui.Other.View? bad; }", true),
            ("Helper.cs", "namespace App.Ui.Shared; public class Helper {}", true),
            ("View.cs", "namespace App.Ui.Other; public class View {}", true));
        var report = Measurement.Run(model, Policy(new Rule(AllowOnly: new("App.Ui.Screen",
            Shared: ["App.Ui.Shared.**"], Within: ["App.Ui.**"], ModuleDepth: 3))), []);

        Assert.Equal("App.Ui.Screen.Part -> App.Ui.Other", Assert.Single(Readings(report, Metrics.Rules)).Module.Name);
        Assert.Empty(report.Problems);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ClusterRanksFilesBySlocAndIncludesExamplesOnRequest(bool includeEvidence)
    {
        var model = Model(
            ("First.cs", "namespace App.First; partial class One { App.Second.Two? field; }", true),
            ("Partial.cs", "namespace App.First; partial class One {}", true),
            ("Second.cs", "namespace App.Second;\nclass Two { App.First.One? field; }", true));
        var report = Measurement.Run(model, Policy(), [], includeClusterEvidence: includeEvidence);

        var namespaces = Assert.Single(Readings(report, Metrics.NamespaceClusters));
        Assert.Equal(2, namespaces.Value);
        Assert.Equal(new[] { "App.First", "App.Second" }, namespaces.Members);
        var cluster = Assert.Single(Readings(report, Metrics.FileClusters), item => item.Hot);
        Assert.Equal(new[] { "Second.cs", "First.cs" }, cluster.Members);
        Assert.Equal("First.cs + Second.cs", cluster.Module.Id);
        Assert.Equal(3, cluster.Value);
        Assert.Equal(Level.Critical, namespaces.Level);
        Assert.Equal(includeEvidence ? 2 : null, namespaces.Evidence?.Count);
        Assert.Equal(includeEvidence ? 2 : null, cluster.Evidence?.Count);
    }

    [Fact]
    public void UnmatchedPatternFailsTheCheck()
    {
        var model = Model(("First.cs", "namespace App.Core; class First {}", true));
        var report = Measurement.Run(model, Policy(new Rule(Forbid: new("App.Core.*", ["App.Missing.**"]))), []);

        Assert.Equal(2, report.Problems.Count);
        Assert.Empty(Readings(report, Metrics.Rules));
        Assert.True(report.Failed);
    }
}

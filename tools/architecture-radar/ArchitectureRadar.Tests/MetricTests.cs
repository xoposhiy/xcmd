// @tests code-health, quality-checks
using ArchitectureRadar.Core;
using Xunit;
using static ArchitectureRadar.Tests.SampleSources;

namespace ArchitectureRadar.Tests;

public sealed class MetricTests
{
    [Fact]
    public void SlocUsesTheSameSourceLinesForFilesNamespacesAndFunctions()
    {
        var model = Model(("A.cs", """
            #nullable enable
            // comment
            namespace Outer
            {
                /* comment
                   only */
                class A
                {
                    void Run()
                    {
                        // comment

            #if DISABLED
                        Hidden();
            #endif
                        var value = 1; // comment
                    }
                }
                namespace Inner
                {
                    class B {}
                }
            }
            #nullable restore
            """, true));

        var file = Assert.Single(model.Files);
        Assert.Equal(18, file.Sloc);
        Assert.Equal(14, file.NamespaceSloc["Outer"]);
        Assert.Equal(4, file.NamespaceSloc["Outer.Inner"]);
        Assert.Equal(6, Assert.Single(file.Functions).Sloc);
    }

    [Fact]
    public void EachFunctionOwnsItsControlFlow()
    {
        var model = Model(("A.cs", """
            namespace Example;
            class A
            {
                int Count(bool a, bool b, bool c)
                {
                    if (a && b || c)
                    {
                        while (a) { break; }
                    }
                    else if (b) { }
                    int Local(int number) => number > 0 ? 1 : 0;
                    System.Func<int, int> lambda = n => n == 0 ? 0 : 1;
                    return Local(1) + lambda(2);
                }

                int Value => 1;
            }
            """, true));

        var functions = Assert.Single(model.Files).Functions;
        Assert.Equal((3, 7), (functions[0].Parameters, functions[0].Complexity));
        Assert.Equal((1, 1), (functions[1].Parameters, functions[1].Complexity));
        Assert.Equal((1, 1), (functions[2].Parameters, functions[2].Complexity));
        Assert.Equal(0, functions[3].Complexity);
    }

    [Fact]
    public void SwitchCountsOnceRegardlessOfTheNumberOfCases()
    {
        var model = Model(("A.cs", """
            class A
            {
                void Run(int value)
                {
                    switch (value)
                    {
                        case 0: break;
                        case 1: break;
                        default: break;
                    }
                }
            }
            """, true));

        Assert.Equal(1, Assert.Single(Assert.Single(model.Files).Functions).Complexity);
    }

    [Fact]
    public void StoryWeightsUseComplexityAndCountOnlyHeaderTags()
    {
        var model = Model(
            ("First.cs", "// @implements one, two, one\nnamespace A; class First { int Run(bool x) { if (x) { if (!x) return 1; } return 0; } }", true),
            ("Second.cs", "// @implements one\nnamespace A; class Second { int Run(bool x) => x ? 1 : 0; }", true),
            ("Third.cs", "namespace A;\n// @implements one\nclass Third {}", true));
        var report = Measurement.Run(model, Policy(), []);

        var namespaceTangling = Readings(report, Metrics.Tangling).Single(reading => reading.Module.Kind == ModuleKind.Namespace);
        Assert.Equal(3, namespaceTangling.Value);
        Assert.Equal(1, Readings(report, Metrics.Scattering).Single(item => item.Module.Id == "one").Value);
        Assert.Equal("Third.cs", Assert.Single(Readings(report, Metrics.MissingStory), item => item.Hot).Module.Id);
    }

    [Fact]
    public void DuplicateTokensIgnoreRenameOfLocalVariables()
    {
        var model = Model(
            ("First.cs", "class First { void Run() { int left = 1; left += 2; left *= 3; left -= 4; } }", true),
            ("Second.cs", "class Second { void Work() { int right = 1; right += 2; right *= 3; right -= 4; } }", true));
        var report = Measurement.Run(model, Policy(), []);

        var duplicates = Readings(report, Metrics.Duplicates);
        Assert.All(duplicates, reading => Assert.Equal(1, reading.Value));
        Assert.All(duplicates, reading => Assert.Equal(Level.Critical, reading.Level));
    }

    [Fact]
    public void NamespaceSizeAndFunctionComplexityHaveIndependentLimits()
    {
        var model = Model(("A.cs", """
            namespace Example;
            class A
            {
                int Run(bool first, bool second)
                {
                    if (first) { if (second) return 1; }
                    return 0;
                }
            }
            """, true));
        var configuration = Policy();
        configuration.Levels["sloc"][ModuleKind.Namespace] = [3, 5];
        configuration.Levels["cognitive"][ModuleKind.Function] = [1, 2];
        var report = Measurement.Run(model, configuration, []);

        var slocReadings = Readings(report, Metrics.Sloc);
        Assert.Equal(new[] { ModuleKind.Namespace, ModuleKind.File, ModuleKind.Function },
            slocReadings.Select(reading => reading.Module.Kind).Distinct().Order());
        Assert.Equal(Level.Critical,
            Assert.Single(slocReadings, item => item.Module.Kind == ModuleKind.Namespace).Level);
        Assert.Equal(Level.Critical, Assert.Single(Readings(report, Metrics.Cognitive)).Level);
        Assert.True(report.Failed);
    }

    [Fact]
    public void ExceptionOnlyCoversAnExistingCriticalReadingWithinTheAllowance()
    {
        var model = Model(("A.cs", "namespace Example; class A {}", true));
        var configuration = Policy() with
        {
            Exceptions = [new("Example", "sloc", 1, "Sample reason", ModuleKind.Namespace)]
        };

        var report = Measurement.Run(model, configuration, []);
        Assert.NotNull(Readings(report, Metrics.Sloc).Single(reading => reading.Module.Kind == ModuleKind.Namespace).Exception);
        Assert.Empty(report.Problems);

        configuration.Levels["sloc"][ModuleKind.Namespace] = [1, 1];
        report = Measurement.Run(model, configuration, []);
        Assert.Contains("Stale exception", Assert.Single(report.Problems), StringComparison.Ordinal);
        Assert.True(report.Failed);
    }
}

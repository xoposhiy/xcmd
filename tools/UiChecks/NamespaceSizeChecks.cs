// @tests quality-checks
namespace UiChecks;

internal static class NamespaceSizeChecks
{
    public static void Check()
    {
        var fileScoped = NamespaceSize.CountLines("""
            // Header
            namespace Feature;

            class Entry { }
            """);
        var nested = NamespaceSize.CountLines("""
            namespace Feature
            {
                class Entry { }

                namespace Details
                {
                    class Detail { }
                }
            }
            """);
        if (fileScoped.Count != 1 || fileScoped.GetValueOrDefault("Feature") != 3 ||
            nested.Count != 2 || nested.GetValueOrDefault("Feature") != 4 ||
            nested.GetValueOrDefault("Feature.Details") != 4)
            throw new InvalidOperationException("Namespace sizes must count nonblank source lines once, in the exact namespace.");
        Console.WriteLine("PASS namespace size checks");
    }
}

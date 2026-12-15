// @implements collect-file-action-dataset, benchmark-file-action-recognition
using Sminer.Benchmark;
using Sminer.Collection;
using Sminer.Hooks;
using Sminer.Relabeling;
using Sminer.Review;

const string Usage = """
    sminer collect [--dataset DIR]                 collect labeled tool calls until Ctrl+C
    sminer benchmark [--dataset DIR] [--output DIR] [--snapshot SUMMARY | --calls-from SUMMARY]
    sminer differences --help                      list differences from a saved benchmark run
    sminer review  [--dataset DIR] [--runs DIR] [--port PORT] [--predictions FILE]
    sminer relabel [--dataset DIR]                 label the stored calls again with the current labeler
    sminer hook claude|codex                       called by the agent hooks
    """;

var command = args.FirstOrDefault();
var root = FindProjectDirectory();
var dataset = Option("--dataset") ?? Path.Combine(root, "dataset");

return command switch
{
    "hook" when args.Length >= 2 && Enum.TryParse<Agent>(args[1], ignoreCase: true, out var agent) => HookPipe.RunHook(agent),
    "collect" => CollectCommand.Run(dataset),
    "benchmark" => BenchmarkCommand.Run(new BenchmarkRequest(dataset, Option("--output") ?? Path.Combine(root, "runs"),
        Option("--snapshot"), Option("--calls-from"))),
    "differences" => DifferencesCommand.Run(Path.Combine(root, "runs"), args[1..]),
    "review" => ReviewCommand.Run(dataset, Option("--runs") ?? Path.Combine(root, "runs"),
        int.Parse(Option("--port") ?? "5177"), Option("--predictions")),
    "relabel" when args is ["relabel"] => RelabelCommand.Run(dataset),
    "relabel" when args is ["relabel", "--dataset", var path] &&
        !string.IsNullOrWhiteSpace(path) && !path.StartsWith("--", StringComparison.Ordinal) => RelabelCommand.Run(path),
    _ => ShowUsage(),
};

string FindProjectDirectory()
{
    for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory != null; directory = directory.Parent)
        if (File.Exists(Path.Combine(directory.FullName, "Sminer.slnx")))
            return directory.FullName;
    return Directory.GetCurrentDirectory();
}

string? Option(string name)
{
    var index = Array.IndexOf(args, name);
    return index >= 0 && index + 1 < args.Length ? args[index + 1] : null;
}

int ShowUsage()
{
    Console.Error.WriteLine(Usage);
    return 2;
}

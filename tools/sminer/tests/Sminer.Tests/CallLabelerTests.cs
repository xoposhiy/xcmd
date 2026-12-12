// @tests collect-file-action-dataset
using Sminer.Labeling;
using static Sminer.Tests.Infrastructure.Calls;

namespace Sminer.Tests;

public class CallLabelerTests
{
    private static readonly string Readme = InRepo("README.md");
    private static readonly string Parser = InRepo(@"src\Parser.cs");
    private static readonly string Reader = InRepo(@"src\Reader.cs");

    private const AccessKind OpenRead = AccessKind.Open | AccessKind.Read;
    private const AccessKind Redirect = AccessKind.Open | AccessKind.Replace | AccessKind.Write;
    private const AccessKind Append = AccessKind.Open | AccessKind.Write;
    private const AccessKind Rewrite = AccessKind.Open | AccessKind.Read | AccessKind.ReadBeforeWrite | AccessKind.Replace | AccessKind.Write;

    [Fact]
    public void Whole_file_in_output_is_a_full_read()
    {
        var labels = CallLabeler.Label(Call("cat README.md", ReadmeText), [Mentioned(Readme, ReadmeText, OpenRead)]);
        Assert.Equal([(Readme, "Read.Full")], Summary(labels));
    }

    [Fact]
    public void Line_numbers_in_output_do_not_hide_a_full_read()
    {
        var labels = CallLabeler.Label(Call("", WithLineNumbers(ReadmeText)), [Accessed(Readme, ReadmeText)]);
        Assert.Equal([(Readme, "Read.Full")], Summary(labels));
    }

    [Fact]
    public void Line_numbers_before_tables_and_lists_keep_the_line_content()
    {
        var markdown = Lines("| Path evidence | Normalization |", "- Use explicit paths as evidence.", "- Skip bare mentions of files.");
        var labels = CallLabeler.Label(Call("", WithLineNumbers(markdown)), [Accessed(Readme, markdown)]);
        Assert.Equal([(Readme, "Read.Full")], Summary(labels));
    }

    [Fact]
    public void A_read_of_an_empty_file_is_a_mention_with_zero_size()
    {
        var label = Assert.Single(CallLabeler.Label(Call("Get-Content README.md -Tail 12", ""), [Mentioned(Readme, "", OpenRead)]));
        Assert.Equal((null, LabelBasis.Mention, 0L), (label.Action, label.Basis, label.Size));
    }

    [Fact]
    public void Some_lines_in_output_are_a_partial_read()
    {
        var output = Lines("This project collects labeled tool calls.", "Run the collector with administrator rights.");
        var labels = CallLabeler.Label(Call("head -n 4 README.md", output), [Mentioned(Readme, ReadmeText, OpenRead)]);
        Assert.Equal([(Readme, "Read.Part")], Summary(labels));
    }

    [Fact]
    public void Grep_location_prefixes_do_not_hide_a_partial_read()
    {
        var output = Lines("README.md:3:This project collects labeled tool calls.", "README.md:5:The review app shows random calls.");
        var labels = CallLabeler.Label(Call("rg calls", output), [Accessed(Readme, ReadmeText, AccessKind.Open)]);
        Assert.Equal([(Readme, "Read.Part")], Summary(labels));
    }

    [Fact]
    public void Label_points_to_every_matched_line_of_the_call_text()
    {
        var output = Lines("header", "This project collects labeled tool calls.", "noise", "Run the collector with administrator rights.", "The review app shows random calls.");
        var label = Assert.Single(CallLabeler.Label(Call("", output), [Mentioned(Readme, ReadmeText, OpenRead)]));
        Assert.Equal([1, 3, 4], label.Coverage.TextLines);
    }

    [Fact]
    public void One_matching_line_of_a_long_file_is_not_a_read()
    {
        var labels = CallLabeler.Label(Call("", "This project collects labeled tool calls."), [Accessed(Readme, ReadmeText)]);
        Assert.Empty(labels);
    }

    [Fact]
    public void Unnamed_file_needs_a_run_of_lines_in_output()
    {
        var output = Lines("This project collects labeled tool calls.", "Run the collector with administrator rights.");
        var labels = CallLabeler.Label(Call("Get-Content $file -TotalCount 4", output), [Accessed(Readme, ReadmeText)]);
        Assert.Empty(labels);

        output = Lines("# Project readme", "This project collects labeled tool calls.", "Run the collector with administrator rights.");
        labels = CallLabeler.Label(Call("Get-Content $file -TotalCount 4", output), [Accessed(Readme, ReadmeText)]);
        Assert.Equal([(Readme, "Read.Part")], Summary(labels));
    }

    [Fact]
    public void Unnamed_file_that_the_call_only_opened_is_not_a_read()
    {
        var labels = CallLabeler.Label(Call("", ReadmeText), [Accessed(Readme, ReadmeText, AccessKind.Open)]);
        Assert.Empty(labels);
    }

    [Fact]
    public void Files_that_share_only_common_lines_with_the_output_are_not_reads()
    {
        var labels = CallLabeler.Label(Call("cat src/Parser.cs", ParserText), [Mentioned(Parser, ParserText, OpenRead), Accessed(Reader, ReaderText)]);
        Assert.Equal([(Parser, "Read.Full")], Summary(labels));
    }

    [Fact]
    public void Each_of_two_files_with_the_same_header_is_a_full_read()
    {
        var call = Call("cat src/Parser.cs src/Reader.cs", ParserText + "\n" + ReaderText);
        var labels = CallLabeler.Label(call, [Mentioned(Parser, ParserText, OpenRead), Mentioned(Reader, ReaderText, OpenRead)]);
        Assert.Equal([(Parser, "Read.Full"), (Reader, "Read.Full")], Summary(labels));
    }

    [Fact]
    public void Copy_of_a_shown_file_that_the_call_did_not_read_is_not_a_read()
    {
        var copy = InRepo(@"bin\README.md");
        var labels = CallLabeler.Label(Call("Get-Content $env:REPO/README.md", ReadmeText), [Accessed(copy, ReadmeText, AccessKind.Open), Accessed(Readme, ReadmeText)]);
        Assert.Equal([(Readme, "Read.Full")], Summary(labels));
    }

    [Fact]
    public void Long_run_of_a_file_goes_to_that_file_before_single_lines_of_other_files()
    {
        var settings = InRepo("settings.json");
        var settingsText = Lines("{", "  \"hooks\": {", "    \"Stop\": [", "      \"say done\"", "    ]", "  }", "}");
        var hooks = InRepo("hooks.json");
        var hooksText = Lines("{", "  \"hooks\": {", "    \"PreToolUse\": [", "      \"sminer hook codex\"", "    ]", "  }", "}");
        var labels = CallLabeler.Label(Call("cat hooks.json settings.json", hooksText), [Mentioned(settings, settingsText, OpenRead), Mentioned(hooks, hooksText, OpenRead)]);
        Assert.Equal([(settings, (string?)null), (hooks, "Read.Full")], Summary(labels));
    }

    [Fact]
    public void Listed_file_without_content_is_a_path_without_action()
    {
        var labels = CallLabeler.Label(Call("rg -l rights", "README.md"), [Mentioned(Readme, ReadmeText, OpenRead)]);
        Assert.Equal([(Readme, (string?)null)], Summary(labels));
    }

    [Fact]
    public void File_that_the_agent_did_not_see_gets_no_label()
    {
        var labels = CallLabeler.Label(Call("rg -l nothing", ""), [Accessed(Readme, ReadmeText)]);
        Assert.Empty(labels);
    }

    [Fact]
    public void New_content_in_input_is_a_full_write()
    {
        var labels = CallLabeler.Label(Call($"Set-Content README.md @'\n{ReadmeText}\n'@", ""), [Written(Readme, ReadmeText)]);
        Assert.Equal([(Readme, "Write.Full")], Summary(labels));
    }

    [Fact]
    public void Patch_lines_in_input_are_a_partial_write()
    {
        var patch = Lines("*** Update File: README.md", "-Run the collector.", "+Run the collector with administrator rights.");
        var labels = CallLabeler.Label(Call(patch, "Success."), [Written(Readme, ReadmeText)]);
        Assert.Equal([(Readme, "Write.Part")], Summary(labels));
    }

    [Fact]
    public void Patch_that_shows_every_line_between_removed_lines_is_a_partial_write()
    {
        var patch = Lines(
            "*** Update File: README.md",
            "@@",
            " # Project readme",
            "-This project collects tool calls.",
            "+This project collects labeled tool calls.",
            "-Run the collector.",
            "+Run the collector with administrator rights.",
            " The review app shows random calls.");
        var labels = CallLabeler.Label(Call(patch, "Success."), [Written(Readme, ReadmeText, Rewrite)]);
        Assert.Equal([(Readme, "Write.Part")], Summary(labels));
    }

    [Fact]
    public void Redirect_into_a_file_is_a_full_write()
    {
        var log = InRepo("build.log");
        var labels = CallLabeler.Label(Call("dotnet build > build.log", ""), [Written(log, "Build succeeded.\n0 Warning(s)", Redirect)]);
        Assert.Equal([(log, "Write.Full")], Summary(labels));
    }

    [Fact]
    public void Log_file_that_a_started_process_writes_later_is_a_full_write()
    {
        var log = InRepo("test.log");
        var labels = CallLabeler.Label(Call("Start-Process pwsh -RedirectStandardOutput test.log", "Id 4120"), [Written(log, "", AccessKind.Open | AccessKind.Replace)]);
        Assert.Equal([(log, "Write.Full")], Summary(labels));
    }

    [Fact]
    public void Append_to_a_file_is_a_partial_write()
    {
        var log = InRepo("build.log");
        var labels = CallLabeler.Label(Call("dotnet build >> build.log", ""), [Written(log, "Build succeeded.\n0 Warning(s)", Append)]);
        Assert.Equal([(log, "Write.Part")], Summary(labels));
    }

    [Fact]
    public void Script_that_reads_and_rewrites_a_file_is_a_partial_write()
    {
        var call = Call("python -c \"p=Path('README.md'); p.write_text(p.read_text().replace('calls', 'tool calls'))\"", "");
        var labels = CallLabeler.Label(call, [Written(Readme, ReadmeText, Rewrite)]);
        Assert.Equal([(Readme, "Write.Part")], Summary(labels));
    }

    [Fact]
    public void Atomic_save_without_a_read_is_a_full_write()
    {
        var labels = CallLabeler.Label(Call("save README.md", ""), [Written(Readme, ReadmeText, AccessKind.Modified)]);
        Assert.Equal([(Readme, "Write.Full")], Summary(labels));
    }

    [Fact]
    public void Copied_file_is_a_path_without_action()
    {
        var copy = InRepo("README.copy.md");
        var labels = CallLabeler.Label(Call("cp README.md README.copy.md", ""), [Mentioned(Readme, ReadmeText, OpenRead), Written(copy, ReadmeText, Redirect)]);
        Assert.Equal([(Readme, (string?)null), (copy, (string?)null)], Summary(labels));
    }

    [Fact]
    public void Written_file_that_the_call_does_not_mention_gets_no_write()
    {
        var message = InRepo(@".git\COMMIT_EDITMSG");
        var labels = CallLabeler.Label(Call("git commit -m \"Run the collector with administrator rights.\"", ""), [Accessed(message, "Run the collector with administrator rights.", Redirect)]);
        Assert.Empty(labels);
    }

    [Fact]
    public void Unchanged_file_content_in_input_is_not_a_write_without_a_file_write()
    {
        var labels = CallLabeler.Label(Call(ReadmeText, ""), [Mentioned(Readme, ReadmeText, OpenRead)]);
        Assert.Equal([(Readme, (string?)null)], Summary(labels));
    }

    [Fact]
    public void Read_and_write_in_one_call_give_both_actions()
    {
        var call = Call($"cat README.md; Set-Content README.md @'\n{ReadmeText}\n'@", ReadmeText);
        var labels = CallLabeler.Label(call, [Written(Readme, ReadmeText, AccessKind.Open | AccessKind.Read | AccessKind.ReadBeforeWrite | AccessKind.Write)]);
        Assert.Equal([(Readme, "Read.Full"), (Readme, "Write.Full")], Summary(labels));
    }

    [Fact]
    public void Relevant_candidates_give_the_same_labels()
    {
        var call = Call("cat src/Parser.cs", ParserText);
        var unrelated = InRepo("notes.txt");
        var candidates = new[] { Mentioned(Parser, ParserText, OpenRead), Accessed(Reader, ReaderText), Accessed(unrelated, "Nothing in common with the call.") };
        var (labels, relevant) = CallLabeler.Run(call, candidates);
        Assert.DoesNotContain(relevant, candidate => candidate.Path == unrelated);
        Assert.Equal(Summary(labels), Summary(CallLabeler.Label(call, relevant)));
    }
}

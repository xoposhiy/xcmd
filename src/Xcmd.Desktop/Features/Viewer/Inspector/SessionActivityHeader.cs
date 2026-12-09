// @implements agent-session-overview
using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Layout;
using Avalonia.Media;
using Xcmd.Core;

namespace Xcmd.Desktop.Features.Viewer;

internal sealed class SessionActivityHeader : UserControl
{
    private static readonly string[] NumberUnits = ["", "K", "M", "B", "T"];
    internal const string ContextDefinition =
        "Context ≈ tokens added to agent histories.\n" +
        "Each request: input growth + new output, reasoning included.\n" +
        "Cached or resent input counts once.\n" +
        "Subagent or compaction: a new history. A fork skips the parent's part.\n" +
        "≥: some input is unknown.";
    private readonly SessionActivityReport report;
    private readonly Grid body = InspectorStyle.Grid("SessionActivity.infoLayout", "*", "Auto,Auto");
    private readonly Grid fields = InspectorStyle.Grid("SessionActivity.headerFields", "1.45*,1.05*,.85*,.85*", "Auto");
    private readonly TextBlock totals = InspectorStyle.Text("SessionActivity.totalTokensAndCost", "", 26, strong: true);
    private readonly Run totalContextValue = new() { Foreground = UiPalette.Focus };
    private readonly Run totalContextLabel = new();
    private readonly TextBlock selectedContext = InspectorStyle.Text("SessionActivity.selectedContext", "", 26, InspectorStyle.Accent, strong: true);
    private readonly TextBlock apiCost = InspectorStyle.Text("SessionActivity.apiCost", "", 21);
    private readonly Run costValue = new() { Foreground = UiPalette.Mark, FontWeight = FontWeight.Bold };
    private readonly Run costLabel = new();
    private readonly TextBlock duration = InspectorStyle.Text("SessionActivity.duration", "", 16);
    private readonly TextBlock selectedTime = InspectorStyle.Text("SessionActivity.selectedTime", "", 16, InspectorStyle.Accent);
    private readonly Border contextSelection;
    private readonly Border timeSelection;
    private readonly StackPanel split = InspectorStyle.Stack("SessionActivity.tokenSplit", 4);
    private readonly StackPanel skills = InspectorStyle.Stack("SessionActivity.skillRefs", 4);
    private readonly StackPanel servers = InspectorStyle.Stack("SessionActivity.serverRefs", 4);
    private readonly Control skillList;
    private readonly Control serverList;
    private bool compact;

    internal SessionActivityHeader(AgentSession session, SessionActivityReport report)
    {
        this.report = report;
        var summary = InspectorStyle.Stack("SessionActivity.summary", 6);
        totals.Inlines!.AddRange([totalContextValue, totalContextLabel]);
        contextSelection = SelectionValue("SessionActivity.contextSelection", selectedContext);
        summary.Children.Add(WithSelection("SessionActivity.contextLine", totals, contextSelection, ContextInfo()));
        apiCost.Inlines!.AddRange([costValue, costLabel]);
        summary.Children.Add(apiCost);
        Grid.SetIsSharedSizeScope(split, true);
        summary.Children.Add(split);

        var identity = InspectorStyle.Stack("SessionActivity.identity", 6);
        var agent = AgentSession.AgentName(session.Agent);
        if (report.Trace.Model is { } model) agent += " · " + model;
        var agentLine = InspectorStyle.Text("SessionActivity.agentName", agent, 21, strong: true);
        ToolTip.SetTip(agentLine, agent);
        identity.Children.Add(agentLine);
        identity.Children.Add(InspectorStyle.Text("SessionActivity.date", DateTimeOffset.FromUnixTimeMilliseconds(report.Trace.Start)
            .ToLocalTime().ToString("yyyy-MM-dd HH:mm"), 16, UiPalette.Secondary));
        timeSelection = SelectionValue("SessionActivity.timeSelection", selectedTime);
        identity.Children.Add(WithSelection("SessionActivity.elapsedLine", duration, timeSelection));
        identity.Children.Add(SessionIdRow(session.Id));

        skillList = ReferencesPanel("SessionActivity.skills", "SessionActivity.skillsHeading", "SessionActivity.skillScroll", "Skills", skills);
        serverList = ReferencesPanel("SessionActivity.servers", "SessionActivity.serversHeading", "SessionActivity.serverScroll", "MCP", servers);
        fields.ColumnSpacing = 24;
        fields.RowSpacing = 12;
        InspectorStyle.Put(fields, summary);
        InspectorStyle.Put(fields, identity, 1);
        InspectorStyle.Put(fields, skillList, 2);
        InspectorStyle.Put(fields, serverList, 3);

        body.RowSpacing = 12;
        InspectorStyle.Put(body, InspectorStyle.Text("SessionActivity.infoTitle", "Info", 23, strong: true));
        InspectorStyle.Put(body, fields, 0, 1);
        Content = InspectorStyle.Box("SessionActivity.infoSurface", body, UiPalette.Surface, new Thickness(18, 12, 18, 16));
    }

    private static TextBlock Label([FeedbackId] string id, string label) =>
        InspectorStyle.Text(id, label, 16, UiPalette.Secondary, strong: true);

    private static Grid SessionIdRow(Guid sessionId)
    {
        var id = sessionId.ToString("D");
        var row = InspectorStyle.Grid("SessionActivity.sessionId", "*,Auto");
        row.HorizontalAlignment = HorizontalAlignment.Left;
        row.ColumnSpacing = 4;
        var value = InspectorStyle.Text("SessionActivity.sessionIdValue", id, UiPalette.MetaSize, UiPalette.Secondary);
        ToolTip.SetTip(value, id);
        InspectorStyle.Put(row, value);
        InspectorStyle.Put(row, InspectorStyle.CopySessionId("SessionActivity.copySessionId", "SessionActivity.copySessionIdIcon", id), 1);
        return row;
    }

    private static Grid WithSelection([FeedbackId] string id, TextBlock total, Border selection, Control? info = null)
    {
        var line = InspectorStyle.Grid(id, "Auto,Auto,*");
        line.ColumnSpacing = 8;
        InspectorStyle.Put(line, total);
        if (info != null) InspectorStyle.Put(line, info, 1);
        InspectorStyle.Put(line, selection, 2);
        return line;
    }

    private static Control ContextInfo()
    {
        var glyph = Geometry.Parse("M 8,0 A 8,8 0 1 1 7.99,0 Z M 8,1.5 A 6.5,6.5 0 1 0 8.01,1.5 Z " +
            "M 7,3.5 H 9 V 5.5 H 7 Z M 7,7 H 9 V 12.5 H 7 Z");
        var icon = new PathIcon { Data = glyph, Width = 16, Height = 16, Foreground = UiPalette.Secondary }
            .WithFeedbackId("SessionActivity.contextInfoIcon");
        var info = new Border
        {
            Background = Brushes.Transparent,
            Padding = new Thickness(2),
            VerticalAlignment = VerticalAlignment.Center,
            Child = icon
        }.WithFeedbackId("SessionActivity.contextInfo");
        AutomationProperties.SetName(info, "What Context means");
        AutomationProperties.SetHelpText(info, ContextDefinition);
        ToolTip.SetTip(info, new TextBlock { Text = ContextDefinition, TextWrapping = TextWrapping.Wrap, MaxWidth = 420 }
            .WithFeedbackId("SessionActivity.contextInfoText"));
        ToolTip.SetShowDelay(info, 0);
        return info;
    }

    private static Border SelectionValue([FeedbackId] string id, TextBlock value) => new Border
    {
        BorderBrush = InspectorStyle.AccentEdge,
        BorderThickness = new Thickness(1, 0, 0, 0),
        Padding = new Thickness(8, 0, 0, 0),
        VerticalAlignment = VerticalAlignment.Center,
        Child = value
    }.WithFeedbackId(id);

    internal void Compact(bool compact)
    {
        if (this.compact == compact) return;
        this.compact = compact;
        selectedContext.FontSize = totals.FontSize = compact ? 21 : 26;
        body.RowSpacing = compact ? 8 : 12;
        fields.RowSpacing = compact ? 8 : 12;
        fields.ColumnDefinitions = new ColumnDefinitions(compact ? "1.3*,*" : "1.45*,1.05*,.85*,.85*");
        fields.RowDefinitions = new RowDefinitions(compact ? "Auto,Auto" : "Auto");
        Avalonia.Controls.Grid.SetColumn(skillList, compact ? 0 : 2);
        Avalonia.Controls.Grid.SetColumn(serverList, compact ? 1 : 3);
        Avalonia.Controls.Grid.SetRow(skillList, compact ? 1 : 0);
        Avalonia.Controls.Grid.SetRow(serverList, compact ? 1 : 0);
    }

    internal void Update(IReadOnlyList<SessionResponseActivity> selection, SessionActivityMetrics? selected, long? active)
    {
        var all = report.Totals;
        var context = SetMetric(totalContextValue, totalContextLabel, ContextAmount(all), "Context");
        AutomationProperties.SetName(totals, context);
        ToolTip.SetTip(totals, context + "\n\n" + ContextDefinition);
        var cost = SetMetric(costValue, costLabel, CostAmount(all), "API cost");
        AutomationProperties.SetName(apiCost, cost);
        ToolTip.SetTip(apiCost, cost + "\nSum of recorded API calls at the model's rates, including cached input and model output.");
        duration.Text = "Elapsed " + InspectorStyle.Duration(report.Trace.End - report.Trace.Start);
        timeSelection.IsVisible = active.HasValue;
        if (active is { } time) SetSelectedValue(selectedTime, "Selected time", InspectorStyle.Duration(time));
        contextSelection.IsVisible = selected != null;
        if (selected != null) SetSelectedValue(selectedContext, "Selected context", ContextAmount(selected));
        split.Children.Clear();
        var actions = all.ContextByAction;
        var picked = selected?.ContextByAction;
        var largest = Math.Max(all.StartupContextTokens, Math.Max(actions.Read, Math.Max(actions.Write, actions.Other)));
        split.Children.Add(TokenRow("Startup context", UiPalette.Text, largest, all.ContextTokensAdded,
            all.StartupContextTokens, selected?.StartupContextTokens,
            "The recorded input tokens in the first model request of each history. Includes system instructions, tool descriptions, " +
            "the first user prompt and cached input. The model's tool calls and their results count separately. " +
            "After compaction a new history starts. A fork counts only input added to the parent history."));
        split.Children.Add(TokenRow("Read", SessionActionGlyph.Read, largest, all.ContextTokensAdded, actions.Read, picked?.Read,
            "Estimated tokens for tool calls that read files. Xcmd assigns a share of new input and output tokens based on the length " +
            "of recorded tool arguments and results."));
        split.Children.Add(TokenRow("Write", SessionActionGlyph.Write, largest, all.ContextTokensAdded, actions.Write, picked?.Write,
            "Estimated tokens for tool calls that change files. Xcmd assigns a share of new input and output tokens based on the length " +
            "of recorded tool arguments and results."));
        split.Children.Add(TokenRow("Other", SessionActionGlyph.Run, largest, all.ContextTokensAdded, actions.Other, picked?.Other,
            "Includes later prompts, model replies, reasoning and other tool activity such as running commands. " +
            "Xcmd uses recorded reasoning counts when available and estimates the remaining shares from the length of recorded text."));
        var entries = selection.ToHashSet();
        ShowReferences(skills, report.Skills, entries);
        ShowReferences(servers, report.Servers, entries);
    }

    private static void SetSelectedValue(TextBlock text, string label, string? value)
    {
        text.Text = value ?? "—";
        var description = label + " " + (value ?? "unavailable");
        AutomationProperties.SetName(text, description);
        ToolTip.SetTip(text, description);
    }

    internal static string SetMetric(Run value, Run label, string? amount, string name)
    {
        value.Text = amount ?? "";
        label.Text = amount != null ? " " + name : name + " unavailable";
        return value.Text + label.Text;
    }

    internal static string? ContextAmount(SessionActivityMetrics metrics) =>
        ContextAmount(metrics.ContextTokensAdded, metrics.IncompleteContext == 0);

    internal static string? ContextAmount(decimal amount, bool complete)
    {
        if (!complete && amount == 0) return null;
        var prefix = complete ? "" : "≥";
        return prefix + CompactNumber(amount);
    }

    internal static string? CostAmount(SessionActivityMetrics metrics)
    {
        if (metrics.MissingCosts > 0 && metrics.ApiCost == 0) return null;
        var prefix = metrics.MissingCosts > 0 ? "≥" : "";
        return prefix + "$" + FormatMetric(RoundMetric(metrics.ApiCost));
    }

    private static decimal RoundMetric(decimal amount) => amount >= 10m
        ? decimal.Round(amount, 0, MidpointRounding.AwayFromZero)
        : decimal.Parse(amount.ToString("G3", CultureInfo.InvariantCulture), NumberStyles.Float, CultureInfo.InvariantCulture);

    private static string CompactNumber(decimal amount)
    {
        var unit = 0;
        while (amount >= 1_000m && unit < NumberUnits.Length - 1)
        {
            amount /= 1_000m;
            unit++;
        }
        var rounded = RoundMetric(amount);
        if (rounded == 1_000m && unit < NumberUnits.Length - 1) return "1" + NumberUnits[unit + 1];
        return FormatMetric(rounded) + NumberUnits[unit];
    }

    private static string FormatMetric(decimal amount) =>
        amount.ToString("0.############################", CultureInfo.InvariantCulture);

    private static Control TokenRow(string label, IBrush color, decimal largest, decimal total, decimal amount, decimal? selected,
        string explanation)
    {
        var row = InspectorStyle.Grid("SessionActivity.tokenKind", "Auto,Auto,Auto,*");
        row.Background = Brushes.Transparent;
        row.ColumnDefinitions[0].SharedSizeGroup = "Action";
        row.ColumnDefinitions[1].SharedSizeGroup = "Total";
        row.ColumnDefinitions[2].SharedSizeGroup = "Selection";
        row.ColumnSpacing = 6;
        var name = InspectorStyle.Text("SessionActivity.tokenKindLabel", label, 14, UiPalette.Secondary);
        AutomationProperties.SetHelpText(name, explanation);
        InspectorStyle.Put(row, name);
        var track = new Grid { Height = 10, VerticalAlignment = VerticalAlignment.Center }.WithFeedbackId("SessionActivity.tokenBar");
        var share = total > 0 ? (double)(amount / total) : 0;
        Split(track, largest > 0 ? (double)(amount / largest) : 0);
        var bar = new Grid().WithFeedbackId("SessionActivity.tokenTotalBar");
        bar.Background = color;
        if (selected is { } value && amount > 0)
        {
            bar.Background = null;
            InspectorStyle.Put(bar, new Border { Background = color, Opacity = 0.4 }.WithFeedbackId("SessionActivity.dimmedTokenBar"));
            var selection = new Grid().WithFeedbackId("SessionActivity.selectedTokenTrack");
            Split(selection, Math.Clamp((double)(value / amount), 0, 1));
            InspectorStyle.Put(selection, new Border { Background = color, BorderBrush = InspectorStyle.Accent, BorderThickness = new Thickness(0, 0, 0, 2) }
                .WithFeedbackId("SessionActivity.selectedTokenBar"));
            InspectorStyle.Put(bar, selection);
        }
        InspectorStyle.Put(track, bar);
        InspectorStyle.Put(row, track, 3);
        var usage = InspectorStyle.Text("SessionActivity.tokenKindTotal", $"{CompactNumber(amount)} · {share:P0}", 14, UiPalette.Secondary);
        usage.TextTrimming = TextTrimming.None;
        usage.TextAlignment = TextAlignment.Right;
        InspectorStyle.Put(row, usage, 1);
        if (selected is { } part)
        {
            var picked = InspectorStyle.Text("SessionActivity.tokenKindSelection", "", 14, InspectorStyle.Accent);
            picked.TextTrimming = TextTrimming.None;
            picked.TextAlignment = TextAlignment.Right;
            SetSelectedValue(picked, "Selected " + label.ToLowerInvariant() + " context", CompactNumber(part));
            InspectorStyle.Put(row, SelectionValue("SessionActivity.tokenSelectionFrame", picked), 2);
        }
        ToolTip.SetTip(row, new TextBlock
        {
            Text = $"{label} · {amount:N0} tokens\n\n{explanation}",
            TextWrapping = TextWrapping.Wrap,
            MaxWidth = 340
        }.WithFeedbackId("SessionActivity.tokenKindHelp"));
        return row;
    }

    private static void Split(Grid track, double fraction)
    {
        track.ColumnDefinitions.Add(new(new GridLength(fraction, GridUnitType.Star)));
        track.ColumnDefinitions.Add(new(new GridLength(1 - fraction, GridUnitType.Star)));
    }

    private static Control ReferencesPanel([FeedbackId] string id, [FeedbackId] string titleId, [FeedbackId] string scrollId,
        string title, Control list)
    {
        var panel = InspectorStyle.Stack(id, 6);
        panel.Children.Add(Label(titleId, title));
        panel.Children.Add(new ScrollViewer { MaxHeight = 102, Content = list }.WithFeedbackId(scrollId));
        return panel;
    }

    private static void ShowReferences(StackPanel panel, IReadOnlyList<SessionActivityReference> items, HashSet<SessionResponseActivity> selected)
    {
        panel.Children.Clear();
        if (items.Count == 0) panel.Children.Add(InspectorStyle.Text("SessionActivity.noReferences", "—", 16, UiPalette.Secondary));
        foreach (var item in items)
        {
            var refs = item.Responses.Select(entry => entry.Number).Distinct().ToArray();
            var highlighted = item.Responses.Any(selected.Contains);
            var text = InspectorStyle.Text("SessionActivity.reference",
                item.Name + " (" + string.Join(", ", refs.Take(3)) + (refs.Length > 3 ? ", …)" : ")"),
                16, highlighted ? InspectorStyle.Accent : UiPalette.Text);
            if (highlighted) text.Background = InspectorStyle.AccentSurface;
            ToolTip.SetTip(text, item.Name + " · " + string.Join(", ", refs));
            panel.Children.Add(text);
        }
    }
}

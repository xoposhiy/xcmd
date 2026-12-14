// @implements agent-session-file-spending, agent-session-orientation
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Styling;
using Xcmd.Core.Sessions;
using Xcmd.Desktop.Features.Viewer.Inspector.Presentation;
using Path = Avalonia.Controls.Shapes.Path;

namespace Xcmd.Desktop.Features.Viewer.Inspector.Files;

internal static class SessionActivityFileFilter
{
    private const string FilterClass = "file-kind-filter";
    private static readonly Geometry CheckMark = Geometry.Parse("M1,6 L4,9 L10,2");

    internal static IBrush Color(SessionFileKind kind) => kind switch
    {
        SessionFileKind.Source => InspectorStyle.Color("source"),
        SessionFileKind.Tests => InspectorStyle.Color("tests"),
        SessionFileKind.Docs => InspectorStyle.Color("docs"),
        _ => UiPalette.Text
    };

    internal static ToggleButton Create(SessionFileKind kind)
    {
        var title = kind.ToString();
        var color = Color(kind);
        var button = new ToggleButton
        {
            Content = title,
            IsChecked = true,
            Margin = new Thickness(0, 0, 5, 5),
            MinHeight = UiPalette.ControlHeight,
            Template = new FuncControlTemplate<ToggleButton>((toggle, scope) =>
            {
                var check = new Path
                {
                    Name = "Included",
                    Data = CheckMark,
                    Stroke = color,
                    StrokeThickness = 1.5,
                    Width = 12,
                    Height = 12,
                    VerticalAlignment = VerticalAlignment.Center
                }.WithFeedbackId("SessionActivity.fileFilterCheck");
                scope.Register("Included", check);

                var content = InspectorStyle.Grid("SessionActivity.fileFilterContent", "12,Auto");
                content.ColumnSpacing = 5;
                content.IsHitTestVisible = false;
                InspectorStyle.Put(content, check);
                InspectorStyle.Put(content, InspectorStyle.Text("SessionActivity.fileFilterLabel", title, 15, color), 1);
                var face = new Border
                {
                    Padding = new Thickness(7, 3),
                    BorderThickness = new Thickness(1),
                    Child = content
                }.WithFeedbackId("SessionActivity.fileFilterFace");
                face.Bind(Border.BackgroundProperty, toggle.GetObservable(TemplatedControl.BackgroundProperty));
                face.Bind(Border.BorderBrushProperty, toggle.GetObservable(TemplatedControl.BorderBrushProperty));
                return face;
            })
        }.WithFeedbackId("SessionActivity.fileFilter");
        button.Classes.Add(FilterClass);
        AutomationProperties.SetName(button, title);
        return button;
    }

    internal static void AddStyles(WrapPanel panel)
    {
        panel.Styles.Add(new Style(s => s.OfType<ToggleButton>().Class(FilterClass))
        {
            Setters =
            {
                new Setter(TemplatedControl.BackgroundProperty, Brushes.Transparent),
                new Setter(TemplatedControl.BorderBrushProperty, UiPalette.ControlBorder)
            }
        });
        panel.Styles.Add(new Style(s => s.OfType<ToggleButton>().Class(FilterClass).Class(":checked"))
        {
            Setters = { new Setter(TemplatedControl.BackgroundProperty, UiPalette.Raised) }
        });
        panel.Styles.Add(new Style(s => s.OfType<ToggleButton>().Class(FilterClass)
            .PropertyEquals(ToggleButton.IsCheckedProperty, false).Template().OfType<Path>().Name("Included"))
        {
            Setters = { new Setter(Visual.OpacityProperty, 0d) }
        });
        panel.Styles.Add(new Style(s => s.OfType<ToggleButton>().Class(FilterClass).Class(":pointerover"))
        {
            Setters = { new Setter(TemplatedControl.BorderBrushProperty, UiPalette.Secondary) }
        });
        panel.Styles.Add(new Style(s => s.OfType<ToggleButton>().Class(FilterClass).Class(":focus-visible"))
        {
            Setters = { new Setter(TemplatedControl.BorderBrushProperty, UiPalette.Focus) }
        });
        panel.Styles.Add(new Style(s => s.OfType<ToggleButton>().Class(FilterClass).Class(":pressed"))
        {
            Setters = { new Setter(TemplatedControl.BackgroundProperty, InspectorStyle.Subtle) }
        });
    }
}

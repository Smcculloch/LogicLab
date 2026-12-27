using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using LogicLab.Core.Electronics;
using LogicLab.Core.Model;

namespace LogicLab.App.Controls;

/// <summary>The oscilloscope under the workspace: a row of controls above its screen, the <see cref="ScopeView"/>.</summary>
public sealed class ScopePanel : UserControl
{
    private readonly ComboBox time = new() { Width = 100, FontSize = 12 }, trigger = new() { Width = 116, FontSize = 12 };
    private readonly Button probe = new() { Content = "Add Probe", FontSize = 12 };
    private readonly Button live = new() { Content = "Back to now", FontSize = 12, IsVisible = false };
    private CircuitCanvas? canvas;
    private bool updating;
    private int?[] triggers = [];

    public ScopePanel()
    {
        time.ItemsSource = ScopeSettings.TimeScales.Select(s => Units.Format(s, "s")).ToList();
        ToolTip.SetTip(probe, "Then click what to measure: a pin, a hole in a breadboard, or a wire.");
        ToolTip.SetTip(time, "The time from one vertical line to the next. The mouse wheel changes it too.");
        ToolTip.SetTip(trigger, "Holds a repeating signal still: the picture starts where this channel rises. Off: it scrolls by.");
        ToolTip.SetTip(live, "You dragged the picture back in time. This follows the present again.");
        var close = new Button { Content = "×", Classes = { "tabclose" }, VerticalAlignment = VerticalAlignment.Center };
        ToolTip.SetTip(close, "Close the oscilloscope (F8). Its probes stay.");

        var bar = new DockPanel { Margin = new Thickness(10, 5) };
        DockPanel.SetDock(close, Dock.Right);
        bar.Children.Add(close);
        bar.Children.Add(new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            Children = { Text("OSCILLOSCOPE", "section"), probe, Text("Time per square"), time, Text("Trigger"), trigger, live },
        });
        var root = new DockPanel();
        DockPanel.SetDock(bar, Dock.Top);
        root.Children.Add(bar);
        root.Children.Add(View);
        Content = new Border { Classes = { "side" }, Child = root };

        close.Click += (_, _) => CloseRequested?.Invoke(this, EventArgs.Empty);
        probe.Click += (_, _) => ProbeRequested?.Invoke(this, EventArgs.Empty);
        live.Click += (_, _) => Set(s => s.End = null);
        time.SelectionChanged += (_, _) => Set(s => s.SecondsPerDivision = ScopeSettings.TimeScales[Math.Max(0, time.SelectedIndex)]);
        trigger.SelectionChanged += (_, _) => Set(s => s.Trigger = triggers.ElementAtOrDefault(trigger.SelectedIndex));
        View.SettingsChanged += (_, _) => Refresh();
        View.ProbeClicked += (_, p) => canvas?.Select([p.Part]);
        View.RemoveRequested += (_, p) => canvas?.RemoveProbes([p]);

        static TextBlock Text(string text, string style = "dim") => new() { Text = text, Classes = { style }, FontSize = 12, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(style == "dim" ? 6 : 0, 0, 0, 0) };
    }

    public ScopeView View { get; } = new();

    public event EventHandler? CloseRequested;
    public event EventHandler? ProbeRequested;

    internal ComboBox TimeBox => time;
    internal ComboBox TriggerBox => trigger;
    internal Button ProbeButton => probe;
    internal Button LiveButton => live;

    public void Attach(CircuitCanvas shown) => canvas = shown;

    /// <summary>Shows a project's probes, after switching to it or after any edit.</summary>
    public void Show(Workspace workspace, ScopeSettings settings)
    {
        View.Show(workspace, settings);
        Refresh();
    }

    private void Set(Action<ScopeSettings> change)
    {
        if (updating) return;
        change(View.Settings);
        Refresh();
    }

    private void Refresh()
    {
        updating = true;
        var settings = View.Settings;
        time.SelectedIndex = Array.IndexOf(ScopeSettings.TimeScales, settings.SecondsPerDivision);
        int?[] channels = [null, .. canvas?.Workspace.Circuit.Probes.Select(p => (int?)p.Channel) ?? []];
        if (!channels.SequenceEqual(triggers) || trigger.ItemsSource is null)
        {
            triggers = channels;
            trigger.ItemsSource = channels.Select(c => c is null ? "Off" : $"Channel {c + 1}").ToList();
        }
        trigger.SelectedIndex = Math.Max(0, Array.IndexOf(channels, settings.Trigger));
        live.IsVisible = settings.End is not null;
        updating = false;
        View.RefreshLabels();
    }
}

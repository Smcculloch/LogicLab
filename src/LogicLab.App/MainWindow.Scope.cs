using Avalonia.Controls;
using Avalonia.Interactivity;

namespace LogicLab.App;

/// <summary>The oscilloscope under the workspace. Each project has its own probes and settings.</summary>
public partial class MainWindow
{
    private double scopeHeight = 230;

    private void AttachScope()
    {
        Scope.Attach(Canvas);
        Scope.CloseRequested += (_, _) => OpenScope(false);
        Scope.ProbeRequested += (_, _) =>
        {
            if (Canvas.IsProbing)
            {
                Canvas.CancelGesture();
                return;
            }
            Canvas.BeginProbing();
            HintText.Text = "Click what to measure: a pin, a hole or a wire. Esc cancels.";
        };
        Canvas.ProbingEnded += (_, _) => HintText.Text = "";
        Canvas.ProbeAdded += (_, _) => OpenScope(true);
    }

    private void OnToggleScope(object? sender, RoutedEventArgs e) => OpenScope(!active.Scope.IsOpen);

    internal void OpenScope(bool open)
    {
        active.Scope.IsOpen = open;
        ShowScope();
    }

    /// <summary>Brings the panel in line with the active project.</summary>
    private void ShowScope()
    {
        bool open = active.Scope.IsOpen;
        var row = WorkArea.RowDefinitions[2];
        if (open != Scope.IsVisible)
        {
            if (!open) scopeHeight = row.ActualHeight;
            row.Height = open ? new GridLength(scopeHeight) : GridLength.Auto;
            row.MinHeight = open ? 110 : 0;
            WorkArea.RowDefinitions[0].MinHeight = 150;
            Scope.IsVisible = ScopeSplitter.IsVisible = open;
        }
        ScopeMenu.IsChecked = open;
        Scope.Show(Current, active.Scope);
    }
}

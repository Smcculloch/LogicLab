using Avalonia.Controls;
using Avalonia.Interactivity;
using LogicLab.Core.Examples;

namespace LogicLab.App;

/// <summary>The sidebar: the parts and the Library are its two pages. It can be made wider, or hidden.</summary>
public partial class MainWindow
{
    private const double SidebarWidth = 264, SidebarMinWidth = 220, SidebarMaxWidth = 480;

    private void AttachLibrary()
    {
        Library.Attach(preferences);
        Library.ExampleRequested += (_, request) => OpenFromLibrary(request.Example, request.NewTab);
        Library.CheckRequested += (_, lesson) => CheckExercise(lesson);
        Library.PartRequested += (_, id) =>
        {
            if (Current.Circuit.Find(id) is { } part) Canvas.Reveal(part);
            else HintText.Text = "That part is gone.";
        };
        Library.Left += (_, _) => Canvas.Focus();
        SidebarSplitter.DragCompleted += (_, _) =>
            preferences.Sidebar = preferences.Sidebar with { Width = MainArea.ColumnDefinitions[0].ActualWidth };
        ShowSidebar();
    }

    /// <summary>
    /// Opens a lesson or example, or goes to its tab if it is open already. One that nobody has changed makes way for the
    /// next, so that going through a course does not leave a row of tabs behind.
    /// </summary>
    internal void OpenFromLibrary(Example example, bool newTab = false)
    {
        if (Canvas.IsPlacing) Canvas.CancelPlacement();
        if (!newTab && documents.FirstOrDefault(d => d.Workspace.Example == example) is { } open)
        {
            if (example.IsLesson) preferences.LastLesson = example.Name;
            Activate(open);
        }
        else
        {
            bool isBeingProgrammed = programEditors.Keys.Any(k => k.Item1 == Current);
            OpenExample(example, replaceActive: !newTab && active.IsUnchangedExample && !isBeingProgrammed);
        }
        Canvas.Focus();
    }

    /// <summary>Checks the exercise on a copy of the circuit, on another thread: the window carries on meanwhile.</summary>
    private async void CheckExercise(Example lesson)
    {
        if (Current.Example != lesson) return;
        Library.ShowChecking();
        ExerciseResult result;
        try
        {
            var check = ExampleCircuits.PrepareCheck(lesson, Current.Circuit);
            result = await Task.Run(check);
        }
        catch (Exception e)
        {
            // A circuit can be changed beyond what the check knows. That is no reason to lose it.
            result = new ExerciseResult(false, $"This circuit could not be checked: {e.Message}", []);
        }
        Library.ShowResult(lesson, result);
    }

    private void OnOpenLibrary(object? sender, RoutedEventArgs e)
    {
        preferences.Sidebar = preferences.Sidebar with { LibraryShown = true, Hidden = false };
        ShowSidebar();
        Library.FocusSearch();
    }

    private void OnShowParts(object? sender, RoutedEventArgs e) => ShowPage(library: false);

    private void OnShowLibrary(object? sender, RoutedEventArgs e) => ShowPage(library: true);

    private void ShowPage(bool library)
    {
        preferences.Sidebar = preferences.Sidebar with { LibraryShown = library };
        ShowSidebar();
    }

    private void OnToggleSidebar(object? sender, RoutedEventArgs e)
    {
        preferences.Sidebar = preferences.Sidebar with { Hidden = !preferences.Sidebar.Hidden };
        ShowSidebar();
        if (preferences.Sidebar.Hidden) Canvas.Focus(); // not left in a search box that is gone
    }

    /// <summary>Brings the sidebar in line with the preferences.</summary>
    private void ShowSidebar()
    {
        var (library, hidden, width) = preferences.Sidebar;
        var column = MainArea.ColumnDefinitions[0];
        column.MinWidth = hidden ? 0 : SidebarMinWidth;
        column.MaxWidth = SidebarMaxWidth;
        column.Width = new GridLength(hidden ? 0 : width > 0 ? Math.Clamp(width, SidebarMinWidth, SidebarMaxWidth) : SidebarWidth);
        Sidebar.IsVisible = SidebarSplitter.IsVisible = SidebarEdge.IsVisible = SidebarMenu.IsChecked = !hidden;
        PartsPage.IsChecked = Palette.IsVisible = !library;
        LibraryPage.IsChecked = Library.IsVisible = library;
    }
}

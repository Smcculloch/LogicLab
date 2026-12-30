using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using LogicLab.App.Controls;
using LogicLab.App.Rendering;
using LogicLab.Core.Components;
using LogicLab.Core.Electronics;
using LogicLab.Core.Examples;
using LogicLab.Core.Model;
using LogicLab.Core.Serialization;
using LogicLab.Core.Simulation;

namespace LogicLab.App;

public partial class MainWindow : Window
{
    private static readonly double[] Speeds = [0.25, 0.5, 1, 2, 5, 10];

    private static readonly FilePickerFileType CircuitFileType = new("LogicLab circuit")
    {
        Patterns = ["*" + CircuitSerializer.FileExtension],
        MimeTypes = ["application/json"],
    };

    private static readonly FilePickerFileType PngFileType = new("PNG image") { Patterns = ["*.png"], MimeTypes = ["image/png"] };

    private readonly List<Document> documents = [];
    private readonly Dictionary<(Workspace, Guid), ProgramEditorWindow> programEditors = [];
    private readonly RecentFiles recentFiles;
    private readonly Preferences preferences;
    private readonly Recovery recovery;
    private readonly DispatcherTimer timer;
    private readonly Stopwatch clock = Stopwatch.StartNew();
    private Document active = null!;
    private double lastTick, lastStatus;
    private long lastGeneration = -1;
    private bool running = true;
    private bool closeConfirmed;
    private string? pendingOpenPath;

    public MainWindow() : this(null) { }

    /// <param name="openPath">File to open on startup (command line).</param>
    /// <param name="recentFiles">Recent-files store; defaults to the user's settings folder.</param>
    /// <param name="preferences">Remembered settings; default to the user's settings folder.</param>
    /// <param name="chipLibrary">The user's own chips; default to a folder beside their settings.</param>
    /// <param name="recovery">Copies of unsaved work; default to a folder beside the settings too.</param>
    public MainWindow(string? openPath, RecentFiles? recentFiles = null, Preferences? preferences = null, ChipLibrary? chipLibrary = null, Recovery? recovery = null)
    {
        InitializeComponent();
        Icon = CreateIcon();
        pendingOpenPath = openPath;
        this.recentFiles = recentFiles ?? new RecentFiles(RecentFiles.DefaultStorePath);
        this.recentFiles.Changed += (_, _) => BuildRecentMenu();
        this.preferences = preferences ?? new Preferences(Preferences.DefaultStorePath);
        BurnOutMenu.IsChecked = this.preferences.PartsBurnOut;
        this.chipLibrary = chipLibrary ?? new ChipLibrary(ChipLibrary.DefaultFolder);
        this.recovery = recovery ?? new Recovery(Recovery.DefaultFolder);

        Palette.Canvas = Canvas;
        Palette.Hint += (_, text) => HintText.Text = text;
        Properties.Attach(Canvas);
        AttachChips();
        AttachScope();
        AttachLibrary();
        AttachRecovery();

        Canvas.SelectionChanged += (_, _) => UpdateCommands();
        Canvas.ViewChanged += (_, _) => ZoomText.Text = $"{Canvas.Zoom * 100:0}%";
        Canvas.ComponentActivated += (_, component) =>
        {
            if (component is ElectricalPart chip && ChipLanguage.For(chip) is not null) OpenProgramEditor(chip);
            else if (component is CustomChip custom) EditChip(custom.Definition);
            else if (component is SerialTerminal terminal) OpenTerminal(terminal);
            else Properties.FocusFirstEditor();
        };
        Properties.EditProgramRequested += (_, chip) => OpenProgramEditor(chip);
        Properties.TerminalRequested += (_, terminal) => OpenTerminal(terminal);
        Properties.LoadRomRequested += (_, rom) => LoadRom(rom);
        Properties.WriteRomRequested += (_, rom) => OpenEepromWriter(rom);
        Properties.SaveRomRequested += (_, rom) => SaveRom(rom);
        Properties.StartAgainRequested += (_, _) => StartAgain();
        Canvas.PlacementEnded += (_, _) => HintText.Text = "";
        Tabs.TabSelected += (_, doc) => Activate(doc);
        Tabs.TabCloseRequested += async (_, doc) => await CloseDocumentAsync(doc);

        Activate(AddDocument(new Workspace()));
        BuildRecentMenu();
        AddHandler(KeyDownEvent, OnWindowKeyDown, RoutingStrategies.Bubble);
        AddHandler(KeyDownEvent, OnTabSwitchKeyDown, RoutingStrategies.Tunnel);
        Closing += OnWindowClosing;
        Opened += OnOpened;
        ScreenFit.Keep(this);

        timer = new DispatcherTimer(TimeSpan.FromMilliseconds(15), DispatcherPriority.Render, OnTick);
        timer.Start();
        UpdateRunButton();
    }

    /// <summary>The workspace of the tab being shown. Only this one simulates; background tabs are paused.</summary>
    private Workspace Current => active.Workspace;

    internal IReadOnlyList<Document> Documents => documents;
    internal Document ActiveDocument => active;

    /// <summary>Draws the app logo (gradient tile with an AND gate) so every platform gets a window icon.</summary>
    private static WindowIcon CreateIcon()
    {
        var bitmap = new RenderTargetBitmap(new PixelSize(128, 128), new Vector(96, 96));
        using (var ctx = bitmap.CreateDrawingContext())
        {
            var tile = new LinearGradientBrush
            {
                StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
                EndPoint = new RelativePoint(1, 1, RelativeUnit.Relative),
                GradientStops = { new GradientStop(Color.Parse("#2EE58E"), 0), new GradientStop(Color.Parse("#1C8FFF"), 1) },
            };
            ctx.DrawRectangle(tile, null, new Rect(4, 4, 120, 120), 28, 28);
            var ink = new SolidColorBrush(Color.Parse("#0B0F16"));
            ctx.DrawGeometry(ink, null, StreamGeometry.Parse("M34,34 H62 C82,34 96,47 96,64 C96,81 82,94 62,94 H34 Z"));
            var pen = new Pen(ink, 7, lineCap: PenLineCap.Round);
            ctx.DrawLine(pen, new Point(16, 50), new Point(34, 50));
            ctx.DrawLine(pen, new Point(16, 78), new Point(34, 78));
            ctx.DrawLine(pen, new Point(96, 64), new Point(112, 64));
        }
        return new WindowIcon(bitmap);
    }

    private void OnOpened(object? sender, EventArgs e)
    {
        Canvas.Focus();
        if (pendingOpenPath is { } path)
        {
            pendingOpenPath = null;
            OpenFile(path);
        }
        _ = OfferUnsavedWork();
    }

    // ---- Simulation loop ------------------------------------------------------------------------

    /// <summary>Whether the simulation follows real time. Tests turn this off and advance it themselves.</summary>
    internal bool FollowsRealTime
    {
        get => timer.IsEnabled;
        set => timer.IsEnabled = value;
    }

    private void OnTick(object? sender, EventArgs e)
    {
        double now = clock.Elapsed.TotalSeconds;
        double dt = Math.Min(now - lastTick, 0.1);
        lastTick = now;

        var sim = Current.Simulator;
        sim.Electrical.PartsBurnOut = preferences.PartsBurnOut; // undo and opening files bring a new simulator
        if (running) RunWithinFrame(sim, dt * Speeds[Math.Clamp(SpeedBox.SelectedIndex, 0, Speeds.Length - 1)]);
        else if (Current.Circuit.HasPendingChanges) sim.Propagate();

        if (sim.Generation != lastGeneration)
        {
            lastGeneration = sim.Generation;
            Canvas.InvalidateVisual();
        }
        if (Scope.IsVisible) Scope.View.InvalidateVisual();

        if (now - lastStatus > 0.1)
        {
            lastStatus = now;
            if (Scope.IsVisible) Scope.View.RefreshLabels();
            UpdateSimStatus();
            Properties.RefreshLiveValues();
            RefreshTerminals();
        }
    }

    /// <summary>Real time one tick may spend simulating, so the window stays responsive.</summary>
    private const double FrameBudgetSeconds = 0.010;

    /// <summary>
    /// Runs the simulation for <paramref name="seconds"/>, in slices, until the tick's budget of real time is spent. A
    /// circuit too heavy to simulate in real time (a 6502 computer on breadboards) then runs slower than real time,
    /// instead of freezing the window while it catches up.
    /// </summary>
    private static void RunWithinFrame(Simulator sim, double seconds)
    {
        long start = Stopwatch.GetTimestamp();
        double slice = Math.Max(0.005, seconds / 8);
        while (seconds > 1e-12)
        {
            double step = Math.Min(slice, seconds);
            sim.Run(step);
            seconds -= step;
            if (Stopwatch.GetElapsedTime(start).TotalSeconds > FrameBudgetSeconds) break;
        }
    }

    private void UpdateSimStatus()
    {
        var sim = Current.Simulator;
        string state;
        string color, background;
        if (sim.IsUnstable)
        {
            (state, color, background) = ("UNSTABLE", "#FF5C7A", "#3A1A24");
            ToolTip.SetTip(SimPill, "A feedback loop never settles (it oscillates). Check for loops with an odd number of inverters.");
        }
        else if (Current.Circuit.Components.OfType<ElectricalPart>().FirstOrDefault(p => p.Warning is not null) is { } warned)
        {
            (state, color, background) = ("CHECK PARTS", "#FFB547", "#33291A");
            ToolTip.SetTip(SimPill, warned.Warning);
        }
        else if (running)
        {
            (state, color, background) = ("RUNNING", "#2EE58E", "#16301F");
            ToolTip.SetTip(SimPill, "Clocks are running.");
        }
        else
        {
            (state, color, background) = ("PAUSED", "#FFB547", "#33291A");
            ToolTip.SetTip(SimPill, "Clocks are paused. Press F10 to step, F5 to resume.");
        }
        if (SimText.Text != state)
        {
            SimText.Text = state;
            SimText.Foreground = new SolidColorBrush(Color.Parse(color));
            SimPill.Background = new SolidColorBrush(Color.Parse(background));
        }
        TimeText.Text = $"t = {sim.Time:0.0} s";
    }

    private void UpdateRunButton()
    {
        RunIcon.Data = (Geometry)this.FindResource(running ? "IconPause" : "IconPlay")!;
        RunText.Text = running ? "Running" : "Paused";
        RunButton.Classes.Set("paused", !running);
        UpdateSimStatus();
    }

    // ---- State & chrome -------------------------------------------------------------------------

    private void OnWorkspaceChanged(Document doc)
    {
        UpdateTabs();
        if (doc != active) return;
        Title = $"{Current.DisplayName}{(Current.IsDirty ? " •" : "")} — LogicLab";
        EmptyHint.IsVisible = Current.Circuit.Components.Count == 0;
        Palette.Style = Current.Circuit.Style;
        Palette.ShowChipsOf(Current.Circuit);
        StartAgainMenu.IsEnabled = Current.Example is not null;
        StartAgainMenu.Header = Current.Example is { IsLesson: true } ? "Start Lesson A_gain" : "Start Example A_gain";
        Library.Show(Current.Example);
        ShowScope();
        MakeChipMenu.IsEnabled = Current.Circuit.Style == CircuitStyle.Schematic;
        BuildGuideMenu.IsEnabled = !MakeChipMenu.IsEnabled;
        CountText.Text = $"{Current.Circuit.Components.Count} parts · {Current.Circuit.Wires.Count} wires";
        UpdateCommands();
    }

    private void UpdateCommands()
    {
        UndoButton.IsEnabled = UndoMenu.IsEnabled = Current.History.CanUndo;
        RedoButton.IsEnabled = RedoMenu.IsEnabled = Current.History.CanRedo;
    }

    // ---- Documents (tabs) -----------------------------------------------------------------------

    private Document AddDocument(Workspace workspace, int? index = null)
    {
        var doc = new Document(workspace);
        workspace.Changed += (_, _) => OnWorkspaceChanged(doc);
        documents.Insert(index ?? documents.Count, doc);
        return doc;
    }

    /// <summary>
    /// Shows a newly created or loaded workspace in its own tab. An untouched, empty "Untitled" tab is
    /// replaced rather than kept, so opening your first file doesn't leave a useless blank tab behind.
    /// </summary>
    /// <param name="replaceActive">Whether the tab being shown makes way. A blank one that nobody has touched always does.</param>
    private void ShowInTab(Workspace workspace, ViewDto? view, bool replaceActive = false)
    {
        var replaced = active.IsPristine || replaceActive ? active : null;
        var doc = AddDocument(workspace, replaced is null ? null : documents.IndexOf(replaced));
        if (replaced is not null)
        {
            documents.Remove(replaced);
            replaced.CloseCompanions();
        }
        doc.View = view;
        doc.Scope = ScopeSettings.From(view?.Scope);
        if (view?.Scope is null) doc.Scope.IsOpen = workspace.Circuit.Probes.Count > 0;
        Activate(doc);
    }

    private void Activate(Document doc)
    {
        if (doc == active) return;
        if (active is not null && documents.Contains(active)) active.View = Canvas.GetView();
        active = doc;
        Canvas.Workspace = doc.Workspace;
        ShowScope();
        WorkArea.UpdateLayout(); // the oscilloscope takes its room before the circuit is fitted to what is left
        Canvas.SetView(doc.View); // null fits the circuit to the window
        lastGeneration = -1;
        HintText.Text = "";
        OnWorkspaceChanged(doc);
    }

    /// <summary>Closes a tab, asking to save first if needed. Returns false if the user cancelled.</summary>
    internal async Task<bool> CloseDocumentAsync(Document doc)
    {
        if (doc.Workspace.IsDirty)
        {
            Activate(doc);
            if (!await ConfirmDiscard()) return false;
        }
        int index = documents.IndexOf(doc);
        if (index < 0) return true;
        documents.Remove(doc);
        doc.CloseCompanions();
        if (documents.Count == 0) AddDocument(new Workspace());
        if (doc == active) Activate(documents[Math.Min(index, documents.Count - 1)]);
        else UpdateTabs();
        return true;
    }

    private void UpdateTabs()
    {
        Tabs.IsVisible = documents.Count > 1;
        if (Tabs.IsVisible) Tabs.Show(documents, active);
    }

    private string NextUntitledName()
    {
        for (int n = 1; ; n++)
        {
            string name = n == 1 ? "Untitled" : $"Untitled {n}";
            if (!documents.Any(d => d.Workspace.FilePath is null && d.Workspace.DisplayName == name)) return name;
        }
    }

    private void OnTabSwitchKeyDown(object? sender, KeyEventArgs e)
    {
        // Tunnelling handler: Ctrl+Tab must be caught before keyboard focus navigation consumes Tab.
        if (e.Key != Key.Tab || !e.KeyModifiers.HasFlag(KeyModifiers.Control) || documents.Count < 2) return;
        int step = e.KeyModifiers.HasFlag(KeyModifiers.Shift) ? -1 : 1;
        Activate(documents[(documents.IndexOf(active) + step + documents.Count) % documents.Count]);
        e.Handled = true;
    }

    // ---- Menus ----------------------------------------------------------------------------------

    internal void OpenExample(Example example, bool replaceActive = false)
    {
        var workspace = new Workspace();
        workspace.Load(example);
        if (example.IsLesson) preferences.LastLesson = example.Name;
        ShowInTab(workspace, view: null, replaceActive);
        HintText.Text = example.Description;
    }

    private void OnStartAgain(object? sender, RoutedEventArgs e) => StartAgain();

    private void StartAgain()
    {
        if (Current.Example is not { } example) return;
        if (Canvas.IsPlacing) Canvas.CancelPlacement();
        Current.StartAgain();
        HintText.Text = $"The {(example.IsLesson ? "lesson" : "example")} is as it was at the start. Undo (Ctrl+Z) brings your changes back.";
    }

    private void BuildRecentMenu()
    {
        var items = new List<object>();
        var paths = recentFiles.Paths;
        for (int i = 0; i < paths.Count; i++)
        {
            string path = paths[i];
            var item = new MenuItem { Header = RecentHeader(i, path) };
            ToolTip.SetTip(item, path);
            item.Click += (_, _) => OpenFile(path);
            items.Add(item);
        }
        if (items.Count == 0)
        {
            items.Add(new MenuItem { Header = "No recent files", IsEnabled = false });
        }
        else
        {
            var clear = new MenuItem { Header = "_Clear Recent Files" };
            clear.Click += (_, _) => recentFiles.Clear();
            items.Add(new Separator());
            items.Add(clear);
        }
        RecentMenu.ItemsSource = items;
    }

    /// <summary>"1  name.logic   folder" with an access key for the first nine entries.</summary>
    private static string RecentHeader(int index, string path)
    {
        static string Escape(string s) => s.Replace("_", "__"); // underscores are access-key markers in headers
        string folder = Path.GetDirectoryName(path) ?? "";
        if (folder.Length > 48) folder = "…" + folder[^47..];
        string number = index < 9 ? $"_{index + 1}" : $"{index + 1}";
        return $"{number}   {Escape(Path.GetFileName(path))}     {Escape(folder)}";
    }

    // ---- Keyboard -------------------------------------------------------------------------------

    private void OnWindowKeyDown(object? sender, KeyEventArgs e)
    {
        bool ctrl = (e.KeyModifiers & (KeyModifiers.Control | KeyModifiers.Meta)) != 0;
        bool shift = e.KeyModifiers.HasFlag(KeyModifiers.Shift);

        // Available everywhere, even while typing in a field.
        Action? global = (e.Key, ctrl, shift) switch
        {
            (Key.F5, _, _) => () => OnRunPause(null, e),
            (Key.F10, _, _) => () => OnStep(null, e),
            (Key.F8, _, _) => () => OnToggleScope(null, e),
            (Key.L, true, false) => () => OnOpenLibrary(null, e),
            (Key.B, true, false) => () => OnToggleSidebar(null, e),
            (Key.F1, _, _) => () => OnShortcuts(null, e),
            (Key.S, true, false) => () => OnSave(null, e),
            (Key.S, true, true) => () => OnSaveAs(null, e),
            (Key.O, true, _) => () => OnOpen(null, e),
            (Key.N, true, false) => () => OnNew(null, e),
            (Key.N, true, true) => () => OnNewBreadboard(null, e),
            (Key.W, true, _) => () => OnCloseTab(null, e),
            (Key.T, true, false) => () => OnTruthTable(null, e),
            (Key.M, true, false) when MakeChipMenu.IsEnabled => () => OnMakeChip(null, e),
            _ => null,
        };
        if (global is not null)
        {
            global();
            e.Handled = true;
            return;
        }

        if (FocusManager?.GetFocusedElement() is TextBox) return;

        Action? edit = (e.Key, ctrl, shift) switch
        {
            (Key.Z, true, false) => () => OnUndo(null, e),
            (Key.Z, true, true) or (Key.Y, true, _) => () => OnRedo(null, e),
            (Key.C, true, _) => Canvas.Copy,
            (Key.X, true, _) => Canvas.Cut,
            (Key.V, true, _) => () => Canvas.Paste(),
            (Key.D, true, _) => Canvas.Duplicate,
            (Key.A, true, _) => Canvas.SelectAll,
            (Key.R, true, _) => () => OnReset(null, e),
            (Key.OemPlus or Key.Add, true, _) => () => Canvas.ZoomBy(1.25),
            (Key.OemMinus or Key.Subtract, true, _) => () => Canvas.ZoomBy(0.8),
            (Key.D0 or Key.NumPad0, true, _) => Canvas.ResetZoom,
            (Key.Delete or Key.Back, false, _) => Canvas.DeleteSelection,
            (Key.R, false, false) => () => Canvas.RotateSelection(1),
            (Key.R, false, true) => () => Canvas.RotateSelection(-1),
            (Key.F, false, _) => Canvas.FitToContent,
            (Key.Left, false, _) => () => Canvas.ArrowKey(-1, 0, shift),
            (Key.Right, false, _) => () => Canvas.ArrowKey(1, 0, shift),
            (Key.Up, false, _) => () => Canvas.ArrowKey(0, -1, shift),
            (Key.Down, false, _) => () => Canvas.ArrowKey(0, 1, shift),
            (Key.Escape, _, _) => OnEscape,
            _ => null,
        };
        if (edit is not null)
        {
            edit();
            e.Handled = true;
        }
    }

    private void OnEscape()
    {
        if (Canvas.IsPlacing) Canvas.CancelPlacement();
        else Canvas.CancelGesture();
        Canvas.ClearSelection();
        HintText.Text = "";
    }

    // ---- File -----------------------------------------------------------------------------------

    /// <summary>Asks whether to save the active tab's unsaved changes. Returns false if the user cancelled.</summary>
    private async Task<bool> ConfirmDiscard()
    {
        if (!Current.IsDirty) return true;
        const string saveCopy = "Save a Copy…";
        var answer = Current.Example is { } example
            ? await Dialogs.Ask(this, "Keep a copy of your changes?",
                $"You have changed {Current.DisplayName}. The {(example.IsLesson ? "lesson" : "example")} itself always stays as it was, but you can save what you made as a file of your own.",
                saveCopy, "Don't Save", "Cancel")
            : await Dialogs.Ask(this, "Save changes?",
                $"Do you want to save the changes to {Current.DisplayName}?", "Save", "Don't Save", "Cancel");
        return answer switch
        {
            "Save" or saveCopy => await SaveAsync(forceDialog: false),
            "Don't Save" => true,
            _ => false,
        };
    }

    private void OnNew(object? sender, RoutedEventArgs e) => ShowInTab(new Workspace(NextUntitledName()), view: null);

    /// <summary>A project laid out on real breadboards, to build hole for hole on the bench.</summary>
    private void OnNewBreadboard(object? sender, RoutedEventArgs e) =>
        ShowInTab(Workspace.NewBreadboardProject(NextUntitledName()), view: null);

    private async void OnOpen(object? sender, RoutedEventArgs e)
    {
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Open circuit",
            AllowMultiple = true,
            FileTypeFilter = [CircuitFileType, FilePickerFileTypes.All],
        });
        foreach (var file in files)
            if (file.TryGetLocalPath() is { } path) OpenFile(path);
    }

    /// <summary>Opens a circuit in a new tab, or switches to its tab if it is already open.</summary>
    public void OpenFile(string path) => OpenFile(path, remember: !chipLibrary.IsInFolder(path));

    private void OpenFile(string path, bool remember)
    {
        if (documents.FirstOrDefault(d => d.Workspace.FilePath is { } p && RecentFiles.SamePath(p, path)) is { } open)
        {
            Activate(open);
            if (remember) recentFiles.Add(path);
            return;
        }
        try
        {
            var workspace = new Workspace();
            var result = workspace.Open(path);
            ShowInTab(workspace, result.View);
            if (remember) recentFiles.Add(path);
            HintText.Text = $"Opened {Path.GetFileName(path)}";
            if (result.Warnings.Count > 0)
                _ = Dialogs.Info(this, "Opened with warnings", string.Join(Environment.NewLine, result.Warnings.Distinct()));
        }
        catch (Exception ex)
        {
            if (!File.Exists(path)) recentFiles.Remove(path);
            _ = Dialogs.Info(this, "Could not open file", $"{Path.GetFileName(path)}\n\n{ex.Message}");
        }
    }

    private async void OnCloseTab(object? sender, RoutedEventArgs e) => await CloseDocumentAsync(active);

    private async void OnSave(object? sender, RoutedEventArgs e) => await SaveAsync(forceDialog: false);

    private async void OnSaveAs(object? sender, RoutedEventArgs e) => await SaveAsync(forceDialog: true);

    private async Task<bool> SaveAsync(bool forceDialog)
    {
        var chip = Current.Circuit.Chip;
        string? path = forceDialog ? null : Current.FilePath;
        if (path is null && chip is not null && !forceDialog)
        {
            // The inside of a chip that came with a project: saving puts it in the library.
            try
            {
                path = chipLibrary.PathOf(chip.Id) ?? chipLibrary.NewPath(chip.Name);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                await Dialogs.Info(this, "Could not save", ex.Message);
                return false;
            }
        }
        if (path is null)
        {
            var file = await StorageProvider.SaveFilePickerAsync(SaveOptions());
            if (file is null) return false;
            path = file.TryGetLocalPath();
            if (path is null)
            {
                await Dialogs.Info(this, "Cannot save here", "Please choose a folder on this computer.");
                return false;
            }
        }
        try
        {
            var saved = Current;
            var view = Canvas.GetView();
            view.Scope = active.Scope.ToSave();
            saved.Save(path, view);
            if (chipLibrary.IsInFolder(path))
            {
                if (chip is not null) await ChipSavedAsync(saved, chip);
                else chipLibrary.Refresh();
                return true;
            }
            recentFiles.Add(path);
            HintText.Text = $"Saved {Path.GetFileName(path)}";
            return true;
        }
        catch (Exception ex)
        {
            await Dialogs.Info(this, "Could not save", ex.Message);
            return false;
        }
    }

    /// <summary>What the save window says. A lesson or example is saved as a copy, and its name says so.</summary>
    internal FilePickerSaveOptions SaveOptions() => new()
    {
        Title = Current.Example is null ? "Save circuit" : "Save your own copy",
        SuggestedFileName = Current.Example is null ? Current.SuggestedName : $"{Current.SuggestedName} (my copy)",
        DefaultExtension = CircuitSerializer.FileExtension.TrimStart('.'),
        FileTypeChoices = [CircuitFileType],
        ShowOverwritePrompt = true,
    };

    private async void OnExportImage(object? sender, RoutedEventArgs e)
    {
        using var bitmap = Canvas.RenderToBitmap();
        if (bitmap is null)
        {
            await Dialogs.Info(this, "Nothing to export", "The workspace is empty.");
            return;
        }
        var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Export image",
            SuggestedFileName = Current.SuggestedName,
            DefaultExtension = "png",
            FileTypeChoices = [PngFileType],
            ShowOverwritePrompt = true,
        });
        if (file is null) return;
        await using var stream = await file.OpenWriteAsync();
        bitmap.Save(stream, PngBitmapEncoderOptions.Default);
        HintText.Text = $"Exported {file.Name}";
    }

    private void OnExit(object? sender, RoutedEventArgs e) => Close();

    private async void OnWindowClosing(object? sender, WindowClosingEventArgs e)
    {
        if (closeConfirmed) return;
        var editors = programEditors.Values.ToList();
        if (!editors.Any(w => w.HasUnprogrammedChanges) && !documents.Any(d => d.Workspace.IsDirty))
        {
            foreach (var editor in editors) editor.CloseWithoutAsking();
            return;
        }
        e.Cancel = true;
        foreach (var editor in editors)
            if (!await editor.ConfirmCloseAsync()) return;
        foreach (var doc in documents.Where(d => d.Workspace.IsDirty).ToList())
        {
            Activate(doc);
            if (!await ConfirmDiscard()) return;
        }
        closeConfirmed = true;
        foreach (var editor in editors) editor.CloseWithoutAsking();
        Close();
    }

    // ---- Chip programs --------------------------------------------------------------------------

    /// <summary>Opens (or brings forward) the program editor for a microcontroller on the current workspace.</summary>
    internal ProgramEditorWindow OpenProgramEditor(ElectricalPart chip)
    {
        var key = (Current, chip.Id);
        if (programEditors.TryGetValue(key, out var existing))
        {
            existing.Activate();
            return existing;
        }
        var editor = new ProgramEditorWindow(Current, chip);
        programEditors[key] = editor;
        editor.Closed += (_, _) =>
        {
            programEditors.Remove(key);
            Canvas.Focus();
        };
        editor.Show(this);
        return editor;
    }

    // ---- Edit -----------------------------------------------------------------------------------

    private void OnUndo(object? sender, RoutedEventArgs e)
    {
        if (Current.Undo()) HintText.Text = "Undo";
    }

    private void OnRedo(object? sender, RoutedEventArgs e)
    {
        if (Current.Redo()) HintText.Text = "Redo";
    }

    private void OnCut(object? sender, RoutedEventArgs e) => Canvas.Cut();
    private void OnCopy(object? sender, RoutedEventArgs e) => Canvas.Copy();
    private void OnPaste(object? sender, RoutedEventArgs e) => Canvas.Paste(atPointer: false);
    private void OnDuplicate(object? sender, RoutedEventArgs e) => Canvas.Duplicate();
    private void OnDelete(object? sender, RoutedEventArgs e) => Canvas.DeleteSelection();
    private void OnSelectAll(object? sender, RoutedEventArgs e) => Canvas.SelectAll();
    private void OnRotateCw(object? sender, RoutedEventArgs e) => Canvas.RotateSelection(1);
    private void OnRotateCcw(object? sender, RoutedEventArgs e) => Canvas.RotateSelection(-1);

    // ---- View -----------------------------------------------------------------------------------

    private void OnZoomIn(object? sender, RoutedEventArgs e) => Canvas.ZoomBy(1.25);
    private void OnZoomOut(object? sender, RoutedEventArgs e) => Canvas.ZoomBy(0.8);
    private void OnZoomReset(object? sender, RoutedEventArgs e) => Canvas.ResetZoom();
    private void OnFit(object? sender, RoutedEventArgs e) => Canvas.FitToContent();

    private void OnToggleBurnOut(object? sender, RoutedEventArgs e) =>
        Current.Simulator.Electrical.PartsBurnOut = preferences.PartsBurnOut = BurnOutMenu.IsChecked;

    private void OnToggleGrid(object? sender, RoutedEventArgs e)
    {
        Canvas.ShowGrid = GridMenu.IsChecked;
        Canvas.InvalidateVisual();
    }

    private void OnToggleGateNames(object? sender, RoutedEventArgs e)
    {
        Canvas.Settings = Canvas.Settings with { ShowGateNames = GateNamesMenu.IsChecked };
        Canvas.InvalidateVisual();
    }

    private void OnTogglePinLabels(object? sender, RoutedEventArgs e)
    {
        Canvas.Settings = Canvas.Settings with { ShowPinLabels = PinLabelsMenu.IsChecked };
        Canvas.InvalidateVisual();
    }

    private void OnCurvedWires(object? sender, RoutedEventArgs e)
    {
        Canvas.WireStyle = WireStyle.Curved;
        Canvas.InvalidateVisual();
    }

    private void OnStraightWires(object? sender, RoutedEventArgs e)
    {
        Canvas.WireStyle = WireStyle.Orthogonal;
        Canvas.InvalidateVisual();
    }

    // ---- Simulation -----------------------------------------------------------------------------

    private void OnRunPause(object? sender, RoutedEventArgs e)
    {
        running = !running;
        UpdateRunButton();
    }

    private void OnStep(object? sender, RoutedEventArgs e)
    {
        if (running)
        {
            running = false;
            UpdateRunButton();
        }
        Current.Simulator.StepClock();
        Canvas.InvalidateVisual();
        HintText.Text = "Stepped one clock pulse.";
    }

    private void OnReset(object? sender, RoutedEventArgs e)
    {
        Current.Simulator.Reset();
        Canvas.InvalidateVisual();
        HintText.Text = "Reset all memory and clocks.";
    }

    // ---- Help -----------------------------------------------------------------------------------

    private void OnShortcuts(object? sender, RoutedEventArgs e) => _ = Dialogs.Info(this, "Keyboard & mouse",
        """
        Place a part: drag it from the left panel, or click it then click the workspace (Shift+click places several).
        Wire: drag from one pin to another. Drag the input end of a wire away to remove it.
        Breadboard project: parts plug into the holes under their legs. Drag from hole to hole for a jumper;
        click a jumper to select it, then drag an end to another hole. Right-click it to change its colour.
        A part that moves to other holes takes its jumpers along; hold Alt to leave them where they are.
        Drag a jumper to bend it, drag a bend to move it, double-click a bend to remove it. Hover a hole to see which holes its strip joins.
        Operate: click switches, DIP switches and buttons. Click either half of a potentiometer to turn it, or a position on the multimeter's dial.
        Serial terminal: double-click it to open its screen, and type there.
        Your own chips: File > Make Chip turns a circuit, or the selected parts, into a chip. Double-click a chip to open its inside.
        Program: select an HT46R47 to see its program; double-click it to edit. Ctrl+S in the editor programs the chip.
        Select: click, Ctrl+click, or drag a box on empty space.
        Scroll: mouse wheel or two-finger swipe (Shift+wheel scrolls sideways), or right-drag, middle-drag, Space+drag.
        Zoom: Ctrl+wheel or pinch.  Arrow keys scroll when nothing is selected.

        Del  delete          R / Shift+R  rotate
        Ctrl+C / X / V  copy, cut, paste        Ctrl+D  duplicate
        Ctrl+Z / Ctrl+Y  undo, redo             Ctrl+A  select all
        Arrows  nudge selection (Shift: bigger steps)     F  fit to circuit
        F8  oscilloscope: right-click a pin, hole or wire to probe it. In the oscilloscope, the wheel changes the
            time scale, dragging looks back in time.
        Ctrl+L  library of courses and examples (Ctrl+click opens one in a new tab)     Ctrl+B  show or hide the sidebar
        F5  run / pause clock     F10  step one pulse     Ctrl+R  reset
        Ctrl+N / O / S  new, open, save     Ctrl+Shift+N  new breadboard project
        Ctrl+W  close tab     Ctrl+Tab  next tab     Ctrl+M  make a chip of this circuit
        Ctrl+T  truth table of the circuit, or of the selected gates and chips
        """);

    private void OnAbout(object? sender, RoutedEventArgs e) => _ = Dialogs.Info(this, "About LogicLab",
        $"""
        LogicLab {typeof(App).Assembly.GetName().Version?.ToString(3)} — a logic and electronics sandbox.
        Build circuits from gates and chips and watch signals flow, or build breadboard circuits and watch the voltages.

        Circuits are saved as readable JSON ({CircuitSerializer.FileExtension} files).
        Runs on Windows, Linux and macOS (.NET {Environment.Version.Major} + Avalonia).
        """);
}

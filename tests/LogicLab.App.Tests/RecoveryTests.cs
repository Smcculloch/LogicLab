using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using LogicLab.Core.Components;
using LogicLab.Core.Electronics;
using LogicLab.Core.Examples;
using LogicLab.Core.Serialization;

namespace LogicLab.App.Tests;

/// <summary>Work that was not saved when LogicLab stopped comes back.</summary>
public class RecoveryTests
{
    private static string[] Copies(string folder) => Directory.Exists(folder) ? Directory.GetFiles(folder, "*.json", SearchOption.AllDirectories) : [];

    private static void Edit(MainWindow w)
    {
        w.Canvas.Workspace.Edit(() => w.Circuit().Add(new Led { Label = "Mine" }));
        Ui.Pump();
    }

    private static Window? Question(MainWindow w) => w.OwnedWindows.SingleOrDefault(o => o.Title == "Bring back unsaved work?");

    private static void Answer(MainWindow w, string answer)
    {
        var button = Question(w)!.GetVisualDescendants().OfType<Button>().Single(b => b.Content as string == answer);
        button.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        Ui.Pump();
        Ui.Pump();
    }

    /// <summary>What is on the disk after a crash: the copies, and nobody who holds on to them.</summary>
    private static string Crash(string folder)
    {
        string after = Ui.TempRecoveryFolder();
        foreach (var copy in Copies(folder))
        {
            string to = Path.Combine(after, Path.GetRelativePath(folder, copy));
            Directory.CreateDirectory(Path.GetDirectoryName(to)!);
            File.Copy(copy, to);
        }
        return after;
    }

    [AvaloniaFact]
    public void UnsavedWorkComesBackAfterACrash()
    {
        string folder = Ui.TempRecoveryFolder(), file = Path.ChangeExtension(Ui.TempStorePath(), ".logic");
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        CircuitSerializer.Save(file, ExampleCircuits.All.Single(e => e.Name == "Half Adder").Build());
        var lesson = ExampleCircuits.All.Single(e => e.Name.StartsWith("Breadboard Tutorial: 3."));

        var w = Ui.Open(recovery: new Recovery(folder));
        w.OpenFile(file);
        w.KeepCopies();
        Assert.Empty(Copies(folder)); // nothing is unsaved
        Edit(w);
        w.OpenFromLibrary(lesson, newTab: true);
        w.Canvas.Workspace.Edit(() => w.Circuit().SetProperty(w.Circuit().Components.OfType<Resistor>().Single(r => r.Label == "R2"), "Resistance", "2k"));
        w.KeepCopies();
        Assert.Equal(2, Copies(folder).Length);

        // Another LogicLab beside it leaves them alone.
        Assert.Null(Question(Ui.Open(recovery: new Recovery(folder))));

        string left = Crash(folder);
        var after = Ui.Open(recovery: new Recovery(left));
        after.Snapshot("133-recovery-question");
        Answer(after, "Bring back");
        after.Snapshot("133-recovery-done");
        Assert.Equal(2, after.Documents.Count);
        var (first, second) = (after.Documents[0].Workspace, after.Documents[1].Workspace);
        Assert.Equal((file, true), (first.FilePath, first.IsDirty));
        Assert.Contains(first.Circuit.Components, c => c.Label == "Mine");
        Assert.DoesNotContain(CircuitSerializer.Open(file).Circuit.Components, c => c.Label == "Mine");
        Assert.Equal((null, lesson, true), (second.FilePath, second.Example, second.IsDirty));
        Assert.Equal(2000, second.Circuit.Components.OfType<Resistor>().Single(r => r.Label == "R2").Resistance);
        second.StartAgain();
        Assert.Equal(1000, second.Circuit.Components.OfType<Resistor>().Single(r => r.Label == "R2").Resistance);

        // They are kept again from the start, and only once.
        Assert.Equal(2, Copies(left).Length);
        var next = Ui.Open(recovery: new Recovery(Crash(left)));
        Assert.NotNull(Question(next));
        Answer(next, "Delete");
        Assert.Single(next.Documents);
    }

    [AvaloniaFact]
    public void NotNowAsksAgainAndDeleteDoesNot()
    {
        string folder = Ui.TempRecoveryFolder();
        var w = Ui.Open(recovery: new Recovery(folder));
        Edit(w);
        w.KeepCopies();
        string left = Crash(folder);
        Answer(Ui.Open(recovery: new Recovery(left)), "Not now");
        Answer(Ui.Open(recovery: new Recovery(left)), "Delete");
        Assert.Empty(Directory.GetDirectories(left));
        Assert.Null(Question(Ui.Open(recovery: new Recovery(left))));
    }

    [AvaloniaFact]
    public void SavedWorkAndAProperEndLeaveNothing()
    {
        string folder = Ui.TempRecoveryFolder(), file = Path.ChangeExtension(Ui.TempStorePath(), ".logic");
        var w = Ui.Open(recovery: new Recovery(folder));
        Edit(w);
        w.KeepCopies();
        string copy = Assert.Single(Copies(folder));
        var written = File.GetLastWriteTimeUtc(copy);
        w.KeepCopies(); // nothing changed
        Assert.Equal(written, File.GetLastWriteTimeUtc(copy));

        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        w.Canvas.Workspace.Save(file, w.Canvas.GetView());
        w.KeepCopies();
        Assert.Empty(Copies(folder));
        w.Close();
        Assert.Empty(Directory.GetDirectories(folder));
    }

    [AvaloniaFact]
    public void ADamagedCopyDoesNotStopTheRest()
    {
        string folder = Ui.TempRecoveryFolder();
        var w = Ui.Open(recovery: new Recovery(folder));
        Edit(w);
        w.KeepCopies();
        string left = Crash(folder);
        File.WriteAllText(Path.Combine(Path.GetDirectoryName(Copies(left)[0])!, "0.json"), "{ \"Name\": ");
        var after = Ui.Open(recovery: new Recovery(left));
        Answer(after, "Bring back");
        Assert.Contains(after.Circuit().Components, c => c.Label == "Mine");
    }
}

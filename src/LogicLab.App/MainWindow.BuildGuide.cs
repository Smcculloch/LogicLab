using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using LogicLab.Core.Electronics;
using LogicLab.Core.Model;

namespace LogicLab.App;

/// <summary>File > Build Guide: how to build a breadboard project for real.</summary>
public partial class MainWindow
{
    private static readonly FilePickerFileType WebPageFileType = new("Web page") { Patterns = ["*.html"] };

    private readonly Dictionary<Document, BuildGuideWindow> buildGuides = [];

    private void OnBuildGuide(object? sender, RoutedEventArgs e) => OpenBuildGuide();

    internal BuildGuideWindow OpenBuildGuide()
    {
        var document = active;
        if (buildGuides.TryGetValue(document, out var open))
        {
            open.Activate();
            return open;
        }
        var window = new BuildGuideWindow(document);
        buildGuides[document] = window;
        document.Accompany(window);
        window.Closed += (_, _) => buildGuides.Remove(document);
        window.StepChosen += (_, step) => ShowStep(document, step);
        window.SaveRequested += (_, guide) => SaveGuide(document, guide);
        // Over the properties, to leave the board in sight.
        window.WindowStartupLocation = WindowStartupLocation.Manual;
        window.Position = this.PointToScreen(new Point(Math.Max(0, Bounds.Width - window.Width - 8), 40));
        window.Show(this);
        return window;
    }

    private void ShowStep(Document document, BuildStep step)
    {
        if (!documents.Contains(document)) return;
        if (active != document) Activate(document);
        if (step.Wire is { } wire && Current.Circuit.Wires.Contains(wire)) Canvas.Reveal(wire);
        else if (step.Part is { } part && Current.Circuit.Components.Contains(part)) Canvas.Reveal(part);
    }

    private async void SaveGuide(Document document, BuildGuide guide)
    {
        if (!documents.Contains(document)) return;
        if (active != document) Activate(document);
        string page = GuidePage(guide);
        if (!buildGuides.TryGetValue(document, out var window)) return;
        var file = await window.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Save the build guide",
            SuggestedFileName = $"{document.Workspace.SuggestedName} - build guide",
            DefaultExtension = "html",
            FileTypeChoices = [WebPageFileType],
            ShowOverwritePrompt = true,
        });
        if (file is null) return;
        try
        {
            var bytes = Encoding.UTF8.GetBytes(page);
            await using var stream = await file.OpenWriteAsync();
            await stream.WriteAsync(bytes);
            if (stream.CanSeek) stream.SetLength(bytes.Length);
            HintText.Text = $"Saved {file.Name}. Open it in a browser to print it";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            await Dialogs.Info(window, "Could not write the file", ex.Message);
        }
    }

    /// <summary>The guide of the active tab as a web page, with a picture of the board as it is now.</summary>
    internal string GuidePage(BuildGuide guide)
    {
        // Without the notes around them. The picture of a large project would have a hundred million dots, were it not for the scale.
        var parts = Current.Circuit.Components.OfType<ElectricalPart>().Select(p => p.Bounds).ToList();
        Rect2? area = parts.Count == 0 ? null
            : Rect2.FromPoints(new(parts.Min(b => b.X), parts.Min(b => b.Y)), new(parts.Max(b => b.Right), parts.Max(b => b.Bottom)));
        using var bitmap = Canvas.RenderToBitmap(Math.Clamp(2400 / Math.Max(1, area?.Width ?? 1), 0.5, 2), area);
        using var png = new MemoryStream();
        bitmap?.Save(png, PngBitmapEncoderOptions.Default);
        return guide.ToHtml(Current.DisplayName, bitmap is null ? null : png.ToArray());
    }
}

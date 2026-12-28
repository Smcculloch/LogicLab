using System.Text;
using Avalonia.Controls;
using Avalonia.Platform.Storage;
using LogicLab.Core.Electronics;
using LogicLab.Core.Electronics.Computer;

namespace LogicLab.App;

/// <summary>The EEPROM's program from and to files: the ones a chip programmer uses, and assembly source.</summary>
public partial class MainWindow
{
    private static readonly string[] SourceExtensions = [".s", ".asm", ".a65", ".inc", ".txt"];

    private static readonly FilePickerFileType BinaryFileType = new("Binary image") { Patterns = ["*.bin", "*.rom"] };
    private static readonly FilePickerFileType HexFileType = new("Intel HEX") { Patterns = ["*.hex", "*.ihx", "*.ihex"] };
    private static readonly FilePickerFileType AssemblyFileType = new("6502 assembly") { Patterns = [.. SourceExtensions.Select(e => "*" + e)] };
    private static readonly FilePickerFileType ProgramFileTypes = new("Programs for the EEPROM")
    {
        Patterns = [.. BinaryFileType.Patterns!, .. HexFileType.Patterns!, .. AssemblyFileType.Patterns!],
    };

    // ---- Real chips -----------------------------------------------------------------------------

    /// <summary>How the writer's window finds and opens ports; tests put in their own.</summary>
    internal (Func<IReadOnlyList<string>> Names, Func<string, IWriterPort> Open) WriterPorts { get; set; } = (SerialWriterPort.Names, name => new SerialWriterPort(name));

    /// <summary>The window that writes the chip's program into a real one.</summary>
    internal EepromWriterWindow OpenEepromWriter(Eeprom28C256 rom)
    {
        var (document, id) = (active, rom.Id);
        if (document.Companions.OfType<EepromWriterWindow>().FirstOrDefault(w => Equals(w.Tag, id)) is { } open)
        {
            open.Activate();
            return open;
        }
        Eeprom28C256? Chip() => document.Workspace.Circuit.Components.FirstOrDefault(c => c.Id == id) as Eeprom28C256;
        var window = new EepromWriterWindow(() => Chip() is { Assembled.IsValid: true } chip ? chip.Contents.ToArray() : null,
            WriterPorts.Names, WriterPorts.Open, preferences.WriterPort) { Tag = id };
        window.PortWorked += (_, name) => preferences.WriterPort = name;
        window.SketchRequested += (_, _) => SaveSketch(window);
        window.ChipRead += (_, bytes) =>
        {
            if (Chip() is not { } chip) return;
            Activate(document);
            LoadRom(chip, "a real chip", bytes);
        };
        document.Accompany(window);
        window.Show(this);
        return window;
    }

    private async void SaveSketch(Window owner)
    {
        var folders = await owner.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = $"Where to put the folder {EepromProgrammer.SketchName}" });
        if (folders.Count == 0 || folders[0].TryGetLocalPath() is not { } folder) return;
        try
        {
            HintText.Text = $"Saved {WriteSketch(folder)}";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            await Dialogs.Info(owner, "Could not write the file", ex.Message);
        }
    }

    /// <summary>Puts the Arduino program in a folder of its own name, as the Arduino IDE wants it. Returns the file.</summary>
    internal static string WriteSketch(string folder)
    {
        if (Path.GetFileName(folder.TrimEnd(Path.DirectorySeparatorChar)) != EepromProgrammer.SketchName) folder = Path.Combine(folder, EepromProgrammer.SketchName);
        Directory.CreateDirectory(folder);
        string file = Path.Combine(folder, EepromProgrammer.SketchName + ".ino");
        File.WriteAllText(file, EepromProgrammer.Sketch);
        return file;
    }

    // ---- Files ----------------------------------------------------------------------------------

    private async void LoadRom(Eeprom28C256 rom)
    {
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Load the EEPROM from a file",
            FileTypeFilter = [ProgramFileTypes, FilePickerFileTypes.All],
        });
        if (files.Count == 0) return;
        try
        {
            await using var stream = await files[0].OpenReadAsync();
            using var bytes = new MemoryStream();
            // Hex takes some three times the room of the bytes; anything much larger is some other kind of file.
            var buffer = new byte[81920];
            while (bytes.Length <= 4_000_000 && await stream.ReadAsync(buffer) is var count and > 0) bytes.Write(buffer, 0, count);
            LoadRom(rom, files[0].Name, bytes.ToArray());
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or RomFileException)
        {
            await Dialogs.Info(this, "Could not load the file", $"{files[0].Name}\n\n{ex.Message}");
        }
    }

    /// <summary>
    /// Puts a file in the chip as one undoable edit. The chip keeps its program as assembly, so that it can be read and changed:
    /// bytes are turned back into it.
    /// </summary>
    internal void LoadRom(Eeprom28C256 rom, string name, byte[] file)
    {
        // Undo, or another tab, may have come between.
        if (Current.Circuit.Components.FirstOrDefault(c => c.Id == rom.Id) is not Eeprom28C256 chip) return;
        string source;
        if (SourceExtensions.Contains(Path.GetExtension(name).ToLowerInvariant()))
        {
            source = new StreamReader(new MemoryStream(file)).ReadToEnd().ReplaceLineEndings("\n");
        }
        else
        {
            var image = RomFile.Read(file, Eeprom28C256.Size);
            if (image.AsSpan().SequenceEqual(chip.Contents))
            {
                HintText.Text = $"The EEPROM holds exactly what is in {name} already";
                return;
            }
            source = Disassembler6502.Disassemble(image, $"Read from {name}.",
                "The file has no names or comments in it, so labels are called after their addresses.");
        }
        var editor = programEditors.GetValueOrDefault((Current, chip.Id));
        bool follows = editor is { HasUnprogrammedChanges: false };
        Current.Edit(() => Current.Circuit.SetProperty(chip, "Program", source));
        Current.Circuit.MarkDirty(chip);
        if (follows) editor!.Editor.Text = source;
        HintText.Text = $"Loaded {name} into the EEPROM";
    }

    private async void SaveRom(Eeprom28C256 rom)
    {
        var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Save the EEPROM to a file",
            SuggestedFileName = Current.SuggestedName,
            DefaultExtension = "bin",
            FileTypeChoices = [BinaryFileType, HexFileType, AssemblyFileType],
            ShowOverwritePrompt = true,
        });
        if (file is null) return;
        try
        {
            var bytes = RomToFile(rom, file.Name);
            await using var stream = await file.OpenWriteAsync();
            await stream.WriteAsync(bytes);
            if (stream.CanSeek) stream.SetLength(bytes.Length);
            HintText.Text = $"Saved {file.Name}";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or RomFileException)
        {
            await Dialogs.Info(this, "Could not write the file", ex.Message);
        }
    }

    /// <summary>What goes in a file of that name: the source, Intel HEX, or else the 32 KiB as they are in the chip.</summary>
    internal static byte[] RomToFile(Eeprom28C256 rom, string name)
    {
        string extension = Path.GetExtension(name).ToLowerInvariant();
        if (SourceExtensions.Contains(extension)) return Encoding.UTF8.GetBytes(rom.Program);
        if (!rom.Assembled.IsValid) throw new RomFileException("The program has errors, so the chip is still blank. Mend them first, or save the program as assembly (.s).");
        return extension is ".hex" or ".ihx" or ".ihex" ? Encoding.ASCII.GetBytes(RomFile.ToHex(rom.Contents)) : rom.Contents.ToArray();
    }
}

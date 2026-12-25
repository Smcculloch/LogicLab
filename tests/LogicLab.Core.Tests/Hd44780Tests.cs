using LogicLab.Core.Electronics.Computer;

namespace LogicLab.Core.Tests;

public class Hd44780Tests
{
    // ---- Helpers: a CPU that waits long enough after every byte, as Ben Eater's lcd_wait does --------

    private static Hd44780 Ready()
    {
        var lcd = new Hd44780();
        lcd.Elapse(Hd44780.PowerOnTime);
        return lcd;
    }

    /// <summary>An 8-bit module set up for two lines, display on, cursor on, increment.</summary>
    private static Hd44780 Initialised()
    {
        var lcd = Ready();
        Command(lcd, 0x38);
        Command(lcd, 0x0E);
        Command(lcd, 0x06);
        Command(lcd, 0x01);
        return lcd;
    }

    private static void Command(Hd44780 lcd, byte code)
    {
        if (lcd.FourBit)
        {
            lcd.Write(false, code);
            lcd.Write(false, (byte)(code << 4));
        }
        else lcd.Write(false, code);
        lcd.Elapse(2e-3);
    }

    private static void Print(Hd44780 lcd, string text)
    {
        foreach (char c in text)
        {
            if (lcd.FourBit)
            {
                lcd.Write(true, (byte)c);
                lcd.Write(true, (byte)(c << 4));
            }
            else lcd.Write(true, (byte)c);
            lcd.Elapse(50e-6);
        }
    }

    private static string Line(Hd44780 lcd, int row, int columns = 16) =>
        new([.. Enumerable.Range(0, columns).Select(c => lcd.CodeAt(row, c, columns) is >= 0 and var code ? (char)code : '·')]);

    // ---- Initialisation ----------------------------------------------------------------------

    [Fact]
    public void PowersOnAsTheInternalResetCircuitLeavesIt()
    {
        var lcd = new Hd44780();
        Assert.True(lcd.Busy);
        Assert.False(lcd.FourBit);
        Assert.False(lcd.TwoLines);
        Assert.False(lcd.DisplayOn);
        Assert.False(lcd.CursorOn);
        Assert.False(lcd.BlinkOn);
        Assert.True(lcd.Increment);
        Assert.Equal(0, lcd.AddressCounter);
        Assert.All(lcd.Ddram, b => Assert.Equal(0x20, b));
        lcd.Elapse(Hd44780.PowerOnTime);
        Assert.False(lcd.Busy);
    }

    [Fact]
    public void EightBitInitThenHelloWorldShowsOnLineOne()
    {
        var lcd = Initialised();
        Print(lcd, "Hello, world!");
        Assert.True(lcd.TwoLines);
        Assert.True(lcd.DisplayOn);
        Assert.True(lcd.CursorOn);
        Assert.Equal("Hello, world!   ", Line(lcd, 0));
        Assert.Equal("                ", Line(lcd, 1));
        Assert.Equal(13, lcd.AddressCounter);
        Assert.True(lcd.CursorAt(0, 13));
    }

    [Fact]
    public void FourBitInitFromPowerOnWithTheThreeThreeThreeTwoTrick()
    {
        var lcd = Ready();
        foreach (byte nibble in new byte[] { 0x30, 0x30, 0x30, 0x20 })
        {
            lcd.Write(false, nibble);           // D3-D0 not connected: read as low
            lcd.Elapse(5e-3);
        }
        Assert.True(lcd.FourBit);
        Command(lcd, 0x28);
        Command(lcd, 0x0C);
        Command(lcd, 0x06);
        Command(lcd, 0x01);
        Print(lcd, "4-bit mode");
        Assert.True(lcd.TwoLines);
        Assert.Equal("4-bit mode      ", Line(lcd, 0));
    }

    [Fact]
    public void TheTrickResynchronisesFourBitModeAfterAStrayNibble()
    {
        var lcd = Ready();
        lcd.Write(false, 0x20);                 // into 4-bit mode
        lcd.Elapse(1e-3);
        lcd.Write(false, 0x80);                 // half a byte, then the CPU resets
        Assert.True(lcd.AwaitingSecondNibble);
        foreach (byte nibble in new byte[] { 0x30, 0x30, 0x30, 0x20 })
        {
            lcd.Write(false, nibble);
            lcd.Elapse(5e-3);
        }
        Assert.True(lcd.FourBit);
        Assert.False(lcd.AwaitingSecondNibble);
        Command(lcd, 0x28);
        Command(lcd, 0x0C);
        Command(lcd, 0x01);
        Print(lcd, "OK");
        Assert.Equal("OK              ", Line(lcd, 0));
    }

    // ---- Addressing --------------------------------------------------------------------------

    [Fact]
    public void SetDdramAddressC0WritesLineTwo()
    {
        var lcd = Initialised();
        Print(lcd, "Line one");
        Command(lcd, 0xC0);
        Print(lcd, "Line two");
        Assert.Equal("Line one        ", Line(lcd, 0));
        Assert.Equal("Line two        ", Line(lcd, 1));
        Assert.Equal(0x48, lcd.AddressCounter);
    }

    [Fact]
    public void TwoLineAddressesWrapFromLineOneToLineTwoAndBack()
    {
        var lcd = Initialised();
        Command(lcd, 0x80 | 0x27);
        Print(lcd, "A");
        Assert.Equal(0x40, lcd.AddressCounter);
        Command(lcd, 0x80 | 0x67);
        Print(lcd, "B");
        Assert.Equal(0x00, lcd.AddressCounter);
        Command(lcd, 0x04);                     // decrement
        Print(lcd, "C");
        Assert.Equal(0x67, lcd.AddressCounter);
        Command(lcd, 0x80 | 0x40);
        Print(lcd, "D");
        Assert.Equal(0x27, lcd.AddressCounter);
    }

    [Fact]
    public void OneLineAddressesRunTo4FThenWrap()
    {
        var lcd = Ready();
        Command(lcd, 0x30);                     // 8-bit, one line
        Command(lcd, 0x80 | 0x4F);
        Print(lcd, "Z");
        Assert.Equal(0, lcd.AddressCounter);
        Assert.Equal((byte)'Z', lcd.Ddram[0x4F]);
        Assert.Equal(-1, lcd.CodeAt(1, 0));     // the second row is not driven in one-line mode
    }

    [Fact]
    public void EntryModeDecrementWritesBackwards()
    {
        var lcd = Initialised();
        Command(lcd, 0x04);
        Command(lcd, 0x85);
        Print(lcd, "AB");
        Assert.Equal((byte)'A', lcd.Ddram[5]);
        Assert.Equal((byte)'B', lcd.Ddram[4]);
        Assert.Equal(3, lcd.AddressCounter);
    }

    [Fact]
    public void EntryModeShiftMovesTheDisplayOnEachWrite()
    {
        var lcd = Initialised();
        Command(lcd, 0x07);                     // increment and shift: the text scrolls left, the cursor stays put
        Command(lcd, 0x80 | 16);
        Print(lcd, "abc");
        Assert.Equal(3, lcd.DisplayShift);
        Assert.Equal("             abc", Line(lcd, 0));
        Assert.DoesNotContain(Enumerable.Range(0, 16), c => lcd.CursorAt(0, c));   // just past the right edge
        Assert.Equal(19, lcd.AddressCounter);
    }

    [Fact]
    public void CursorAndDisplayShiftInstructions()
    {
        var lcd = Initialised();
        Print(lcd, "0123456789");
        Command(lcd, 0x02);                     // home
        Command(lcd, 0x14);                     // cursor right
        Assert.Equal(1, lcd.AddressCounter);
        Command(lcd, 0x10);                     // cursor left
        Assert.Equal(0, lcd.AddressCounter);
        Command(lcd, 0x10);                     // and left again wraps to the end of line 2
        Assert.Equal(0x67, lcd.AddressCounter);
        Command(lcd, 0x02);

        Command(lcd, 0x18);                     // display left
        Assert.Equal("123456789       ", Line(lcd, 0));
        Assert.Equal(0, lcd.AddressCounter);
        Assert.False(lcd.CursorAt(0, 0));       // the cursor moved off screen with the display
        Command(lcd, 0x1C);                     // display right
        Command(lcd, 0x1C);
        Assert.Equal(" 0123456789     ", Line(lcd, 0));
        Assert.True(lcd.CursorAt(0, 1));
    }

    [Fact]
    public void ClearAndHome()
    {
        var lcd = Initialised();
        Print(lcd, "Hello");
        Command(lcd, 0x04);                     // decrement
        Command(lcd, 0x18);
        Command(lcd, 0x02);                     // home: text stays, shift and address go
        Assert.Equal("Hello           ", Line(lcd, 0));
        Assert.Equal(0, lcd.AddressCounter);
        Assert.Equal(0, lcd.DisplayShift);
        Assert.False(lcd.Increment);

        Command(lcd, 0xC5);
        Command(lcd, 0x01);                     // clear: spaces, address 0, increment again
        Assert.Equal("                ", Line(lcd, 0));
        Assert.Equal(0, lcd.AddressCounter);
        Assert.True(lcd.Increment);
    }

    // ---- Busy flag ---------------------------------------------------------------------------

    [Fact]
    public void BusyFlagReadsBusyThenReady()
    {
        var lcd = Initialised();
        lcd.Write(true, (byte)'X');
        Assert.True(lcd.Busy);
        Assert.Equal(0x80, lcd.ReadValue(false) & 0x80);
        lcd.Elapse(Hd44780.InstructionTime);
        Assert.False(lcd.Busy);
        Assert.Equal(0x00, lcd.ReadValue(false));   // tADD: the address counter shows the old value a moment longer
        lcd.Elapse(Hd44780.AddressUpdateTime);
        Assert.Equal(0x01, lcd.ReadValue(false));

        lcd.Write(false, 0x01);
        lcd.Elapse(1e-3);
        Assert.True(lcd.Busy);                  // clearing takes 1.52 ms
        lcd.Elapse(0.6e-3);
        Assert.False(lcd.Busy);
    }

    [Fact]
    public void WritesWhileBusyAreIgnored()
    {
        var lcd = Initialised();
        lcd.Write(true, (byte)'A');
        lcd.Write(true, (byte)'B');             // too soon
        lcd.Elapse(1e-3);
        Assert.Equal("A               ", Line(lcd, 0));
        Assert.Equal(1, lcd.AddressCounter);
    }

    [Fact]
    public void FourBitBusyFlagReadComesInTwoNibbles()
    {
        var lcd = Ready();
        lcd.Write(false, 0x20);
        lcd.Elapse(1e-3);
        Command(lcd, 0x28);
        Command(lcd, 0xC5);                     // address 0x45
        Assert.Equal(0x40, lcd.ReadValue(false));   // BF=0, AC6-4
        lcd.CompleteRead(false);
        Assert.Equal(0x50, lcd.ReadValue(false));   // AC3-0 on D7-D4
        lcd.CompleteRead(false);
        Assert.False(lcd.AwaitingSecondNibble);
        Print(lcd, "!");                        // and writing still pairs nibbles correctly
        Assert.Equal((byte)'!', lcd.Ddram[40 + 5]);
    }

    // ---- Reading data and CGRAM --------------------------------------------------------------

    [Fact]
    public void ReadsDataBackAndAdvances()
    {
        var lcd = Initialised();
        Print(lcd, "Hi");
        Command(lcd, 0x80);
        Assert.Equal((byte)'H', lcd.ReadValue(true));
        lcd.CompleteRead(true);
        Assert.Equal(1, lcd.AddressCounter);
        lcd.Elapse(50e-6);
        Assert.Equal((byte)'i', lcd.ReadValue(true));
    }

    [Fact]
    public void ReadsDataInFourBitMode()
    {
        var lcd = Ready();
        lcd.Write(false, 0x20);
        lcd.Elapse(1e-3);
        Command(lcd, 0x28);
        Print(lcd, "Q");                        // 0x51
        Command(lcd, 0x80);
        Assert.Equal(0x50, lcd.ReadValue(true));
        lcd.CompleteRead(true);
        Assert.Equal(0x10, lcd.ReadValue(true));
        Assert.Equal(0, lcd.AddressCounter);    // moves only once the whole byte is read
        lcd.CompleteRead(true);
        Assert.Equal(1, lcd.AddressCounter);
    }

    [Fact]
    public void CustomCharacterFromCgram()
    {
        var lcd = Initialised();
        byte[] smiley = [0x00, 0x0A, 0x0A, 0x00, 0x11, 0x0E, 0x00, 0xE0];   // top bits are not pixels
        Command(lcd, 0x40 | 0x08);              // character 1
        foreach (byte row in smiley)
        {
            lcd.Write(true, row);
            lcd.Elapse(50e-6);
        }
        Assert.True(lcd.AddressesCgram);
        Assert.Equal(16, lcd.AddressCounter);
        Assert.Equal(0, lcd.DisplayShift);
        Command(lcd, 0x80);
        lcd.Write(true, 0x01);
        lcd.Elapse(50e-6);
        Assert.Equal(1, lcd.CodeAt(0, 0));
        byte[] expected = [0x00, 0x0A, 0x0A, 0x00, 0x11, 0x0E, 0x00, 0x00];
        Assert.Equal(expected, lcd.Glyph(1).ToArray());
        Assert.Equal(expected, lcd.Glyph(9).ToArray());     // 8-15 mirror 0-7

        Command(lcd, 0x40 | 0x08);              // and it reads back, top bits included
        Assert.Equal(0x00, lcd.ReadValue(true));
        Command(lcd, 0x40 | 0x0F);
        Assert.Equal(0xE0, lcd.ReadValue(true));
    }

    // ---- Font --------------------------------------------------------------------------------

    [Fact]
    public void RomGlyphsMatchTheA00Table()
    {
        var lcd = new Hd44780();
        Assert.Equal(new byte[] { 0x0E, 0x11, 0x11, 0x11, 0x1F, 0x11, 0x11, 0x00 }, lcd.Glyph('A').ToArray());
        Assert.Equal(new byte[] { 0x0E, 0x11, 0x13, 0x15, 0x19, 0x11, 0x0E, 0x00 }, lcd.Glyph('0').ToArray());
        Assert.Equal(new byte[] { 0x11, 0x0A, 0x1F, 0x04, 0x1F, 0x04, 0x04, 0x00 }, lcd.Glyph(0x5C).ToArray());  // ¥
        Assert.Equal(new byte[] { 0x00, 0x04, 0x02, 0x1F, 0x02, 0x04, 0x00, 0x00 }, lcd.Glyph(0x7E).ToArray());  // →
        Assert.Equal(new byte[] { 0x00, 0x04, 0x08, 0x1F, 0x08, 0x04, 0x00, 0x00 }, lcd.Glyph(0x7F).ToArray());  // ←
        Assert.Equal(new byte[] { 0x1F, 0x01, 0x05, 0x06, 0x04, 0x04, 0x08, 0x00 }, lcd.Glyph(0xB1).ToArray());  // ア
        Assert.Equal(new byte[8], lcd.Glyph(' ').ToArray());
        Assert.Equal(new byte[8], lcd.Glyph(0x10).ToArray());
        Assert.Equal(new byte[8], lcd.Glyph(0x80).ToArray());
        Assert.All(Enumerable.Range(0x21, 0x5F), code => Assert.Contains(lcd.Glyph(code).ToArray(), row => row != 0));
        Assert.All(Enumerable.Range(0, 256), code => Assert.All(lcd.Glyph(code).ToArray(), row => Assert.True(row < 32)));
    }

    [Fact]
    public void BlinkAlternatesAtAbout379Milliseconds()
    {
        var lcd = Initialised();
        Command(lcd, 0x0F);
        Assert.True(lcd.BlinkOn);
        lcd.Elapse(Hd44780.BlinkInterval * 2 - lcd.BlinkTime + 0.01);
        Assert.True(lcd.BlinkShowsBlock);
        lcd.Elapse(Hd44780.BlinkInterval);
        Assert.False(lcd.BlinkShowsBlock);
        lcd.Elapse(Hd44780.BlinkInterval);
        Assert.True(lcd.BlinkShowsBlock);
    }

    // ---- Save and load -----------------------------------------------------------------------

    [Fact]
    public void SaveAndLoadRoundTrip()
    {
        var lcd = Ready();
        lcd.Write(false, 0x20);
        lcd.Elapse(1e-3);
        Command(lcd, 0x28);
        Command(lcd, 0x0F);
        Command(lcd, 0x48);
        Print(lcd, "\x1F\x11");
        Command(lcd, 0xC3);
        Print(lcd, "Saved");
        Command(lcd, 0x18);
        lcd.Write(true, 0x40);                  // save between the two nibbles of 'A'
        lcd.Elapse(0.123);

        string saved = lcd.SaveState();
        var copy = new Hd44780();
        copy.LoadState(saved);
        Assert.Equal(saved, copy.SaveState());
        Assert.True(copy.AwaitingSecondNibble);
        Assert.Equal(Line(lcd, 1), Line(copy, 1));
        Assert.Equal(lcd.BlinkShowsBlock, copy.BlinkShowsBlock);
        lcd.Write(true, 0x10);                  // completes 'A' in both
        copy.Write(true, 0x10);
        Assert.Equal(lcd.SaveState(), copy.SaveState());
        Assert.Equal("  SavedA        ", Line(copy, 1));    // shifted one place left
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("1,2,3;zz;zz")]
    [InlineData("x,0,0,0,0,0,0,0;" + "20" + ";00")]
    public void LoadingBadStateLeavesTheChipAlone(string? state)
    {
        var lcd = Initialised();
        Print(lcd, "Keep");
        string before = lcd.SaveState();
        lcd.LoadState(state);
        Assert.Equal(before, lcd.SaveState());
    }
}

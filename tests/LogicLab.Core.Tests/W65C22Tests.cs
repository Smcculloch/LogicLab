using LogicLab.Core.Electronics.Computer;
using static LogicLab.Core.Electronics.Computer.W65C22;

namespace LogicLab.Core.Tests;

public class W65C22Tests
{
    /// <summary>A CPU write cycle followed by the tick that ends it, as the wrapper does on the PHI2 falling edge.</summary>
    private static void WriteCycle(W65C22 via, int register, byte value)
    {
        via.Write(register, value);
        via.Tick();
    }

    private static byte ReadCycle(W65C22 via, int register)
    {
        byte value = via.Peek(register);
        via.CompleteRead(register);
        via.Tick();
        return value;
    }

    private static void Ticks(W65C22 via, int count)
    {
        for (int i = 0; i < count; i++) via.Tick();
    }

    private static bool Flag(W65C22 via, byte flag) => (via.Ifr & flag) != 0;

    // ---- Ports -------------------------------------------------------------------------------

    [Fact]
    public void PortBReadsOutputRegisterForOutputsAndPinsForInputs()
    {
        var via = new W65C22();
        WriteCycle(via, RegDdrb, 0xF0);
        WriteCycle(via, RegOrb, 0xA5);
        via.PortBPins = 0x0F;
        Assert.Equal(0xA5, via.OutputB);
        Assert.Equal(0xF0, via.DirectionB);
        Assert.Equal(0xAF, via.Peek(RegOrb));
        Assert.Equal(0xF0, via.Peek(RegDdrb));
    }

    [Fact]
    public void PortAReadsThePins()
    {
        var via = new W65C22();
        WriteCycle(via, RegDdra, 0xFF);
        WriteCycle(via, RegOra, 0x55);
        via.PortAPins = 0x12;
        Assert.Equal(0x55, via.OutputA);
        Assert.Equal(0xFF, via.DirectionA);
        Assert.Equal(0x12, via.Peek(RegOra));
        Assert.Equal(0x12, via.Peek(RegOraNoHandshake));
    }

    [Fact]
    public void InputLatchingHoldsPortAAtTheCa1Edge()
    {
        var via = new W65C22();
        via.CA1 = true;
        WriteCycle(via, RegAcr, 0x01);
        via.PortAPins = 0x5A;
        via.CA1 = false;                        // the active (negative) edge latches the port
        via.PortAPins = 0x00;
        Assert.Equal(0x5A, via.Peek(RegOra));
        WriteCycle(via, RegAcr, 0x00);
        Assert.Equal(0x00, via.Peek(RegOra));
    }

    // ---- Timer 1 -----------------------------------------------------------------------------

    [Fact]
    public void Timer1OneShotInterruptsOnceNPlusOneCyclesAfterTheWrite()
    {
        var via = new W65C22();
        WriteCycle(via, RegIer, 0x80 | FlagT1);
        WriteCycle(via, RegT1CL, 10);
        WriteCycle(via, RegT1CH, 0);            // write cycle: counter loaded with 10
        Assert.Equal(10, via.Timer1);
        Ticks(via, 10);                         // 10 cycles later: counter at 0, no flag yet
        Assert.Equal(0, via.Timer1);
        Assert.False(Flag(via, FlagT1));
        Assert.False(via.Irq);
        via.Tick();                             // cycle N+1: past zero
        Assert.True(Flag(via, FlagT1));
        Assert.True(via.Irq);
        Assert.Equal(0xC0, via.Peek(RegIfr));

        Assert.Equal(0xFF, ReadCycle(via, RegT1CL));    // reading T1C-L clears the flag
        Assert.False(Flag(via, FlagT1));
        Assert.False(via.Irq);
        Ticks(via, 70000);                      // one-shot: the counter wraps but never interrupts again
        Assert.False(Flag(via, FlagT1));
    }

    [Fact]
    public void Timer1OneShotDrivesPb7LowWhileCounting()
    {
        var via = new W65C22();
        WriteCycle(via, RegAcr, 0x80);
        Assert.Equal(0x80, via.DirectionB);     // PB7 is an output under T1, whatever DDRB says
        WriteCycle(via, RegT1CL, 3);
        WriteCycle(via, RegT1CH, 0);
        Assert.Equal(0, via.OutputB & 0x80);
        Ticks(via, 3);
        Assert.Equal(0, via.OutputB & 0x80);
        via.Tick();
        Assert.Equal(0x80, via.OutputB & 0x80);
    }

    [Fact]
    public void Timer1FreeRunningInterruptsEveryNPlusTwoCyclesAndTogglesPb7()
    {
        var via = new W65C22();
        WriteCycle(via, RegAcr, 0xC0);
        WriteCycle(via, RegT1CL, 4);
        WriteCycle(via, RegT1CH, 0);
        var flags = new List<int>();
        var pb7 = new List<bool>();
        for (int cycle = 1; cycle <= 20; cycle++)
        {
            via.Tick();
            if (Flag(via, FlagT1))
            {
                flags.Add(cycle);
                pb7.Add((via.OutputB & 0x80) != 0);
                via.CompleteRead(RegT1CL);      // as an interrupt handler would
            }
        }
        Assert.Equal([5, 11, 17], flags);       // first at N+1, then every N+2
        Assert.Equal([true, false, true], pb7);
    }

    [Fact]
    public void WritingTheTimer1LatchChangesTheNextPeriodAndClearsTheFlag()
    {
        var via = new W65C22();
        WriteCycle(via, RegAcr, 0x40);
        WriteCycle(via, RegT1CL, 2);
        WriteCycle(via, RegT1CH, 0);
        Ticks(via, 3);
        Assert.True(Flag(via, FlagT1));
        WriteCycle(via, RegT1LL, 9);            // the counter reloads from the new latch
        WriteCycle(via, RegT1LH, 0);
        Assert.False(Flag(via, FlagT1));
        Assert.Equal(9, via.Peek(RegT1LL));
        Assert.Equal(8, via.Timer1);            // reloaded with 9 at the end of the T1L-L write, then counted once
    }

    // ---- Timer 2 -----------------------------------------------------------------------------

    [Fact]
    public void Timer2OneShotInterruptsOnce()
    {
        var via = new W65C22();
        WriteCycle(via, RegT2CL, 5);
        WriteCycle(via, RegT2CH, 0);
        Ticks(via, 5);
        Assert.False(Flag(via, FlagT2));
        via.Tick();
        Assert.True(Flag(via, FlagT2));
        ReadCycle(via, RegT2CL);
        Assert.False(Flag(via, FlagT2));
        Ticks(via, 70000);
        Assert.False(Flag(via, FlagT2));
    }

    [Fact]
    public void Timer2CountsPb6PulsesInPulseCountingMode()
    {
        var via = new W65C22();
        WriteCycle(via, RegAcr, 0x20);
        WriteCycle(via, RegT2CL, 3);
        WriteCycle(via, RegT2CH, 0);
        Ticks(via, 100);                        // PHI2 does not count
        Assert.Equal(3, via.Timer2);
        for (int pulse = 1; pulse <= 3; pulse++)
        {
            Assert.False(Flag(via, FlagT2));
            via.PortBPins = 0x40;
            via.PortBPins = 0x00;               // falling edge of PB6
        }
        Assert.Equal(0, via.Timer2);
        Assert.True(Flag(via, FlagT2));
    }

    // ---- Interrupt registers -----------------------------------------------------------------

    [Fact]
    public void IerSetsAndClearsWithBit7AndReadsBit7AsOne()
    {
        var via = new W65C22();
        Assert.Equal(0x80, via.Peek(RegIer));
        WriteCycle(via, RegIer, 0x80 | FlagCA1 | FlagT1);
        Assert.Equal(0x80 | FlagCA1 | FlagT1, via.Peek(RegIer));
        WriteCycle(via, RegIer, FlagT1);        // bit 7 clear: clear the bits written as 1
        Assert.Equal(0x80 | FlagCA1, via.Peek(RegIer));
    }

    [Fact]
    public void IfrBit7ShowsAnyEnabledFlagAndWritingOnesClearsFlags()
    {
        var via = new W65C22();
        via.CA1 = true;
        via.CA1 = false;
        via.CB1 = true;
        via.CB1 = false;
        Assert.Equal(FlagCA1 | FlagCB1, via.Peek(RegIfr));     // flags set, none enabled: no bit 7, no IRQ
        Assert.False(via.Irq);
        WriteCycle(via, RegIer, 0x80 | FlagCB1);
        Assert.Equal(0x80 | FlagCA1 | FlagCB1, via.Peek(RegIfr));
        Assert.True(via.Irq);
        WriteCycle(via, RegIfr, FlagCB1);
        Assert.Equal(FlagCA1, via.Peek(RegIfr));
        Assert.False(via.Irq);
    }

    // ---- Handshake lines ---------------------------------------------------------------------

    [Fact]
    public void Ca1ActiveEdgeInterruptsAndReadingOraClearsIt()
    {
        var via = new W65C22();
        WriteCycle(via, RegIer, 0x80 | FlagCA1);
        via.CA1 = true;                         // PCR0 = 0: the falling edge is active
        Assert.False(via.Irq);
        via.CA1 = false;
        Assert.True(via.Irq);
        via.Peek(RegOra);                       // looking does not clear
        Assert.True(via.Irq);
        ReadCycle(via, RegOraNoHandshake);      // nor does register 15
        Assert.True(via.Irq);
        ReadCycle(via, RegOra);
        Assert.False(via.Irq);

        WriteCycle(via, RegPcr, 0x01);          // rising edge active
        via.CA1 = true;
        Assert.True(via.Irq);
        WriteCycle(via, RegOra, 0);             // writing ORA clears it too
        Assert.False(via.Irq);
    }

    [Fact]
    public void Ca2InputModesClearOnOraAccessUnlessIndependent()
    {
        var via = new W65C22();
        via.CA2 = true;
        Assert.Null(via.CA2Output);
        via.CA2 = false;                        // PCR 000: negative edge
        Assert.True(Flag(via, FlagCA2));
        ReadCycle(via, RegOra);
        Assert.False(Flag(via, FlagCA2));

        WriteCycle(via, RegPcr, 0x06);          // 011: independent, positive edge
        via.CA2 = true;
        Assert.True(Flag(via, FlagCA2));
        ReadCycle(via, RegOra);
        Assert.True(Flag(via, FlagCA2));
        WriteCycle(via, RegIfr, FlagCA2);
        Assert.False(Flag(via, FlagCA2));
    }

    [Fact]
    public void Ca2HandshakeGoesLowOnOraAccessAndHighOnCa1()
    {
        var via = new W65C22();
        WriteCycle(via, RegPcr, 0x08);          // CA2 handshake output, CA1 negative edge
        Assert.True(via.CA2Output);
        ReadCycle(via, RegOra);
        Assert.False(via.CA2Output);
        Ticks(via, 10);
        Assert.False(via.CA2Output);            // until the peripheral answers on CA1
        via.CA1 = true;
        via.CA1 = false;
        Assert.True(via.CA2Output);
    }

    [Fact]
    public void Ca2PulseLastsOneCycleAndManualModesHoldTheLevel()
    {
        var via = new W65C22();
        WriteCycle(via, RegPcr, 0x0A);          // pulse output
        Assert.True(via.CA2Output);
        via.Write(RegOra, 0x42);
        Assert.False(via.CA2Output);
        via.Tick();                             // end of the write cycle
        Assert.False(via.CA2Output);
        via.Tick();                             // end of the following cycle
        Assert.True(via.CA2Output);

        WriteCycle(via, RegPcr, 0x0C);
        Assert.False(via.CA2Output);
        WriteCycle(via, RegPcr, 0x0E);
        Assert.True(via.CA2Output);
    }

    [Fact]
    public void Cb2HandshakeAnswersWritesToOrbOnly()
    {
        var via = new W65C22();
        WriteCycle(via, RegPcr, 0x80);          // CB2 handshake output
        ReadCycle(via, RegOrb);
        Assert.True(via.CB2Output);
        WriteCycle(via, RegOrb, 1);
        Assert.False(via.CB2Output);
        via.CB1 = true;
        via.CB1 = false;
        Assert.True(via.CB2Output);
    }

    // ---- Shift register ----------------------------------------------------------------------

    [Fact]
    public void ShiftsOutUnderPhi2MostSignificantBitFirst()
    {
        var via = new W65C22();
        WriteCycle(via, RegIer, 0x80 | FlagSr);
        WriteCycle(via, RegAcr, 0x18);          // 110: shift out under PHI2
        Assert.True(via.CB1Output);
        WriteCycle(via, RegSr, 0xA5);
        var bits = new List<int>();
        bool clock = true;
        for (int i = 0; i < 40; i++)
        {
            via.Tick();
            bool now = via.CB1Output!.Value;
            if (now && !clock) bits.Add(via.CB2Output!.Value ? 1 : 0);    // the receiver samples on the rising edge
            clock = now;
        }
        Assert.Equal([1, 0, 1, 0, 0, 1, 0, 1], bits);
        Assert.True(via.Irq);
        Assert.True(via.CB1Output);             // idle high once done
        Assert.Equal(0xA5, via.ShiftRegister);  // shifting out rotates
        ReadCycle(via, RegSr);
        Assert.False(via.Irq);
    }

    [Fact]
    public void ShiftsInUnderPhi2()
    {
        var via = new W65C22();
        WriteCycle(via, RegAcr, 0x08);          // 010: shift in under PHI2
        Assert.Null(via.CB2Output);
        ReadCycle(via, RegSr);                  // reading SR starts it
        const int data = 0x6C;
        int bit = 0;
        bool clock = true;
        for (int i = 0; i < 40; i++)
        {
            via.CB2 = bit < 8 && ((data >> (7 - bit)) & 1) != 0;
            via.Tick();
            bool now = via.CB1Output!.Value;
            if (now && !clock) bit++;
            clock = now;
        }
        Assert.Equal(8, bit);
        Assert.Equal(data, via.Peek(RegSr));
        Assert.True(Flag(via, FlagSr));
    }

    [Fact]
    public void ShiftsInOnExternalCb1Clock()
    {
        var via = new W65C22();
        via.CB1 = true;
        WriteCycle(via, RegAcr, 0x0C);          // 011: shift in under external CB1
        Assert.Null(via.CB1Output);
        ReadCycle(via, RegSr);
        const int data = 0x3B;
        for (int bit = 7; bit >= 0; bit--)
        {
            Assert.False(Flag(via, FlagSr));
            via.CB1 = false;
            via.CB2 = ((data >> bit) & 1) != 0;
            via.CB1 = true;                     // data taken on the rising edge
        }
        Assert.Equal(data, via.Peek(RegSr));
        Assert.True(Flag(via, FlagSr));
    }

    [Fact]
    public void ShiftsOutUnderT2AtNPlusTwoCyclesPerHalfBit()
    {
        var via = new W65C22();
        WriteCycle(via, RegT2CL, 1);
        WriteCycle(via, RegAcr, 0x14);          // 101: shift out under T2
        WriteCycle(via, RegSr, 0x80);
        int cycles = 0;
        while (!Flag(via, FlagSr) && cycles < 1000)
        {
            via.Tick();
            cycles++;
        }
        Assert.Equal(16 * 3, cycles);           // 8 bits x 2 half periods x (N+2)
    }

    // ---- Reset, save and load ----------------------------------------------------------------

    [Fact]
    public void ResetClearsRegistersButKeepsTimersAndShiftRegister()
    {
        var via = new W65C22();
        WriteCycle(via, RegDdra, 0xFF);
        WriteCycle(via, RegOra, 0x12);
        WriteCycle(via, RegPcr, 0xEE);
        WriteCycle(via, RegIer, 0xFF);
        WriteCycle(via, RegT1CL, 0x34);
        WriteCycle(via, RegT1CH, 0x12);
        WriteCycle(via, RegSr, 0x99);
        via.Reset();
        Assert.Equal(0, via.DirectionA);
        Assert.Equal(0, via.OutputA);
        Assert.Equal(0, via.Pcr);
        Assert.Equal(0x80, via.Peek(RegIer));
        Assert.Null(via.CA2Output);
        Assert.Equal(0x1234, via.Timer1Latch);
        Assert.Equal(0x99, via.ShiftRegister);
    }

    [Fact]
    public void SaveAndLoadRoundTripMidCount()
    {
        var via = new W65C22();
        WriteCycle(via, RegDdrb, 0xFF);
        WriteCycle(via, RegOrb, 0x3C);
        WriteCycle(via, RegAcr, 0xD8);          // T1 free-running with PB7, SR out under PHI2
        WriteCycle(via, RegPcr, 0x0A);
        WriteCycle(via, RegIer, 0xFF);
        WriteCycle(via, RegT1CL, 7);
        WriteCycle(via, RegT1CH, 0);
        WriteCycle(via, RegSr, 0x5A);
        via.Write(RegOra, 1);                   // mid-pulse
        via.CA1 = true;
        via.PortAPins = 0x81;
        Ticks(via, 5);

        string saved = via.SaveState();
        var copy = new W65C22();
        copy.LoadState(saved);
        Assert.Equal(saved, copy.SaveState());
        for (int i = 0; i < 50; i++)
        {
            via.Tick();
            copy.Tick();
            Assert.Equal(via.SaveState(), copy.SaveState());
            Assert.Equal(via.OutputB, copy.OutputB);
            Assert.Equal(via.CB2Output, copy.CB2Output);
        }
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("garbage")]
    [InlineData("1,2,3")]
    [InlineData("a,b,c,d,e,f,g,h,i,j,k,l,m,n,o,p,q,r,s,t,u,v")]
    public void LoadingBadStateLeavesTheChipAlone(string? state)
    {
        var via = new W65C22();
        WriteCycle(via, RegDdra, 0x0F);
        string before = via.SaveState();
        via.LoadState(state);
        Assert.Equal(before, via.SaveState());
    }
}

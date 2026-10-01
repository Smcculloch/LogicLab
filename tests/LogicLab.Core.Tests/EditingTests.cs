using LogicLab.Core.Components;
using LogicLab.Core.Editing;
using LogicLab.Core.Model;
using LogicLab.Core.Serialization;
using LogicLab.Core.Simulation;

namespace LogicLab.Core.Tests;

public class EditingTests
{
    [Fact]
    public void RegistryEntriesAreUniqueAndGridAligned()
    {
        Assert.Equal(ComponentRegistry.All.Count, ComponentRegistry.All.Select(i => i.TypeId).Distinct().Count());
        foreach (var info in ComponentRegistry.All)
        {
            var c = info.Create();
            Assert.Equal(info.TypeId, c.TypeId);
            Assert.True(c.Width > 0 && c.Height > 0, info.TypeId);
            foreach (var pin in c.Pins)
            {
                Assert.True(pin.LocalX % 10 == 0 && pin.LocalY % 10 == 0, $"{info.TypeId}.{pin.Name} off grid");
                Assert.True(pin.LocalX >= 0 && pin.LocalX <= c.Width && pin.LocalY >= 0 && pin.LocalY <= c.Height);
            }
        }
    }

    [Fact]
    public void ConnectReplacesExistingDriver()
    {
        var circuit = new Circuit();
        var (a, b) = (circuit.Add(new ToggleSwitch()), circuit.Add(new ToggleSwitch()));
        var led = circuit.Add(new Led());
        circuit.Connect(a.Outputs[0], led.Inputs[0]);
        circuit.Connect(led.Inputs[0], b.Outputs[0]);
        Assert.Single(circuit.Wires);
        Assert.Same(b.Outputs[0], led.Inputs[0].Wires[0].From);
        Assert.Empty(a.Outputs[0].Wires);
    }

    [Fact]
    public void ChangingInputCountKeepsSurvivingWires()
    {
        var circuit = new Circuit();
        var gate = circuit.Add(new Gate(GateKind.And));
        gate.SetProperty("Inputs", "4");
        var switches = Enumerable.Range(0, 4).Select(_ => circuit.Add(new ToggleSwitch())).ToArray();
        for (int i = 0; i < 4; i++) circuit.Connect(switches[i].Outputs[0], gate.Inputs[i]);
        var led = circuit.Add(new Led());
        circuit.Connect(gate.Outputs[0], led.Inputs[0]);
        circuit.Connect(gate.Outputs[0], gate.Inputs[3]); // self loop replaces switch 3

        circuit.SetProperty(gate, "Inputs", "3");

        Assert.Equal(3, gate.Inputs.Count);
        Assert.Equal(4, circuit.Wires.Count); // three inputs + LED; self loop dropped with pin 3
        Assert.All(gate.Inputs, p => Assert.True(p.IsConnected));
    }

    [Fact]
    public void RotationMapsPinsAroundBounds()
    {
        var gate = new Gate(GateKind.And) { X = 100, Y = 50 };
        var output = gate.Outputs[0];
        Assert.Equal(new Point2(180, 70), output.WorldPosition);
        gate.Rotation = 1;
        Assert.Equal(new Point2(120, 130), output.WorldPosition);
        Assert.Equal(PinSide.Bottom, output.WorldSide);
        Assert.Equal(new Point2(10, 70), gate.WorldToLocal(gate.LocalToWorld(10, 70)));
        gate.Rotation = 3;
        Assert.Equal(new Point2(33, 12), gate.WorldToLocal(gate.LocalToWorld(33, 12)));
    }

    [Fact]
    public void SaveLoadRoundTripPreservesEverything()
    {
        var circuit = new Circuit();
        var sw = circuit.Add(new ToggleSwitch { X = 10, Y = 20, Label = "A", IsOn = true });
        var clock = circuit.Add(new ClockSource { Frequency = 4 });
        var gate = circuit.Add(new Gate(GateKind.Nor) { Rotation = 2 });
        gate.SetProperty("Inputs", "3");
        var counter = circuit.Add(new Counter4());
        var one = circuit.Add(new Constant());
        circuit.Connect(sw.Outputs[0], gate.Inputs[2]);
        circuit.Connect(one.Outputs[0], counter.Inputs[5]);
        circuit.Connect(clock.Outputs[0], counter.Inputs[6]);
        var sim = new Simulator(circuit);
        sim.Propagate();
        for (int i = 0; i < 5; i++) sim.StepClock();
        clock.Toggle(); // leave the clock high mid-cycle
        circuit.MarkDirty(clock);
        sim.Propagate();
        Assert.Equal(6, counter.Value);

        var json = CircuitSerializer.ToJson(CircuitSerializer.ToDocument(circuit, view: new ViewDto { Zoom = 2 }));
        var loaded = CircuitSerializer.Load(CircuitSerializer.FromJson(json));
        var c2 = loaded.Circuit;
        var sim2 = new Simulator(c2);
        sim2.Propagate();

        Assert.Empty(loaded.Warnings);
        Assert.Equal(2, loaded.View!.Zoom);
        Assert.Equal(circuit.Components.Count, c2.Components.Count);
        Assert.Equal(circuit.Wires.Count, c2.Wires.Count);
        var sw2 = Assert.IsType<ToggleSwitch>(c2.Find(sw.Id));
        Assert.True(sw2.IsOn);
        Assert.Equal("A", sw2.Label);
        var gate2 = Assert.IsType<Gate>(c2.Find(gate.Id));
        Assert.Equal(3, gate2.InputCount);
        Assert.Equal(2, gate2.Rotation);
        Assert.True(gate2.Inputs[2].IsConnected);
        Assert.Equal(4, Assert.IsType<ClockSource>(c2.Find(clock.Id)).Frequency);
        var counter2 = Assert.IsType<Counter4>(c2.Find(counter.Id));
        Assert.Equal(6, counter2.Value); // no phantom edge from the high clock on load

        sim2.StepClock();
        Assert.Equal(7, counter2.Value);
    }

    [Fact]
    public void PasteGetsFreshIdsAndOffset()
    {
        var circuit = new Circuit();
        var a = circuit.Add(new ToggleSwitch { X = 0, Y = 0 });
        var led = circuit.Add(new Led { X = 100 });
        circuit.Connect(a.Outputs[0], led.Inputs[0]);
        var doc = CircuitSerializer.ToDocument(circuit, [a, led]);
        var result = CircuitSerializer.Load(doc, circuit, freshIds: true, offset: new Point2(20, 20));
        Assert.Equal(4, circuit.Components.Count);
        Assert.Equal(2, circuit.Wires.Count);
        Assert.DoesNotContain(result.Added, c => c.Id == a.Id || c.Id == led.Id);
        Assert.Equal(120, result.Added[1].X);
    }

    [Fact]
    public void RejectsForeignJson()
    {
        Assert.Throws<InvalidDataException>(() => CircuitSerializer.FromJson("""{"format":"Other"}"""));
    }

    [Fact]
    public void UndoRedo()
    {
        var h = new UndoHistory();
        h.Push("a");
        h.Push("b");
        Assert.Equal("b", h.Undo("c"));
        Assert.Equal("a", h.Undo("b"));
        Assert.Null(h.Undo("a"));
        Assert.Equal("b", h.Redo("a"));
        Assert.Equal("c", h.Redo("b"));
        Assert.False(h.CanRedo);
        h.Undo("c");
        h.Push("z");
        Assert.False(h.CanRedo);
    }
}

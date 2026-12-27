using Avalonia;
using Avalonia.Media;
using LogicLab.App.Rendering;
using LogicLab.Core.Electronics;
using LogicLab.Core.Model;

namespace LogicLab.App.Controls;

/// <summary>The oscilloscope's probes on the canvas: putting them on, taking them off, and drawing them.</summary>
public sealed partial class CircuitCanvas
{
    /// <summary>Raised when the user puts a probe somewhere.</summary>
    public event EventHandler<Probe>? ProbeAdded;

    /// <summary>Raised when the canvas stops waiting for a click to put a probe on.</summary>
    public event EventHandler? ProbingEnded;

    public bool IsProbing => mode == Mode.Probe;

    /// <summary>Waits for a click on what the next probe should measure.</summary>
    public void BeginProbing()
    {
        CancelGesture();
        mode = Mode.Probe;
        Focus();
    }

    private void EndProbing()
    {
        mode = Mode.None;
        ProbingEnded?.Invoke(this, EventArgs.Empty);
        InvalidateVisual();
    }

    /// <summary>
    /// The pin a probe would go on at a point: the pin itself, the leg of a part on a breadboard, the end of a wire, or the
    /// output of a part that has only one.
    /// </summary>
    internal Pin? ProbeTarget(Point2 world)
    {
        var (pin, component, wire) = Hit(world);
        if (pin is not null) return pin;
        if (wire is not null) return wire.From;
        if (component is ElectricalPart { IsPhysical: true, PlugsIn: true } part) return NearestLeg(part, world);
        if (component is Breadboard or null) return null;
        if (component.Outputs.Count == 1) return component.Outputs[0];
        return component.Outputs.Count == 0 && component.Inputs.Count == 1 ? component.Inputs[0] : null;
    }

    private Pin? NearestLeg(ElectricalPart part, Point2 world)
    {
        const double reach = 9; // most of the way to the next leg
        Pin? best = null;
        double distance = reach;
        foreach (var leg in part.Legs)
        {
            var at = part.LocalToWorld(leg.Local.X, leg.Local.Y);
            if ((at - world).Length is var d && d >= distance) continue;
            if ((Breadboard.FindHole(Circuit, at) ?? leg.Terminal) is not { } pin) continue;
            (best, distance) = (pin, d);
        }
        return best;
    }

    public void AddProbe(Pin pin)
    {
        Probe? probe = null;
        workspace.Edit(() => probe = Circuit.AddProbe(pin));
        if (probe is null) Notice?.Invoke(this, $"All {Probe.Max} channels of the oscilloscope are in use. Remove a probe first.");
        else ProbeAdded?.Invoke(this, probe);
        InvalidateVisual();
    }

    public void RemoveProbes(IEnumerable<Probe> probes)
    {
        var gone = probes.ToList();
        workspace.Edit(() => gone.ForEach(Circuit.RemoveProbe));
        InvalidateVisual();
    }

    /// <summary>The context menu's line about a probe at a point, if there is something to probe there.</summary>
    private Avalonia.Controls.MenuItem? ProbeCommand(Point2 world)
    {
        if (ProbeTarget(world) is not { } pin) return null;
        return Circuit.FindProbe(pin) is { } there
            ? Item($"Remove Probe {there.Channel + 1}", null, () => RemoveProbes([there]))
            : Item($"Probe {Probe.Describe(Circuit, pin)}", null, () => AddProbe(pin));
    }

    /// <summary>Each probe is a numbered flag in its channel's colour, beside the pin it is on.</summary>
    private void DrawProbes(DrawingContext ctx)
    {
        foreach (var probe in Circuit.Probes)
        {
            if (probe.Pin is not { } pin) continue;
            var tip = ToPoint(pin.WorldPosition);
            var flag = tip + new Vector(13, -15);
            var brush = Paint.ChannelBrush(probe.Channel);
            ctx.DrawLine(new Pen(brush, 2, lineCap: PenLineCap.Round), tip, flag);
            ctx.DrawEllipse(brush, null, tip, 3, 3);
            ctx.DrawEllipse(brush, new Pen(Paint.BackgroundBrush, 1.5), flag, 8, 8);
            TextCache.Draw(ctx, $"{probe.Channel + 1}", flag, 10.5, Paint.BackgroundBrush, weight: FontWeight.Bold);
        }
    }
}

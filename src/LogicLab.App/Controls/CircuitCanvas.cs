using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using LogicLab.App.Rendering;
using LogicLab.Core.Components;
using LogicLab.Core.Electronics;
using LogicLab.Core.Model;
using LogicLab.Core.Serialization;

namespace LogicLab.App.Controls;

/// <summary>The workspace: renders the circuit and handles all editing gestures.</summary>
public sealed partial class CircuitCanvas : Control
{
    public const double Snap = 10;
    public const double GridSize = 20;
    public const double MinZoom = 0.1;
    public const double MaxZoom = 4;

    private enum Mode { None, Pan, Move, RubberBand, Wire, Place, ScrollBar, Bend, Rewire, Probe }

    internal enum ScrollAxis { None, Horizontal, Vertical }

    private static readonly Cursor ArrowCursor = new(StandardCursorType.Arrow);
    private static readonly Cursor HandCursor = new(StandardCursorType.Hand);
    private static readonly Cursor MoveCursor = new(StandardCursorType.SizeAll);
    private static readonly Cursor CrossCursor = new(StandardCursorType.Cross);

    private static string? clipboard;

    private readonly HashSet<Component> selection = [];
    private Workspace workspace = new();
    private Wire? selectedWire;

    private double zoom = 1;
    private Vector pan = new(60, 60);

    private Mode mode;
    private Point pressScreen, lastScreen;
    private Point2 pressWorld;
    private bool dragged, panWithRightButton, spaceDown;
    private Component? pressedComponent, pressedInteractive;
    private bool deferSelectOnly;
    private Dictionary<Component, Point2> moveOrigins = [];
    // Jumpers whose both ends move with the parts being dragged keep their shape: their bends move too.
    private Dictionary<Wire, (Component Anchor, Point2 Origin, Point2[] Bends)> bendOrigins = [];

    /// <summary>Takes the jumpers of the parts being moved along, and where they are on their way to.</summary>
    private JumperCarrier? carrier;
    private Dictionary<Wire, CarriedJumper> carried = [];

    /// <summary>The same for a row of nudges, which counts as one move: a part may pass others on its way.</summary>
    private JumperCarrier? nudged;
    // The bend being dragged on the selected jumper, and whether this press created it.
    private int bendIndex;
    private bool bendInserted;
    private Wire? bendWire;
    private IReadOnlyList<Point2> bendsBefore = [];
    private Pin? wireStart, wireTarget;
    private bool wirePickedUp;
    private Point2 wireEnd, rubberEnd;
    private bool movesFrom; // while rewiring: which end of the selected jumper is in the hand
    private Component? ghost;
    private bool placementSticky, ghostVisible;

    private ScrollAxis hoverBar, dragBar;
    private Rect2 dragExtent;
    private double dragGrab;
    private Mode resumeMode;

    private Pin? hoverPin;
    private Component? hoverComponent;
    private Wire? hoverWire;
    private Point2 mouseWorld;
    private bool mouseInside;

    private (Size, double, Vector)? gridKey;
    private StreamGeometry? gridDots, gridLines;
    private static readonly IPen GridDotPen = new Pen(new SolidColorBrush(Paint.GridDot), 1.7, lineCap: PenLineCap.Round);
    private static readonly IPen GridLinePen = new Pen(new SolidColorBrush(Paint.GridMajor), 1);

    public CircuitCanvas()
    {
        SelectionChanged += (_, _) => nudged = null;
        Focusable = true;
        ClipToBounds = true;
        AttachWorkspace(workspace);
        PointerTouchPadGestureMagnify += OnTouchPadMagnify;
    }

    public Workspace Workspace
    {
        get => workspace;
        set
        {
            if (value == workspace) return;
            CancelGesture(); // finishes any edit in progress against the old workspace
            workspace.Changed -= OnWorkspaceChanged;
            workspace.CircuitReplaced -= OnCircuitReplaced;
            workspace = value;
            AttachWorkspace(value);
            hoverPin = null;
            hoverComponent = null;
            hoverWire = null;
            ClearSelection();
            WorkspaceSwapped?.Invoke(this, EventArgs.Empty);
            InvalidateVisual();
        }
    }

    /// <summary>Raised after <see cref="Workspace"/> is replaced (switching document tabs).</summary>
    public event EventHandler? WorkspaceSwapped;

    private Circuit Circuit => workspace.Circuit;

    public RenderSettings Settings { get; set; } = new();
    public WireStyle WireStyle { get; set; } = WireStyle.Curved;
    public bool ShowGrid { get; set; } = true;
    public double Zoom => zoom;

    public IReadOnlyCollection<Component> Selection => selection;
    public Wire? SelectedWire => selectedWire;
    public bool HasSelection => selection.Count > 0 || selectedWire is not null;
    public static bool CanPaste => clipboard is not null;

    public event EventHandler? SelectionChanged;
    public event EventHandler? ViewChanged;
    public event EventHandler<Component>? ComponentActivated;

    /// <summary>Raised with something to tell the user, for the status bar.</summary>
    public event EventHandler<string>? Notice;

    /// <summary>Extra commands for the context menu of a user-made chip.</summary>
    internal Func<CustomChip, IEnumerable<(string Header, Action Action)>>? ChipCommands { get; set; }
    public event EventHandler? SignalsChanged;

    /// <summary>Raised when palette placement finishes, whether placed or cancelled.</summary>
    public event EventHandler? PlacementEnded;

    private void AttachWorkspace(Workspace ws)
    {
        ws.Changed += OnWorkspaceChanged;
        ws.CircuitReplaced += OnCircuitReplaced;
        nudged = null;
    }

    private void OnCircuitReplaced(object? sender, EventArgs e)
    {
        CancelGesture();
        ClearSelection();
    }

    private void OnWorkspaceChanged(object? sender, EventArgs e)
    {
        nudged = null;
        int before = selection.Count;
        selection.RemoveWhere(c => !Circuit.Components.Contains(c));
        bool wireGone = selectedWire is not null && !Circuit.Wires.Contains(selectedWire);
        if (wireGone) selectedWire = null;
        if (before != selection.Count || wireGone) SelectionChanged?.Invoke(this, EventArgs.Empty);
        hoverPin = null;
        hoverWire = null;
        hoverComponent = null;
        InvalidateVisual();
    }

    // ---- Coordinates ----------------------------------------------------------------------------

    public Point2 ScreenToWorld(Point p) => new((p.X - pan.X) / zoom, (p.Y - pan.Y) / zoom);

    public Point WorldToScreen(Point2 p) => new(p.X * zoom + pan.X, p.Y * zoom + pan.Y);

    private static double SnapValue(double v) => Math.Round(v / Snap) * Snap;

    private static Point ToPoint(Point2 p) => new(p.X, p.Y);

    public ViewDto GetView() => new() { PanX = pan.X, PanY = pan.Y, Zoom = zoom };

    public void SetView(ViewDto? view)
    {
        if (view is null || view.Zoom <= 0)
        {
            FitToContent();
            return;
        }
        zoom = Math.Clamp(view.Zoom, MinZoom, MaxZoom);
        pan = new Vector(view.PanX, view.PanY);
        ViewChanged?.Invoke(this, EventArgs.Empty);
        InvalidateVisual();
    }

    public void ZoomBy(double factor, Point? screenAnchor = null)
    {
        var anchor = screenAnchor ?? new Point(Bounds.Width / 2, Bounds.Height / 2);
        var world = ScreenToWorld(anchor);
        zoom = Math.Clamp(zoom * factor, MinZoom, MaxZoom);
        pan = new Vector(anchor.X - world.X * zoom, anchor.Y - world.Y * zoom);
        ViewChanged?.Invoke(this, EventArgs.Empty);
        InvalidateVisual();
    }

    public void ResetZoom() => ZoomBy(1 / zoom);

    /// <summary>Screen pixels scrolled per mouse-wheel notch (touchpads send fractions of a notch).</summary>
    public const double WheelScrollStep = 50;

    /// <summary>Scrolls the view: positive values reveal what is up / left, like a scroll wheel turned up.</summary>
    public void ScrollBy(double dx, double dy)
    {
        if (dx == 0 && dy == 0) return;
        pan += new Vector(dx, dy);
        ViewChanged?.Invoke(this, EventArgs.Empty);
        InvalidateVisual();
    }

    /// <summary>Arrow keys: nudge the selection, or scroll the view when nothing is selected.</summary>
    public void ArrowKey(int dx, int dy, bool large)
    {
        if (selection.Count > 0) Nudge(dx * Snap * (large ? 5 : 1), dy * Snap * (large ? 5 : 1));
        else ScrollBy(-dx * (large ? 240 : 60), -dy * (large ? 240 : 60));
    }

    public void FitToContent()
    {
        var content = ContentBounds();
        if (content is not { } r || Bounds.Width < 10 || Bounds.Height < 10)
        {
            zoom = 1;
            pan = new Vector(60, 60);
        }
        else
        {
            r = r.Inflate(40);
            zoom = Math.Clamp(Math.Min(Bounds.Width / r.Width, Bounds.Height / r.Height), MinZoom, 1.6);
            pan = new Vector(Bounds.Width / 2 - r.Center.X * zoom, Bounds.Height / 2 - r.Center.Y * zoom);
        }
        ViewChanged?.Invoke(this, EventArgs.Empty);
        InvalidateVisual();
    }

    private Rect2? ContentBounds()
    {
        if (Circuit.Components.Count == 0) return null;
        double l = double.MaxValue, t = double.MaxValue, r = double.MinValue, b = double.MinValue;
        foreach (var c in Circuit.Components)
        {
            var bb = c.Bounds;
            l = Math.Min(l, bb.X);
            double label = string.IsNullOrEmpty(c.Label) ? 0 : 26;
            bool below = ComponentRenderer.LabelGoesBelow(c);
            t = Math.Min(t, bb.Y - (below ? 0 : label));
            r = Math.Max(r, bb.Right);
            b = Math.Max(b, bb.Bottom + (below ? label : 0));
        }
        return new Rect2(l, t, r - l, b - t);
    }

    // ---- Rendering ------------------------------------------------------------------------------

    public override void Render(DrawingContext ctx)
    {
        var bounds = new Rect(Bounds.Size);
        ctx.FillRectangle(Paint.BackgroundBrush, bounds);
        if (ShowGrid) DrawGrid(ctx, bounds.Size);

        var visible = Rect2.FromPoints(ScreenToWorld(bounds.TopLeft), ScreenToWorld(bounds.BottomRight)).Inflate(40);
        var settings = FrameSettings();
        using (ctx.PushTransform(Matrix.CreateScale(zoom, zoom) * Matrix.CreateTranslation(pan.X, pan.Y)))
        {
            DrawScene(ctx, visible, settings, interactive: true);
            DrawOverlays(ctx, settings);
        }

        if (mode == Mode.RubberBand)
        {
            var a = WorldToScreen(pressWorld);
            var b = WorldToScreen(rubberEnd);
            var rect = new Rect(a, b).Normalize();
            ctx.DrawRectangle(Paint.RubberBandFill, Paint.RubberBandPen, rect);
        }

        if (mode is Mode.None or Mode.Probe && hoverPin is not null) DrawPinTooltip(ctx, hoverPin);
        DrawScrollBars(ctx);
    }

    /// <summary>True for a breadboard project: real-size parts plugged into breadboards, joined by jumper wires.</summary>
    private bool IsBreadboard => Circuit.Style == CircuitStyle.Breadboard;

    /// <summary>
    /// Wires and components. In a breadboard project the boards go underneath, then the jumper wires lying on them,
    /// then the parts plugged in on top.
    /// </summary>
    private void DrawScene(DrawingContext ctx, Rect2 visible, RenderSettings settings, bool interactive)
    {
        if (IsBreadboard)
            foreach (var c in Circuit.Components)
                if (c is Breadboard && c.Bounds.Inflate(24).Intersects(visible))
                    ComponentRenderer.Draw(ctx, c, settings);
        DrawWires(ctx, visible, interactive);
        foreach (var c in Circuit.Components)
            if (!(IsBreadboard && c is Breadboard) && c.Bounds.Inflate(24).Intersects(visible))
                ComponentRenderer.Draw(ctx, c, settings);
        foreach (var c in Circuit.Components)
            if (c is LightEmittingDiode led)
                BurnRenderer.DrawSmoke(ctx, led);
    }

    /// <summary>The render settings for this frame, with the breadboard supply voltage that scales wire colours.</summary>
    private RenderSettings FrameSettings() => Settings with { SupplyVoltage = workspace.Simulator.Electrical.SupplyVoltage };

    private void DrawGrid(DrawingContext ctx, Size size)
    {
        var key = (size, zoom, pan);
        if (gridKey != key)
        {
            gridKey = key;
            gridDots = BuildGrid(size, GridSize, dots: true);
            gridLines = BuildGrid(size, GridSize * 5, dots: false);
        }
        if (gridLines is not null) ctx.DrawGeometry(null, GridLinePen, gridLines);
        if (gridDots is not null) ctx.DrawGeometry(null, GridDotPen, gridDots);
    }

    private StreamGeometry? BuildGrid(Size size, double spacing, bool dots)
    {
        double step = spacing * zoom;
        if (step < (dots ? 9 : 24)) return null;
        var geo = new StreamGeometry();
        using var sc = geo.Open();
        double x0 = pan.X % step, y0 = pan.Y % step;
        if (dots)
        {
            for (double x = x0; x < size.Width; x += step)
                for (double y = y0; y < size.Height; y += step)
                {
                    sc.BeginFigure(new Point(x, y), false);
                    sc.LineTo(new Point(x + 0.01, y));
                    sc.EndFigure(false);
                }
        }
        else
        {
            for (double x = x0; x < size.Width; x += step)
            {
                sc.BeginFigure(new Point(Math.Round(x) + 0.5, 0), false);
                sc.LineTo(new Point(Math.Round(x) + 0.5, size.Height));
                sc.EndFigure(false);
            }
            for (double y = y0; y < size.Height; y += step)
            {
                sc.BeginFigure(new Point(0, Math.Round(y) + 0.5), false);
                sc.LineTo(new Point(size.Width, Math.Round(y) + 0.5));
                sc.EndFigure(false);
            }
        }
        return geo;
    }

    private static WireEnd End(Pin pin) => new(ToPoint(pin.WorldPosition), pin.WorldSide.Outward(), pin.Owner.Bounds);

    /// <summary>Jumper wires on a breadboard run straight from hole to hole.</summary>
    private WirePath RouteWire(Wire w) => IsBreadboard && w.IsElectrical
        ? WirePath.Jumper(ToPoint(w.From.WorldPosition), w.Bends.Select(ToPoint), ToPoint(w.To.WorldPosition))
        : WirePath.Route(End(w.From), End(w.To), WireStyle, lane: w.From.Index);

    /// <summary>The selected wire, when it is a jumper whose bends can be edited.</summary>
    private Wire? BendableWire => IsBreadboard && selectedWire is { IsElectrical: true } w && Circuit.Wires.Contains(w) ? w : null;

    /// <summary>A jumper's corners: its two ends and the bends between them.</summary>
    private static List<Point2> Corners(Wire w) => [w.From.WorldPosition, .. w.Bends, w.To.WorldPosition];

    /// <summary>The end of a jumper that is at a point, if either is: true for <see cref="Wire.From"/>.</summary>
    private bool? EndAt(Wire w, Point2 world)
    {
        double reach = Math.Min(5, HandleReach); // no further than the hole it is in
        double from = (w.From.WorldPosition - world).Length, to = (w.To.WorldPosition - world).Length;
        return Math.Min(from, to) > reach ? null : from <= to;
    }

    /// <summary>Where the end in the hand could go: anywhere the other end is not joined to by a wire already.</summary>
    private bool CanMoveEndTo(Wire w, Pin target)
    {
        var (moving, other) = movesFrom ? (w.From, w.To) : (w.To, w.From);
        return target == moving || Circuit.CanConnect(other, target) && !other.Wires.Any(x => x.From == target || x.To == target);
    }

    /// <summary>Bends snap to half a hole, so a wire can run between rows of holes as well as over them.</summary>
    private static Point2 SnapBend(Point2 p) => new(Math.Round(p.X / 5) * 5, Math.Round(p.Y / 5) * 5);

    private double HandleReach => Math.Max(3, 7 / zoom);

    private void DrawWires(DrawingContext ctx, Rect2 visible, bool interactive)
    {
        var high = new List<StreamGeometry>();
        double supply = workspace.Simulator.Electrical.SupplyVoltage;
        foreach (var w in Circuit.Wires)
        {
            if (interactive && mode == Mode.Rewire && dragged && w == selectedWire) continue; // drawn in the hand instead
            var path = interactive && carried.TryGetValue(w, out var going)
                ? WirePath.Jumper(ToPoint(going.From.WorldPosition), going.Bends.Select(ToPoint), ToPoint(going.To.WorldPosition))
                : RouteWire(w);
            if (!path.Bounds.Inflate(20).Intersects(visible)) continue;
            if (IsBreadboard && w.IsElectrical)
            {
                PhysicalRenderer.DrawJumper(ctx, path, w.Color,
                    interactive && w == selectedWire, interactive && w == hoverWire);
                continue;
            }
            var geo = path.ToGeometry();
            if (interactive && w == selectedWire)
            {
                ctx.DrawGeometry(null, Paint.WireSelectedGlowPen, geo);
                ctx.DrawGeometry(null, Paint.WireSelectedPen, geo);
                continue;
            }
            if (interactive && w == hoverWire) ctx.DrawGeometry(null, Paint.WireHoverPen, geo);
            if (w.IsElectrical) ctx.DrawGeometry(null, Paint.VoltageWirePen(w.From.Voltage, supply), geo);
            else if (w.Value) high.Add(geo);
            else ctx.DrawGeometry(null, Paint.WireLowPen, geo);
        }
        foreach (var geo in high) ctx.DrawGeometry(null, Paint.WireGlowPen, geo);
        foreach (var geo in high) ctx.DrawGeometry(null, Paint.WireHighPen, geo);
    }

    private void DrawOverlays(DrawingContext ctx, RenderSettings settings)
    {
        foreach (var c in selection)
        {
            var r = ToRect(c.Bounds.Inflate(6));
            ctx.DrawRectangle(null, Paint.SelectionGlowPen, r, 7, 7);
            ctx.DrawRectangle(null, Paint.SelectionPen, r, 7, 7);
        }

        if (mode == Mode.Rewire && dragged && BendableWire is { } held)
        {
            if (wireTarget?.Owner is Breadboard under) PhysicalRenderer.DrawStrip(ctx, under, wireTarget);
            else if (wireTarget is not null) DrawPinRing(ctx, wireTarget, 9);
            var end = ToPoint(wireTarget?.WorldPosition ?? wireEnd);
            var (from, to) = movesFrom ? (end, ToPoint(held.To.WorldPosition)) : (ToPoint(held.From.WorldPosition), end);
            PhysicalRenderer.DrawJumper(ctx, WirePath.Jumper(from, held.Bends.Select(ToPoint), to), held.Color, true, false);
        }
        else if (BendableWire is { } bendable)
            PhysicalRenderer.DrawBendHandles(ctx, Corners(bendable).Select(ToPoint).ToList(), zoom);

        if (mode == Mode.None && hoverComponent is not null && hoverPin is null && !selection.Contains(hoverComponent))
            ctx.DrawRectangle(null, Paint.HoverPen, ToRect(hoverComponent.Bounds.Inflate(5)), 7, 7);

        if (mode == Mode.Wire && wireStart is not null)
        {
            // Every hole is a target on a breadboard, so there only the one under the pointer is marked.
            foreach (var c in Circuit.Components)
                if (c is not Breadboard)
                    foreach (var p in c.Pins)
                        if (p != wireStart && !IsLeg(p) && Circuit.CanConnect(wireStart, p))
                            ctx.DrawEllipse(null, Paint.PinTargetPen, ToPoint(p.WorldPosition), 6.5, 6.5);

            var start = End(wireStart);
            WireEnd end;
            if (wireTarget is not null)
            {
                end = End(wireTarget);
                if (wireTarget.Owner is Breadboard targetBoard) PhysicalRenderer.DrawStrip(ctx, targetBoard, wireTarget);
                else DrawPinRing(ctx, wireTarget, 9);
            }
            else
            {
                end = new WireEnd(ToPoint(wireEnd), start.Direction * -1);
            }
            // Logic wires are routed from the output; terminal wires have no direction, so from where the drag began.
            if (IsBreadboard && wireStart.IsTerminal)
            {
                PhysicalRenderer.DrawJumper(ctx, WirePath.Straight(start.Position, end.Position), JumperColors.Default, false, false);
            }
            else
            {
                var path = wireStart.Kind != PinKind.Input
                    ? WirePath.Route(start, end, WireStyle, wireStart.Index)
                    : WirePath.Route(end, start, WireStyle, wireTarget?.Index ?? 0);
                ctx.DrawGeometry(null, Paint.WireDraftPen, path.ToGeometry());
            }
        }
        else if (mode is Mode.None or Mode.Probe && hoverPin is not null)
        {
            // Hovering a hole shows every hole its metal strip joins.
            if (hoverPin.Owner is Breadboard board) PhysicalRenderer.DrawStrip(ctx, board, hoverPin);
            else DrawPinRing(ctx, hoverPin, 7.5);
        }

        DrawProbes(ctx);

        if (mode == Mode.Place && ghost is not null && ghostVisible)
        {
            using (ctx.PushOpacity(0.65))
                ComponentRenderer.Draw(ctx, ghost, settings);
            ctx.DrawRectangle(null, Paint.SelectionPen, ToRect(ghost.Bounds.Inflate(6)), 7, 7);
        }
    }

    private static void DrawPinRing(DrawingContext ctx, Pin pin, double radius)
    {
        var p = ToPoint(pin.WorldPosition);
        ctx.DrawEllipse(null, Paint.SelectionGlowPen, p, radius, radius);
        ctx.DrawEllipse(null, new Pen(Paint.AccentBrush, 1.6), p, radius, radius);
    }

    private void DrawPinTooltip(DrawingContext ctx, Pin pin)
    {
        string name = pin.Name.StartsWith('~') ? "NOT " + pin.Name[1..] : pin.Name;
        string text = pin.IsTerminal
            ? $"{name}  ·  {LogicLab.Core.Electronics.Units.Format(pin.Voltage, "V")}"
            : $"{name}  ·  {(pin.Kind == PinKind.Input ? "in" : "out")}  ·  {(pin.Value ? "1" : "0")}";
        var ft = TextCache.Get(text, 11.5, Paint.TextBrush, FontWeight.Medium);
        var anchor = WorldToScreen(pin.WorldPosition);
        var rect = new Rect(anchor.X + 12, anchor.Y - 30, ft.Width + 16, ft.Height + 8);
        if (rect.Right > Bounds.Width) rect = rect.WithX(anchor.X - rect.Width - 12);
        if (rect.Top < 0) rect = rect.WithY(anchor.Y + 12);
        ctx.DrawRectangle(Paint.TooltipFill, Paint.TooltipPen, rect, 5, 5);
        ctx.DrawText(ft, new Point(rect.X + 8, rect.Y + 4));
    }

    private static Rect ToRect(Rect2 r) => new(r.X, r.Y, r.Width, r.Height);

    /// <summary>Renders the whole circuit to a bitmap (for image export).</summary>
    /// <param name="area">The part of the workspace to draw; null for all there is in it.</param>
    public RenderTargetBitmap? RenderToBitmap(double scale = 2, Rect2? area = null)
    {
        if ((area ?? ContentBounds()) is not { } content) return null;
        var r = content.Inflate(30);
        var size = new PixelSize((int)Math.Ceiling(r.Width * scale), (int)Math.Ceiling(r.Height * scale));
        var bitmap = new RenderTargetBitmap(size, new Vector(96, 96));
        using (var ctx = bitmap.CreateDrawingContext())
        {
            ctx.FillRectangle(Paint.BackgroundBrush, new Rect(0, 0, size.Width, size.Height));
            using (ctx.PushTransform(Matrix.CreateTranslation(-r.X, -r.Y) * Matrix.CreateScale(scale, scale)))
                DrawScene(ctx, r, FrameSettings(), interactive: false);
        }
        return bitmap;
    }

    // ---- Scroll bars ----------------------------------------------------------------------------

    private const double ScrollBarThickness = 8;
    private const double ScrollBarInset = 3;
    private const double ScrollBarHitWidth = 16;
    private const double MinThumbLength = 28;

    private static readonly IBrush ScrollTrackFill = new SolidColorBrush(Colors.White, 0.05);
    private static readonly IBrush ScrollThumbFill = new SolidColorBrush(Color.Parse("#9AA8BD"), 0.42);
    private static readonly IBrush ScrollThumbHoverFill = new SolidColorBrush(Color.Parse("#C2CCDA"), 0.6);
    private static readonly IBrush ScrollThumbDragFill = new SolidColorBrush(Paint.Accent, 0.6);

    private Rect2 ViewportWorld =>
        Rect2.FromPoints(ScreenToWorld(new Point(0, 0)), ScreenToWorld(new Point(Bounds.Width, Bounds.Height)));

    /// <summary>
    /// The scrollable area: the circuit plus a margin, always including what is on screen now so the
    /// thumbs never jump when you scroll past the edge of the circuit.
    /// </summary>
    private Rect2 ScrollExtent()
    {
        var view = ViewportWorld;
        if (ContentBounds() is not { } content) return view;
        content = content.Inflate(Math.Max(view.Width, view.Height) * 0.25);
        double l = Math.Min(content.X, view.X), t = Math.Min(content.Y, view.Y);
        return new Rect2(l, t, Math.Max(content.Right, view.Right) - l, Math.Max(content.Bottom, view.Bottom) - t);
    }

    /// <summary>Track and thumb rectangles in screen space, or null when that axis has nothing to scroll.</summary>
    private (Rect Track, Rect Thumb)? ScrollBarGeometry(ScrollAxis axis, Rect2 extent)
    {
        var view = ViewportWorld;
        bool vertical = axis == ScrollAxis.Vertical;
        double viewSize = vertical ? view.Height : view.Width;
        double extentSize = vertical ? extent.Height : extent.Width;
        if (viewSize >= extentSize - 0.5 || Bounds.Width < 60 || Bounds.Height < 60) return null;

        // Leave the bottom-right corner free so the two bars never overlap.
        double corner = ScrollBarThickness + 2 * ScrollBarInset;
        var track = vertical
            ? new Rect(Bounds.Width - ScrollBarThickness - ScrollBarInset, ScrollBarInset, ScrollBarThickness, Bounds.Height - ScrollBarInset - corner)
            : new Rect(ScrollBarInset, Bounds.Height - ScrollBarThickness - ScrollBarInset, Bounds.Width - ScrollBarInset - corner, ScrollBarThickness);
        double trackLength = vertical ? track.Height : track.Width;
        double thumbLength = Math.Clamp(trackLength * viewSize / extentSize, MinThumbLength, trackLength);
        double scrolled = vertical ? view.Y - extent.Y : view.X - extent.X;
        double offset = Math.Clamp(scrolled / (extentSize - viewSize), 0, 1) * (trackLength - thumbLength);
        var thumb = vertical
            ? new Rect(track.X, track.Y + offset, track.Width, thumbLength)
            : new Rect(track.X + offset, track.Y, thumbLength, track.Height);
        return (track, thumb);
    }

    /// <summary>For tests: the thumb of one scroll bar in canvas coordinates, or null if hidden.</summary>
    internal Rect? GetScrollThumb(ScrollAxis axis) => ScrollBarGeometry(axis, ScrollExtent())?.Thumb;

    private ScrollAxis HitScrollBar(Point p)
    {
        var extent = ScrollExtent();
        if (ScrollBarGeometry(ScrollAxis.Vertical, extent) is { } v
            && p.X >= Bounds.Width - ScrollBarHitWidth && p.Y >= v.Track.Top && p.Y <= v.Track.Bottom)
            return ScrollAxis.Vertical;
        if (ScrollBarGeometry(ScrollAxis.Horizontal, extent) is { } h
            && p.Y >= Bounds.Height - ScrollBarHitWidth && p.X >= h.Track.Left && p.X <= h.Track.Right)
            return ScrollAxis.Horizontal;
        return ScrollAxis.None;
    }

    private void BeginScrollBarDrag(ScrollAxis axis, Point p)
    {
        // Freeze the extent for the whole drag: it depends on the viewport, which the drag is moving.
        dragExtent = ScrollExtent();
        if (ScrollBarGeometry(axis, dragExtent) is not { } bar) return;
        resumeMode = mode == Mode.Place ? Mode.Place : Mode.None;
        mode = Mode.ScrollBar;
        dragBar = axis;
        bool vertical = axis == ScrollAxis.Vertical;
        double along = vertical ? p.Y : p.X;
        double thumbStart = vertical ? bar.Thumb.Top : bar.Thumb.Left;
        double thumbLength = vertical ? bar.Thumb.Height : bar.Thumb.Width;
        // Grabbing the thumb keeps it under the pointer; clicking the track jumps the thumb there.
        dragGrab = along >= thumbStart && along <= thumbStart + thumbLength ? along - thumbStart : thumbLength / 2;
        DragScrollBar(p);
    }

    private void DragScrollBar(Point p)
    {
        if (ScrollBarGeometry(dragBar, dragExtent) is not { } bar) return;
        bool vertical = dragBar == ScrollAxis.Vertical;
        var view = ViewportWorld;
        double trackStart = vertical ? bar.Track.Top : bar.Track.Left;
        double trackLength = vertical ? bar.Track.Height : bar.Track.Width;
        double thumbLength = vertical ? bar.Thumb.Height : bar.Thumb.Width;
        double fraction = Math.Clamp(((vertical ? p.Y : p.X) - dragGrab - trackStart) / Math.Max(1, trackLength - thumbLength), 0, 1);
        if (vertical)
        {
            double top = dragExtent.Y + fraction * (dragExtent.Height - view.Height);
            pan = new Vector(pan.X, -top * zoom);
        }
        else
        {
            double left = dragExtent.X + fraction * (dragExtent.Width - view.Width);
            pan = new Vector(-left * zoom, pan.Y);
        }
        ViewChanged?.Invoke(this, EventArgs.Empty);
        InvalidateVisual();
    }

    private static readonly ScrollAxis[] BothAxes = [ScrollAxis.Vertical, ScrollAxis.Horizontal];

    private void DrawScrollBars(DrawingContext ctx)
    {
        var extent = mode == Mode.ScrollBar ? dragExtent : ScrollExtent();
        foreach (var axis in BothAxes)
        {
            if (ScrollBarGeometry(axis, extent) is not { } bar) continue;
            bool active = dragBar == axis;
            bool hover = hoverBar == axis && mode == Mode.None;
            if (active || hover) ctx.DrawRectangle(ScrollTrackFill, null, bar.Track, 4, 4);
            ctx.DrawRectangle(active ? ScrollThumbDragFill : hover ? ScrollThumbHoverFill : ScrollThumbFill, null, bar.Thumb, 4, 4);
        }
    }

    // ---- Hit testing ----------------------------------------------------------------------------

    /// <summary>
    /// What is under the pointer. On a breadboard a part sitting on the board comes first (its legs fill the holes
    /// beneath it), then a jumper wire where it can be seen, then a hole, and the board itself last. A jumper lies over a
    /// whole row of holes, so if those came first there would be nowhere to take hold of it; the hole it ends in is a hole.
    /// </summary>
    private (Pin? Pin, Component? Component, Wire? Wire) Hit(Point2 world)
    {
        if (IsBreadboard && HitComponent(world, boards: false) is { } part) return (null, part, null);
        var pin = HitPin(world);
        if (pin is { Owner: Breadboard, IsConnected: false } && HitWire(world, JumperReach) is { } over) return (null, null, over);
        if (pin is not null) return (pin, pin.Owner, null);
        if (IsBreadboard && HitWire(world) is { } jumper) return (null, null, jumper);
        if (HitComponent(world) is { } component) return (null, component, null);
        return (null, null, HitWire(world));
    }

    /// <summary>A breadboard part's legs are in holes: wires go to the hole (or another in its strip), not the leg.</summary>
    private static bool IsLeg(Pin p) => p.Owner is ElectricalPart { IsPhysical: true, PlugsIn: true };

    private Pin? HitPin(Point2 world, Func<Pin, bool>? filter = null)
    {
        double radius = Math.Min(12, Math.Max(6, 8 / zoom));
        // Holes are only 10 apart: a smaller reach so the pointer always picks the hole it is over.
        if (IsBreadboard) radius = Math.Min(radius, 5);
        Pin? best = null;
        double bestDistance = radius;
        for (int i = Circuit.Components.Count - 1; i >= 0; i--)
        {
            var c = Circuit.Components[i];
            if (!c.Bounds.Inflate(radius).Contains(world)) continue;
            foreach (var p in c.Pins)
            {
                if (filter is not null && !filter(p)) continue;
                if (IsLeg(p)) continue;
                double d = (p.WorldPosition - world).Length;
                if (d < bestDistance)
                {
                    bestDistance = d;
                    best = p;
                }
            }
        }
        return best;
    }

    private Component? HitComponent(Point2 world, bool boards = true)
    {
        for (int i = Circuit.Components.Count - 1; i >= 0; i--)
        {
            var c = Circuit.Components[i];
            if (c is Breadboard || !c.Bounds.Inflate(2).Contains(world)) continue;
            if (c.HitTest(c.WorldToLocal(world))) return c;
        }
        if (boards)
            for (int i = Circuit.Components.Count - 1; i >= 0; i--)
                if (Circuit.Components[i] is Breadboard board && board.Bounds.Contains(world))
                    return board;
        return null;
    }

    /// <summary>From the middle of a jumper to just past the edge of its insulation, which leaves room beside it to point at the holes.</summary>
    private const double JumperReach = 3;

    private Wire? HitWire(Point2 world, double? reach = null)
    {
        double threshold = reach ?? Math.Max(4, 6 / zoom);
        var p = ToPoint(world);
        Wire? best = null;
        foreach (var w in Circuit.Wires)
        {
            var path = RouteWire(w);
            if (!path.Bounds.Inflate(threshold).Contains(world)) continue;
            double d = path.DistanceTo(p);
            if (d < threshold)
            {
                threshold = d;
                best = w;
            }
        }
        return best;
    }

    // ---- Pointer input --------------------------------------------------------------------------

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        Focus();
        var point = e.GetCurrentPoint(this);
        var props = point.Properties;
        var world = ScreenToWorld(point.Position);
        pressScreen = lastScreen = point.Position;
        pressWorld = world;
        dragged = false;
        e.Handled = true;

        if (props.IsLeftButtonPressed && HitScrollBar(point.Position) is var bar and not ScrollAxis.None)
        {
            BeginScrollBarDrag(bar, point.Position);
            e.Pointer.Capture(this);
            return;
        }

        if (mode == Mode.Place)
        {
            if (props.IsLeftButtonPressed) PlaceGhost(e.KeyModifiers.HasFlag(KeyModifiers.Shift) || placementSticky);
            else CancelPlacement();
            return;
        }

        if (mode == Mode.Probe && !props.IsMiddleButtonPressed)
        {
            // A click on nothing leaves it waiting, so a near miss costs only another try.
            var target = props.IsLeftButtonPressed ? ProbeTarget(world) : null;
            if (target is not null || !props.IsLeftButtonPressed) EndProbing();
            if (target is not null) AddProbe(target);
            return;
        }

        if (props.IsMiddleButtonPressed || props.IsRightButtonPressed || (props.IsLeftButtonPressed && spaceDown))
        {
            mode = Mode.Pan;
            panWithRightButton = props.IsRightButtonPressed;
            e.Pointer.Capture(this);
            return;
        }
        if (!props.IsLeftButtonPressed) return;

        bool additive = (e.KeyModifiers & (KeyModifiers.Control | KeyModifiers.Shift | KeyModifiers.Meta)) != 0;
        e.Pointer.Capture(this);

        if (!additive && BendableWire is { } jumper && BeginBend(jumper, world, e.ClickCount)) return;

        var hit = Hit(world);
        if (hit.Pin is { } pin)
        {
            BeginWire(pin, world, pickUp: !additive);
            return;
        }

        if (hit.Component is { } component)
        {
            // The first click must have selected this part: two quick clicks at one point of the screen can land on
            // different parts when the view moves in between.
            if (e.ClickCount == 2 && !component.IsInteractive && selection.Contains(component))
            {
                ComponentActivated?.Invoke(this, component);
                mode = Mode.None;
                return;
            }
            PressComponent(component, world, additive);
            return;
        }

        if (hit.Wire is { } wire)
        {
            selection.Clear();
            selectedWire = wire;
            SelectionChanged?.Invoke(this, EventArgs.Empty);
            mode = Mode.None;
            InvalidateVisual();
            // Dragging on bends it at once, without a click to select it first.
            if (!additive && BendableWire is { } pressed) BeginBend(pressed, world, 1);
            return;
        }

        if (!additive) ClearSelection();
        mode = Mode.RubberBand;
        rubberEnd = world;
        InvalidateVisual();
    }

    private void BeginWire(Pin pin, Point2 world, bool pickUp)
    {
        wirePickedUp = false;
        if (pickUp && pin.Kind == PinKind.Input && pin.IsConnected)
        {
            // Grab the end of an existing wire so it can be re-routed or dropped.
            var existing = pin.Wires[0];
            workspace.BeginEdit();
            Circuit.Disconnect(existing);
            wireStart = existing.From;
            wirePickedUp = true;
        }
        else
        {
            wireStart = pin;
        }
        wireEnd = world;
        wireTarget = null;
        mode = Mode.Wire;
        InvalidateVisual();
    }

    /// <summary>
    /// A press on the selected jumper: on a bend, picks it up (a double-click removes it); on an end, picks that up to
    /// plug it in elsewhere; anywhere else on the wire, adds a bend there and picks that up. Returns false when the press
    /// missed the wire.
    /// </summary>
    private bool BeginBend(Wire wire, Point2 world, int clickCount)
    {
        var corners = Corners(wire);
        double reach = HandleReach;
        bendWire = wire;
        bendsBefore = wire.Bends;
        for (int i = 1; i < corners.Count - 1; i++)
        {
            if ((corners[i] - world).Length > reach) continue;
            if (clickCount == 2)
            {
                workspace.Edit(() => wire.Bends = [.. wire.Bends.Where((_, j) => j != i - 1)]);
                mode = Mode.None;
                InvalidateVisual();
                return true;
            }
            workspace.BeginEdit();
            bendIndex = i - 1;
            bendInserted = false;
            mode = Mode.Bend;
            return true;
        }

        if (EndAt(wire, world) is { } isFrom)
        {
            movesFrom = isFrom;
            wireEnd = world;
            wireTarget = null;
            mode = Mode.Rewire;
            return true;
        }

        // Anywhere along the wire: a new bend on the stretch that was pressed.
        int segment = -1;
        double best = Math.Max(2.5, 5 / zoom);
        for (int i = 0; i + 1 < corners.Count; i++)
        {
            double d = WirePath.Straight(ToPoint(corners[i]), ToPoint(corners[i + 1])).DistanceTo(ToPoint(world));
            if (d < best)
            {
                best = d;
                segment = i;
            }
        }
        if (segment < 0) return false;
        workspace.BeginEdit();
        var bends = wire.Bends.ToList();
        bends.Insert(segment, world);
        wire.Bends = bends;
        bendIndex = segment;
        bendInserted = true;
        mode = Mode.Bend;
        return true;
    }

    private void PressComponent(Component component, Point2 world, bool additive)
    {
        selectedWire = null;
        deferSelectOnly = false;
        if (additive)
        {
            if (!selection.Remove(component)) selection.Add(component);
        }
        else if (!selection.Contains(component))
        {
            selection.Clear();
            selection.Add(component);
        }
        else
        {
            deferSelectOnly = selection.Count > 1;
        }
        SelectionChanged?.Invoke(this, EventArgs.Empty);

        pressedComponent = component;
        pressedInteractive = null;
        if (component.IsInteractive)
        {
            pressedInteractive = component;
            if (component.Interact(InteractionKind.Press, component.WorldToLocal(world))) SignalChanged(component);
        }

        moveOrigins = selection.ToDictionary(c => c, c => new Point2(c.X, c.Y));
        // Picking up a breadboard picks up what is plugged into it.
        foreach (var board in selection.OfType<Breadboard>().ToList())
            foreach (var c in Circuit.Components)
                if (c is ElectricalPart { IsPhysical: true, PlugsIn: true } part && !moveOrigins.ContainsKey(c)
                    && part.Legs.Any(l => board.HoleAt(part.LocalToWorld(l.Local.X, l.Local.Y)) is not null))
                    moveOrigins[c] = new Point2(c.X, c.Y);
        bendOrigins = Circuit.Wires
            .Where(w => w.Bends.Count > 0 && moveOrigins.ContainsKey(w.From.Owner) && moveOrigins.ContainsKey(w.To.Owner))
            .ToDictionary(w => w, w => (w.From.Owner, moveOrigins[w.From.Owner], w.Bends.ToArray()));
        carrier = IsBreadboard ? new JumperCarrier(Circuit, moveOrigins.Keys) : null;
        mode = Mode.Move;
        InvalidateVisual();
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (mode == Mode.Move && e.KeyModifiers.HasFlag(KeyModifiers.Alt)) carrier = null; // the parts alone
        TrackPointer(e.GetPosition(this));
    }

    /// <summary>
    /// Updates whatever follows the pointer (hover, drag, wire, ghost). Also called after the view scrolls or
    /// zooms under a stationary pointer, since the world point beneath it has changed.
    /// </summary>
    private void TrackPointer(Point screen)
    {
        var world = ScreenToWorld(screen);
        mouseWorld = world;
        mouseInside = true;

        if (!dragged && (screen - pressScreen) is var d && Math.Abs(d.X) + Math.Abs(d.Y) > 4)
            dragged = mode != Mode.None;

        switch (mode)
        {
            case Mode.Pan:
                pan += screen - lastScreen;
                gridKey = null;
                ViewChanged?.Invoke(this, EventArgs.Empty);
                InvalidateVisual();
                break;

            case Mode.Move when dragged:
                if (pressedInteractive is not null)
                {
                    if (pressedInteractive.Interact(InteractionKind.Release, default)) SignalChanged(pressedInteractive);
                    pressedInteractive = null;
                }
                workspace.BeginEdit();
                double dx = world.X - pressWorld.X, dy = world.Y - pressWorld.Y;
                foreach (var (c, origin) in moveOrigins)
                {
                    c.X = SnapValue(origin.X + dx);
                    c.Y = SnapValue(origin.Y + dy);
                }
                foreach (var (w, (anchor, origin, bends)) in bendOrigins)
                {
                    var shift = new Point2(anchor.X - origin.X, anchor.Y - origin.Y);
                    w.Bends = [.. bends.Select(b => new Point2(b.X + shift.X, b.Y + shift.Y))];
                }
                carried = carrier?.Plan().ToDictionary(j => j.Wire) ?? [];
                InvalidateVisual();
                break;

            case Mode.Bend when dragged && BendableWire is { } bent:
                var moved = bent.Bends.ToList();
                if (bendIndex < moved.Count)
                {
                    moved[bendIndex] = SnapBend(world);
                    bent.Bends = moved;
                }
                InvalidateVisual();
                break;

            case Mode.Wire:
                wireEnd = world;
                wireTarget = HitPin(world, p => p != wireStart && wireStart is not null && Circuit.CanConnect(wireStart, p));
                InvalidateVisual();
                break;

            case Mode.Rewire when dragged && BendableWire is { } moving:
                wireEnd = world;
                wireTarget = HitPin(world, p => CanMoveEndTo(moving, p));
                InvalidateVisual();
                break;

            case Mode.RubberBand:
                rubberEnd = world;
                InvalidateVisual();
                break;

            case Mode.Place:
                MoveGhost(world);
                break;

            case Mode.ScrollBar:
                DragScrollBar(screen);
                break;

            case Mode.Probe:
                UpdateHover(world);
                Cursor = CrossCursor;
                break;

            case Mode.None:
                var bar = HitScrollBar(screen);
                if (bar != hoverBar)
                {
                    hoverBar = bar;
                    InvalidateVisual();
                }
                if (bar != ScrollAxis.None)
                {
                    hoverPin = null;
                    hoverComponent = null;
                    hoverWire = null;
                    Cursor = ArrowCursor;
                    break;
                }
                UpdateHover(world);
                break;
        }
        lastScreen = screen;
    }

    private void UpdateHover(Point2 world)
    {
        var (pin, component, wire) = Hit(world);
        if (pin != hoverPin || component != hoverComponent || wire != hoverWire)
        {
            hoverPin = pin;
            hoverComponent = component;
            hoverWire = wire;
            InvalidateVisual();
        }
        Cursor = spaceDown || BendableWire is { } selected && EndAt(selected, world) is not null ? MoveCursor
            : pin is not null ? CrossCursor
            : component is { IsInteractive: true } ? HandCursor
            : component is not null ? MoveCursor
            : wire is not null ? HandCursor
            : ArrowCursor;
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (mode == Mode.Probe) return;
        var world = ScreenToWorld(e.GetPosition(this));
        var finished = mode;
        mode = Mode.None;
        e.Pointer.Capture(null);

        switch (finished)
        {
            case Mode.Pan when panWithRightButton && !dragged:
                ShowContextMenu(world);
                break;

            case Mode.ScrollBar:
                dragBar = ScrollAxis.None;
                mode = resumeMode; // e.g. keep placing a part after scrolling
                break;

            case Mode.Bend:
                if (!dragged && bendInserted && BendableWire is { } clicked)
                    clicked.Bends = [.. clicked.Bends.Where((_, j) => j != bendIndex)]; // a click alone adds nothing
                workspace.CommitEdit(); // records nothing when the wire is unchanged
                break;

            case Mode.Move:
                if (dragged)
                {
                    bool moved = moveOrigins.Any(kv => kv.Key.X != kv.Value.X || kv.Key.Y != kv.Value.Y);
                    if (moved)
                    {
                        carrier?.Apply();
                        workspace.CommitEdit();
                    }
                    else workspace.CancelEdit();
                }
                else
                {
                    if (pressedInteractive is not null)
                    {
                        var local = pressedInteractive.WorldToLocal(world);
                        bool changed = pressedInteractive.Interact(InteractionKind.Release, local);
                        changed |= pressedInteractive.Interact(InteractionKind.Click, local);
                        if (changed) SignalChanged(pressedInteractive);
                    }
                    if (deferSelectOnly && pressedComponent is not null)
                    {
                        selection.Clear();
                        selection.Add(pressedComponent);
                        SelectionChanged?.Invoke(this, EventArgs.Empty);
                    }
                }
                pressedInteractive = null;
                pressedComponent = null;
                carrier = null;
                carried = [];
                break;

            case Mode.Wire:
                if (wireStart is not null && wireTarget is not null)
                {
                    workspace.BeginEdit();
                    var wire = Circuit.Connect(wireStart, wireTarget);
                    if (IsBreadboard && wire.IsElectrical) wire.Color ??= JumperColors.For(wireStart, wireTarget);
                    workspace.CommitEdit();
                }
                else if (wirePickedUp)
                {
                    workspace.CommitEdit(); // dropped in empty space: the wire is deleted
                }
                else if (!dragged && IsBreadboard && wireStart is { IsTerminal: true, IsConnected: true })
                {
                    SelectWire(wireStart.Wires[^1]); // a click where a jumper ends
                }
                wireStart = wireTarget = null;
                break;

            case Mode.Rewire when BendableWire is { } wire:
                if (!dragged)
                {
                    // Several wires can end in one place: each click takes the next.
                    var here = (movesFrom ? wire.From : wire.To).Wires;
                    SelectWire(here[(here.ToList().IndexOf(wire) + 1) % here.Count]);
                }
                else if (wireTarget is not null) MoveWireEnd(wire, movesFrom, wireTarget);
                wireTarget = null; // dropped beside the holes, it stays where it was
                break;

            case Mode.RubberBand:
                var rect = Rect2.FromPoints(pressWorld, rubberEnd);
                if (rect.Width > 2 || rect.Height > 2)
                {
                    foreach (var c in Circuit.Components)
                        if (c.Bounds.Intersects(rect)) selection.Add(c);
                    SelectionChanged?.Invoke(this, EventArgs.Empty);
                }
                break;
        }
        UpdateHover(world);
        InvalidateVisual();
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        if (mode == Mode.ScrollBar)
        {
            dragBar = ScrollAxis.None;
            mode = resumeMode;
            InvalidateVisual();
            return;
        }
        if (mode is Mode.Move or Mode.Wire or Mode.RubberBand or Mode.Pan or Mode.Bend or Mode.Rewire)
        {
            if (mode == Mode.Move && dragged)
            {
                carrier?.Apply();
                carrier = null;
                carried = [];
                workspace.CommitEdit();
            }
            if (mode == Mode.Bend)
            {
                if (!dragged && bendInserted && BendableWire is { } clicked)
                    clicked.Bends = [.. clicked.Bends.Where((_, j) => j != bendIndex)];
                workspace.CommitEdit();
            }
            if (mode == Mode.Wire && wirePickedUp) workspace.CommitEdit();
            if (pressedInteractive?.Interact(InteractionKind.Release, default) == true) SignalChanged(pressedInteractive);
            pressedInteractive = null;
            mode = Mode.None;
            InvalidateVisual();
        }
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        mouseInside = false;
        if (hoverBar != ScrollAxis.None && mode != Mode.ScrollBar)
        {
            hoverBar = ScrollAxis.None;
            InvalidateVisual();
        }
        if (mode == Mode.Place)
        {
            ghostVisible = false;
            InvalidateVisual();
        }
        if (mode == Mode.None && (hoverPin ?? (object?)hoverComponent ?? hoverWire) is not null)
        {
            hoverPin = null;
            hoverComponent = null;
            hoverWire = null;
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Scroll wheel / two-finger swipe pans; Shift turns a vertical wheel into horizontal scrolling;
    /// Ctrl (Cmd on macOS) zooms. Windows reports touchpad pinch as Ctrl+wheel, so pinch zooms too.
    /// </summary>
    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);
        var screen = e.GetPosition(this);
        var delta = e.Delta;
        if ((e.KeyModifiers & (KeyModifiers.Control | KeyModifiers.Meta)) != 0)
        {
            ZoomBy(Math.Pow(1.15, delta.Y), screen);
        }
        else
        {
            if (e.KeyModifiers.HasFlag(KeyModifiers.Shift) && delta.X == 0) delta = new Vector(delta.Y, 0);
            ScrollBy(delta.X * WheelScrollStep, delta.Y * WheelScrollStep);
        }
        TrackPointer(screen);
        e.Handled = true;
    }

    /// <summary>Native touchpad pinch (macOS): Delta.X is the relative change in magnification.</summary>
    private void OnTouchPadMagnify(object? sender, PointerDeltaEventArgs e)
    {
        var screen = e.GetPosition(this);
        ZoomBy(Math.Max(0.1, 1 + e.Delta.X), screen);
        TrackPointer(screen);
        e.Handled = true;
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Key == Key.Space && !spaceDown)
        {
            spaceDown = true;
            Cursor = MoveCursor;
            e.Handled = true;
        }
    }

    protected override void OnKeyUp(KeyEventArgs e)
    {
        base.OnKeyUp(e);
        if (e.Key == Key.Space)
        {
            spaceDown = false;
            Cursor = ArrowCursor;
            e.Handled = true;
        }
    }

    private void SignalChanged(Component component)
    {
        Circuit.MarkDirty(component);
        workspace.Simulator.Propagate();
        SignalsChanged?.Invoke(this, EventArgs.Empty);
        InvalidateVisual();
    }

    /// <summary>Abandons any gesture in progress (Escape key).</summary>
    public void CancelGesture()
    {
        if (mode == Mode.Wire && wirePickedUp) workspace.CommitEdit();
        if (mode == Mode.Move && dragged)
        {
            foreach (var (c, origin) in moveOrigins)
            {
                c.X = origin.X;
                c.Y = origin.Y;
            }
            foreach (var (w, (_, _, bends)) in bendOrigins) w.Bends = bends;
            carrier = null;
            carried = [];
            workspace.CancelEdit();
        }
        if (mode == Mode.Bend)
        {
            // Escape mid-drag: put the wire back as it was before the press.
            if (bendWire is not null) bendWire.Bends = bendsBefore;
            workspace.CancelEdit();
        }
        if (mode == Mode.Place) ghost = null;
        if (mode == Mode.Probe) EndProbing();
        mode = Mode.None;
        wireStart = wireTarget = null;
        InvalidateVisual();
    }

    // ---- Placement (palette) --------------------------------------------------------------------

    public bool IsPlacing => mode == Mode.Place;

    /// <summary>Arms the canvas to place a new component; it follows the pointer until clicked.</summary>
    public void BeginPlacement(ComponentInfo info, bool sticky = false)
    {
        CancelGesture();
        ghost = info.Create();
        if (ghost is CustomChip chip && Circuit.ProblemWithChips(chip.Chips.WithInner([chip.Definition.Id]).Select(c => c.Id)) is { } problem)
        {
            ghost = null;
            Notice?.Invoke(this, problem);
            return;
        }
        Circuit.Shape(ghost, Circuit.Style);
        placementSticky = sticky;
        ghostVisible = false;
        mode = Mode.Place;
        if (mouseInside) MoveGhost(mouseWorld);
        Focus();
    }

    /// <summary>Drag from the palette: position the ghost from a point in canvas coordinates.</summary>
    public void DragPlacement(Point screen)
    {
        if (mode != Mode.Place) return;
        bool inside = new Rect(Bounds.Size).Contains(screen);
        if (!inside)
        {
            if (ghostVisible)
            {
                ghostVisible = false;
                InvalidateVisual();
            }
            return;
        }
        MoveGhost(ScreenToWorld(screen));
    }

    /// <summary>Drop from the palette. Returns true when the component was placed.</summary>
    public bool DropPlacement(Point screen)
    {
        if (mode != Mode.Place) return false;
        if (!new Rect(Bounds.Size).Contains(screen))
        {
            CancelPlacement();
            return false;
        }
        MoveGhost(ScreenToWorld(screen));
        PlaceGhost(keepPlacing: false);
        return true;
    }

    public void CancelPlacement()
    {
        if (mode != Mode.Place) return;
        ghost = null;
        mode = Mode.None;
        PlacementEnded?.Invoke(this, EventArgs.Empty);
        InvalidateVisual();
    }

    private void MoveGhost(Point2 world)
    {
        if (ghost is null) return;
        ghost.X = SnapValue(world.X - ghost.BoundsWidth / 2);
        ghost.Y = SnapValue(world.Y - ghost.BoundsHeight / 2);
        ghostVisible = true;
        InvalidateVisual();
    }

    private void PlaceGhost(bool keepPlacing)
    {
        if (ghost is null) return;
        var placed = ghost;
        string? problem = null;
        workspace.Edit(() =>
        {
            if (placed is CustomChip chip) problem = Circuit.UseChips(chip.Chips.WithInner([chip.Definition.Id]));
            if (problem is null) Circuit.Add(placed);
        });
        if (problem is not null)
        {
            CancelPlacement();
            Notice?.Invoke(this, problem);
            return;
        }
        selection.Clear();
        selectedWire = null;
        selection.Add(placed);
        SelectionChanged?.Invoke(this, EventArgs.Empty);

        if (keepPlacing)
        {
            ghost = ComponentRegistry.Describe(placed)!.Create();
            Circuit.Shape(ghost, Circuit.Style);
            ghost.X = placed.X;
            ghost.Y = placed.Y;
        }
        else
        {
            ghost = null;
            mode = Mode.None;
            PlacementEnded?.Invoke(this, EventArgs.Empty);
        }
        InvalidateVisual();
    }

    // ---- Editing commands -----------------------------------------------------------------------

    public void ClearSelection()
    {
        if (selection.Count == 0 && selectedWire is null) return;
        selection.Clear();
        selectedWire = null;
        SelectionChanged?.Invoke(this, EventArgs.Empty);
        InvalidateVisual();
    }

    public void Select(IEnumerable<Component> components)
    {
        selection.Clear();
        selectedWire = null;
        selection.UnionWith(components);
        SelectionChanged?.Invoke(this, EventArgs.Empty);
        InvalidateVisual();
    }

    public void SelectAll() => Select(Circuit.Components);

    /// <summary>Selects a part and brings it into view.</summary>
    public void Reveal(Component part)
    {
        Select([part]);
        BringIntoView(part.Bounds.Center);
    }

    /// <summary>Selects a wire and brings it into view.</summary>
    public void Reveal(Wire wire)
    {
        selection.Clear();
        selectedWire = wire;
        SelectionChanged?.Invoke(this, EventArgs.Empty);
        InvalidateVisual();
        BringIntoView((wire.From.WorldPosition + wire.To.WorldPosition) * 0.5);
    }

    private void BringIntoView(Point2 world)
    {
        var at = WorldToScreen(world);
        if (new Rect(Bounds.Size).Deflate(60).Contains(at)) return;
        ScrollBy(Bounds.Width / 2 - at.X, Bounds.Height / 2 - at.Y);
    }

    public void DeleteSelection()
    {
        if (!HasSelection) return;
        var doomed = selection.ToList();
        var wire = selectedWire;
        workspace.Edit(() =>
        {
            foreach (var c in doomed) Circuit.Remove(c);
            if (wire is not null) Circuit.Disconnect(wire);
        });
        selection.Clear();
        selectedWire = null;
        SelectionChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Rotates each selected component a quarter turn about its own centre.</summary>
    public void RotateSelection(int quarterTurns)
    {
        if (selection.Count == 0) return;
        workspace.Edit(() =>
        {
            foreach (var c in selection)
            {
                var center = c.Bounds.Center;
                c.Rotation += quarterTurns;
                c.X = SnapValue(center.X - c.BoundsWidth / 2);
                c.Y = SnapValue(center.Y - c.BoundsHeight / 2);
            }
        });
    }

    /// <summary>Puts new LEDs in place of the burnt ones in the selection.</summary>
    public void ReplaceBurntLeds() => workspace.Edit(() =>
    {
        foreach (var led in selection.OfType<LightEmittingDiode>().Where(l => l.IsBurnt))
        {
            led.Replace();
            Circuit.MarkDirty(led);
        }
    });

    /// <summary>Puts a new fuse in the selected multimeters whose fuse has blown.</summary>
    public void ReplaceFuses() => workspace.Edit(() =>
    {
        foreach (var meter in selection.OfType<Multimeter>().Where(m => m.IsFuseBlown))
        {
            meter.ReplaceFuse();
            Circuit.MarkDirty(meter);
        }
    });

    public void Nudge(double dx, double dy)
    {
        if (selection.Count == 0) return;
        var jumpers = !IsBreadboard ? null : nudged ?? new JumperCarrier(Circuit, selection);
        workspace.Edit(() =>
        {
            foreach (var c in selection)
            {
                c.X += dx;
                c.Y += dy;
            }
            foreach (var w in Circuit.Wires)
                if (w.Bends.Count > 0 && selection.Contains(w.From.Owner) && selection.Contains(w.To.Owner))
                    w.Bends = [.. w.Bends.Select(b => new Point2(b.X + dx, b.Y + dy))];
            jumpers?.Apply();
        });
        nudged = jumpers;
    }

    public void BringSelectionToFront()
    {
        if (selection.Count == 0) return;
        workspace.Edit(() =>
        {
            foreach (var c in Circuit.Components.Where(selection.Contains).ToList())
                Circuit.BringToFront(c);
        });
    }

    public void Copy()
    {
        if (selection.Count == 0) return;
        clipboard = CircuitSerializer.ToJson(CircuitSerializer.ToDocument(Circuit, selection));
    }

    public void Cut()
    {
        Copy();
        DeleteSelection();
    }

    /// <summary>Pastes at the pointer when it is over the canvas, otherwise offset from the originals.</summary>
    public void Paste(bool atPointer = true)
    {
        if (clipboard is null) return;
        var doc = CircuitSerializer.FromJson(clipboard);
        if (doc.Components.Count == 0) return;
        double left = doc.Components.Min(c => c.X), top = doc.Components.Min(c => c.Y);
        var offset = atPointer && mouseInside
            ? new Point2(SnapValue(mouseWorld.X - left), SnapValue(mouseWorld.Y - top))
            : new Point2(2 * GridSize, 2 * GridSize);

        LoadResult? result = null;
        workspace.Edit(() => result = CircuitSerializer.Load(doc, Circuit, freshIds: true, offset: offset));
        if (result is null) return;
        Select(result.Added);
        if (result.Warnings.Count > 0) Notice?.Invoke(this, string.Join(" ", result.Warnings.Distinct()));
    }

    public void Duplicate()
    {
        if (selection.Count == 0) return;
        var saved = clipboard;
        Copy();
        Paste(atPointer: false);
        clipboard = saved;
    }

    // ---- Context menu ---------------------------------------------------------------------------

    private void ShowContextMenu(Point2 world)
    {
        var items = new List<object>();
        var hit = Hit(world);
        if ((hit.Component ?? (hit.Wire is null ? hit.Pin?.Owner : null)) is { } component)
        {
            if (!selection.Contains(component)) Select([component]);
            if (selection.Any(c => c is LightEmittingDiode { IsBurnt: true }))
            {
                items.Add(Item("Replace Burnt LED", null, ReplaceBurntLeds));
                items.Add(new Separator());
            }
            if (selection.Any(c => c is Multimeter { IsFuseBlown: true }))
            {
                items.Add(Item("Replace Fuse", null, ReplaceFuses));
                items.Add(new Separator());
            }
            if (selection.Count == 1 && component is CustomChip chip && ChipCommands is not null)
            {
                foreach (var (header, action) in ChipCommands(chip)) items.Add(Item(header, null, action));
                items.Add(new Separator());
            }
            items.Add(Item("Rotate Clockwise", "R", () => RotateSelection(1)));
            items.Add(Item("Rotate Counter-clockwise", "Shift+R", () => RotateSelection(-1)));
            items.Add(Item("Duplicate", "Ctrl+D", Duplicate));
            items.Add(Item("Copy", "Ctrl+C", Copy));
            items.Add(Item("Cut", "Ctrl+X", Cut));
            items.Add(Item("Bring to Front", null, BringSelectionToFront));
            items.Add(new Separator());
            items.Add(Item("Delete", "Del", DeleteSelection));
        }
        else if (hit.Wire is { } wire)
        {
            selection.Clear();
            selectedWire = wire;
            SelectionChanged?.Invoke(this, EventArgs.Empty);
            if (IsBreadboard && wire.IsElectrical)
            {
                var colours = new MenuItem { Header = "Wire Colour" };
                colours.ItemsSource = JumperColors.Names.Select(name =>
                {
                    var item = Item(name, null, () => SetWireColor(wire, name));
                    item.Icon = new Avalonia.Controls.Shapes.Ellipse
                    {
                        Width = 10,
                        Height = 10,
                        Fill = new SolidColorBrush(Paint.JumperColor(name)),
                    };
                    if ((wire.Color ?? JumperColors.Default) == name) item.FontWeight = FontWeight.Bold;
                    return item;
                }).ToList();
                items.Add(colours);
                var straighten = Item("Straighten Wire", null, () => StraightenWire(wire));
                straighten.IsEnabled = wire.Bends.Count > 0;
                items.Add(straighten);
                items.Add(new Separator());
            }
            items.Add(Item("Delete Wire", "Del", DeleteSelection));
        }
        else
        {
            var paste = Item("Paste", "Ctrl+V", () => Paste());
            paste.IsEnabled = CanPaste;
            items.Add(paste);
            items.Add(Item("Select All", "Ctrl+A", SelectAll));
            items.Add(new Separator());
            items.Add(Item("Fit to Circuit", "F", FitToContent));
            items.Add(Item("Reset Zoom", "Ctrl+D0", ResetZoom));
        }
        if (ProbeCommand(world) is { } probe)
        {
            items.Insert(0, probe);
            items.Insert(1, new Separator());
        }
        InvalidateVisual();
        var menu = new ContextMenu { ItemsSource = items };
        menu.Open(this);
    }

    private void SelectWire(Wire wire)
    {
        selection.Clear();
        selectedWire = wire;
        SelectionChanged?.Invoke(this, EventArgs.Empty);
        InvalidateVisual();
    }

    /// <summary>Plugs one end of a jumper in somewhere else. It keeps its colour, its bends and its direction.</summary>
    private void MoveWireEnd(Wire wire, bool from, Pin target)
    {
        if (target == (from ? wire.From : wire.To)) return;
        workspace.BeginEdit();
        Circuit.Disconnect(wire);
        var moved = from ? Circuit.Connect(target, wire.To) : Circuit.Connect(wire.From, target);
        moved.Color = wire.Color;
        moved.Bends = wire.Bends;
        workspace.CommitEdit();
        SelectWire(moved);
    }

    /// <summary>Removes every bend from a jumper wire.</summary>
    public void StraightenWire(Wire wire)
    {
        if (wire.Bends.Count == 0) return;
        workspace.Edit(() => wire.Bends = []);
        InvalidateVisual();
    }

    /// <summary>Colours a jumper wire. The undo snapshot finds the wire again by its ends.</summary>
    public void SetWireColor(Wire wire, string color)
    {
        if (wire.Color == color) return;
        workspace.Edit(() => wire.Color = color);
        InvalidateVisual();
    }

    private static MenuItem Item(string header, string? gesture, Action action)
    {
        var item = new MenuItem { Header = header };
        if (gesture is not null) item.InputGesture = KeyGesture.Parse(gesture.Replace("Del", "Delete"));
        item.Click += (_, _) => action();
        return item;
    }
}

using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Client.Stylesheets;
using Content.Client.UserInterface.Controls;
using Content.Moshpit.Client.Structures;
using Content.Moshpit.Shared.LongMarch;
using Content.Moshpit.Shared.Structures;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Localization;
using Robust.Shared.Maths;
using Robust.Shared.Timing;

namespace Content.Moshpit.Client.LongMarch;

public sealed class MentalMapWindow : FancyWindow
{
    public event Action<MarchMapCommand>? Command;
    public event Action<int?, Vector2>? Navigate;

    private enum Pane { Map, Targets, Key }

    private readonly MentalMapControl _map = new();
    private readonly BoxContainer _layout = Column(6);
    private readonly BoxContainer _chart = Column(6);
    private readonly BoxContainer _side = Column(6);
    private readonly WrapContainer _legend = new() { SeparationOverride = 10, CrossSeparationOverride = 4 };
    private readonly BoxContainer _body;
    private readonly BoxContainer _toolbar;
    private readonly BoxContainer _footer;
    private readonly BoxContainer _miniBar;
    private readonly ScrollContainer _key = new() { HScrollEnabled = false, VerticalExpand = true };
    private readonly Button _miniFollow = SmallButton("mental-map-mini-follow");
    private readonly Button _targets = SmallButton("mental-map-targets");
    private readonly Button _showKey = SmallButton("mental-map-key");
    private Pane _pane;
    private bool _compact;
    private Vector2 _fullSize;
    private Vector2? _fullPosition;
    private Vector2 _miniSize = new(300, 240);
    private Vector2? _miniPosition;

    private readonly Button _follow = new() { Text = Loc.GetString("mental-map-follow"), ToggleMode = true, Pressed = true };
    private readonly Label _bearing = new() { ClipText = true, HorizontalExpand = true, FontColorOverride = Color.Aquamarine };
    private string _targetName = string.Empty;
    private int _distance = -1;
    private readonly Button _extraction = new() { Text = Loc.GetString("mental-map-extraction") };
    private readonly Label _hint = new();
    private readonly LineEdit _search = new();
    private readonly BoxContainer _entries = Column(2);
    private readonly Label _selection = new() { ClipText = true };
    private readonly Label _details = new() { ClipText = true, FontColorOverride = Color.LightGray };
    private readonly Button _navigate = new() { Text = Loc.GetString("mental-map-navigate"), HorizontalExpand = true };
    private readonly Button _respawn = new() { Text = Loc.GetString("mental-map-respawn") };
    private readonly Button _remove = new() { Text = Loc.GetString("mental-map-remove") };
    private readonly OptionButton _kind = new() { HorizontalExpand = true };
    private readonly Button _add = new() { Text = Loc.GetString("mental-map-add") };
    private readonly Button _rename = new() { Text = Loc.GetString("mental-map-rename") };
    private readonly LineEdit _name = new()
    {
        HorizontalExpand = true,
        SelectAllOnFocus = true,
        IsValid = text => text.Length <= MarchMapCommand.MaxNameLength,
    };
    private readonly Label _spawnLabel = new() { ClipText = true, HorizontalExpand = true, FontColorOverride = Color.Gold };
    private readonly Button _resetSpawn = new() { Text = Loc.GetString("mental-map-reset") };
    private readonly BoxContainer _actions = Column(5);
    private readonly BoxContainer _preference;
    private readonly Dictionary<int, MarchMapPoint> _points = new();
    private readonly List<MentalMapPin> _pins = new();
    private readonly Dictionary<int, Entry> _rows = new();
    private int _self;
    private int? _spawn;
    private int? _source;
    private int? _goal;
    private bool _centered;
    private bool CanEdit => _points.TryGetValue(_self, out var self) && self.Kind == MarchPointKind.Explorer;

    public MentalMapWindow()
    {
        Title = Loc.GetString("mental-map-title");
        MinSize = new Vector2(220, 180);
        _fullSize = Vector2.Min(new Vector2(1100, 640), UserInterfaceManager.WindowRoot.Size - new Vector2(32));
        SetSize = _fullSize;
        Resizable = true;

        var minus = new Button { Text = "−", MinWidth = 34, ToolTip = Loc.GetString("mental-map-zoom-out") };
        var plus = new Button { Text = "+", MinWidth = 34, ToolTip = Loc.GetString("mental-map-zoom-in") };
        minus.OnPressed += _ => _map.Zoom(-1);
        plus.OnPressed += _ => _map.Zoom(1);
        _follow.OnPressed += _ => Follow(_follow.Pressed);
        _map.Panned += () => Follow(false);
        var overview = new Button { Text = Loc.GetString("mental-map-overview") };
        overview.OnPressed += _ =>
        {
            Follow(false);
            _map.Overview();
        };
        _extraction.OnPressed += _ => Focus(_goal);
        _map.Picked += Pick;

        var mini = new Button { Text = Loc.GetString("mental-map-mini") };
        mini.OnPressed += _ => SwitchSize();
        _toolbar = Row(_follow, overview, _extraction, new Control { HorizontalExpand = true }, minus, plus);
        _footer = Row(_bearing, _hint, mini);
        _chart.HorizontalExpand = true;
        _chart.AddChild(_toolbar);
        _chart.AddChild(_map);
        _chart.AddChild(_footer);

        var key = new WrapContainer { SeparationOverride = 8, CrossSeparationOverride = 2 };
        _key.AddChild(key);
        foreach (var terrain in Enum.GetValues<MarchMapTile>())
        {
            if (terrain == MarchMapTile.Unknown)
                continue;
            PanelContainer Swatch(int size) => new()
            {
                SetSize = new Vector2(size),
                VerticalAlignment = VAlignment.Center,
                PanelOverride = new StyleBoxFlat(MentalMapControl.TerrainColor(terrain)),
            };
            var name = TerrainName(terrain);
            _legend.AddChild(Row(Swatch(12), new Label { Text = name }));
            key.AddChild(Row(Swatch(8), new Label { Text = name, StyleClasses = { StyleClass.FontSmall } }));
        }

        _side.SetWidth = 300;
        _side.AddChild(_search);
        _side.AddChild(new ScrollContainer { VerticalExpand = true, HScrollEnabled = false, Children = { _entries } });
        _search.OnTextChanged += _ => FilterEntries();
        _side.AddChild(_selection);
        _side.AddChild(_details);
        _side.AddChild(_actions);
        _actions.AddChild(Row(_navigate, _respawn, _remove));
        _actions.AddChild(Row(_name, _rename));
        _actions.AddChild(Row(_kind, _add));
        _respawn.ToolTip = _resetSpawn.ToolTip = Loc.GetString("mental-map-respawn-help");
        _preference = Row(_spawnLabel, _resetSpawn);
        _actions.AddChild(_preference);
        _body = Row(_chart, _side);
        _body.SeparationOverride = 10;
        _body.VerticalExpand = true;
        _layout.AddChild(_body);
        _layout.AddChild(_legend);
        _layout.AddChild(_key);
        ContentsContainer.AddChild(_layout);

        var expand = SmallButton("mental-map-full");
        expand.OnPressed += _ => SwitchSize();
        _miniFollow.ToggleMode = true;
        _miniFollow.OnPressed += _ => Follow(_miniFollow.Pressed);
        _targets.OnPressed += _ => ShowPane(_pane == Pane.Targets ? Pane.Map : Pane.Targets);
        _showKey.OnPressed += _ => ShowPane(_pane == Pane.Key ? Pane.Map : Pane.Key);
        _miniBar = Row(_miniFollow, _targets, _showKey, expand);
        _miniBar.SeparationOverride = 2;
        _miniBar.VerticalAlignment = VAlignment.Bottom;
        _miniBar.Margin = new Thickness(6);
        ContentsContainer.AddChild(_miniBar);
        OnResized += AdaptLayout;
        ShowPane(Pane.Map);

        foreach (var kind in Enum.GetValues<MarchPointKind>())
        {
            if (kind >= MarchPointKind.Rally)
                _kind.AddItem($"{Symbol(kind).Icon}  {KindName(kind)}", (int) kind);
        }
        _kind.OnItemSelected += args => _kind.SelectId(args.Id);
        _add.OnPressed += _ => SubmitName();
        _rename.OnPressed += _ => SubmitName();
        _name.OnTextEntered += _ => SubmitName();
        _remove.OnPressed += _ => SendSelected(MarchMapOperation.Remove);
        _respawn.OnPressed += _ => SendSelected(MarchMapOperation.Respawn);
        _resetSpawn.OnPressed += _ => Command?.Invoke(new MarchMapCommand(MarchMapOperation.Respawn));
        _navigate.OnPressed += _ =>
        {
            if (_map.Selected is { } id && _points.TryGetValue(id, out var point))
                Navigate?.Invoke(id, point.Position);
            else if (_map.Waypoint is { } waypoint && _map.CellAt(waypoint) != 0)
                Navigate?.Invoke(null, waypoint);
            Follow(true);
        };
    }

    private static Button SmallButton(string key) => new()
    {
        StyleClasses = { StyleClass.ButtonSmall },
        Text = Loc.GetString(key),
        HorizontalExpand = true,
    };

    // The map stays in the tree so changing layouts preserves its page texture, zoom and center.
    private void AdaptLayout()
    {
        _hint.Visible = Width >= 890 || _source != null;
        var compact = Width < 740 || Height < 410;
        if (compact == _compact)
            return;
        _compact = compact;
        _toolbar.Visible = _footer.Visible = _legend.Visible = !compact;
        _side.SetWidth = compact ? float.NaN : 300;
        _side.HorizontalExpand = compact;
        _side.SeparationOverride = compact ? 2 : 6;
        _entries.SeparationOverride = compact ? 1 : 2;
        _map.Compact = compact;
        ShowPane(Pane.Map);
    }

    private void ShowPane(Pane pane)
    {
        _pane = pane;
        _chart.Visible = pane == Pane.Map;
        _side.Visible = !_compact || pane == Pane.Targets;
        _key.Visible = pane == Pane.Key;
        _body.Visible = !_key.Visible;
        // Leave the stock resize handles clear of both the chart and its overlay.
        _layout.Margin = pane == Pane.Map ? new Thickness(6) : new Thickness(6, 3, 6, 32);
        _selection.Visible = _details.Visible = !_compact;
        _actions.Visible = !_compact && _source == null;
        _miniFollow.Visible = _source == null && pane == Pane.Map;
        _miniFollow.Pressed = _map.Following;
        _targets.Text = Loc.GetString(pane == Pane.Targets ? "mental-map-back" : "mental-map-targets");
        _showKey.Text = Loc.GetString(pane == Pane.Key ? "mental-map-back" : "mental-map-key");
        _miniBar.Visible = _compact;
        if (_side.Visible)
        {
            _search.PlaceHolder = Loc.GetString(_compact ? "mental-map-mini-search" :
                _source == null ? "mental-map-search" : "mental-map-search-beacons");
            UpdateEntries();
        }
        else
            _search.ReleaseKeyboardFocus();
        if (_compact)
            _name.ReleaseKeyboardFocus();
        UpdateTitle();
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);
        if (!_compact || _pane != Pane.Map)
            return;

        // Overlay the buttons only while interacting. Hovering must never shift the camera.
        var hovered = UserInterfaceManager.CurrentlyHovered;
        while (hovered != null && hovered != this)
            hovered = hovered.Parent;
        _miniBar.Visible = hovered == this;
    }

    private void UpdateTitle()
    {
        Title = !_compact ? Loc.GetString("mental-map-title") : _pane switch
        {
            Pane.Targets => Loc.GetString("mental-map-targets"),
            Pane.Key => Loc.GetString("mental-map-key"),
            _ when _source != null => Loc.GetString("mental-map-link"),
            _ => Loc.GetString("mental-map-mini-bearing", ("target", _targetName), ("distance", _distance)),
        };
    }

    private void SwitchSize()
    {
        if (_compact)
        {
            _miniSize = Size;
            _miniPosition = Position;
            Place(_fullSize, _fullPosition);
        }
        else
        {
            _fullSize = Size;
            _fullPosition = Position;
            Place(_miniSize, _miniPosition ?? Position);
        }
    }

    private void Place(Vector2 size, Vector2? position)
    {
        var screen = UserInterfaceManager.WindowRoot.Size;
        SetSize = Vector2.Clamp(size, MinSize, Vector2.Max(MinSize, screen));
        var limit = Vector2.Max(screen - SetSize, Vector2.Zero);
        LayoutContainer.SetPosition(this, Vector2.Clamp(position ?? limit / 2, Vector2.Zero, limit));
    }

    public void OpenMap((Vector2 Size, Vector2 Position, float Zoom)? saved)
    {
        if (saved is not { } view)
        {
            OpenCentered();
            return;
        }
        _map.ZoomLevel = view.Zoom;
        Open();
        Place(view.Size, view.Position);
    }

    public (Vector2 Size, Vector2 Position, float Zoom)? MinimapView => _compact ? (Size, Position, _map.ZoomLevel) : null;

    private void Follow(bool enabled)
    {
        _miniFollow.Pressed = _follow.Pressed = _map.Following = enabled;
        if (enabled)
            _map.CenterOn(_map.Player);
    }

    public void MovePlayer(Vector2 position)
    {
        var previous = _map.Player;
        _map.Player = position;
        if (_map.Following)
            _map.CenterOn(position);
        if (_map.Selected == _self && previous.Floored() != position.Floored() && _points.TryGetValue(_self, out var self))
            _details.ToolTip = _details.Text = $"{Status(self)} · {Coordinates(position)}";

        if (_map.Destination is not { } target)
            return;

        var distance = (int) MathF.Round(Vector2.Distance(position, target));
        if (_distance == distance)
            return;
        _distance = distance;
        _bearing.Text = Loc.GetString("march-map-bearing", ("target", _targetName), ("distance", distance));
        if (_compact && _pane == Pane.Map)
            UpdateTitle();
    }

    public void Refresh(MarchMapFrame frame, Dictionary<Vector2i, byte[]> chunks)
    {
        var points = frame.Points;
        var self = frame.Self;
        var spawn = frame.Spawn;
        var source = frame.Source;
        _map.Chunks = chunks;
        _self = _map.Self = self;
        _goal = null;
        _points.Clear();
        foreach (var point in points)
        {
            _points.Add(point.Id, point);
            if (point.Kind == MarchPointKind.Extraction)
                _goal = point.Id;
        }
        if (!CanEdit)
            source = null;
        if (_source != source)
        {
            Follow(source == null);
            _centered = false;
            _search.Text = string.Empty;
            _map.Selected = source;
            _map.Waypoint = null;
        }
        _source = source;
        if (frame.Open)
            ShowPane(Pane.Map);
        if (!_centered && _points.TryGetValue(source ?? self, out var origin))
        {
            _map.CenterOn(origin.Position);
            _centered = true;
        }
        if (_map.Selected is { } selected && !_points.ContainsKey(selected))
            _map.Selected = null;

        _follow.Visible = source == null;
        var tracking = frame.Target is { } target && _points.TryGetValue(target, out var tracked)
            ? (Position: tracked.Position, Name: PointName(tracked))
            : (Position: frame.Waypoint, Name: Loc.GetString("march-map-waypoint"));
        if (_targetName != tracking.Name)
        {
            _targetName = tracking.Name;
            _distance = -1;
        }
        _bearing.Visible = source == null && _points.ContainsKey(self);
        _map.Target = frame.Target;
        _map.Destination = _bearing.Visible ? tracking.Position : null;
        if (_points.TryGetValue(self, out var player) && (frame.Open || player.Kind == MarchPointKind.Fallen))
            MovePlayer(player.Position);

        _extraction.Visible = source == null;
        _extraction.Disabled = _goal == null;
        _hint.Text = Loc.GetString(source == null ? "mental-map-controls" : "mental-map-link");
        _hint.FontColorOverride = source == null ? Color.LightGray : Color.Gold;
        _hint.ToolTip = _hint.Text;
        _actions.Visible = !_compact && source == null;
        _spawn = spawn;
        _preference.Visible = spawn != null;
        if (spawn is { } id && _points.TryGetValue(id, out var beacon))
        {
            _spawnLabel.Text = Loc.GetString("mental-map-dawn", ("name", beacon.Name));
            _spawnLabel.ToolTip = _spawnLabel.Text;
        }

        _pins.Clear();
        foreach (var point in points)
        {
            if (source != null && point.Kind != MarchPointKind.Portal)
                continue;
            var (icon, color, _) = Symbol(point.Kind);
            if (point.Id == self && point.Kind == MarchPointKind.Explorer)
                color = Color.White;
            if (point.Kind == MarchPointKind.Portal && !Ready(point))
                color = point.ActiveSeconds > 0 ? Color.LightGreen : Color.Silver;
            var label = PointName(point);
            if (point.Kind == MarchPointKind.Portal)
                label = $"{label} · {Status(point)}";
            _pins.Add(new MentalMapPin(point, icon, color, label, ShortLabel(point)));
        }
        if (_side.Visible)
            UpdateEntries();
        UpdateSelection();
    }

    private void UpdateEntries()
    {
        foreach (var id in _rows.Keys.ToArray())
        {
            if (!_points.TryGetValue(id, out var point) || (_source != null && point.Kind != MarchPointKind.Portal))
            {
                _rows[id].Orphan();
                _rows.Remove(id);
            }
        }

        foreach (var pin in _pins)
        {
            var point = pin.Point;
            var id = point.Id;
            if (!_rows.TryGetValue(id, out var row))
            {
                row = new Entry();
                row.OnPressed += _ =>
                {
                    if (_source != null)
                        Pick(id, default);
                    else if (_compact)
                    {
                        if (id != _self)
                            Navigate?.Invoke(id, _points[id].Position);
                        Follow(true);
                        ShowPane(Pane.Map);
                    }
                    else
                        Focus(id);
                };
                _rows.Add(id, row);
                _entries.AddChild(row);
            }
            row.Set(pin, PointName(point), Status(point), _compact);
            row.Disabled = _source != null && !CanLink(point);
        }
        FilterEntries();
    }

    private void FilterEntries()
    {
        var query = _search.Text.Trim();
        foreach (var row in _rows.Values)
            row.Visible = row.ToolTip?.Contains(query, StringComparison.OrdinalIgnoreCase) == true;
    }

    private void Focus(int? id)
    {
        if (id is not { } target || !_points.TryGetValue(target, out var point))
            return;
        Follow(target == _self);
        if (!_map.Following)
            _map.CenterOn(point.Position);
        if (_source == null)
            Pick(target, point.Position);
    }

    private void Pick(int? id, Vector2 position)
    {
        if (_source is { } source)
        {
            if (id is { } target && _points.TryGetValue(target, out var point) && CanLink(point))
                Command?.Invoke(new MarchMapCommand(MarchMapOperation.Link, target, source: source));
            return;
        }
        _map.Selected = id;
        _map.Waypoint = id == null ? position : null;
        _name.Text = id is { } selected && _points.TryGetValue(selected, out var pin) && pin.Kind == MarchPointKind.Portal
            ? pin.Name : string.Empty;
        UpdateSelection();
    }

    private static bool Ready(MarchMapPoint point) => point.Kind == MarchPointKind.Portal &&
        point.ActiveSeconds <= 0 && point.CooldownSeconds <= 0;

    private bool CanLink(MarchMapPoint point) => _source is { } source && source != point.Id && Ready(point) &&
        _points.TryGetValue(source, out var origin) && Ready(origin);

    private void UpdateSelection()
    {
        var point = _map.Selected is { } id ? _points.GetValueOrDefault(id) : default;
        var portal = point.Kind == MarchPointKind.Portal;
        var picked = _map.Waypoint;
        var cell = picked is { } pos ? _map.CellAt(pos) : (byte) 0;
        var terrain = MarchMapChunk.Terrain(cell);
        var explored = terrain != MarchMapTile.Unknown;
        _navigate.Visible = (_map.Selected != null && _map.Selected != _self) || explored;
        _respawn.Visible = portal && _map.Selected != _spawn;
        _remove.Visible = CanEdit && point.CanRemove;
        _rename.Visible = CanEdit && portal;
        _add.Visible = _kind.Visible = CanEdit && explored;
        _name.Visible = _rename.Visible || _add.Visible;
        _name.PlaceHolder = Loc.GetString(portal ? "mental-map-beacon-name" : "mental-map-label");
        _selection.FontColorOverride = Color.LightSkyBlue;
        if (_source is { } source)
        {
            _selection.Text = Loc.GetString("mental-map-source", ("name", _points.GetValueOrDefault(source).Name ?? ""));
            _details.Text = Loc.GetString(_points.Values.Any(CanLink) ? "mental-map-destination" : "mental-map-no-link");
        }
        else if (_map.Selected != null)
        {
            _selection.Text = PointName(point);
            var position = point.Id == _self ? _map.Player : point.Position;
            _details.Text = $"{Status(point)} · {Coordinates(position)}";
        }
        else if (picked is { } at)
        {
            var name = TerrainName(terrain);
            if (MarchMapChunk.IsCharted(cell))
                name = Loc.GetString("mental-map-charted", ("terrain", name));
            _selection.Text = $"{name} · {Coordinates(at)}";
            _details.Text = Loc.GetString(!explored ? "mental-map-unexplored" : CanEdit ? "mental-map-share" : "mental-map-waypoint");
        }
        else
        {
            _selection.Text = Loc.GetString("mental-map-select");
            _details.Text = Loc.GetString("mental-map-ground");
        }
        _selection.ToolTip = _selection.Text;
        _details.ToolTip = _details.Text;
        foreach (var (key, entry) in _rows)
            entry.Pressed = key == _map.Selected;
        _pins.Sort((a, b) => (Priority(a.Point), a.Point.Id).CompareTo((Priority(b.Point), b.Point.Id)));
        _map.SetPins(_pins);
    }

    private int Priority(MarchMapPoint point) => point.Id == _map.Selected ? 0 : point.Id == _self ? 1 : point.Kind switch
    {
        MarchPointKind.Critical => 2,
        MarchPointKind.Explorer or MarchPointKind.Fallen => 4,
        _ => 3,
    };

    private void SendSelected(MarchMapOperation operation)
    {
        if (_map.Selected is { } id && (operation != MarchMapOperation.Remove || _remove.Visible))
            Command?.Invoke(new MarchMapCommand(operation, id));
    }

    private void SubmitName()
    {
        var name = _name.Text.Trim();
        if (_rename.Visible && _map.Selected is { } id && name.Length > 0)
            Command?.Invoke(new MarchMapCommand(MarchMapOperation.Rename, id, name));
        else if (_add.Visible && _map.Waypoint is { } position)
        {
            var kind = (MarchPointKind) _kind.SelectedId;
            Command?.Invoke(new MarchMapCommand(MarchMapOperation.Add,
                name: name.Length > 0 ? name : KindName(kind), position: position, kind: kind));
        }
    }

    private static string ShortLabel(MarchMapPoint point) => point.Kind switch
    {
        MarchPointKind.Extraction => Loc.GetString("mental-map-exit"),
        MarchPointKind.Start => Loc.GetString("mental-map-start"),
        MarchPointKind.Explorer or MarchPointKind.Critical or MarchPointKind.Fallen
            when point.Name.IndexOf(' ') is > 0 and var split => point.Name[..split],
        _ => point.Name,
    };

    private string PointName(MarchMapPoint point)
    {
        if (point.Kind == MarchPointKind.Extraction)
            return Loc.GetString("mental-map-extraction");
        if (point.Id == _self)
            return Loc.GetString("mental-map-you", ("name", point.Name));
        return point.Name;
    }

    private static string Status(MarchMapPoint point)
    {
        if (point.Kind != MarchPointKind.Portal)
            return KindName(point.Kind);
        return point.ActiveSeconds > 0 ? Loc.GetString("mental-map-active", ("seconds", point.ActiveSeconds))
            : point.CooldownSeconds > 0 ? Loc.GetString("mental-map-cooldown", ("seconds", point.CooldownSeconds))
            : Loc.GetString("mental-map-ready");
    }

    private static string Coordinates(Vector2 position)
    {
        var tile = position.Floored();
        return $"({tile.X}, {tile.Y})";
    }

    private static string TerrainName(MarchMapTile terrain) => Loc.GetString(terrain switch
    {
        MarchMapTile.Passage => "mental-map-floor",
        MarchMapTile.Wall => "mental-map-wall",
        MarchMapTile.Door => "mental-map-door",
        MarchMapTile.Window => "mental-map-glass",
        MarchMapTile.Machine => "mental-map-machine",
        _ => MarchMapChart.Departments.TryGetValue(terrain, out var room) ? room.Name : "mental-map-unknown",
    });

    private static string KindName(MarchPointKind kind) => Loc.GetString(Symbol(kind).Name);

    private static (string Icon, Color Color, LocId Name) Symbol(MarchPointKind kind) => kind switch
    {
        MarchPointKind.Explorer => ("●", Color.Cyan, "mental-map-alive"),
        MarchPointKind.Critical => ("✚", Color.OrangeRed, "mental-map-critical"),
        MarchPointKind.Fallen => ("✖", Color.Silver, "mental-map-fallen"),
        MarchPointKind.Extraction => ("★", Color.LightGreen, "mental-map-goal"),
        MarchPointKind.Start => ("◆", Color.Gold, "mental-map-start"),
        MarchPointKind.Portal => ("◎", Color.Plum, "mental-map-beacon"),
        MarchPointKind.Rally => ("⚑", Color.Gold, "mental-map-rally"),
        MarchPointKind.Base => ("⌂", Color.LightGreen, "mental-map-base"),
        MarchPointKind.Danger => ("⚠", Color.Salmon, "mental-map-danger"),
        MarchPointKind.Supplies => ("▣", Color.SandyBrown, "mental-map-supplies"),
        MarchPointKind.Machinery => ("⚙", Color.Plum, "mental-map-machine"),
        MarchPointKind.Medical => ("✚", Color.Aquamarine, "mental-map-medical"),
        MarchPointKind.Explore => ("?", Color.LightSkyBlue, "mental-map-explore"),
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };

    private static BoxContainer Column(int gap) => new()
    {
        Orientation = BoxContainer.LayoutOrientation.Vertical,
        SeparationOverride = gap,
    };

    private static BoxContainer Row(params Control[] children)
    {
        var row = new BoxContainer { SeparationOverride = 5 };
        foreach (var child in children)
            row.AddChild(child);
        return row;
    }

    private sealed class Entry : Button
    {
        private readonly Label _name = new() { ClipText = true, HorizontalExpand = true };
        private readonly Label _status = new();

        public Entry()
        {
            AddChild(Row(_name, _status));
        }

        public void Set(MentalMapPin pin, string name, string status, bool compact)
        {
            if (HasStyleClass(StyleClass.ButtonSmall) != compact)
            {
                if (compact)
                {
                    AddStyleClass(StyleClass.ButtonSmall);
                    _name.AddStyleClass(StyleClass.FontSmall);
                    _status.AddStyleClass(StyleClass.FontSmall);
                }
                else
                {
                    RemoveStyleClass(StyleClass.ButtonSmall);
                    _name.RemoveStyleClass(StyleClass.FontSmall);
                    _status.RemoveStyleClass(StyleClass.FontSmall);
                }
            }
            _status.Visible = !compact || pin.Point.Kind is MarchPointKind.Critical or MarchPointKind.Fallen or MarchPointKind.Portal;
            var text = $"{pin.Icon}  {name}";
            if (_name.Text != text)
                _name.Text = text;
            if (_status.Text != status)
                _status.Text = status;
            _status.FontColorOverride = pin.Color;
            _name.FontColorOverride = compact ? pin.Color : null;
            ToolTip = $"{name} · {status} · {Coordinates(pin.Point.Position)}";
        }
    }
}

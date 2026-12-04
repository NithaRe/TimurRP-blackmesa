using System.Linq;
using System.Numerics;
using Content.Client._BlackM.Cargo.UI;
using Content.Shared._BlackM.Cargo.Workshop;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Client._BlackM.Cargo.Workshop;

public abstract class WorkshopWindow : DefaultWindow
{
    [Dependency] private readonly IResourceCache _resources = default!;
    [Dependency] protected readonly IPrototypeManager Prototypes = default!;
    [Dependency] private readonly IEntityManager _entities = default!;

    protected static readonly Color Amber = Color.FromHex("#D7AE66");
    protected static readonly Color Green = Color.FromHex("#81B79A");
    protected static readonly Color Muted = Color.FromHex("#949C97");
    protected static readonly Color Red = Color.FromHex("#DB7165");
    protected readonly BoxContainer Root;
    private readonly Dictionary<string, Texture?> _icons = new();
    public event Action<WorkshopRequestMessage>? Request;

    protected WorkshopWindow()
    {
        IoCManager.InjectDependencies(this);
        MinSize = new Vector2(560, 380);
        var screen = new PanelContainer
        {
            PanelOverride = new StyleBoxFlat(Color.FromHex("#171C1A")),
            Stylesheet = CargoTerminalStylesheet.Create(_resources),
        };
        Root = VBox(10);
        Root.Margin = new Thickness(12);
        screen.AddChild(Root);
        screen.AddChild(new CargoTerminalGlass());
        Contents.AddChild(screen);
        OnOpen += () =>
        {
            var available = UserInterfaceManager.WindowRoot.Size - new Vector2(24, 24);
            if (available.X <= 0 || available.Y <= 0)
                return;
            MinSize = Vector2.Min(MinSize, available);
            SetSize = Vector2.Min(SetSize, available);
        };
    }

    protected void Send(WorkshopCommand command, string id = "", int amount = 1) => Request?.Invoke(new WorkshopRequestMessage(command, id, amount));

    protected void AddHeading(string key, Label? trailing = null)
    {
        var header = new BoxContainer { SeparationOverride = 10 };
        header.AddChild(new CargoTerminalLogo { SetSize = new Vector2(30, 30) });
        header.AddChild(new Label { Text = Loc.GetString(key), FontColorOverride = Amber, HorizontalExpand = true, ClipText = true });
        if (trailing != null)
            header.AddChild(trailing);
        Root.AddChild(header);
        Root.AddChild(Rule());
    }

    internal Texture? Icon(string proto)
    {
        if (string.IsNullOrEmpty(proto))
            return null;
        if (_icons.TryGetValue(proto, out var cached))
            return cached;
        var icon = Prototypes.TryIndex<EntityPrototype>(proto, out var entity)
            ? _entities.System<SpriteSystem>().GetPrototypeIcon(entity).Default : null;
        _icons[proto] = icon;
        return icon;
    }

    internal static BoxContainer VBox(int separation = 6) => new()
    {
        Orientation = BoxContainer.LayoutOrientation.Vertical,
        SeparationOverride = separation,
        HorizontalExpand = true,
    };

    internal static Label Caption(string key) => new()
    {
        Text = Loc.GetString(key), FontColorOverride = Amber, ClipText = true,
        HorizontalExpand = true, Margin = new Thickness(0, 4, 0, 2),
    };

    internal static PanelContainer Rule() => new()
    {
        SetHeight = 1, HorizontalExpand = true,
        PanelOverride = new StyleBoxFlat(Color.FromHex("#3F5148")),
    };

    internal static ScrollContainer Scroll(Control content, float height = float.NaN)
    {
        var scroll = new ScrollContainer
        {
            HScrollEnabled = false, HorizontalExpand = true,
            VerticalExpand = float.IsNaN(height), SetHeight = height,
        };
        scroll.AddChild(content);
        return scroll;
    }

    internal static TextureRect Preview() => new()
    {
        SetSize = new Vector2(192, 192), CanShrink = true,
        Stretch = TextureRect.StretchMode.KeepAspectCentered,
        HorizontalAlignment = HAlignment.Center, MouseFilter = MouseFilterMode.Ignore,
    };

    internal static Button Command(string key) => new()
    {
        Text = Loc.GetString(key), ToolTip = Loc.GetString(key), MinHeight = 32,
        HorizontalExpand = true, Disabled = true,
    };

    protected Button EjectButton(string key)
    {
        var button = new Button { ToolTip = Loc.GetString(key), SetSize = new Vector2(34, 30), Disabled = true };
        button.AddChild(new TextureRect
        {
            Texture = _resources.GetResource<TextureResource>("/Textures/Interface/VerbIcons/eject.svg.192dpi.png").Texture,
            SetSize = new Vector2(18, 18), CanShrink = true, Stretch = TextureRect.StretchMode.KeepAspectCentered,
            HorizontalAlignment = HAlignment.Center, VerticalAlignment = VAlignment.Center,
            MouseFilter = MouseFilterMode.Ignore, ModulateSelfOverride = Green,
        });
        return button;
    }

    internal static ProgressBar Progress() => new()
    {
        MinValue = 0, MaxValue = 1, SetHeight = 8, HorizontalExpand = true,
        BackgroundStyleBoxOverride = new StyleBoxFlat(Color.FromHex("#29332E")),
        ForegroundStyleBoxOverride = new StyleBoxFlat(Green),
    };

    internal static string ContractKey(WorkshopContractEntry entry) => entry.Active
        ? "active:" + entry.Number : "offer:" + entry.Id;

    internal static string ContractSummary(WorkshopContractEntry entry) => Loc.GetString("workshop-ui-contract-progress",
        ("number", entry.Number), ("delivered", entry.Delivered), ("requested", entry.Requested), ("reserved", entry.Reserved));

    internal static void Message(RichTextLabel label, string text) => label.SetMessage(FormattedMessage.FromUnformatted(text));
}

internal sealed record WorkshopRowData(string Key, string Name, string Detail = "", string Proto = "", bool Enabled = true, bool Warning = false);

/// <summary>Reuse row controls on telemetry ticks; only changes in row count alter the tree.</summary>
internal sealed class WorkshopRows : BoxContainer
{
    private readonly WorkshopWindow _window;
    private readonly List<Row> _rows = new();
    private readonly Label _empty = new() { Text = Loc.GetString("workshop-ui-empty"), FontColorOverride = Color.Gray };
    public event Action<string>? Selected;

    public WorkshopRows(WorkshopWindow window)
    {
        _window = window;
        Orientation = LayoutOrientation.Vertical;
        HorizontalExpand = true;
        SeparationOverride = 2;
        AddChild(_empty);
    }

    public void Update(IEnumerable<WorkshopRowData> entries, string? selected = null)
    {
        var data = entries.ToList();
        while (_rows.Count > data.Count)
        {
            _rows[^1].Button.Dispose();
            _rows.RemoveAt(_rows.Count - 1);
        }
        while (_rows.Count < data.Count)
        {
            var row = new Row();
            row.Button.OnPressed += _ => Selected?.Invoke(row.Key);
            AddChild(row.Button);
            _rows.Add(row);
        }
        _empty.Visible = data.Count == 0;
        for (var i = 0; i < data.Count; i++)
        {
            var entry = data[i];
            var row = _rows[i];
            row.Key = entry.Key;
            row.Name.Text = entry.Name;
            row.Detail.Text = entry.Detail;
            row.Detail.Visible = entry.Detail.Length > 0;
            row.Button.ToolTip = entry.Name + (entry.Detail.Length > 0 ? "\n" + entry.Detail : "");
            row.Button.Disabled = !entry.Enabled;
            row.Button.Pressed = entry.Key == selected;
            row.Icon.Texture = _window.Icon(entry.Proto);
            row.Icon.Visible = row.Icon.Texture != null;
            var color = row.Button.Pressed ? Color.FromHex("#171C1A") : Color.FromHex("#81B79A");
            row.Name.FontColorOverride = color;
            row.Detail.FontColorOverride = row.Button.Pressed ? color : entry.Warning ? Color.FromHex("#DB7165") : Color.FromHex("#949C97");
        }
    }

    private sealed class Row
    {
        public string Key = "";
        public readonly ContainerButton Button = new() { MinHeight = 44, ToggleMode = true, HorizontalExpand = true };
        public readonly Label Name = new() { HorizontalExpand = true, ClipText = true };
        public readonly Label Detail = new() { HorizontalExpand = true, ClipText = true };
        public readonly TextureRect Icon = new()
        {
            SetSize = new Vector2(32, 32), CanShrink = true,
            Stretch = TextureRect.StretchMode.KeepAspectCentered, MouseFilter = MouseFilterMode.Ignore,
        };

        public Row()
        {
            var box = new BoxContainer { SeparationOverride = 8 };
            var text = WorkshopWindow.VBox(0);
            text.AddChild(Name);
            text.AddChild(Detail);
            box.AddChild(Icon);
            box.AddChild(text);
            Button.AddChild(box);
        }
    }
}

internal sealed class WorkshopTextList : BoxContainer
{
    private readonly List<RichTextLabel> _lines = new();
    private readonly List<string> _previous = new();

    public WorkshopTextList()
    {
        Orientation = LayoutOrientation.Vertical;
        HorizontalExpand = true;
        SeparationOverride = 8;
    }

    public void Update(IEnumerable<string> entries)
    {
        var data = entries.ToList();
        if (data.Count == 0)
            data.Add(Loc.GetString("workshop-ui-empty"));
        if (_previous.SequenceEqual(data))
            return;
        _previous.Clear();
        _previous.AddRange(data);
        while (_lines.Count > data.Count)
        {
            _lines[^1].Dispose();
            _lines.RemoveAt(_lines.Count - 1);
        }
        while (_lines.Count < data.Count)
        {
            var line = new RichTextLabel { HorizontalExpand = true };
            AddChild(line);
            _lines.Add(line);
        }
        for (var i = 0; i < data.Count; i++)
            WorkshopWindow.Message(_lines[i], data[i]);
    }
}

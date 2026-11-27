using Godot;
using TIndustry.Shared;
using static TIndustry.Godot.HudStyle;

namespace TIndustry.Godot;

/// <summary>
/// One belt the selected path can become: its conveyor id, what the replacement of the path's cells that are not of it
/// costs (<see cref="Construction.ReplacementDifference"/>) and how many of them it replaces (0: nothing to replace,
/// every cell already is of it or planned).
/// </summary>
public readonly record struct BeltPathOption(string ConveyorId, IReadOnlyList<CostEntry> Cost, int Cells);

/// <summary>
/// The card of a belt path selected with a double click on a belt (<see cref="BeltPath.Walk"/>): its number of cells and
/// one button per unlocked belt (icon, name, cost of the difference). A button raises <see cref="ReplaceChosen"/> (the
/// world sends one <see cref="PlaceBelt"/> per cell, each with its own direction) and closes the card; a belt with
/// nothing to replace (every cell already is of it) stays disabled. Esc, a click elsewhere, another tool, a panel or the
/// path broken close it (see the world).
/// </summary>
public partial class BeltPathPanel : PanelContainer
{
    /// <summary>Side of a belt icon in UI units (the 32 px block art at its native size at 100%).</summary>
    private const float IconSide = 32f;

    /// <summary>Gap between the card and the cell it was opened on, in UI units.</summary>
    private const float Gap = 6f;

    private VBoxContainer? _body;
    private IReadOnlyList<BeltPathOption> _options = [];
    private FactoryContent? _content;

    /// <summary>The player chose the belt (the id) the whole path (its cells, first to last) becomes.</summary>
    public event Action<IReadOnlyList<GridPosition>, string>? ReplaceChosen;

    /// <summary>The selected path, first cell to last; empty while closed.</summary>
    public IReadOnlyList<GridPosition> Cells { get; private set; } = [];

    /// <summary>The cell the double click selected the path from (the card stands by it); null while closed.</summary>
    public GridPosition? StartCell { get; private set; }

    public bool IsOpen => Visible;

    public override void _Ready()
    {
        StylePanel(this, "BeltPathPanel");
        Visible = false;
        _body = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        AddChild(_body);
    }

    /// <summary>Opens the card for <paramref name="cells"/>, selected from <paramref name="anchor"/>, offering <paramref name="options"/>.</summary>
    public void Open(GridPosition anchor, IReadOnlyList<GridPosition> cells, IReadOnlyList<BeltPathOption> options,
        FactoryContent? content)
    {
        StartCell = anchor;
        Cells = cells;
        _content = content;
        Visible = true;
        SetOptions(options);
    }

    /// <summary>New buttons (the path's belts or the unlocked ones changed while the card is open).</summary>
    public void SetOptions(IReadOnlyList<BeltPathOption> options)
    {
        _options = options;
        Rebuild();
        // Shrink to the new contents.
        Size = Vector2.Zero;
    }

    public void Close()
    {
        Visible = false;
        StartCell = null;
        Cells = [];
    }

    /// <summary>
    /// Puts the card above the point <paramref name="top"/> (the middle of the anchor cell's top edge, in the HUD root's
    /// units), or under <paramref name="bottom"/> when there is no room above, kept inside the HUD root.
    /// </summary>
    public void PlaceNear(Vector2 top, Vector2 bottom)
    {
        var size = GetCombinedMinimumSize();
        var area = GetParentAreaSize();
        var x = Math.Clamp(top.X - size.X / 2f, 0f, Math.Max(0f, area.X - size.X));
        var y = top.Y - Gap - size.Y;
        if (y < 0f)
        {
            y = bottom.Y + Gap;
        }

        y = Math.Clamp(y, 0f, Math.Max(0f, area.Y - size.Y));
        Position = new Vector2(MathF.Round(x), MathF.Round(y));
    }

    public override void _Notification(int what)
    {
        if (what == NotificationTranslationChanged && Visible)
        {
            Rebuild(); // new language: title, names and costs follow
        }
    }

    private void Rebuild()
    {
        if (_body is null)
        {
            return;
        }

        foreach (var child in _body.GetChildren())
        {
            _body.RemoveChild(child);
            child.QueueFree();
        }

        _body.AddChild(MakeLabel(Cells.Count == 1 ? Testi.T("percorso.titolo.uno") : Testi.F("percorso.titolo", Cells.Count),
            UiTheme.TestoTenue));
        foreach (var option in _options)
        {
            _body.AddChild(MakeOption(option));
        }
    }

    /// <summary>A row button: the belt's icon, its name and the cost of the difference (or why it is disabled).</summary>
    private Button MakeOption(BeltPathOption option)
    {
        var id = option.ConveyorId;
        var name = Testi.Struttura(id, _content);
        var disabled = option.Cells == 0;
        var button = new Button
        {
            // Stable name for the agents' ui tool.
            Name = $"Percorso_{id}",
            FocusMode = FocusModeEnum.None,
            Disabled = disabled,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            ThemeTypeVariation = UiTheme.PulsanteRiga,
            TooltipText = disabled ? ""
                : option.Cells == 1 ? Testi.F("percorso.sostituisci.suggerimento.uno", name)
                : Testi.F("percorso.sostituisci.suggerimento", option.Cells, name)
        };

        var row = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.RigaLarga };
        row.AddChild(MakeIcon(Sprites.For(id), IconSide));
        var text = new VBoxContainer
        {
            MouseFilter = MouseFilterEnum.Ignore,
            ThemeTypeVariation = UiTheme.ColonnaStretta,
            SizeFlagsVertical = SizeFlags.ShrinkCenter
        };
        text.AddChild(MakeLabel(name, disabled ? UiTheme.TestoTenue : ""));
        text.AddChild(MakeLabel(disabled ? Testi.T("percorso.niente") : CostText(option.Cost), UiTheme.TestoTenue));
        row.AddChild(text);
        button.AddChild(row);

        // A Button does not size to its children: the row sits inside the style's margins and sets the button's size.
        void Fit()
        {
            var box = button.GetThemeStylebox("normal");
            var left = box.GetMargin(Side.Left);
            var top = box.GetMargin(Side.Top);
            row.SetAnchorsPreset(LayoutPreset.FullRect);
            row.OffsetLeft = left;
            row.OffsetTop = top;
            row.OffsetRight = -box.GetMargin(Side.Right);
            row.OffsetBottom = -box.GetMargin(Side.Bottom);
            button.CustomMinimumSize = row.GetCombinedMinimumSize() + new Vector2(left + box.GetMargin(Side.Right),
                top + box.GetMargin(Side.Bottom));
        }

        row.MinimumSizeChanged += Fit;
        button.ThemeChanged += Fit;
        button.Ready += Fit;
        button.Pressed += () => Choose(id);
        return button;
    }

    /// <summary>"Costo: $12 · 3× Grafite", or "Nessun costo" (a downgrade, or the same cost).</summary>
    private string CostText(IReadOnlyList<CostEntry> cost)
    {
        var money = cost.Where(c => c.ItemId is null).Sum(c => c.Amount);
        var items = cost.Where(c => c.ItemId is not null).Select(c => new ResourceAmount(c.ItemId!, c.Amount)).ToList();
        var text = Testi.Mancanze(money, items, _content);
        return text.Length == 0 ? Testi.T("percorso.gratis") : Testi.F("percorso.costo", text);
    }

    private void Choose(string conveyorId)
    {
        if (StartCell is null)
        {
            return;
        }

        var cells = Cells;
        Close();
        ReplaceChosen?.Invoke(cells, conveyorId);
    }
}

using System.Numerics;
using Content.Client.CF.Character;
using Content.Shared.CF.Character;
using Content.Shared.CF.Spells;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;

namespace Content.Client.CF.Hud;

/// <summary>
/// The deck's trackers. A spontaneous caster sees boxes and a count for each rank it has slots in, and clicking one
/// goes to that rank. Anyone with a focus pool sees its gems. A prepared caster's rows show only where asked for, since
/// the Spells tab has its charges on the spells themselves.
/// </summary>
public sealed class CFSpellPips : BoxContainer
{
    private static readonly Color GemReady = new(150, 110, 230);
    private static readonly Color GemSpent = new(72, 72, 76);

    private Container _ranks = new BoxContainer
    {
        Orientation = LayoutOrientation.Horizontal,
        SeparationOverride = 12,
        HorizontalExpand = true,
    };

    private readonly BoxContainer _focus = new()
    {
        Orientation = LayoutOrientation.Horizontal,
        SeparationOverride = 2,
    };

    private string _shown = string.Empty;
    private bool _wraps;

    /// <summary>A rank's boxes were clicked.</summary>
    public event Action<int>? RankPressed;

    public CFSpellPips()
    {
        Orientation = LayoutOrientation.Horizontal;
        SeparationOverride = 8;
        AddChild(_ranks);
        AddChild(_focus);
    }

    /// <summary>The ranks and the gems go on as many rows as the width needs. Called before there are any.</summary>
    public void Wrap()
    {
        _wraps = true;
        RemoveAllChildren();
        AddChild(_ranks = new WrapContainer { SeparationOverride = 12, CrossSeparationOverride = 2, HorizontalExpand = true });
    }

    public void SetBook(CFSpellbookComponent? book, CFFocusPoolComponent? pool, bool prepared = false)
    {
        var key = Key(book, pool) + prepared;
        if (key == _shown)
            return;

        _shown = key;
        _ranks.RemoveAllChildren();
        _focus.RemoveAllChildren();
        if (book == null && pool == null)
        {
            Visible = false;
            return;
        }

        if (book != null)
        {
            foreach (var entry in book.Entries)
            {
                if (entry.Prepared && !prepared)
                    continue;

                var extra = CFPreparedSpells.EvolutionRank(entry);
                if (extra > 0)
                {
                    _ranks.AddChild(new Label
                    {
                        Text = Loc.GetString(entry.EvolutionSpent ? "cf-evolution-used" : "cf-evolution-ready", ("rank", extra)),
                        FontColorOverride = entry.EvolutionSpent ? Color.Gray : Color.White,
                    });
                }

                for (var rank = 1; rank < entry.Slots.Count; rank++)
                {
                    var (ready, total) = CFPreparedSpells.Left(entry, rank);
                    if (total > 0)
                        _ranks.AddChild(RankBoxes(rank, total, ready));
                }
            }
        }

        if (pool != null && pool.FocusPoints > 0)
            AddGems(pool);

        if (_wraps && _focus.ChildCount > 0)
            _ranks.AddChild(_focus);

        Visible = _ranks.ChildCount > 0 || _focus.ChildCount > 0;
    }

    private void AddGems(CFFocusPoolComponent book)
    {
        var tooltip = Loc.GetString("cf-hud-focus-tooltip", ("ready", CFFocusSystem.Remaining(book)), ("max", book.FocusPoints));
        _focus.AddChild(new Label { Text = Loc.GetString("cf-hud-focus"), ToolTip = tooltip, MouseFilter = MouseFilterMode.Stop, Margin = new Thickness(0, 0, 4, 0) });
        for (var i = 0; i < book.FocusPoints; i++)
        {
            _focus.AddChild(new Label
            {
                Text = "◆",
                FontColorOverride = i < CFFocusSystem.Remaining(book) ? GemReady : GemSpent,
                ToolTip = tooltip,
                MouseFilter = MouseFilterMode.Stop,
            });
        }
    }

    private ContainerButton RankBoxes(int rank, int count, int ready)
    {
        var button = new ContainerButton { ToolTip = CFSpellsTab.RankTitle(rank) };
        var row = new BoxContainer { Orientation = LayoutOrientation.Horizontal, SeparationOverride = 2 };
        row.AddChild(new Label { Text = Loc.GetString("cf-hud-rank-tracker", ("rank", rank)), Margin = new Thickness(0, 0, 3, 0) });
        for (var i = 0; i < count; i++)
        {
            row.AddChild(new PanelContainer
            {
                MinSize = new Vector2(12, 12),
                VerticalAlignment = VAlignment.Center,
                PanelOverride = Box(i < ready),
            });
        }

        row.AddChild(new Label { Text = $"{ready}/{count}", Margin = new Thickness(3, 0, 0, 0) });
        button.AddChild(row);
        button.OnPressed += _ => RankPressed?.Invoke(rank);
        return button;
    }

    private static string Key(CFSpellbookComponent? book, CFFocusPoolComponent? pool)
    {
        var slots = string.Empty;
        if (book != null)
        {
            foreach (var entry in book.Entries)
            {
                slots += entry.Id + "|" + entry.Prepared + "|" + string.Join(',', entry.Slots) + "|" + string.Join(',', entry.Expended)
                    + "|" + entry.EvolutionSpells.Count + "|" + entry.EvolutionSpent + "|" + entry.SpareSlotSpells.Count;
                foreach (var slot in entry.PreparedSlots)
                    slots += "|" + slot.Rank + (slot.Spent ? "-" : "+");

                slots += ";";
            }
        }

        var focus = pool == null ? string.Empty : pool.FocusPoints + "|" + pool.FocusSpent;
        return slots + "#" + focus;
    }

    private static StyleBoxFlat Box(bool ready)
    {
        return new StyleBoxFlat
        {
            BackgroundColor = ready ? new Color(64, 140, 210) : new Color(48, 48, 54),
            BorderColor = ready ? new Color(186, 220, 245) : new Color(90, 90, 98),
            BorderThickness = new Thickness(1),
        };
    }
}

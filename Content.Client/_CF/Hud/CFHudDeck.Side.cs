using System.Numerics;
using Content.Shared.Actions.Components;
using Content.Shared.CF.Actions;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;

namespace Content.Client.CF.Hud;

/// <summary>How the deck is laid out.</summary>
public enum CFDeckShape : byte
{
    /// <summary>Sliding out of the bottom bar, its sections side by side.</summary>
    Drawer,

    /// <summary>Always open in a side bar, its sections one above another, with as many slots as there is room for.</summary>
    Column,

    /// <summary>In a side bar, with the basic actions as words over the numbered hotbar, and the other tabs a grid of slots.</summary>
    Words,
}

public sealed partial class CFHudDeck
{
    private const int WordColumns = 3;

    /// <summary>Room for the list's scroll bar.</summary>
    private const float ScrollRoom = 12f;

    private readonly GridContainer _words = new()
    {
        Columns = WordColumns,
        HSeparationOverride = 4,
        VSeparationOverride = 4,
        HorizontalExpand = true,
        VerticalAlignment = VAlignment.Top,
        Visible = false,
    };

    private CFDeckShape _shape = CFDeckShape.Drawer;
    private string _shownWords = string.Empty;

    /// <summary>Lays the deck out for a side bar, for good: each screen has a deck of its own.</summary>
    public void UseSideBar(CFDeckShape shape)
    {
        _shape = shape;
        var words = shape == CFDeckShape.Words;
        VerticalExpand = true;

        // It is always open, and its rows follow its height.
        PinButton.Visible = false;
        RowsLess.Visible = false;
        RowsMore.Visible = false;
        TabAll.Visible = !words;
        TabCustom.Visible = !words;
        TabCommon.Text = Loc.GetString("cf-hud-side-deck-basic");
        TabClass.Text = Loc.GetString("cf-hud-side-deck-class");
        foreach (var button in _tabs.Values)
            button.HorizontalExpand = true;

        RankRow.RemoveAllChildren();
        var ranks = new WrapContainer { SeparationOverride = 2, CrossSeparationOverride = 2, HorizontalExpand = true };
        RankRow.AddChild(ranks);
        foreach (var button in _rankButtons)
        {
            button.HorizontalExpand = false;
            ranks.AddChild(button);
        }

        TrackerRow.Orientation = BoxContainer.LayoutOrientation.Vertical;
        TrackerRow.SeparationOverride = 2;
        Shapes.Wrap();
        Trackers.Wrap();

        Sections.HorizontalAlignment = HAlignment.Stretch;
        Sections.VerticalExpand = !words;
        if (!words)
        {
            Sections.RemoveAllChildren();
            var stack = new CFDeckStack { HorizontalExpand = true, VerticalExpand = true };
            stack.Add(BasicSection, () => RowsFor(BasicGrid.ChildCount));
            stack.Add(FeaturesSection, () => RowsFor(FeaturesGrid.ChildCount));
            stack.Add(CustomSection, () => RowsFor(Bar.ActionsContainer.SlotsInUse()));
            Sections.AddChild(stack);
        }
        else
            CustomSection.HorizontalExpand = true;

        foreach (var grid in new[] { BasicGrid, FeaturesGrid })
        {
            grid.Fill = true;
            grid.VerticalExpand = true;
        }

        var hotbar = Bar.ActionsContainer;
        hotbar.LeastRows = words ? 2 : 1;
        hotbar.HorizontalAlignment = HAlignment.Stretch;
        hotbar.VerticalAlignment = VAlignment.Stretch;
        hotbar.VerticalExpand = true;
        Bar.VerticalExpand = true;
        if (hotbar.Parent is { } holder)
            holder.HorizontalExpand = true;

        ListHolder.HorizontalAlignment = HAlignment.Stretch;
        ListHolder.VerticalExpand = true;
        ListHolder.SetSize = new Vector2(float.NaN, float.NaN);
        ListHolder.MinHeight = words ? 2 * 38f : CFDeckLayout.Height(1);
        ListScroll.SetSize = new Vector2(float.NaN, float.NaN);
        List.VerticalAlignment = VAlignment.Top;
        ListScroll.AddChild(_words);
        if (words)
        {
            // The words take what they need, and the hotbar under them the rest. A grid of slots only leaves it its least.
            var at = Sections.GetPositionInParent();
            ListHolder.Orphan();
            Sections.Orphan();
            var split = new CFDeckSplit(ListHolder, Sections, () => _tab == CFDeckTab.Common ? _words.DesiredSize.Y : float.MaxValue);
            Rows.AddChild(split);
            split.SetPositionInParent(at);
        }

        SelectTab(CFDeckTab.All);
    }

    /// <summary>
    /// The hotbar under The Rack's Basic tab has two rows at the least, or one with the worn gear unfolded or on a low screen.
    /// </summary>
    public void MakeRoom(bool tight)
    {
        var rows = tight ? 1 : 2;
        var hotbar = Bar.ActionsContainer;
        if (_shape != CFDeckShape.Words || hotbar.LeastRows == rows)
            return;

        hotbar.LeastRows = rows;
        hotbar.InvalidateMeasure();
    }

    private int RowsFor(int slots)
    {
        var columns = Math.Max(1, BasicGrid.SlotColumns);
        return (slots + columns - 1) / columns;
    }

    /// <summary>The list has as many columns as its width holds.</summary>
    private void FitList()
    {
        if (_shape == CFDeckShape.Drawer || ListScroll.Width <= 0f)
            return;

        var columns = CFDeckLayout.Fit(ListScroll.Width - ScrollRoom);
        if (List.Columns != columns)
            List.Columns = columns;

        if (ListHolder.Visible && List.Visible)
            FillGrid(columns);
    }

    /// <summary>Empty slots after the last action, down to the bottom of the list. The actions are left as they are, for a drag.</summary>
    private void FillGrid(int columns)
    {
        var actions = 0;
        foreach (var child in List.Children)
        {
            if (child is not CFEmptySlot)
                actions++;
        }

        // Whole rows only, with a hair to spare for a UI scale that rounds up, or the list would get a scroll bar.
        var rows = (int) MathF.Floor((ListScroll.Height + CFDeckLayout.Separation - 1f) / (CFDeckLayout.Slot + CFDeckLayout.Separation));
        rows = Math.Max(rows, (actions + columns - 1) / columns);
        var wanted = actions == 0 ? 0 : rows * columns;
        while (List.ChildCount < wanted)
            List.AddChild(new CFEmptySlot());

        while (List.ChildCount > wanted)
            List.RemoveChild(List.GetChild(List.ChildCount - 1));
    }

    private void ShowWords(List<Entity<ActionComponent>> listed)
    {
        var key = string.Join(',', listed.ConvertAll(action => action.Owner.ToString()));
        if (key == _shownWords)
            return;

        _shownWords = key;
        _words.RemoveAllChildren();
        foreach (var action in listed)
        {
            var meta = _entities.GetComponent<MetaDataComponent>(action);
            var button = new CFWordButton(action, meta.EntityName, meta.EntityDescription);
            button.OnPressed += _ =>
            {
                if (_entities.TryGetComponent(button.Action, out ActionComponent? comp))
                    Controller.UseAction((button.Action, comp));
            };
            _words.AddChild(button);
        }
    }

    private void RefreshWords(EntityUid? user)
    {
        if (!_words.Visible)
            return;

        foreach (var child in _words.Children)
        {
            if (child is not CFWordButton button || !_entities.TryGetComponent(button.Action, out ActionComponent? comp))
                continue;

            button.Disabled = !comp.Enabled;
            button.Cost = CFWordButton.Dots(_entities.System<CFActionPoolSystem>().CostIcon(button.Action, user));
        }
    }

    private void PaintWords()
    {
        foreach (var child in _words.Children)
        {
            if (child is CFWordButton button)
                button.ApplyTheme();
        }
    }
}

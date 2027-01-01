using Content.Client.UserInterface.Systems.Inventory;
using Content.Client.CF.Hud;
using Content.Client.Gameplay;
using Content.Client.Viewport;
using Content.Shared.CF.Cover;
using Robust.Client.Input;
using Robust.Client.State;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;
using Content.Client.UserInterface.Systems.Actions.Controls;
using Content.Client.UserInterface.Systems.Actions.Widgets;
using Content.Client.UserInterface.Systems.Hotbar.Widgets;
using Content.Shared.Bed.Sleep;
using Content.Shared.CF.Actions;
using Content.Shared.CF.Character;
using Content.Shared.CF.Checks;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Spells;
using Content.Shared.CF.Detection;
using Content.Shared.CF.Effects;
using Content.Shared.CF.Items;
using Content.Shared.Ghost.Components;
using JetBrains.Annotations;
using Robust.Client.Player;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controllers;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Client.CF.Hud;

/// <summary>
/// Fills the hit point bars, Armor Class, spell trackers, saves and conditions from the local creature's Carpfinder components.
/// </summary>
[UsedImplicitly]
public sealed partial class CFHudUiController : UIController
{
    /// <summary>Saves and conditions only change now and then, so they are not read every frame.</summary>
    private const float StatusSeconds = 0.2f;

    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IInputManager _input = default!;
    [Dependency] private IStateManager _state = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;

    private float _statusTimer;
    private UIWidget? _slotsClaimedBy;
    private int _acModifier;

    public override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);

        if (UIManager.GetActiveUIWidgetOrNull<CFGameHud>() is not { } hud)
        {
            if (UIManager.GetActiveUIWidgetOrNull<CFVanillaHud>() is not { } vanilla)
                return;

            // Stock fills the slots before it has claimed the clothing's, so they are filled again.
            if (vanilla != _slotsClaimedBy)
            {
                _slotsClaimedBy = vanilla;
                UIManager.GetUIController<InventoryUIController>().ReloadSlots();
            }

            UpdateVanilla(vanilla, args.DeltaSeconds);
            return;
        }

        // A new screen brings a new HUD: give it the inventory slots, then fill them.
        if (hud != _slotsClaimedBy)
        {
            _slotsClaimedBy = hud;
            hud.ClaimSlotGroups();
            UIManager.GetUIController<InventoryUIController>().ReloadSlots();
        }

        // A ghost gets the stock HUD, because this one covers the ghost buttons (return to body, warp, ghost roles).
        var ghost = _player.LocalEntity is { } local && EntityManager.HasComponent<GhostComponent>(local);
        hud.Visible = !ghost;

        // In a body, the stock hotbar strip (hands, status panels, old slot row) stays hidden.
        // Storage windows still parent to that widget, above this HUD.
        if (UIManager.GetActiveUIWidgetOrNull<HotbarGui>() is { } hotbar
            && hotbar.HandContainer.Parent is { } row)
            row.Visible = ghost;

        if (ghost)
        {
            // Ghost actions stay usable on the numbered hotbar, put where stock keeps its action row.
            if (VoteMenu() is { Parent: { } parent } vote)
                hud.Deck.LendHotbar(parent, vote.GetPositionInParent() + 1);
            return;
        }

        hud.Deck.LendHotbar(null);

        if (_player.LocalEntity is not { } player
            || !EntityManager.TryGetComponent<CFCombatantComponent>(player, out var combatant))
        {
            hud.SetCombatant(false);
            hud.ActionPips.Set(null);
            hud.Deck.SetBook(null, null);
            hud.Status.Set(new List<CFHudStatus>());
            return;
        }

        _statusTimer -= args.DeltaSeconds;
        if (_statusTimer <= 0f)
        {
            _statusTimer = StatusSeconds;
            _acModifier = EntityManager.System<CFConditionSystem>().ArmorClassModifier(player);
            UpdateDefenses(hud, player, combatant);
            hud.Status.Set(Statuses(player, combatant));
        }

        hud.SetCombatant(true);
        UpdateBars(hud.HpBar, hud.TempBar, combatant);
        hud.Armor.Set(combatant.ArmorClass, _acModifier, IsOffGuard(player));
        EntityManager.TryGetComponent<CFActionPoolComponent>(player, out var actions);
        hud.ActionPips.Set(actions);
        EntityManager.TryGetComponent<CFSpellbookComponent>(player, out var book);
        EntityManager.TryGetComponent<CFFocusPoolComponent>(player, out var pool);
        hud.Deck.SetBook(book, pool);
    }

    /// <summary>The screen's vote box. Stock's action row sat just below it.</summary>
    private Control? VoteMenu()
    {
        if (UIManager.ActiveScreen is not { } screen)
            return null;

        try
        {
            return screen.FindControl<Control>("VoteMenu");
        }
        catch (ArgumentException)
        {
            return null;
        }
    }

    /// <summary>The strip of hit points and actions in stock's layout, and the cost and charges on its action bar.</summary>
    private void UpdateVanilla(CFVanillaHud hud, float seconds)
    {
        // For a ghost too: the bar keeps its buttons, and the last body's costs with them.
        RefreshVanillaActions(seconds);

        var hotbar = UIManager.GetActiveUIWidgetOrNull<HotbarGui>();
        if (_player.LocalEntity is not { } player
            || !EntityManager.TryGetComponent<CFCombatantComponent>(player, out var combatant)
            || EntityManager.HasComponent<GhostComponent>(player))
        {
            hud.Show(false, hotbar);
            return;
        }

        hud.Show(true, hotbar);
        UpdateBars(hud.HpBar, hud.TempBar, combatant);
        EntityManager.TryGetComponent<CFActionPoolComponent>(player, out var actions);
        hud.ActionPips.Set(actions);
    }

    private void RefreshVanillaActions(float seconds)
    {
        _statusTimer -= seconds;
        if (_statusTimer > 0f || UIManager.GetActiveUIWidgetOrNull<ActionsBar>() is not { } bar)
            return;

        _statusTimer = StatusSeconds;
        foreach (var child in bar.ActionsContainer.Children)
        {
            if (child is ActionButton button)
                CFActionOverlay.Refresh(button, EntityManager, _player.LocalEntity);
        }
    }

    private static void UpdateBars(CFHudBar hpBar, CFHudBar tempBar, CFCombatantComponent combatant)
    {
        var max = Math.Max(0, combatant.MaxHp);
        var current = Math.Max(0, combatant.CurrentHp);
        var temp = Math.Max(0, combatant.TemporaryHp);
        hpBar.Set(max <= 0 ? 0f : current / (float) max, Loc.GetString("cf-hud-bar-hp", ("current", current), ("max", max)));
        tempBar.Set(max <= 0 ? 0f : temp / (float) max, Loc.GetString("cf-hud-bar-temp", ("amount", temp)));
        hpBar.ToolTip = Loc.GetString("cf-hud-hp-tooltip", ("current", current), ("max", max));
        tempBar.ToolTip = Loc.GetString("cf-hud-temp-tooltip", ("amount", temp));
    }

    private bool IsOffGuard(EntityUid player)
    {
        return EntityManager.TryGetComponent(player, out CFOffGuardComponent? flanked) && flanked.Active
               || EntityManager.TryGetComponent(player, out CFConditionComponent? cond) && cond.OffGuardAll
               || EntityManager.System<CFConditionSystem>().IsProne(player);
    }

    private void UpdateDefenses(CFGameHud hud, EntityUid player, CFCombatantComponent combat)
    {
        if (!EntityManager.TryGetComponent(player, out CFAbilityScoreComponent? abilities))
        {
            hud.Defenses.Visible = false;
            return;
        }

        var conditions = EntityManager.System<CFConditionSystem>();
        hud.Defenses.Visible = true;
        for (var i = 0; i < CFDefensePanel.Shown.Length; i++)
        {
            var defense = CFDefensePanel.Shown[i];
            var rank = defense == CFDefenseType.Perception
                ? CFDefense.PerceptionRank(_prototypes, combat)
                : CFDefense.SaveRank(_prototypes, combat, defense.ToString());

            hud.Defenses.Set(
                i,
                conditions.DefenseModifier(player, defense),
                CFDefense.SaveModifier(_prototypes, combat, abilities, defense),
                rank);
        }
    }

    private List<CFHudStatus> Statuses(EntityUid player, CFCombatantComponent combat)
    {
        var statuses = new List<CFHudStatus>();
        var conditions = EntityManager.System<CFConditionSystem>();
        EntityManager.TryGetComponent(player, out CFConditionComponent? cond);
        EntityManager.TryGetComponent(player, out CFCombatOptionsComponent? options);

        void Add(string name, bool good, int value = 0)
        {
            var text = Loc.GetString($"cf-hud-status-{name}");
            statuses.Add(new CFHudStatus(value > 0 ? $"{text} {value}" : text, good));
        }

        if (combat.Dying > 0)
            Add("dying", false, combat.Dying);
        if (combat.Wounded > 0)
            Add("wounded", false, combat.Wounded);
        if (EntityManager.HasComponent<SleepingComponent>(player))
            Add("asleep", false);
        if (conditions.IsProne(player))
            Add("prone", false);
        if (IsOffGuard(player))
            Add("off-guard", false);
        if (conditions.Frightened(player) is var frightened and > 0)
            Add("frightened", false, frightened);
        if (conditions.Clumsy(player) is var clumsy and > 0)
            Add("clumsy", false, clumsy);
        if (conditions.Stupefied(player) is var stupefied and > 0)
            Add("stupefied", false, stupefied);
        if (cond is { SickenedValue: > 0 })
            Add("sickened", false, cond.SickenedValue);
        if (conditions.Value(player, CFConditionKind.Enfeebled) is var enfeebled and > 0)
            Add("enfeebled", false, enfeebled);
        if (cond != null)
        {
            foreach (var (kind, value) in cond.Values)
            {
                if (kind is CFConditionKind.Enfeebled or CFConditionKind.Clumsy)
                    continue;
                // Only these have a value worth showing. Poisoned and diseased show their stage.
                var valued = kind is CFConditionKind.Drained or CFConditionKind.Doomed
                    or CFConditionKind.Slowed or CFConditionKind.Poisoned or CFConditionKind.Diseased or CFConditionKind.Cursed;
                Add(kind.ToString().ToLowerInvariant(), kind == CFConditionKind.Quickened, valued ? value : 0);
            }
        }
        if (cond is { Grabbed: true })
            Add("grabbed", false);
        if (cond is { Immobilized: true })
            Add("immobilized", false);
        if (cond is { Blinded: true })
            Add("blinded", false);
        if (cond is { Charmed: true })
            Add("charmed", false);
        if (cond is { Calmed: true })
            Add("calmed", false);
        if (EntityManager.System<CFEncumbranceSystem>().IsEncumbered(player))
            Add("encumbered", false);

        // The slowed and quickened conditions name themselves above. This is for an action cap with no condition behind it.
        if (EntityManager.TryGetComponent(player, out CFActionPoolComponent? pool)
            && pool.MaxActions != 3
            && cond?.Values.ContainsKey(CFConditionKind.Slowed) != true
            && cond?.Values.ContainsKey(CFConditionKind.Quickened) != true)
            Add(pool.MaxActions > 3 ? "quickened" : "slowed", pool.MaxActions > 3);

        if (EntityManager.System<CFShieldSystem>().RaisedBonus(player) > 0)
            Add("shield-raised", true);
        if (cond is { ShieldHardness: > 0 })
            Add("spell-shield", true);
        if (options is { Raging: true })
            Add("raging", true);
        if (EntityManager.TryGetComponent(player, out CFBattleFormComponent? form))
            statuses.Add(new CFHudStatus(BattleFormLabel(form), true));
        if (options is { Panache: true })
            Add("panache", true);
        if (EntityManager.TryGetComponent(player, out CFStealthComponent? stealth) && stealth.Active)
            Add("hidden", true);
        if (cond is { Concealed: true })
            Add("concealed", true);
        if (cond is { Sanctuary: true })
            Add("sanctuary", true);

        // Where the player stands: enemies without the eyes for it see them worse there.
        switch (EntityManager.System<Content.Shared.CF.Lighting.CFLightSystem>().LevelAt(player))
        {
            case Content.Shared.CF.Lighting.CFLightLevel.Dim:
                Add("dim-light", true);
                break;
            case Content.Shared.CF.Lighting.CFLightLevel.Darkness:
                Add("darkness", true);
                break;
        }

        AddBonus(statuses, player, "attack", CFBonusStat.AttackRoll);
        AddBonus(statuses, player, "damage", CFBonusStat.Damage, CFBonusStat.MeleeDamage);
        AddBonus(statuses, player, "saves", CFBonusStat.Saves);
        AddBonus(statuses, player, "perception", CFBonusStat.Perception);
        AddBonus(statuses, player, "skills", CFBonusStat.SkillChecks);
        AddBonus(statuses, player, "speed", CFBonusStat.Speed);

        if (EntityManager.HasComponent<Content.Shared.CF.Surfaces.CFWetComponent>(player))
            Add("wet", false);

        AddCoverStatuses(statuses, EntityManager.System<CFCoverSystem>(), player, HoveredCombatant());

        // Last, because it comes and goes with every Strike and the rest of the row should not shift.
        if (pool is { MapAttacks: > 0 })
        {
            var map = EntityManager.System<CFStrikeSystem>().NextStrikeMapPenalty(player);
            statuses.Add(new CFHudStatus($"{Loc.GetString("cf-hud-status-map")} {CFSkills.FormatSigned(map)}", false));
        }

        return statuses;
    }

    private EntityUid? HoveredCombatant()
    {
        if (_state.CurrentState is not GameplayStateBase screen
            || UIManager.CurrentlyHovered is not IViewportControl viewport
            || !_input.MouseScreenPosition.IsValid)
            return null;

        var position = viewport.PixelToMap(_input.MouseScreenPosition.Position);
        var target = viewport is ScalingViewport scaled
            ? screen.GetClickedEntity(position, scaled.Eye)
            : screen.GetClickedEntity(position);
        return target is { } uid && EntityManager.HasComponent<CFCombatantComponent>(uid) ? uid : null;
    }

    /// <summary>Show the extra AC against a ranged attack from this direction, without changing general AC.</summary>
    public static void AddCoverStatuses(List<CFHudStatus> statuses, CFCoverSystem cover, EntityUid player, EntityUid? hovered)
    {
        if (cover.TookCover(player))
            statuses.Add(new CFHudStatus(Loc.GetString("cf-hud-status-taking-cover"), true));

        if (hovered is not { } target || target == player)
            return;

        var own = cover.AcBonus(player, target, ranged: true);
        if (own > 0)
            statuses.Add(new CFHudStatus(Loc.GetString("cf-hud-status-your-cover", ("bonus", own)), true));

        var theirs = cover.AcBonus(target, player, ranged: true);
        if (theirs > 0)
            statuses.Add(new CFHudStatus(Loc.GetString("cf-hud-status-their-cover", ("bonus", theirs)), false));
    }

    /// <summary>The spell and the shape, as "Animal Form: Cat". Every spell that changes the caster's shape shows this.</summary>
    public static string BattleFormLabel(CFBattleFormComponent form)
    {
        var shape = Loc.GetString(form.Name);
        return string.IsNullOrEmpty(form.SpellName) ? shape : $"{form.SpellName}: {shape}";
    }

    /// <summary>A spell's bonus or penalty. Lasting ones are on the sheet, and sickened already has its own entry.</summary>
    private void AddBonus(
        List<CFHudStatus> statuses,
        EntityUid player,
        string name,
        CFBonusStat stat,
        CFBonusStat? also = null)
    {
        var value = EntityManager.System<CFBonusSystem>().TimedTotal(player, stat, also);

        if (value != 0)
            statuses.Add(new CFHudStatus($"{Loc.GetString($"cf-hud-status-{name}")} {CFSkills.FormatSigned(value)}", value > 0));
    }
}

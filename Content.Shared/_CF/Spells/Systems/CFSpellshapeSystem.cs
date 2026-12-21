using Content.Shared.CF.Classes;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Checks;
using Content.Shared.CF.Actions;
using Content.Shared.CF.Character;
using Content.Shared.CF.Effects;
using Content.Shared.Popups;
using Robust.Shared.Map.Components;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Shared.CF.Spells;

/// <summary>
/// Spellshapes. One is a toggle: while it is on it changes every spell the creature casts, and each of those spells costs
/// its extra action (<see cref="Surcharge"/>). It stays on until it is turned off or another is turned on.
/// <see cref="CFEffectSystem"/> asks here for the extra range and area.
/// </summary>
public sealed partial class CFSpellshapeSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private INetManager _net = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private CFCharacterFeatureSystem _features = default!;
    [Dependency] private CFBonusSystem _bonuses = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private CFTemporaryHpSystem _tempHp = default!;

    public int ExtraRangeFeet(EntityUid source, EntityUid user)
    {
        return HasComp<CFSpellComponent>(source) ? Current(user)?.ExtraRangeFeet ?? 0 : 0;
    }

    /// <summary>
    /// How big the source's area is now, in feet: its own size, or its chosen mode's, plus what a sustained run has grown
    /// it by, plus Widen Spell. Everything that draws or resolves an area asks here, so they agree.
    /// </summary>
    public int AreaFeet(EntityUid source, EntityUid user, CFAreaEffectComponent area)
    {
        var feet = TryComp(source, out CFModeChoiceComponent? mode) && mode.ChosenOption() is { SizeFeet: > 0 } chosen
            ? chosen.SizeFeet
            : area.SizeFeet;

        if (area.GrowsFeet > 0 && TryComp(user, out CFSustainedCastsComponent? casts))
        {
            foreach (var cast in casts.Casts)
            {
                if (cast.Action == source)
                    feet = Math.Min(area.MaxFeet > 0 ? area.MaxFeet : int.MaxValue, feet + area.GrowsFeet * cast.Pulses);
            }
        }

        return feet + ExtraAreaFeet(source, user, area);
    }

    /// <summary>How many feet a spell's area grows. Only bursts of at least 10 feet, cones and lines qualify.</summary>
    public int ExtraAreaFeet(EntityUid source, EntityUid user, CFAreaEffectComponent area)
    {
        if (Current(user) is not { Widens: true } || !HasNoDuration(source))
            return 0;

        return area.Shape switch
        {
            CFAreaShape.Burst when area.SizeFeet >= 10 => 5,
            CFAreaShape.Cone or CFAreaShape.Line => area.SizeFeet <= 15 ? 5 : 10,
            _ => 0,
        };
    }

    public bool IsAmping(EntityUid user)
    {
        return Current(user) is { Amp: true };
    }

    /// <summary>Which amp the armed Amp action gives. Normal when none is armed.</summary>
    public CFAmpVariant CurrentAmpVariant(EntityUid user)
    {
        return Current(user) is { Amp: true } shape ? shape.AmpVariant : CFAmpVariant.Normal;
    }

    private static readonly string[] Energies = { "Acid", "Cold", "Electricity", "Fire", "Force", "Sonic", "Vitality", "Void" };

    /// <summary>A spell is being cast. A spellshape that answers the spell itself, such as Energy Ablation, does so here.</summary>
    public void NoteCast(EntityUid user, CFSpellComponent spell)
    {
        if (Current(user) is { Snowdrift: true }
            && _prototypes.TryIndex(spell.Spell, out var cast)
            && !cast.Traits.Contains("Fire")
            && (cast.Traits.Contains("Air") || cast.Traits.Contains("Water") || cast.Traits.Contains("Cold")))
        {
            EnsureComp<CFSnowdriftPendingComponent>(user).Until = _timing.CurTime + SnowdriftWaits;
        }

        if (Current(user) is { Vampiric: true })
        {
            var vampiric = EnsureComp<CFVampiricPendingComponent>(user);
            vampiric.Until = _timing.CurTime + SnowdriftWaits;
            vampiric.Most = 0;
        }

        if (Current(user) is not { EnergyAblation: true } || !_prototypes.TryIndex(spell.Spell, out var proto))
            return;

        foreach (var energy in Energies)
        {
            if (!proto.Traits.Contains(energy))
                continue;

            var rank = Math.Max(1, spell.Focus || spell.Rank == 0
                ? CFCasting.CantripRank(CompOrNull<CFCombatantComponent>(user)?.Level ?? 1)
                : spell.ResolvedRank);
            _bonuses.AddResistance(user, energy, rank, weakness: false, 6f);
            return;
        }
    }

    /// <summary>How long after the cast a spell with Snowdrift Spell can still leave its snow, for a bolt still flying.</summary>
    private static readonly TimeSpan SnowdriftWaits = TimeSpan.FromSeconds(10);

    private static readonly EntProtoId SnowPrototype = "CFFillSnowdrift";

    /// <summary>
    /// A spell has affected <paramref name="target"/>. If it was cast with Snowdrift Spell, the tile under the creature and
    /// the eight around it fill with snow.
    /// </summary>
    public void NoteAffected(EntityUid user, EntityUid source, EntityUid target)
    {
        if (!_net.IsServer
            || !HasComp<CFSpellComponent>(source)
            || !TryComp(user, out CFSnowdriftPendingComponent? pending))
        {
            return;
        }

        RemComp(user, pending);
        var xform = Transform(target);
        if (_timing.CurTime > pending.Until || xform.GridUid is not { } gridUid || !TryComp(gridUid, out MapGridComponent? grid))
            return;

        var centre = _map.TileIndicesFor(gridUid, grid, xform.Coordinates);
        for (var x = -1; x <= 1; x++)
        {
            for (var y = -1; y <= 1; y++)
            {
                var tile = centre + new Vector2i(x, y);
                if (!_map.TryGetTileRef(gridUid, grid, tile, out var tileRef) || tileRef.Tile.IsEmpty)
                    continue;

                SpawnAtPosition(SnowPrototype, _map.GridTileToLocal(gridUid, grid, tile));
            }
        }
    }

    /// <summary>
    /// A spell of <paramref name="user"/> has dealt <paramref name="amount"/> to one creature. With Vampiric Spell, the caster
    /// gains temporary Hit Points equal to half the most one creature has taken from it, for a minute.
    /// </summary>
    public void NoteDamage(EntityUid user, EntityUid source, int amount)
    {
        if (!_net.IsServer
            || amount <= 0
            || !HasComp<CFSpellComponent>(source)
            || !TryComp(user, out CFVampiricPendingComponent? pending)
            || _timing.CurTime > pending.Until
            || amount <= pending.Most)
        {
            return;
        }

        pending.Most = amount;
        _tempHp.Grant(user, amount / 2, 60f, "vampiric");
    }

    public bool IsDivineInfusion(EntityUid user)
    {
        return Current(user) is { DivineInfusion: true };
    }

    public bool IsFormControl(EntityUid user)
    {
        return Current(user) is { FormControl: true };
    }

    public bool IsSubtle(EntityUid user)
    {
        return Current(user) is { Subtle: true };
    }

    /// <summary>The spell has been cast. A spellshape stays on, unless it is one that works once.</summary>
    public void Consume(EntityUid user)
    {
        // Deferred, so the spell's own payment straight after this still finds the extra action to charge.
        if (TryComp(user, out CFActiveSpellshapeComponent? active) && Current(user) is { Once: true })
            End(user, active);
    }

    /// <summary>
    /// The actions <paramref name="spell"/> costs on top of its own because of the spellshape <paramref name="user"/> has
    /// on. A volley pays it once, with its first bolt.
    /// </summary>
    public int Surcharge(EntityUid user, EntityUid spell)
    {
        if (!HasComp<CFSpellComponent>(spell) || !TryComp(user, out CFActiveSpellshapeComponent? active))
            return 0;

        if (TryComp(spell, out CFProjectileDeliveryComponent? bolts) && bolts.IsVolley && !bolts.PayThisShot)
            return 0;

        return Math.Max(0, active.Cost);
    }

    /// <summary>The spellshape action prototype that is on, or null.</summary>
    public EntProtoId? ActiveShape(EntityUid user)
    {
        if (TryComp(user, out CFActiveSpellshapeComponent? active) && active.Shape != default)
            return active.Shape;

        return null;
    }

    private CFSpellshapeComponent? Current(EntityUid user)
    {
        if (!TryComp(user, out CFActiveSpellshapeComponent? active) || !_prototypes.TryIndex(active.Shape, out var proto))
            return null;

        return proto.TryComp<CFSpellshapeComponent>(out var shape, Factory) ? shape : null;
    }

    public bool HasNoDuration(EntityUid source)
    {
        if (!TryComp(source, out CFSpellComponent? spell) || !_prototypes.TryIndex(spell.Spell, out var proto))
            return false;

        return string.IsNullOrWhiteSpace(proto.Duration)
               || proto.Duration.Contains("instant", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>The client asks to turn off the spellshape that is on.</summary>
    public void RequestOff()
    {
        if (_net.IsClient)
            RaiseNetworkEvent(new CFSpellshapeOffEvent());
    }

    /// <summary>Turns off the spellshape that is on, if there is one.</summary>
    public void TurnOff(EntityUid user)
    {
        if (TryComp(user, out CFActiveSpellshapeComponent? active))
            End(user, active);
    }

    [SubscribeNetworkEvent]
    private void OnOff(CFSpellshapeOffEvent ev, EntitySessionEventArgs args)
    {
        if (_net.IsServer && args.SenderSession.AttachedEntity is { } user)
            TurnOff(user);
    }

    private void End(EntityUid user, CFActiveSpellshapeComponent active)
    {
        _features.SetActionToggled(user, active.Shape, false);
        RemCompDeferred(user, active);
    }

    /// <summary>Using a spellshape's action turns it on, in place of any other, or off again if it was on. It costs nothing itself.</summary>
    [SubscribeLocalEvent]
    private void OnPerform(Entity<CFSpellshapeComponent> ent, ref CFActivityInstantEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;
        if (!_net.IsServer || MetaData(ent).EntityPrototype is not { } proto)
            return;

        var user = args.Performer;
        var name = MetaData(ent).EntityName;
        if (TryComp(user, out CFActiveSpellshapeComponent? on) && on.Shape == proto.ID)
        {
            End(user, on);
            _popup.PopupEntity(Loc.GetString("cf-spellshape-off", ("name", name)), user, user);
            return;
        }

        var active = EnsureComp<CFActiveSpellshapeComponent>(user);
        if (active.Shape != default && active.Shape != proto.ID)
            _features.SetActionToggled(user, active.Shape, false);

        active.Shape = proto.ID;
        active.Cost = TryComp(ent, out CFRadialSlotComponent? slot) && slot.Group == CFRadialGroup.Free ? 0 : Math.Max(1, slot?.Actions ?? 1);
        Dirty(user, active);
        _features.SetActionToggled(user, proto.ID, true);
        _popup.PopupEntity(Loc.GetString("cf-spellshape-on", ("name", name), ("actions", active.Cost)), user, user);
    }
}

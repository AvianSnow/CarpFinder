using Content.Shared.CF.Classes;
using Content.Shared.CF.Effects.Areas;
using Content.Shared.CF.Spells;
using Content.Shared.CF.Checks;
using Content.Shared.CF.Combat;
using Content.Shared.CF.DamageTypes;
using Robust.Shared.Player;
using Robust.Shared.Random;

namespace Content.Shared.CF.Effects;

/// <summary>
/// Hit point changes that effects share: damage with resistances and object hardness, healing, and the floating number.
/// </summary>
public sealed partial class CFEffectSystem
{
    /// <summary>Rolls <paramref name="dice"/>d<paramref name="die"/> + flat. A critical doubles the dice.</summary>
    public static int Roll(IRobustRandom random, int dice, int die, int flat, bool critical)
    {
        if (dice <= 0 || die <= 0)
            return Math.Max(0, flat);

        return CFMelee.RollDamage(random, dice, die, flat, critical);
    }

    /// <summary>What the user adds to a damage roll that is not a Strike.</summary>
    public int DamageBonus(EntityUid user)
    {
        return _bonuses.Total(user, CFBonusStat.Damage);
    }

    /// <summary>What Sorcerous Potency adds to a spell cast from a slot: its rank. Cantrips and focus spells get nothing.</summary>
    public int PotencyBonus(CFEffectArgs args)
    {
        if (!TryComp(args.Source, out CFSpellComponent? spell))
            return 0;

        // A spell from a wand or a staff takes no slot of the caster's, and has none of a slot's power.
        if (HasComp<Content.Shared.CF.Items.CFItemSpellComponent>(args.Source))
            return 0;

        if (CompOrNull<CFCombatOptionsComponent>(args.User)?.SorcerousPotency == true && !spell.Focus && spell.Rank > 0)
            return spell.ResolvedRank;

        // Channeler's Stance: an apparition spell or a vessel spell deals, or heals, its rank more. A vessel spell is a focus
        // spell, so its rank is the one focus spells are heightened to.
        if (_stances.Current(args.User) is { Channeler: true }
            && (spell.Focus || CompOrNull<Content.Shared.CF.Classes.CFApparitionsComponent>(args.User)?.ApparitionSpells.Contains(spell.Spell) == true))
        {
            return spell.ResolvedRank > 0
                ? spell.ResolvedRank
                : CFCasting.CantripRank(CompOrNull<CFCombatantComponent>(args.User)?.Level ?? 1);
        }

        return 0;
    }

    /// <summary>What the cast behind these effects is amped with, or null.</summary>
    public CFPsiCantripComponent? AmpOf(CFEffectArgs args)
    {
        return _psi.Amped(args.Source);
    }

    /// <summary>A duration, or the amp's replacement for it.</summary>
    public float Duration(CFEffectArgs args, float seconds)
    {
        return AmpOf(args) is { AmpDurationSeconds: > 0 } amp ? amp.AmpDurationSeconds : seconds;
    }

    /// <summary>What an Unleashed Psyche adds to a damaging spell with no duration: double its rank.</summary>
    public int UnleashBonus(CFEffectArgs args)
    {
        if (!HasComp<CFUnleashedComponent>(args.User) || !TryComp(args.Source, out CFSpellComponent? spell) || !_spellshapes.HasNoDuration(args.Source))
            return 0;

        return 2 * (spell.Rank > 0 ? spell.Rank : CFCasting.CantripRank(CompOrNull<CFCombatantComponent>(args.User)?.Level ?? 1));
    }

    public int Roll(int dice, int die, int flat)
    {
        return Roll(_random, dice, die, flat, critical: false);
    }

    /// <summary>
    /// How much of a damage roll a target takes for the check's degree.
    /// Attacks: miss none, hit full, critical hit double. Basic saves: none, half, full, double.
    /// No check, or a save that is not basic: full.
    /// </summary>
    public float DamageMultiplier(CFEffectArgs args)
    {
        switch (args.Defense)
        {
            case CFDefenseType.None:
                return 1f;
            case CFDefenseType.ArmorClass:
                return args.Degree switch
                {
                    // Critical immunity changes damage, not the outcome that chooses the other effects.
                    CFDegree.CriticalSuccess when args.Target is { } target && _conditions.ImmuneToCriticalHits(target) => 1f,
                    CFDegree.CriticalSuccess => 2f,
                    CFDegree.Success => 1f,
                    _ => 0f,
                };
        }

        if (!args.BasicSave)
            return 1f;

        return args.Degree switch
        {
            CFDegree.CriticalSuccess => 0f,
            CFDegree.Success => 0.5f,
            CFDegree.Failure => 1f,
            _ => 2f,
        };
    }

    /// <summary>
    /// Deals damage of a type. Weakness and resistance apply, then an object's hardness.
    /// A creature already at 0 HP gains dying instead.
    /// </summary>
    public void DealDamage(EntityUid user, EntityUid target, int amount, string damageType, bool critical,
        bool attackRoll = false, bool persistent = false, bool magical = false, bool area = false, bool spell = false)
    {
        target = EntityManager.System<Content.Shared.CF.Classes.CFMirrorSystem>().Real(target);
        if (!_bridge.TryEnsureCombatTarget(target, out var combat, out var hardness, out var isObject))
            return;

        var rolled = amount;
        var formation = CompOrNull<CFFormationComponent>(target);
        amount = _bonuses.ModifyDamage(target, damageType, amount, magical, area ? formation?.AreaWeakness ?? 0 : 0);
        if (isObject && hardness > 0)
            amount = Math.Max(0, amount - hardness);

        var display = amount > 0 && critical ? CFDegree.CriticalSuccess : CFDegree.Success;
        if (!isObject && amount > 0 && !persistent && HasComp<CFHydraComponent>(target)
            && EntityManager.System<CFHydraSystem>().RouteDamage(user, target, amount, damageType, area))
        {
            _rolls.Damage(user, target, amount, rolled, damageType, persistent);
            return;
        }

        if (!isObject && _dying.IsDown(combat))
        {
            if (amount <= 0)
                return;
            _rolls.Damage(user, target, amount, rolled, damageType, persistent);
            EntityManager.System<CFFastHealingSystem>().Deactivate(target, damageType);
            _dying.ApplyDamageWhileDown(target, combat, critical, user);
            ShowNumber(target, display, amount, damageType);
            return;
        }

        if (!isObject)
        {
            if (amount > 0 && _shields.TryGetSpellBlocker(target, magical, spell && !area && !persistent, out var shield)
                && !shield.Comp.Broken && !_reactions.OutranksShieldBlock(target, user, damageType, critical && attackRoll)
                && _conditions.TrySpendReaction(target, CFReactions.Block))
            {
                amount = _shields.Block(target, shield, amount, user);
            }

            amount = _reactions.AnswerDamage(target, user, amount, damageType);
            amount = _tempHp.Absorb(target, combat, amount);
            if (formation != null)
                amount = CFFormationSystem.LimitDamage(formation, combat, amount, area);
        }

        _rolls.Damage(user, target, amount, rolled, damageType, persistent);
        if (amount > 0)
        {
            combat.CurrentHp = Math.Max(0, combat.CurrentHp - amount);
            Dirty(target, combat);
            var damaged = new CFDamagedEvent(user, amount, damageType, critical && attackRoll, persistent, attackRoll);
            RaiseLocalEvent(target, ref damaged);
        }

        if (isObject && _conditions.Petrified(target))
        {
            if (combat.CurrentHp <= 0 && amount > 0)
                _conditions.BreakStatue(target, user);
            else
                _dying.SyncHealthBar(target, combat);
        }
        else if (!isObject && combat.CurrentHp <= 0 && amount > 0)
            _dying.KnockOut(target, combat, critical, user);
        else if (!isObject)
            _dying.SyncHealthBar(target, combat);

        ShowNumber(target, display, amount, damageType);
    }

    /// <summary>Healing Hands and Harming Hands make those two spells roll d10s.</summary>
    public int SpellDie(CFEffectArgs args, int die)
    {
        if (die != 8
            || !TryComp(args.User, out CFCombatOptionsComponent? options)
            || !TryComp(args.Source, out CFSpellComponent? spell))
        {
            return die;
        }

        return options.HealingHands && spell.Spell == "Heal" || options.HarmingHands && spell.Spell == "Harm" ? 10 : die;
    }

    /// <param name="voidEnergy">Void healing (Harm), which heals only the undead. Otherwise vitality, which heals only the living.</param>
    public void Heal(EntityUid user, EntityUid target, int amount, bool voidEnergy = false)
    {
        // Constructs are not alive: what heals the living does nothing for them.
        if (amount <= 0 || _conditions.Petrified(target) || !_bridge.TryEnsureCombatTarget(target, out _, out _, out _))
            return;

        if (_conditions.ImmuneToHealing(target) || HasComp<CFVoidHealingComponent>(target) != voidEnergy)
            return;

        // Red-Gold Mortality: the contradictory energies let nothing through.
        if (_conditions.Value(target, CFConditionKind.HealingBlocked) > 0)
            return;

        // Touch of Undeath: vitality heals only half. Red-Gold Mortality halves healing of either kind.
        if (!voidEnergy && _conditions.Value(target, CFConditionKind.HealingHalved) > 0 || voidEnergy && _conditions.Value(target, CFConditionKind.HealingHalved) > 1)
            amount = Math.Max(1, amount / 2);

        _dying.RestoreHitPoints(target, amount, user, voidEnergy);
        ShowNumber(target, CFDegree.Success, amount, "Vitality");

        _vfx.Healing(target);
        if (user != target)
            _vfx.Healing(user);
    }

    /// <summary>
    /// Communal Healing: when a heal spell heals one creature, another living creature within 30 feet regains the spell's
    /// rank in Hit Points. The caster comes first, then the nearest hurt ally.
    /// </summary>
    public void CommunalHealing(EntityUid user, EntityUid healed, int rank)
    {
        EntityUid? other = null;
        if (user != healed && IsHurt(user))
        {
            other = user;
        }
        else
        {
            var best = float.MaxValue;
            var from = _transform.GetWorldPosition(user);
            foreach (var (uid, _) in _lookup.GetEntitiesInRange<CFCombatantComponent>(Transform(user).Coordinates, 30f / CFAreaGrid.FeetPerTile))
            {
                if (uid == healed || !IsHurt(uid) || !PassesFilter(user, uid, CFTargetFilter.Allies, selfAllowed: true) || !CFVitalEnergies.IsLiving(EntityManager, uid))
                    continue;

                var distance = (_transform.GetWorldPosition(uid) - from).Length();
                if (distance < best)
                {
                    best = distance;
                    other = uid;
                }
            }
        }

        if (other is { } target)
            Heal(user, target, rank);
    }

    private bool IsHurt(EntityUid uid)
    {
        return TryComp(uid, out CFCombatantComponent? combat) && combat.CurrentHp < combat.MaxHp;
    }

    /// <summary>The floating "miss" number for an attack that missed or a save that took nothing.</summary>
    public void ShowMiss(EntityUid target, string damageType)
    {
        ShowNumber(target, CFDegree.Failure, 0, damageType);
    }

    public void ShowNumber(EntityUid target, CFDegree degree, int amount, string damageType)
    {
        RaiseNetworkEvent(
            new CFCombatNumberEvent(GetNetEntity(target), degree, amount, damageType),
            Filter.Pvs(target));
    }
}

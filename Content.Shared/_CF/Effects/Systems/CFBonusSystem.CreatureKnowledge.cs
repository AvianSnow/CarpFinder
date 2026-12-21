using Content.Shared.CF.Traits;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Party;
using Content.Shared.CF.Languages;
using Content.Shared.Interaction;
using Content.Shared.Popups;

namespace Content.Shared.CF.Effects;

/// <summary>What this creature has learned about particular opponents. Kept until daily preparation.</summary>
[RegisterComponent]
public sealed partial class CFCreatureKnowledgeComponent : Component
{
    // An expired or spent entry still prevents another use on this creature today.
    public Dictionary<EntityUid, TimeSpan> Whispers = new();
    public HashSet<EntityUid> Identified = new();
    public HashSet<EntityUid> HunterAttacks = new();
    public HashSet<EntityUid> MonsterWards = new();
}

public sealed partial class CFBonusSystem
{
    public bool TryWhisper(EntityUid user, EntityUid target)
    {
        return EnsureComp<CFCreatureKnowledgeComponent>(user).Whispers.TryAdd(target, _timing.CurTime + Round);
    }

    /// <summary>Only a roll against this foe can spend the bonus. Keep any better status bonus already in the roll.</summary>
    public int TakeKnowledgeBonus(EntityUid user, EntityUid target, string? skill = null, CFBonusStat? also = null)
    {
        if (!TryComp(user, out CFCreatureKnowledgeComponent? knowledge))
            return 0;

        var whisper = knowledge.Whispers.TryGetValue(target, out var end) && end > _timing.CurTime;
        var hunter = skill == null && knowledge.HunterAttacks.Remove(target);
        if (!whisper && !hunter)
            return 0;

        if (whisper)
            knowledge.Whispers[target] = TimeSpan.Zero;
        var stat = skill == null ? CFBonusStat.AttackRoll : CFBonusStat.SkillChecks;
        var traits = skill == null ? CompOrNull<CFTraitComponent>(target)?.Traits : null;
        return Total(user, stat, also, traits, skill, whisper ? 2 : 0, hunter ? 1 : 0)
            - Total(user, stat, also, traits, skill);
    }

    /// <summary>A spoken warning to the party, within 30 feet.</summary>
    public void ShareHunt(EntityUid ranger, EntityUid prey, bool warden)
    {
        if (!_net.IsServer || !EnsureComp<CFCreatureKnowledgeComponent>(ranger).Identified.Add(prey))
            return;

        var party = EntityManager.System<CFPartySystem>();
        var languages = EntityManager.System<CFLanguageSystem>();
        var conditions = EntityManager.System<CFConditionSystem>();
        var interaction = EntityManager.System<SharedInteractionSystem>();
        var popup = EntityManager.System<SharedPopupSystem>();
        var message = Loc.GetString(warden ? "cf-warden-told" : "cf-hunter-told", ("target", prey));
        languages.TryGetSpoken(ranger, out var language);

        Grant(ranger);
        foreach (var (uid, _) in EntityManager.System<EntityLookupSystem>()
                     .GetEntitiesInRange<CFCombatantComponent>(Transform(ranger).Coordinates, 6f))
        {
            if (uid == ranger || uid == prey || !party.SameParty(ranger, uid)
                || conditions.Deafened(uid) || language != null && !languages.Understands(uid, language.ID)
                || !interaction.InRangeUnobstructed(ranger, uid, 6f))
                continue;

            Grant(uid);
        }

        void Grant(EntityUid ally)
        {
            var learned = EnsureComp<CFCreatureKnowledgeComponent>(ally);
            learned.HunterAttacks.Add(prey);
            if (warden)
                learned.MonsterWards.Add(prey);
            popup.PopupEntity(message, ally, ally);
        }
    }

    public int TakeArmorWard(EntityUid defender, EntityUid attacker, int cover, bool consume = true)
    {
        if (!TryComp(defender, out CFCreatureKnowledgeComponent? knowledge)
            || !knowledge.MonsterWards.Contains(attacker))
            return 0;
        if (consume)
            knowledge.MonsterWards.Remove(attacker);

        var traits = CompOrNull<CFTraitComponent>(attacker)?.Traits;
        var extra = Total(defender, CFBonusStat.ArmorClass, traits: traits, circumstanceFloor: 2)
            - Total(defender, CFBonusStat.ArmorClass, traits: traits);
        return Math.Max(0, extra - _shields.RaisedBonus(defender) - cover);
    }

    public int TakeSaveWard(EntityUid defender, EntityUid attacker)
    {
        return TryComp(defender, out CFCreatureKnowledgeComponent? knowledge)
            && knowledge.MonsterWards.Remove(attacker) ? 2 : 0;
    }
}

using System.Collections.Generic;
using Content.IntegrationTests.Fixtures;
using Content.Shared.Actions;
using Content.Shared.CF.Actions;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Effects;
using Robust.Client.GameObjects;
using Robust.Shared.Audio;
using Robust.Shared.ContentPack;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests.CF.Effects;

/// <summary>
/// Every attack is seen and heard. A breath weapon fills its area (<c>CFAreaFill</c>, <c>CFBreathGas</c>) or shows
/// something on its user (<c>CFUseVfx</c>), and makes a sound as it goes off. A monster's ranged attack flies, or is
/// drawn as a line, and has a sound of its own. An area a monster lets loose around itself (an action with
/// <c>CFEffectAction</c> and <c>CFAreaEffect</c> that a creature is granted) fills it or shows on its user, and has
/// a sound. And the art each names is there.
/// </summary>
[TestFixture]
public sealed class CFAttackEffectsTest : GameTest
{
    private enum Kind
    {
        Breath,
        Shot,
        MonsterArea,
    }

    /// <summary>Every breath weapon, monster shot and granted area action, by id.</summary>
    private SortedDictionary<string, (EntityPrototype Prototype, Kind Kind)> Attacks(IComponentFactory factory)
    {
        var attacks = new SortedDictionary<string, (EntityPrototype, Kind)>();
        foreach (var prototype in SProtoMan.EnumeratePrototypes<EntityPrototype>())
        {
            // Test prototypes stand in for real ones and are only spawned by their own tests.
            if (prototype.Abstract || prototype.ID.Contains("Test"))
                continue;

            if (prototype.TryComp<CFBreathWeaponComponent>(out _, factory))
                attacks[prototype.ID] = (prototype, Kind.Breath);
            else if (prototype.TryComp<CFMonsterShotComponent>(out _, factory))
                attacks[prototype.ID] = (prototype, Kind.Shot);

            if (!prototype.TryComp<ActionGrantComponent>(out var grant, factory))
                continue;

            foreach (var id in grant.Actions)
            {
                if (attacks.ContainsKey(id) || id.Id.Contains("Test") || !SProtoMan.TryIndex(id, out var action))
                    continue;

                if (action.TryComp<CFEffectActionComponent>(out _, factory)
                    && action.TryComp<CFAreaEffectComponent>(out _, factory))
                {
                    attacks[id] = (action, Kind.MonsterArea);
                }
            }
        }

        return attacks;
    }

    private static string Path(SoundSpecifier sound)
    {
        return sound is SoundPathSpecifier path ? path.Path.ToString() : null;
    }

    [Test]
    public async Task EveryAttackIsSeenAndHeard()
    {
        await Server.WaitAssertion(() =>
        {
            var factory = Server.ResolveDependency<IComponentFactory>();
            var resources = Server.ResolveDependency<IResourceManager>();
            var vfx = SEntMan.System<CFVfxSystem>();
            var attacks = Attacks(factory);

            Assert.That(attacks.Values, Has.Some.Matches<(EntityPrototype, Kind Kind)>(a => a.Kind == Kind.Breath));
            Assert.That(attacks.Values, Has.Some.Matches<(EntityPrototype, Kind Kind)>(a => a.Kind == Kind.Shot));
            Assert.That(attacks.Values, Has.Some.Matches<(EntityPrototype, Kind Kind)>(a => a.Kind == Kind.MonsterArea));

            Assert.Multiple(() =>
            {
                foreach (var (id, (prototype, kind)) in attacks)
                {
                    var fills = prototype.TryComp<CFAreaFillComponent>(out _, factory)
                                || prototype.TryComp<CFBreathGasComponent>(out _, factory);
                    var onUser = prototype.TryComp<CFUseVfxComponent>(out _, factory);
                    prototype.TryComp<CFSpellSoundComponent>(out var own, factory);

                    SoundSpecifier sound;
                    switch (kind)
                    {
                        case Kind.Shot:
                            var flies = prototype.TryComp<CFTargetingComponent>(out var targeting, factory)
                                        && targeting.Delivery == CFDelivery.Projectile
                                        && prototype.TryComp<CFProjectileDeliveryComponent>(out _, factory);
                            var line = prototype.TryComp<CFBeamVisualComponent>(out _, factory);
                            Assert.That(flies || line || onUser, $"{id} is a ranged attack that cannot be seen");
                            sound = own?.Cast;
                            break;
                        case Kind.Breath:
                            Assert.That(fills || onUser, $"{id} is a breath with nothing to see on its area");
                            // A breath is heard as a spell is: its own sound, its damage or its traits.
                            var breath = SEntMan.Spawn(id, MapCoordinates.Nullspace);
                            sound = vfx.CastSound(breath);
                            SEntMan.DeleteEntity(breath);
                            break;
                        default:
                            Assert.That(fills || onUser, $"{id} is a monster's area with nothing to see");
                            sound = own?.Cast;
                            break;
                    }

                    Assert.That(sound, Is.Not.Null, $"{id} makes no sound");
                    if (sound != null && Path(sound) is { } path)
                        Assert.That(resources.ContentFileExists(path), $"{id}: {path} does not exist");
                }
            });
        });
    }

    [Test]
    public async Task WhatTheyShowHasItsArt()
    {
        var factory = Server.ResolveDependency<IComponentFactory>();
        var shown = new SortedSet<string>();
        foreach (var (prototype, _) in Attacks(factory).Values)
        {
            if (prototype.TryComp<CFAreaFillComponent>(out var fill, factory) && fill.Fill.Tile is { } tile)
                shown.Add(tile);
            if (prototype.TryComp<CFUseVfxComponent>(out var use, factory))
                shown.Add(use.Effect);
            if (prototype.TryComp<CFBeamVisualComponent>(out var beam, factory))
                shown.Add(beam.Beam);
        }

        Assert.That(shown, Is.Not.Empty);

        var problems = new List<string>();
        await Client.WaitPost(() =>
        {
            foreach (var id in shown)
            {
                var uid = CEntMan.Spawn(id, MapCoordinates.Nullspace);
                if (!CEntMan.TryGetComponent(uid, out SpriteComponent sprite))
                {
                    problems.Add($"{id} has no sprite.");
                }
                else
                {
                    foreach (var layer in sprite.AllLayers)
                    {
                        if (!layer.RsiState.IsValid || layer.ActualRsi is not { } rsi)
                        {
                            problems.Add($"{id} has a layer with no sprite.");
                            continue;
                        }

                        if (!rsi.TryGetState(layer.RsiState, out _))
                            problems.Add($"{id} has no state {layer.RsiState.Name}.");
                    }
                }

                CEntMan.DeleteEntity(uid);
            }
        });

        Assert.That(problems, Is.Empty);
    }
}

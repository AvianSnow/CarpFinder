using Content.IntegrationTests.Fixtures;
using Content.Shared.CF.DamageTypes;
using Content.Shared.CF.Effects;
using Content.Shared.CF.Spells;
using Robust.Shared.Audio;
using Robust.Shared.ContentPack;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests.CF.Effects;

/// <summary>
/// What a spell sounds like as it is cast (<c>CFVfxSystem.CastSound</c>): its own <c>CFSpellSound</c>, else the
/// sound of its damage type, else of its traits.
/// </summary>
[TestFixture]
public sealed class CFSpellSoundTest : GameTest
{
    public override PoolSettings PoolSettings => new() { Connected = false };

    private static string Path(SoundSpecifier sound)
    {
        return sound is SoundPathSpecifier path ? path.Path.ToString() : null;
    }

    [Test]
    public async Task ASpellTakesItsSoundFromItsDamageUnlessItHasItsOwn()
    {
        await Server.WaitAssertion(() =>
        {
            var vfx = SEntMan.System<CFVfxSystem>();
            var fire = SProtoMan.Index(new ProtoId<CFDamageTypePrototype>("Fire"));

            // Ignition deals fire damage and says nothing about sound.
            var ignition = SEntMan.Spawn("CFIgnition", MapCoordinates.Nullspace);
            Assert.That(fire.SpellSound, Is.Not.Null);
            Assert.That(Path(vfx.CastSound(ignition)), Is.EqualTo(Path(fire.SpellSound)));

            // Lightning Bolt has a sound of its own.
            var bolt = SEntMan.Spawn("CFLightningBolt", MapCoordinates.Nullspace);
            var own = SEntMan.GetComponent<CFSpellSoundComponent>(bolt);
            Assert.That(own.Cast, Is.Not.Null);
            Assert.That(vfx.CastSound(bolt), Is.SameAs(own.Cast));

            // Fear deals no damage: its traits decide, and that is not the sound of a spell with neither.
            var fear = SEntMan.Spawn("CFFear", MapCoordinates.Nullspace);
            var shield = SEntMan.Spawn("CFShield", MapCoordinates.Nullspace);
            Assert.That(vfx.CastSound(fear), Is.Not.Null);
            Assert.That(vfx.CastSound(shield), Is.Not.Null);
            Assert.That(Path(vfx.CastSound(fear)), Is.Not.EqualTo(Path(vfx.CastSound(shield))));

            own.Silent = true;
            Assert.That(vfx.CastSound(bolt), Is.Null);
        });
    }

    [Test]
    public async Task EverySpellHasASoundThatExists()
    {
        await Server.WaitAssertion(() =>
        {
            var vfx = SEntMan.System<CFVfxSystem>();
            var resources = Server.ResolveDependency<IResourceManager>();
            var factory = Server.ResolveDependency<IComponentFactory>();

            Assert.Multiple(() =>
            {
                foreach (var prototype in SProtoMan.EnumeratePrototypes<EntityPrototype>())
                {
                    if (prototype.Abstract || !prototype.TryComp<CFSpellComponent>(out _, factory))
                        continue;

                    var spell = SEntMan.Spawn(prototype.ID, MapCoordinates.Nullspace);
                    var sound = vfx.CastSound(spell);
                    Assert.That(sound, Is.Not.Null, $"{prototype.ID} has no cast sound");

                    if (Path(sound) is { } path)
                        Assert.That(resources.ContentFileExists(path), $"{prototype.ID}: {path} does not exist");

                    SEntMan.DeleteEntity(spell);
                }
            });
        });
    }
}

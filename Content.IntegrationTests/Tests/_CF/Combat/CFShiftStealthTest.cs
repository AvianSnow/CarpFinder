using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Tests.CF;
using Content.Shared.CF.Actions;
using Content.Shared.CF.Character;
using Content.Shared.CF.Detection;
using Content.Shared.CF.Factions;
using Content.Shared.CF.Party;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Components;
using Content.Shared.Movement.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests.CF.Combat;

/// <summary>A player's stealth: the Walk key, and the 2 seconds to get back into cover.</summary>
[TestFixture]
[TestOf(typeof(CFStealthSystem))]
public sealed class CFShiftStealthTest : GameTest
{
    private static readonly Box2i Footprint = new(-1, -1, 8, 2);

    public override PoolSettings PoolSettings => new() { Connected = true, Dirty = true };

    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  parent: MobHuman
  id: CFShiftHero
  components:
  - type: CFCombatant
    level: 1
    armorClass: 10
    maxHp: 200
    currentHp: 200
  - type: CFAbilityScore
  - type: CFCombatOptions
  - type: CFFaction
    faction: Neutral
  - type: CFParty
    party: Adventurers

- type: entity
  parent: CFShiftHero
  id: CFShiftFoe
  components:
  - type: CFFaction
    faction: Monster
  - type: CFParty
    party: ''

- type: entity
  parent: CFShiftHero
  id: CFShiftStranger
  components:
  - type: CFPlayerCharacter
  - type: CFParty
    party: ''
";

    private CFDevMap _map = default!;
    private EntityUid _hero;
    private EntityUid _foe;

    private CFStealthSystem Stealth => SEntMan.System<CFStealthSystem>();

    private async Task Setup()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitPost(() =>
        {
            _hero = SEntMan.SpawnAttachedTo("CFShiftHero", _map.Local(0, 0));
            _foe = SEntMan.SpawnAttachedTo("CFShiftFoe", _map.Local(2, 0));
            Server.PlayerMan.SetAttachedEntity(Pair.Player!, _hero);
        });
        await Pair.RunSeconds(0.5f);
    }

    private void Sneak(CFDetection detection)
    {
        var stealth = SEntMan.EnsureComponent<CFStealthComponent>(_hero);
        stealth.Active = true;
        stealth.Detection[_foe] = detection;
    }

    private async Task Expect(CFDetection detection, string why = "")
    {
        await Server.WaitAssertion(() => Assert.That(Stealth.Detection(_hero, _foe), Is.EqualTo(detection), why));
    }

    private EntityUid Wall()
    {
        return SEntMan.SpawnAtPosition("WallSolid", _map.Local(1, 0));
    }

    private float Stamina => SEntMan.GetComponent<CFActionPoolComponent>(_hero).Stamina;

    private bool Active => SEntMan.TryGetComponent(_hero, out CFStealthComponent? stealth) && stealth.Active;

    [Test]
    public async Task PressingWalkBehindCoverHides()
    {
        await Setup();
        await Server.WaitAssertion(() =>
        {
            Wall();
            SEntMan.GetComponent<CFAbilityScoreComponent>(_hero).AbilityModifiers[CFAbility.Dexterity] = 60;
            Stealth.PressStealth(_hero);
            Assert.That(Active);
            Assert.That(Stamina, Is.EqualTo(2f));
            Assert.That(Stealth.Detection(_hero, _foe), Is.EqualTo(CFDetection.Hidden));
            Stealth.PressStealth(_hero);
            Assert.That(Stamina, Is.EqualTo(2f), "Already hidden.");
        });
    }

    [Test]
    public async Task PressingWalkInTheOpenCostsNothing()
    {
        await Setup();
        await Server.WaitAssertion(() =>
        {
            Stealth.PressStealth(_hero);
            Assert.That(Active, Is.False);
            Assert.That(Stamina, Is.EqualTo(3f));
        });
    }

    [Test]
    public async Task PressingWalkWithNoEnemySneaksForFree()
    {
        await Setup();
        await Server.WaitAssertion(() =>
        {
            SEntMan.DeleteEntity(_foe);
            Stealth.PressStealth(_hero);
            Assert.That(Active);
            Assert.That(Stamina, Is.EqualTo(3f));
        });
        await Pair.RunSeconds(1f);
        await Server.WaitAssertion(() => Assert.That(Active, "Nobody to be seen by."));
    }

    [Test]
    public async Task ADownedCreatureDoesNotHideOnPress()
    {
        await Setup();
        await Server.WaitAssertion(() =>
        {
            SEntMan.DeleteEntity(_foe);
            SEntMan.System<MobStateSystem>().ChangeMobState(_hero, MobState.Critical);
            Stealth.PressStealth(_hero);
            Assert.That(Active, Is.False);
        });
    }

    [Test]
    public async Task TheWalkKeyPressesStealth()
    {
        await Setup();
        void Walk(bool held)
        {
            var mover = SEntMan.GetComponent<InputMoverComponent>(_hero);
            SEntMan.System<SharedMoverController>().SetSprinting((_hero, mover), 0, held);
        }

        await Server.WaitPost(() =>
        {
            SEntMan.DeleteEntity(_foe);
            Walk(true);
        });
        await Pair.RunSeconds(0.2f);
        await Server.WaitAssertion(() => Assert.That(Active));
        await Server.WaitPost(() => Walk(false));
        await Pair.RunSeconds(0.2f);
        await Server.WaitAssertion(() => Assert.That(Active, "Letting go while standing keeps you hidden."));
    }

    private EntityUid Stranger(int x = 2)
    {
        SEntMan.DeleteEntity(_foe);
        return _foe = SEntMan.SpawnAttachedTo("CFShiftStranger", _map.Local(x, 0));
    }

    [Test]
    public async Task APvpOpponentInTheOpenIsNotSneakedPastForFree()
    {
        await Setup();
        await Server.WaitAssertion(() =>
        {
            SEntMan.EnsureComponent<CFPlayerCharacterComponent>(_hero);
            Stranger();
            var party = SEntMan.System<CFPartySystem>();
            party.SetPvp(_hero, true);
            party.SetPvp(_foe, true);
            Assert.That(SEntMan.System<CFFactionSystem>().CanHarm(_foe, _hero), "Set up to fight.");
            Stealth.PressStealth(_hero);
            Assert.That(Active, Is.False);
        });
    }

    [Test]
    public async Task ANeutralBystanderDoesNotEndFreeSneaking()
    {
        await Setup();
        await Server.WaitAssertion(() =>
        {
            SEntMan.EnsureComponent<CFPlayerCharacterComponent>(_hero);
            // A villager or a pig: it could be hurt, but it is nobody's enemy.
            Stranger();
            SEntMan.RemoveComponent<CFPlayerCharacterComponent>(_foe);
            Stealth.PressStealth(_hero);
            Assert.That(Active);
        });
        await Pair.RunSeconds(3f);
        await Server.WaitAssertion(() => Assert.That(Active));
    }

    [Test]
    public async Task PressingAgainFromCoverHidesFromOneWhoSpottedYou()
    {
        await Setup();
        await Server.WaitAssertion(() =>
        {
            Wall();
            SEntMan.GetComponent<CFAbilityScoreComponent>(_hero).AbilityModifiers[CFAbility.Dexterity] = 60;
            Sneak(CFDetection.Observed);
            Stealth.PressStealth(_hero);
            Assert.That(Stealth.Detection(_hero, _foe), Is.EqualTo(CFDetection.Hidden));
            Assert.That(Stamina, Is.EqualTo(2f));
        });
    }

    [Test]
    public async Task AShotFromTheOpenLandsBeforeTheWindowCloses()
    {
        await Setup();
        await Server.WaitPost(() => Sneak(CFDetection.Undetected));
        await Pair.RunSeconds(1.5f);
        await Server.WaitPost(() => Stealth.RevealAfterShot(_hero));
        await Pair.RunSeconds(0.8f);
        await Expect(CFDetection.Undetected, "The arrow is still in the air.");
    }

    [Test]
    public async Task ExposedYouKeepYourStateForTwoSeconds()
    {
        await Setup();
        await Server.WaitPost(() => Sneak(CFDetection.Undetected));
        await Pair.RunSeconds(1f);
        await Expect(CFDetection.Undetected);
        await Pair.RunSeconds(1.5f);
        await Expect(CFDetection.Observed);
        await Server.WaitAssertion(() => Assert.That(SEntMan.GetComponent<CFStealthComponent>(_hero).Active, Is.False));
    }

    [Test]
    public async Task BackInCoverInTimeKeepsYouHidden()
    {
        await Setup();
        EntityUid wall = default;
        await Server.WaitPost(() => Sneak(CFDetection.Undetected));
        await Pair.RunSeconds(1f);
        await Server.WaitPost(() => wall = Wall());
        await Pair.RunSeconds(2.5f);
        await Expect(CFDetection.Undetected);
        await Server.WaitPost(() => SEntMan.DeleteEntity(wall));
        await Pair.RunSeconds(1f);
        await Expect(CFDetection.Undetected, "A fresh window.");
    }

    [Test]
    public async Task SneakingInTheOpenGivesAPlayerTheWindow()
    {
        await Setup();
        await Server.WaitAssertion(() =>
        {
            Sneak(CFDetection.Undetected);
            Assert.That(Stealth.TrySneak(_hero));
            Assert.That(Stealth.Detection(_hero, _foe), Is.EqualTo(CFDetection.Undetected));
        });
    }

    [Test]
    public async Task AFooledObserverNeedsNoCover()
    {
        await Setup();
        await Server.WaitPost(() =>
        {
            Sneak(CFDetection.Hidden);
            SEntMan.GetComponent<CFStealthComponent>(_hero).FooledUntil[_foe] =
                Server.Timing.CurTime + TimeSpan.FromSeconds(10);
        });
        await Pair.RunSeconds(3f);
        await Expect(CFDetection.Hidden);
    }
}

using Content.IntegrationTests.Fixtures;
using Content.Server.CF.Character;
using Content.Server.CF.Companions;
using Content.Server.CF.Rest;
using Content.Shared.Alert;
using Content.Shared.CF.Character;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Companions;
using Content.Shared.CF.Spells;
using Content.Shared.Inventory;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Preferences;
using Content.Shared.Storage.EntitySystems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests.CF.Character;

/// <summary>The Call companion button: choosing a pet from a feat taken in play, and getting a lost or dead one back.</summary>
[TestFixture]
[TestOf(typeof(CFCompanionCallSystem))]
public sealed class CFCallCompanionTest : GameTest
{
    private static readonly Box2i Footprint = new(-1, -1, 3, 2);
    private static readonly ProtoId<AlertPrototype> Alert = "CFCallCompanion";

    public override PoolSettings PoolSettings => new() { Connected = false, Dirty = true };

    private CFDevMap _map = default!;

    private CFCompanionCallSystem Calls => SEntMan.System<CFCompanionCallSystem>();

    private CFFocusPoolComponent Pool(EntityUid hero) => SEntMan.GetComponent<CFFocusPoolComponent>(hero);

    private bool Button(EntityUid hero) => SEntMan.System<AlertsSystem>().IsShowingAlert(hero, Alert);

    private EntityUid? Pet(EntityUid hero, CFPetKind kind = CFPetKind.Companion) => Calls.Body(hero, kind);

    private int Bodies(EntityUid hero)
    {
        var count = 0;
        var query = SEntMan.AllEntityQueryEnumerator<CFCompanionComponent>();
        while (query.MoveNext(out var uid, out var companion))
        {
            if (companion.Summoner == hero && !SEntMan.IsQueuedForDeletion(uid))
                count++;
        }

        return count;
    }

    private EntityUid Hero(string cls, string species = "Human")
    {
        var hero = SEntMan.SpawnAttachedTo("MobHuman", _map.Local(0, 0));
        var build = new CFCharacterBuildData { Class = cls };
        SEntMan.System<CFCharacterSpawnSystem>().ApplyBuild(hero, HumanoidCharacterProfile.DefaultWithSpecies(species).WithCFBuild(build));
        return hero;
    }

    /// <summary>Takes levels as the Level Up tab does, with one feat picked at the last.</summary>
    private void LevelTo(EntityUid hero, int to, CFLevelSlot slot, string feat)
    {
        var system = SEntMan.System<CFExperienceSystem>();
        var xp = SEntMan.GetComponent<CFExperienceComponent>(hero);
        for (var level = SEntMan.GetComponent<CFCombatantComponent>(hero).Level + 1; level <= to; level++)
        {
            system.AddXp(hero, CFExperienceComponent.XpPerLevel);
            var sent = xp.Build!.Clone();
            if (level == to)
                CFLevelUp.SetPick(sent, slot, level, feat);
            Assert.That(system.TryLevelUp(hero, sent));
        }
    }

    private EntityUid RangerWithWolf()
    {
        var hero = Hero("Ranger");
        LevelTo(hero, 2, CFLevelSlot.ClassFeat, "CFAnimalCompanionRanger");
        Assert.That(Calls.Choose(hero, CFPetKind.Companion, "CFPetWolf", "Fang"));
        return hero;
    }

    private bool Begin(EntityUid hero) => Calls.TryBegin((hero, SEntMan.GetComponent<CFPetOwnerComponent>(hero)));

    private void Kill(EntityUid uid) => SEntMan.System<MobStateSystem>().ChangeMobState(uid, MobState.Dead);

    private void SendAway(EntityUid uid)
    {
        SEntMan.System<SharedMapSystem>().CreateMap(out var far);
        SEntMan.System<SharedTransformSystem>().SetMapCoordinates(uid, new MapCoordinates(default, far));
    }

    private float Distance(EntityUid a, EntityUid b)
    {
        var xform = SEntMan.System<SharedTransformSystem>();
        var (one, two) = (xform.GetMapCoordinates(a), xform.GetMapCoordinates(b));
        return one.MapId == two.MapId ? (one.Position - two.Position).Length() : float.MaxValue;
    }

    [TestCase("Ranger", CFLevelSlot.ClassFeat, 2, "CFAnimalCompanionRanger", CFPetKind.Companion, "CFPetBear")]
    [TestCase("Champion", CFLevelSlot.ClassFeat, 2, "CFFaithfulSteed", CFPetKind.Companion, "CFPetHorse")]
    [TestCase("Inventor", CFLevelSlot.ClassFeat, 4, "CFPrototypeCompanion", CFPetKind.Construct, "CFPetConstruct")]
    [TestCase("Fighter", CFLevelSlot.GeneralFeat, 3, "CFPet", CFPetKind.Familiar, "CFFamiliarOwl")]
    public async Task AFeatTakenInPlayLetsItsOwnerChooseForFree(string cls, CFLevelSlot slot, int level, string feat, CFPetKind kind, string pet)
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var hero = Hero(cls);
            Assert.That(Button(hero), Is.False);
            LevelTo(hero, level, slot, feat);
            Assert.That(Bodies(hero), Is.Zero, "Nothing appears until it is chosen.");
            Assert.That(Button(hero));

            Assert.That(Calls.Choose(hero, kind, pet, "  [color=red]Biscuit[/color] "));
            Assert.That(Bodies(hero), Is.EqualTo(1));
            var body = Pet(hero, kind)!.Value;
            Assert.That(SEntMan.GetComponent<CFCompanionComponent>(body).PetId, Is.EqualTo(pet));
            Assert.That(SEntMan.GetComponent<MetaDataComponent>(body).EntityName, Is.EqualTo("Biscuit"));
            Assert.That(SEntMan.GetComponent<CFCombatantComponent>(body).Level, Is.EqualTo(level));
            Assert.That(Distance(hero, body), Is.LessThan(2f));
            Assert.That(Button(hero), Is.False);
            Assert.That(Pool(hero).FocusSpent, Is.Zero, "The first one is free.");
            Assert.That(Calls.Choose(hero, kind, pet, ""), Is.False, "Only once.");
            Assert.That(Bodies(hero), Is.EqualTo(1));
        });
    }

    [Test]
    public async Task OnlyWhatTheBuildGivesCanBeChosen()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var fighter = Hero("Fighter");
            Assert.That(Calls.Choose(fighter, CFPetKind.Companion, "CFPetWolf", ""), Is.False);

            var champion = Hero("Champion");
            LevelTo(champion, 2, CFLevelSlot.ClassFeat, "CFFaithfulSteed");
            Assert.That(Calls.Choose(champion, CFPetKind.Companion, "CFPetBat", ""), Is.False, "It has to carry its rider.");
            Assert.That(Calls.Choose(champion, CFPetKind.Companion, "CFFamiliarCat", ""), Is.False);
            Assert.That(Calls.Choose(champion, CFPetKind.Familiar, "CFFamiliarCat", ""), Is.False);
            Assert.That(Calls.Choose(champion, CFPetKind.Companion, "Nonsense", null), Is.False);
            Assert.That(Bodies(champion), Is.Zero);

            Assert.That(Calls.Choose(champion, CFPetKind.Companion, "CFPetHorse", new string('x', 5000)));
            Assert.That(SEntMan.GetComponent<MetaDataComponent>(Pet(champion)!.Value).EntityName, Has.Length.LessThanOrEqualTo(32));
        });
    }

    [Test]
    public async Task ASecondKindOfPetStillBringsUpTheButton()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var hero = RangerWithWolf();
            LevelTo(hero, 3, CFLevelSlot.GeneralFeat, "CFPet");
            Assert.That(Button(hero));
            Assert.That(Calls.Choose(hero, CFPetKind.Familiar, "CFFamiliarCat", ""));
            Assert.That(Bodies(hero), Is.EqualTo(2));
            Assert.That(Button(hero), Is.False);
        });
    }

    [Test]
    public async Task ADeadOneComesBackWholeWithWhatItWore()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        EntityUid hero = default, old = default, bags = default, stored = default;
        await Server.WaitAssertion(() =>
        {
            hero = RangerWithWolf();
            old = Pet(hero)!.Value;
            bags = SEntMan.SpawnAttachedTo("CFPetSaddlebagsItem", _map.Local(0, 0));
            stored = SEntMan.SpawnAttachedTo("CFHealingPotionMinor", _map.Local(0, 0));
            Assert.That(SEntMan.System<SharedStorageSystem>().Insert(bags, stored, out _, playSound: false));
            Assert.That(SEntMan.System<InventorySystem>().TryEquip(old, bags, "back", force: true));
            Kill(old);
            SendAway(old);
        });
        await Pair.RunSeconds(2f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Button(hero));
            Assert.That(Begin(hero));
        });
        await Pair.RunSeconds(10f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Pet(hero), Is.EqualTo(old), "It takes 12 seconds.");
            Assert.That(Pool(hero).FocusSpent, Is.Zero, "Nothing is spent until it works.");
        });
        await Pair.RunSeconds(4f);
        await Server.WaitAssertion(() =>
        {
            var pet = Pet(hero)!.Value;
            var combat = SEntMan.GetComponent<CFCombatantComponent>(pet);
            Assert.That(pet, Is.Not.EqualTo(old));
            Assert.That(SEntMan.EntityExists(old), Is.False, "The old body is gone.");
            Assert.That(Bodies(hero), Is.EqualTo(1));
            Assert.That(SEntMan.System<MobStateSystem>().IsAlive(pet));
            Assert.That(combat.CurrentHp, Is.EqualTo(combat.MaxHp));
            Assert.That(SEntMan.GetComponent<CFCompanionComponent>(pet).PetId, Is.EqualTo("CFPetWolf"));
            Assert.That(SEntMan.GetComponent<MetaDataComponent>(pet).EntityName, Is.EqualTo("Fang"));
            Assert.That(Distance(hero, pet), Is.LessThan(4f));
            Assert.That(SEntMan.System<InventorySystem>().TryGetSlotEntity(pet, "back", out var worn) && worn == bags);
            Assert.That(SEntMan.GetComponent<TransformComponent>(stored).ParentUid, Is.EqualTo(bags));
            Assert.That(Pool(hero).FocusSpent, Is.EqualTo(1));
            Assert.That(Button(hero), Is.False);

            Kill(pet);
            Assert.That(Begin(hero), Is.False, "No Focus Points left.");
        });
    }

    [Test]
    public async Task ALivingOneComesAsItIs()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        EntityUid hero = default, pet = default;
        await Server.WaitAssertion(() =>
        {
            hero = RangerWithWolf();
            pet = Pet(hero)!.Value;
            // It would find its own way back from another level, so its brain is switched off.
            SEntMan.System<Content.Server.CF.GOAP.CFGOAPDriverSystem>().Pause(pet);
            SEntMan.GetComponent<CFCombatantComponent>(pet).CurrentHp = 3;
            // On the same map, which has air: an empty one would finish it off.
            var xform = SEntMan.System<SharedTransformSystem>();
            xform.SetMapCoordinates(pet, xform.GetMapCoordinates(hero).Offset(200f, 0f));
            Assert.That(Begin(hero), Is.False, "It may only be on the stairs.");
        });
        await Pair.RunSeconds(8f);
        await Server.WaitAssertion(() => Assert.That(Begin(hero)));
        await Pair.RunSeconds(13f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Pet(hero), Is.EqualTo(pet));
            Assert.That(Distance(hero, pet), Is.LessThan(4f));
            Assert.That(SEntMan.GetComponent<CFCombatantComponent>(pet).CurrentHp, Is.EqualTo(3));
            Assert.That(Pool(hero).FocusSpent, Is.EqualTo(1));
        });
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task ACallThatFallsThroughCostsNothing(bool dies)
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        EntityUid hero = default, old = default;
        await Server.WaitAssertion(() =>
        {
            hero = RangerWithWolf();
            old = Pet(hero)!.Value;
            Kill(old);
            Assert.That(Begin(hero));
        });
        await Pair.RunSeconds(5f);
        await Server.WaitAssertion(() =>
        {
            if (dies)
                Kill(hero);
            else
                Pool(hero).FocusSpent = 1;
        });
        await Pair.RunSeconds(10f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Pet(hero), Is.EqualTo(old));
            Assert.That(Bodies(hero), Is.EqualTo(1));
            Assert.That(Pool(hero).FocusSpent, Is.EqualTo(dies ? 0 : 1));
        });
    }

    [Test]
    public async Task NothingIsCalledWithNoFloorToStandOn()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var hero = Hero("Ranger");
            LevelTo(hero, 2, CFLevelSlot.ClassFeat, "CFAnimalCompanionRanger");
            SendAway(hero);
            Assert.That(Calls.FindSpot(hero), Is.Null);
            Assert.That(Begin(hero), Is.False);
            Assert.That(Calls.Choose(hero, CFPetKind.Companion, "CFPetWolf", ""), Is.False);
            Assert.That(Bodies(hero), Is.Zero);
            Assert.That(Button(hero), "It is still there to be chosen.");
        });
    }

    [Test]
    public async Task ALongRestBringsADeadOneBackWithNoNewGear()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var hero = Hero("Champion");
            var xp = SEntMan.GetComponent<CFExperienceComponent>(hero);
            xp.Build!.PetId = "CFPetHorse";
            xp.Build.PetBarding = "light";
            LevelTo(hero, 2, CFLevelSlot.ClassFeat, "CFFaithfulSteed");
            SEntMan.System<CFLongRestSystem>().LongRest(hero);
            Assert.That(Bodies(hero), Is.Zero, "A rest does not choose for its owner.");

            Assert.That(Calls.Choose(hero, CFPetKind.Companion, "CFPetHorse", ""));
            Assert.That(Bardings(), Is.EqualTo(1));
            var inventory = SEntMan.System<InventorySystem>();
            var old = Pet(hero)!.Value;
            Assert.That(inventory.TryGetSlotEntity(old, "outerClothing", out var barding));
            var armor = SEntMan.GetComponent<CFCombatantComponent>(old).ArmorClass;
            Kill(old);
            SEntMan.System<CFLongRestSystem>().LongRest(hero);

            var pet = Pet(hero)!.Value;
            Assert.That(pet, Is.Not.EqualTo(old));
            Assert.That(inventory.TryGetSlotEntity(pet, "outerClothing", out var worn) && worn == barding);
            Assert.That(SEntMan.GetComponent<CFCombatantComponent>(pet).ArmorClass, Is.EqualTo(armor));
            Assert.That(Bardings(), Is.EqualTo(1), "No second set of barding.");
        });
    }

    private int Bardings()
    {
        var count = 0;
        var query = SEntMan.AllEntityQueryEnumerator<CFBardingComponent>();
        while (query.MoveNext(out _, out _))
        {
            count++;
        }

        return count;
    }

    [Test]
    public async Task OnlyAnOwnerWithNoFocusPointsIsLentOne()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var features = SEntMan.System<CFCharacterFeatureSystem>();
            var hero = RangerWithWolf();
            Assert.That(Pool(hero).FocusPoints, Is.EqualTo(1));
            features.AddFocusPoints(hero, 1);
            Assert.That(Pool(hero).FocusPoints, Is.EqualTo(1), "A point of its own takes the lent one's place.");
            features.AddFocusPoints(hero, 1);
            Assert.That(Pool(hero).FocusPoints, Is.EqualTo(2));
            Calls.Refresh(hero);
            Assert.That(Pool(hero).FocusPoints, Is.EqualTo(2));

            var before = Hero("Ranger");
            features.AddFocusPoints(before, 1);
            LevelTo(before, 2, CFLevelSlot.ClassFeat, "CFAnimalCompanionRanger");
            Assert.That(Pool(before).FocusPoints, Is.EqualTo(1));
        });
    }

    [Test]
    public async Task AResetTakesThePetAndItsFocusPointAway()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var hero = RangerWithWolf();
            Kill(Pet(hero)!.Value);
            Calls.Refresh(hero);
            Assert.That(Button(hero));
            Assert.That(SEntMan.System<CFCharacterResetSystem>().ResetToLevelOne(hero));
            Assert.That(Bodies(hero), Is.Zero);
            Assert.That(Button(hero), Is.False);
            Assert.That(SEntMan.HasComponent<CFPetOwnerComponent>(hero), Is.False);
            Assert.That(SEntMan.HasComponent<CFFocusPoolComponent>(hero), Is.False);

            LevelTo(hero, 2, CFLevelSlot.ClassFeat, "CFAnimalCompanionRanger");
            Assert.That(Calls.Choose(hero, CFPetKind.Companion, "CFPetBear", ""));
        });
    }
}

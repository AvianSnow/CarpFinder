using System;
using System.Linq;
using Content.Client.CF.Lobby.UI.CharacterBuilder;
using Content.IntegrationTests.Fixtures;
using Content.Server.CF.Character;
using Content.Shared.CF.Character;
using Content.Shared.CF.Combat;
using Content.Shared.Preferences;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests.CF.Character;

[TestFixture]
[TestOf(typeof(CFAttributeMath))]
public sealed class CFAlternateBoostTest : GameTest
{
    public override PoolSettings PoolSettings => new() { Connected = true };

    [Test]
    public async Task SwitchingModesKeepsOtherPicksAndOnlyAcceptsTheVisibleSlots()
    {
        await Client.WaitAssertion(() =>
        {
            var view = new BoostAssignmentView();
            BoostSlotDefinition Slot(string id, string group, bool? alternate, CFAbility selected) => new()
            {
                Id = id,
                Group = group,
                Alternate = alternate,
                Label = id,
                Allowed = Enum.GetValues<CFAbility>().ToList(),
                Selected = selected,
            };
            var slots = new[]
            {
                Slot("a", "ancestry", false, CFAbility.Wisdom),
                Slot("a", "alternate", true, CFAbility.Strength),
                Slot("b", "alternate", true, CFAbility.Constitution),
                Slot("other", "background", null, CFAbility.Strength),
            };
            view.Show("", "", slots, "Sprite");
            var accept = view.FindControl<Button>("AcceptButton");
            Assert.That(view.GetSelections()["a"], Is.EqualTo(CFAbility.Wisdom));
            Assert.That(view.GetSelections().ContainsKey("b"), Is.False);
            view.AlternateAncestryBoosts = true;
            Assert.That(view.FindControl<CheckBox>("AlternateBoosts").Pressed);
            Assert.That(view.GetSelections()["a"], Is.EqualTo(CFAbility.Strength));
            Assert.That(view.GetSelections()["b"], Is.EqualTo(CFAbility.Constitution));
            Assert.That(view.GetSelections()["other"], Is.EqualTo(CFAbility.Strength));
            Assert.That(accept.Disabled, Is.False);
            slots[2] = Slot("b", "alternate", true, CFAbility.Strength);
            view.Show("", "", slots, "Sprite", alternate: true);
            Assert.That(accept.Disabled, "A duplicate cannot fill the second ancestry slot.");
            view.AlternateAncestryBoosts = false;
            Assert.That(accept.Disabled, Is.False);
            Assert.That(view.GetSelections()["a"], Is.EqualTo(CFAbility.Wisdom));
            view.Show("", "", new[] { slots[3] });
            Assert.That(view.FindControl<BoxContainer>("AncestryOptions").Visible, Is.False);
        });
    }

    [Test]
    public async Task AlternatePairReplacesAllAncestryAdjustmentsOnSheetAndBody()
    {
        var map = await CFDevMap.Load(Pair, new Box2i(-1, -1, 2, 2), avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var prototypes = Server.ProtoMan;
            var sprite = prototypes.Index<CFAncestryPrototype>("Sprite");
            var profile = HumanoidCharacterProfile.DefaultWithSpecies(sprite.Species);
            var build = new CFCharacterBuildData
            {
                AlternateAncestryBoosts = true,
                AncestryFreeBoosts = { CFAbility.Strength, CFAbility.Constitution },
            };
            var alternate = profile.WithCFBuild(build.Clone());
            alternate.EnsureValid(ServerSession!, IoCManager.Instance!);
            Assert.That(CFAttributeMath.AncestryBoostsComplete(sprite, alternate.CFBuild));
            var sheet = CFAttributeMath.Snapshot(prototypes, alternate);
            Assert.That(sheet.Modifiers[CFAbility.Strength], Is.EqualTo(1));
            Assert.That(sheet.Modifiers[CFAbility.Constitution], Is.EqualTo(1));
            Assert.That(sheet.Modifiers[CFAbility.Dexterity], Is.Zero);
            Assert.That(sheet.Modifiers[CFAbility.Intelligence], Is.Zero);
            Assert.That(sheet.MaxHp, Is.EqualTo(sprite.HitPoints + 1));

            var hero = SEntMan.SpawnAttachedTo("MobHuman", map.Local(0, 0));
            var spawn = SEntMan.System<CFCharacterSpawnSystem>();
            spawn.ApplyBuild(hero, alternate);
            var scores = SEntMan.GetComponent<CFAbilityScoreComponent>(hero);
            Assert.That(scores.AbilityModifiers, Is.EqualTo(sheet.Modifiers));
            Assert.That(SEntMan.GetComponent<CFCombatantComponent>(hero).MaxHp, Is.EqualTo(sheet.MaxHp));

            build.ResetAncestryBoosts();
            build.AncestryFreeBoosts.Add(CFAbility.Wisdom);
            spawn.ApplyBuild(hero, profile.WithCFBuild(build));
            Assert.That(scores.GetModifier(CFAbility.Strength), Is.EqualTo(-1));
            Assert.That(scores.GetModifier(CFAbility.Dexterity), Is.EqualTo(1));
            Assert.That(scores.GetModifier(CFAbility.Intelligence), Is.EqualTo(1));
            Assert.That(scores.GetModifier(CFAbility.Constitution), Is.Zero);
            Assert.That(scores.GetModifier(CFAbility.Wisdom), Is.EqualTo(1));
        });
    }

    [Test]
    public async Task MalformedPicksCannotEraseFlawsOrStackFixedBoosts()
    {
        await Server.WaitAssertion(() =>
        {
            var prototypes = Server.ProtoMan;
            var sprite = prototypes.Index<CFAncestryPrototype>("Sprite");
            var profile = HumanoidCharacterProfile.DefaultWithSpecies(sprite.Species);
            foreach (var choices in new[]
            {
                new[] { CFAbility.Strength },
                new[] { CFAbility.Strength, CFAbility.Strength },
                new[] { CFAbility.Strength, (CFAbility) 999 },
                new[] { CFAbility.Strength, CFAbility.Constitution, CFAbility.Charisma },
            })
            {
                var invalid = profile.WithCFBuild(new CFCharacterBuildData
                {
                    AlternateAncestryBoosts = true,
                    AncestryFreeBoosts = choices.ToList(),
                });
                Assert.That(CFCharacterRequirements.Missing(prototypes, invalid).Any(id => id.Id == "cf-character-missing-alternate-boosts"));
                var sheet = CFAttributeMath.Snapshot(prototypes, invalid);
                Assert.That(sheet.Modifiers[CFAbility.Strength], Is.EqualTo(-1));
                Assert.That(sheet.Modifiers[CFAbility.Constitution], Is.Zero);
                invalid.EnsureValid(ServerSession!, IoCManager.Instance!);
                Assert.That(invalid.CFBuild.AncestryFreeBoosts, Is.Empty);
            }

            var listed = new CFCharacterBuildData
            {
                AncestryFreeBoosts = { CFAbility.Dexterity, CFAbility.Wisdom, CFAbility.Wisdom, CFAbility.Charisma },
            };
            var mods = CFAttributeMath.ComputeModifiers(prototypes, sprite.Species, listed);
            Assert.That(mods[CFAbility.Dexterity], Is.EqualTo(1));
            Assert.That(mods[CFAbility.Wisdom], Is.EqualTo(1));
            Assert.That(mods[CFAbility.Charisma], Is.Zero);
        });
    }
}

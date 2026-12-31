using System.Collections.Generic;
using System.Linq;
using Content.Client.Gameplay;
using Content.Client.UserInterface.Systems.Chat;
using Content.Client.UserInterface.Systems.Chat.Widgets;
using Content.IntegrationTests.Fixtures;
using Content.Shared.CF.Character;
using Content.Shared.CF.Checks;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Detection;
using Content.Shared.CF.Effects;
using Content.Shared.CF.Party;
using Content.Shared.CF.RollLog;
using Content.Shared.Chat;
using Robust.Client.State;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests.CF.Chat;

/// <summary>The chat's Log: what a player reads there of the rolls and damage around them, and what is kept from them.</summary>
[TestFixture]
[TestOf(typeof(CFRollLogSystem))]
public sealed class CFRollLogTest : GameTest
{
    public override PoolSettings PoolSettings => new() { Connected = true, Dirty = true };

    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  parent: MobHuman
  id: CFRollLogTestHero
  name: Solenne [Test]
  components:
  - type: CFCombatant
    level: 1
    maxHp: 200
    currentHp: 200
  - type: CFAbilityScore
  - type: CFFaction
    faction: Neutral
  - type: CFPlayerCharacter

- type: entity
  parent: MobHuman
  id: CFRollLogTestFoe
  name: test foe
  components:
  - type: CFCombatant
    level: 1
    maxHp: 200
    currentHp: 200
    diesAtZeroHp: true
  - type: CFAbilityScore
  - type: CFFaction
    faction: Monster
";

    private CFDevMap _map = default!;
    private EntityUid _hero;
    private EntityUid _foe;

    private async Task Meet()
    {
        _map = await CFDevMap.Load(Pair, new Box2i(-1, -1, 3, 2), avoidStructures: true);
        await Server.WaitPost(() =>
        {
            _hero = SEntMan.SpawnAttachedTo("CFRollLogTestHero", _map.Local(0, 0));
            _foe = SEntMan.SpawnAttachedTo("CFRollLogTestFoe", _map.Local(1, 0));
            Server.PlayerMan.SetAttachedEntity(Server.PlayerMan.Sessions.Single(), _hero);
        });
        await Pair.RunTicksSync(10);
        await Lines();
    }

    /// <summary>What the Log holds now. It is emptied as it is read.</summary>
    private async Task<List<string>> Lines()
    {
        await Pair.RunTicksSync(5);
        var lines = new List<string>();
        await Client.WaitPost(() =>
        {
            var chat = Client.ResolveDependency<IUserInterfaceManager>().GetUIController<ChatUIController>();
            lines.AddRange(chat.History.Where(entry => entry.Msg.Channel == ChatChannel.Damage).Select(entry => entry.Msg.Message));
            chat.History.RemoveAll(entry => entry.Msg.Channel == ChatChannel.Damage);
        });
        return lines;
    }

    [Test]
    public async Task AStrikeShowsItsRollAndItsDamage()
    {
        await Meet();
        var hit = false;
        await Server.WaitPost(() =>
        {
            for (var i = 0; i < 60 && !hit; i++)
            {
                hit = SEntMan.System<CFStrikeSystem>().ReactionStrike(_hero, _foe);
            }
        });

        var lines = await Lines();
        Assert.That(hit, Is.True, "One of the Strikes hit.");
        Assert.That(lines, Has.Some.Match(@"^Solenne \[Test\] (hits|critically hits) test foe: \d+( [+-] \d+ = -?\d+)?\.$"),
            "The roll and its sum without the monster's AC, with the name's brackets kept: " + string.Join("\n", lines));
        Assert.That(lines, Has.Some.Match(@"^test foe takes \d+ bludgeoning damage from Solenne \[Test\]\."), string.Join("\n", lines));
    }

    [Test]
    public async Task AMonsterKeepsItsNumbersAndAPlayerReadsTheirOwn()
    {
        await Meet();
        await Server.WaitPost(() =>
        {
            var conditions = SEntMan.System<CFConditionSystem>();
            SEntMan.System<CFStrikeSystem>().ReactionStrike(_foe, _hero);
            conditions.RollDefense(_hero, CFDefenseType.Will, 17, out _, source: _foe);
            conditions.RollDefense(_hero, CFDefenseType.Reflex, 18, out _);
            conditions.RollSkill(_hero, _foe, "Athletics", CFAbility.Strength, CFDefenseType.Fortitude);
            conditions.RollSkillAgainst(_hero, "Thievery", CFAbility.Dexterity, 19, out _, against: _foe);
        });

        var lines = await Lines();
        var all = string.Join("\n", lines);
        Assert.Multiple(() =>
        {
            Assert.That(lines, Has.Some.Match(@"^test foe .*(hits|misses) Solenne \[Test\]: -?\d+ vs AC \d+\."), "Their own AC, and only the total of the monster: " + all);
            Assert.That(lines, Has.Some.StartsWith("Solenne [Test], Will save: ").And.None.Contains("DC 17"), "Not the monster's DC: " + all);
            Assert.That(lines, Has.Some.Match(@"Reflex save: .* vs DC 18\."), "A trap's DC: " + all);
            Assert.That(lines, Has.Some.StartsWith("Solenne [Test], Athletics against test foe: "), all);
            Assert.That(lines.Where(line => line.Contains("Athletics") || line.Contains("Thievery")), Has.None.Contains(" vs DC "), all);
        });
    }

    /// <summary>
    /// Strikes until one gets a line of this kind. Each has at least 1 chance in 20. Frightened wears off between batches, so
    /// it is given again for each.
    /// </summary>
    private async Task<string> StrikeUntil(EntityUid user, EntityUid target, string contains, EntityUid? frightened = null)
    {
        for (var round = 0; round < 10; round++)
        {
            await Server.WaitPost(() =>
            {
                if (frightened is { } scared)
                    SEntMan.System<CFConditionSystem>().ApplyCondition(scared, CFConditionKind.Frightened, 2, 60, scared, 15);

                for (var i = 0; i < 40; i++)
                {
                    SEntMan.GetComponent<CFCombatantComponent>(target).CurrentHp = 200;
                    SEntMan.System<CFStrikeSystem>().ReactionStrike(user, target);
                }
            });
            var line = (await Lines()).FirstOrDefault(line => line.Contains(contains));
            if (line != null)
                return line;
        }

        return string.Empty;
    }

    [Test]
    public async Task APenaltyOnTheTargetThatMadeAHitIsNamed()
    {
        await Meet();
        var line = await StrikeUntil(_hero, _foe, "turned a miss into a hit", frightened: _foe);
        Assert.That(line, Does.Match(@"\n    Frightened \(-\d AC\) turned a miss into a hit!$"));
        Assert.That(line, Does.Contain(" hits test foe").And.Not.Contain(" vs AC "));
    }

    [Test]
    public async Task FlankingIsNamed()
    {
        await Meet();
        await Server.WaitPost(() =>
        {
            // Only members of one party flank together. The foe is spawned after the ally, so that it notices both.
            var ally = SEntMan.SpawnAttachedTo("CFRollLogTestHero", _map.Local(2, 0));
            SEntMan.System<CFPartySystem>().Join(_hero, "Log test");
            SEntMan.System<CFPartySystem>().Join(ally, "Log test");
            SEntMan.DeleteEntity(_foe);
            _foe = SEntMan.SpawnAttachedTo("CFRollLogTestFoe", _map.Local(1, 0));
        });
        await Pair.RunTicksSync(5);
        await Server.WaitAssertion(() => Assert.That(SEntMan.System<CFFlankingSystem>().IsOffGuardTo(_foe, _hero), "The foe is flanked."));
        var line = await StrikeUntil(_hero, _foe, "Flanking");
        Assert.That(line, Does.EndWith("\n    Flanking (-2 AC) turned a miss into a hit!")
            .Or.EndWith("\n    Flanking (-2 AC) turned a hit into a critical hit!"));
    }

    [Test]
    public async Task ASpellIsNamedWithItsCaster()
    {
        await Meet();
        await Server.WaitPost(() =>
        {
            var spell = SEntMan.Spawn("CFBless", Robust.Shared.Map.MapCoordinates.Nullspace);
            SEntMan.System<CFEffectSystem>().ResolveArea(spell, _hero,
                SEntMan.System<Robust.Shared.GameObjects.SharedTransformSystem>().GetMapCoordinates(_hero));
        });
        var line = await StrikeUntil(_hero, _foe, "turned a miss into a hit");
        Assert.That(line, Does.EndWith("\n    Solenne [Test]'s Bless (+1) turned a miss into a hit!"));
    }

    [Test]
    public async Task WhatHurtTheRollIsNamedToo()
    {
        await Meet();
        var line = await StrikeUntil(_hero, _foe, "turned a hit into a miss", frightened: _hero);
        Assert.That(line, Does.Match(@"\n    Frightened \(-\d\) turned a hit into a miss!$"));
    }

    [Test]
    public async Task AMonstersSpoiledSaveIsGoodNews()
    {
        await Meet();
        var line = string.Empty;
        for (var i = 0; i < 10 && line.Length == 0; i++)
        {
            await Server.WaitPost(() =>
            {
                var conditions = SEntMan.System<CFConditionSystem>();
                conditions.ApplyCondition(_foe, CFConditionKind.Frightened, 2, 60, _hero, 15);
                for (var roll = 0; roll < 40; roll++)
                {
                    conditions.RollDefense(_foe, CFDefenseType.Will, 15, out _, source: _hero);
                }
            });
            line = (await Lines()).FirstOrDefault(line => line.Contains("turned a success into a failure")) ?? string.Empty;
        }

        Assert.That(line, Does.Match(@" vs DC 15\. Failure\n    Frightened \(-\d\) turned a success into a failure!$"));
    }

    [Test]
    public async Task SavesDamageHealingAndDeathAreLogged()
    {
        await Meet();
        await Server.WaitPost(() =>
        {
            SEntMan.System<CFConditionSystem>().RollDefense(_foe, CFDefenseType.Reflex, 15, out _, source: _hero);
            var effects = SEntMan.System<CFEffectSystem>();
            effects.DealDamage(_foe, _hero, 12, "Fire", critical: false);
            effects.Heal(_hero, _hero, 50);
            effects.DealDamage(_hero, _foe, 900, "Fire", critical: false);
        });

        var lines = await Lines();
        var all = string.Join("\n", lines);
        Assert.Multiple(() =>
        {
            Assert.That(lines, Has.Some.Match(@"^test foe, Reflex save: -?\d+ vs DC 15\. \w+"), all);
            Assert.That(lines, Has.Some.EqualTo("Solenne [Test] takes 12 fire damage from test foe."), all);
            Assert.That(lines, Has.Some.EqualTo("Solenne [Test] regains 12 Hit Points."), "Only what was missing: " + all);
            Assert.That(lines, Has.Some.EqualTo("test foe takes 900 fire damage from Solenne [Test]."), all);
            Assert.That(lines, Has.Some.EqualTo("test foe dies."), all);
        });
    }

    [Test]
    public async Task ASecretCheckAndAMonstersOwnRollsAreNot()
    {
        await Meet();
        await Server.WaitPost(() =>
        {
            var conditions = SEntMan.System<CFConditionSystem>();
            conditions.RollSkillAgainst(_hero, "Arcana", CFAbility.Intelligence, 15, out _, secret: true);
            conditions.RollSkillAgainst(_foe, "Athletics", CFAbility.Strength, 15, out _);
            conditions.RollDefense(_foe, CFDefenseType.Will, 15, out _);
        });
        Assert.That(await Lines(), Is.Empty);

        await Server.WaitPost(() =>
            SEntMan.System<CFConditionSystem>().RollSkillAgainst(_hero, "Arcana", CFAbility.Intelligence, 15, out _));
        Assert.That(await Lines(), Has.Some.StartsWith("Solenne [Test], Arcana: "), "One that is not secret is.");
    }

    [Test]
    public async Task ACreatureNobodyHasFoundKeepsItsName()
    {
        await Meet();
        await Server.WaitPost(() =>
        {
            var stealth = SEntMan.EnsureComponent<CFStealthComponent>(_foe);
            stealth.Active = true;
            stealth.Detection[_hero] = CFDetection.Undetected;
            SEntMan.System<CFEffectSystem>().DealDamage(_foe, _hero, 5, "Fire", critical: false);
        });

        var lines = await Lines();
        Assert.That(lines, Has.Some.EqualTo("Solenne [Test] takes 5 fire damage from Someone unseen."), string.Join("\n", lines));
    }

    [Test]
    public async Task TheLogHasAViewOfItsOwn()
    {
        await Meet();
        var states = Client.ResolveDependency<IStateManager>();
        await Client.WaitPost(() => states.RequestStateChange<GameplayState>());
        await Client.WaitAssertion(() =>
        {
            var ui = Client.ResolveDependency<IUserInterfaceManager>();
            var chat = ui.GetUIController<ChatUIController>();
            var box = new ChatBox();
            ui.RootControl.AddChild(box);
            try
            {
                var contents = box.FindControl<OutputPanel>("Contents");
                var filters = box.ChatInput.FilterButton.Popup;
                Assert.That(box.CFViews.Visible, Is.True, "The buttons are there in a round.");
                Assert.That(filters.IsActive(ChatChannel.Damage), Is.False, "Rolls start hidden in the ordinary chat.");
                Assert.That(filters.IsActive(ChatChannel.Local), Is.True);

                // A new chat box is empty until it is asked for what was said before.
                box.Repopulate();
                var before = contents.EntryCount;
                chat.AddCFLogLine("[color=#FFFFFF]a roll[/color]");
                Assert.That(contents.EntryCount, Is.EqualTo(before), "The chat does not show it.");

                box.SetCFView(true);
                Assert.That(contents.EntryCount, Is.EqualTo(1), "The Log shows it and nothing else.");
                Assert.That(box.CFLogView.Pressed && !box.CFChatView.Pressed, Is.True);

                for (var i = 0; i < ChatUIController.CFLogLines + 20; i++)
                {
                    chat.AddCFLogLine("a roll");
                }

                Assert.That(chat.History.Count(entry => entry.Msg.Channel == ChatChannel.Damage),
                    Is.LessThanOrEqualTo(ChatUIController.CFLogLines), "Old lines go.");

                box.SetCFView(false);
                Assert.That(contents.EntryCount, Is.EqualTo(before), "Back to the chat.");

                // Emptied by something else while full, it fills up again.
                chat.History.RemoveAll(entry => entry.Msg.Channel == ChatChannel.Damage);
                chat.AddCFLogLine("a roll");
                chat.AddCFLogLine("a roll");
                Assert.That(chat.History.Count(entry => entry.Msg.Channel == ChatChannel.Damage), Is.EqualTo(2));
            }
            finally
            {
                box.Orphan();
                chat.History.RemoveAll(entry => entry.Msg.Channel == ChatChannel.Damage);
            }
        });
    }
}

using System.Linq;
using Content.Client.Options.UI.Tabs;
using Content.IntegrationTests.Fixtures;
using Content.Shared.CF.Input;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Inventory;
using Robust.Client.Input;
using Robust.Client.Timing;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.GameObjects;
using Robust.Shared.Input;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests.CF.Input;

public sealed class CFKeybindTest : GameTest
{
    public override PoolSettings PoolSettings => new() { Connected = true, Dirty = true };

    private async Task Tap(BoundKeyFunction key)
    {
        foreach (var state in new[] { BoundKeyState.Down, BoundKeyState.Up })
        {
            await Client.WaitPost(() =>
            {
                var input = Client.ResolveDependency<IInputManager>();
                var timing = Client.ResolveDependency<IClientGameTiming>();
                var message = new ClientFullInputCmdMessage(timing.CurTick, timing.TickFraction,
                    input.NetworkBindMap.KeyFunctionID(key)) { State = state };
                CEntMan.System<Robust.Client.GameObjects.InputSystem>().HandleInputCommand(Client.Session!, key, message);
            });
            await Pair.RunTicksSync(5);
        }
    }

    [Test]
    public async Task HolsterAndDrawFromEachSlot()
    {
        var arena = await CFDevMap.Load(Pair, new Box2i(-1, -1, 3, 2), avoidStructures: true);
        EntityUid hero = default, spear = default;
        await Server.WaitAssertion(() =>
        {
            hero = SEntMan.SpawnAttachedTo("MobHuman", arena.Local(0, 0));
            Server.PlayerMan.SetAttachedEntity(Pair.Player!, hero);
            spear = SEntMan.SpawnAttachedTo("CFSpear", arena.Local(0, 0));
            Assert.That(SEntMan.System<SharedHandsSystem>().TryPickupAnyHand(hero, spear));
        });
        await Pair.RunTicksSync(30);
        foreach (var (function, slot) in new[]
                 {
                     (CFKeyFunctions.CFHolsterBelt, "belt"),
                     (CFKeyFunctions.CFHolsterBack, "back"),
                     (CFKeyFunctions.CFHolsterNeck, "neck"),
                 })
        {
            await Tap(function);
            await Server.WaitAssertion(() =>
            {
                Assert.That(SEntMan.System<InventorySystem>().TryGetSlotEntity(hero, slot, out var item), Is.True, slot);
                Assert.That(item, Is.EqualTo(spear));
            });
            await Tap(function);
            await Server.WaitAssertion(() =>
                Assert.That(SEntMan.System<SharedHandsSystem>().GetActiveItem(hero), Is.EqualTo(spear)));
        }

        // Clicking an empty off hand selects it. Clicking the occupied one transfers its item.
        await Tap(CFKeyFunctions.CFOtherHand);
        await Server.WaitAssertion(() =>
            Assert.That(SEntMan.System<SharedHandsSystem>().GetActiveItem(hero), Is.Null));
        await Tap(CFKeyFunctions.CFOtherHand);
        await Server.WaitAssertion(() =>
            Assert.That(SEntMan.System<SharedHandsSystem>().GetActiveItem(hero), Is.EqualTo(spear)));
    }

    [Test]
    public async Task ControlsSearchAndEquipmentBindings()
    {
        await Client.WaitAssertion(() =>
        {
            var tab = new KeyRebindTab();
            var search = tab.FindControl<LineEdit>("BindSearch");
            var groups = tab.FindControl<BoxContainer>("KeybindsContainer");
            var equipment = groups.Children.OfType<BoxContainer>().First();
            Assert.That(equipment.Visible, Is.False);
            search.SetText("HOLSTER", invokeEvent: true);
            Assert.That(equipment.Visible, Is.True);
            Assert.That(equipment.Children.Count(row => row.Visible), Is.EqualTo(3));
            search.SetText("no matching action 97851", invokeEvent: true);
            Assert.That(tab.FindControl<Label>("NoMatches").Visible, Is.True);
            search.SetText(string.Empty, invokeEvent: true);
            Assert.That(equipment.Visible, Is.False);
            Assert.That(tab.FindControl<Label>("NoMatches").Visible, Is.False);
            tab.FilterByKey(Keyboard.Key.F);
            Assert.That(equipment.Children.Count(row => row.Visible), Is.EqualTo(1));
            tab.FilterByKey(Keyboard.Key.Alt);
            Assert.That(equipment.Children.Count(row => row.Visible), Is.EqualTo(4));
            tab.FilterByKey(null);
            Assert.That(equipment.Visible, Is.False);

            var input = Client.ResolveDependency<IInputManager>();
            foreach (var (function, key) in new[]
                     {
                         (CFKeyFunctions.CFHolsterBelt, Keyboard.Key.F),
                         (CFKeyFunctions.CFHolsterBack, Keyboard.Key.G),
                         (CFKeyFunctions.CFHolsterNeck, Keyboard.Key.R),
                         (CFKeyFunctions.CFOtherHand, Keyboard.Key.X),
                     })
            {
                Assert.That(input.GetKeyBindings(function).Any(b => b.BaseKey == key && b.Mod1 == Keyboard.Key.Alt),
                    Is.True, function.FunctionName);
            }
        });
    }
}

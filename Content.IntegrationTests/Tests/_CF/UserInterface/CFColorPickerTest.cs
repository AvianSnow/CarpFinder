using System.Linq;
using Content.Client.CF.UserInterface.ColorPicker;
using Content.IntegrationTests.Fixtures;
using Content.Shared.CF;
using Robust.Client.UserInterface;
using Robust.Shared.Configuration;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests.CF.UserInterface;

/// <summary>
/// The colour picker of the Body tab: it keeps to what a colour allows, and its grid of saved colours is a
/// client setting every picker shares.
/// </summary>
[TestFixture]
[TestOf(typeof(CFColorPicker))]
public sealed class CFColorPickerTest : GameTest
{
    [Test]
    public async Task ASavedColourIsKeptAndSharedByEveryPicker()
    {
        var cfg = Client.ResolveDependency<IConfigurationManager>();
        var ui = Client.ResolveDependency<IUserInterfaceManager>();
        var old = cfg.GetCVar(CFCVars.ColorPickerSaved);

        await Client.WaitAssertion(() =>
        {
            cfg.SetCVar(CFCVars.ColorPickerSaved, "");
            var first = new CFColorPicker { Color = Color.Red };
            var second = new CFColorPicker { Color = Color.Blue };
            ui.RootControl.AddChild(first);
            ui.RootControl.AddChild(second);
            try
            {
                first.SaveTo(3);
                Assert.That(cfg.GetCVar(CFCVars.ColorPickerSaved), Is.EqualTo(",,,#FF0000"),
                    "The colour is in the setting, so it is still there next session.");

                var raised = 0;
                second.OnColorChanged += _ => raised++;
                second.Use(CFSavedColors.Read(cfg)[3]!.Value);
                Assert.That(second.Color.ToHexNoAlpha(), Is.EqualTo("#FF0000"), "Another picker uses what the first saved.");
                Assert.That(raised, Is.EqualTo(1), "Using a saved colour counts as the player's pick.");

                second.ClearSlot(3);
                Assert.That(cfg.GetCVar(CFCVars.ColorPickerSaved), Is.Empty);
            }
            finally
            {
                first.Orphan();
                second.Orphan();
                cfg.SetCVar(CFCVars.ColorPickerSaved, old);
            }
        });
    }

    [Test]
    public async Task ThePickerKeepsToWhatTheColourAllows()
    {
        await Client.WaitAssertion(() =>
        {
            // Only greys, as a stand-in for a species' skin range.
            static Color Grey(Color color)
            {
                var value = Color.ToHsv(color).Z;
                return new Color(value, value, value, color.A);
            }

            var raised = 0;
            var last = Color.White;
            var picker = new CFColorPicker { Constrain = Grey, Color = Color.Red };
            picker.OnColorChanged += color =>
            {
                raised++;
                last = color;
            };

            Assert.That(picker.Color.ToHexNoAlpha(), Is.EqualTo("#FFFFFF"), "A colour set from outside is brought into range.");
            Assert.That(raised, Is.Zero, "Setting the colour is not the player picking one.");
            Assert.That(picker.IsAllowed(Color.Red), Is.False);
            Assert.That(picker.IsAllowed(Color.Gray), Is.True);

            picker.SetSaturationValue(1f, 0.5f);
            Assert.That(raised, Is.EqualTo(1));
            Assert.That(last.R, Is.EqualTo(last.G).Within(0.01f).And.EqualTo(last.B).Within(0.01f),
                "What the player drags to is brought into range before anyone hears of it.");
        });
    }
}

/// <summary>
/// How the saved colours are written into their setting.
/// </summary>
[TestFixture]
[TestOf(typeof(CFSavedColors))]
public sealed class CFSavedColorsTest
{
    [Test]
    public void SlotsSurviveTheSetting()
    {
        var slots = CFSavedColors.Parse("#FF0000,,nonsense,#00ff00");
        Assert.That(slots, Has.Length.EqualTo(CFSavedColors.Capacity));
        Assert.That(slots[0], Is.EqualTo(Color.Red));
        Assert.That(slots[1], Is.Null);
        Assert.That(slots[2], Is.Null, "What is not a colour is an empty slot.");
        Assert.That(slots[3]!.Value.ToHexNoAlpha(), Is.EqualTo("#00FF00"));
        Assert.That(slots.Skip(4), Is.All.Null);

        Assert.That(CFSavedColors.Format(slots), Is.EqualTo("#FF0000,,,#00FF00"));
        Assert.That(CFSavedColors.Format(CFSavedColors.Parse("")), Is.Empty);

        var tooMany = string.Join(",", Enumerable.Repeat("#FFFFFF", CFSavedColors.Capacity + 5));
        Assert.That(CFSavedColors.Parse(tooMany), Has.Length.EqualTo(CFSavedColors.Capacity));
    }
}

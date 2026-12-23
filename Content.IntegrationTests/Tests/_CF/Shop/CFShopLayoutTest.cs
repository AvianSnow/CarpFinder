using System.Collections.Generic;
using System.Numerics;
using Content.Client.CF.Shop;
using Content.IntegrationTests.Fixtures;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests.CF.Shop;

[TestFixture]
[TestOf(typeof(CFShopView))]
public sealed class CFShopLayoutTest : GameTest
{
    private static readonly EntProtoId Toolkit = "CFAlchemistsToolkit";

    [Test]
    public async Task ExpandingToolkitKeepsPurchaseControlsInPlace()
    {
        await Client.WaitAssertion(() =>
        {
            var proto = Client.ProtoMan.Index<EntityPrototype>(Toolkit);
            var item = CFShopView.ToListing(proto, factory: Client.ResolveDependency<IComponentFactory>());

            Control MakeRow(bool open)
            {
                var expanded = new HashSet<string>();
                if (open)
                    expanded.Add(item.Id);
                return CFShopView.WithDetails(new Control { SetWidth = 40 },
                    new Label { Text = item.Name, ClipText = true, MinWidth = 120, HorizontalExpand = true },
                    item, item.Description, false, expanded, 4,
                    new Label { SetWidth = 80 }, new LineEdit { SetWidth = 60 }, new Button { SetWidth = 70 });
            }

            var closed = MakeRow(false);
            var open = MakeRow(true);
            foreach (var width in new[] { 1024, 600, 1400 })
            {
                foreach (var row in new[] { closed, open })
                {
                    row.Measure(new Vector2(width, float.PositiveInfinity));
                    row.Arrange(UIBox2.FromDimensions(Vector2.Zero, new Vector2(width, row.DesiredSize.Y)));
                }

                Assert.That(open.Height, Is.GreaterThan(closed.Height));
                for (var i = 2; i < open.ChildCount; i++)
                {
                    var cell = open.GetChild(i);
                    Assert.That(cell.Position, Is.EqualTo(closed.GetChild(i).Position));
                    Assert.That(cell.Width, Is.EqualTo(closed.GetChild(i).Width));
                    Assert.That(cell.Position.X + cell.Width, Is.LessThanOrEqualTo(open.Width + 0.01f));
                }

                var column = open.GetChild(2);
                var panel = (PanelContainer) column.GetChild(1);
                Assert.That(panel.Width, Is.EqualTo(column.GetChild(0).Width));
                Assert.That(panel.Position.Y, Is.GreaterThanOrEqualTo(column.GetChild(0).Height));
                Assert.That(panel.GetChild(0).DesiredSize.X, Is.LessThanOrEqualTo(panel.Width));
            }
        });
    }
}

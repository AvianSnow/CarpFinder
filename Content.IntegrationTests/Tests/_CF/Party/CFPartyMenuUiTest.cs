using System.Numerics;
using Content.Client.CF.Party;
using Content.IntegrationTests.Fixtures;
using Content.Shared.CF.Party;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests.CF.Party;

/// <summary>A member's Remove button stays whole and inside its card, however long the name or narrow the window.</summary>
[TestFixture]
[TestOf(typeof(CFPartyMemberRow))]
public sealed class CFPartyMenuUiTest : GameTest
{
    public override PoolSettings PoolSettings => new() { Connected = true };

    [Test]
    public async Task TheRemoveButtonStaysInsideTheRow()
    {
        await Client.WaitAssertion(() =>
        {
            foreach (var width in new[] { 900f, 460f, 380f })
            {
                // A new row for each width: a control only measures again on a real frame (ss14rules.md).
                var row = new CFPartyMemberRow();
                row.Show(new CFPartyMemberState
                {
                    Entity = NetEntity.Invalid,
                    Name = "Maximilian Thunderhammer-Brightwater the Elder of the Northern Reaches",
                    Info = "Level 5 Swashbuckler",
                    Status = CFPartyStatus.Dying,
                    IsLeader = true,
                }, true);

                row.Measure(new Vector2(width, 4000f));
                row.Arrange(UIBox2.FromDimensions(Vector2.Zero, new Vector2(width, row.DesiredSize.Y)));

                var button = row.RemoveButton;
                var right = button.GlobalPosition.X - row.GlobalPosition.X + button.Width;
                Assert.Multiple(() =>
                {
                    Assert.That(row.DesiredSize.X, Is.LessThanOrEqualTo(width + 0.5f),
                        $"At {width} wide the row asks for no more than it is given.");
                    Assert.That(button.Width, Is.GreaterThanOrEqualTo(80f - 0.5f),
                        $"At {width} wide the button keeps its width.");
                    Assert.That(right, Is.LessThanOrEqualTo(width + 0.5f),
                        $"At {width} wide the button is inside the row.");
                    Assert.That(row.NameLabel.Width, Is.GreaterThan(0f), $"At {width} wide the name has room.");
                    Assert.That(row.RemoveButton.Visible, Is.True);
                    Assert.That(row.LeaderLabel.Visible, Is.True, "The leader is marked.");
                });
            }

            var alone = new CFPartyMemberRow();
            alone.Show(new CFPartyMemberState { Name = "Solo", IsSelf = true }, false);
            Assert.That(alone.RemoveButton.Visible, Is.False, "With no party there is nothing to leave.");
        });
    }
}

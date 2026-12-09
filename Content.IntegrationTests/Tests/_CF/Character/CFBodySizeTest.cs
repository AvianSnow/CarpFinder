using Content.IntegrationTests.Fixtures;
using Content.Server.CF.Character;
using Content.Shared.CF.Character;
using Content.Shared.CF.Preferences;
using Content.Shared.Preferences;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests.CF.Character;

/// <summary>
/// How big a character is drawn: a height and width within its PF2e size, kept so when it spawns.
/// </summary>
[TestFixture]
[TestOf(typeof(CFBodySize))]
public sealed class CFBodySizeMathTest
{
    [Test]
    public void TheSizesDoNotOverlap()
    {
        var sizes = new[] { CFSize.Tiny, CFSize.Small, CFSize.Medium, CFSize.Large };
        for (var i = 1; i < sizes.Length; i++)
        {
            var smaller = CFBodySize.For(sizes[i - 1]);
            var larger = CFBodySize.For(sizes[i]);
            Assert.That(smaller.MaxHeight, Is.LessThan(larger.MinHeight), $"{sizes[i - 1]} stays below {sizes[i]}.");
        }
    }

    [Test]
    public void ZeroIsTheMiddleAndTheRestIsClamped()
    {
        var small = CFBodySize.For(CFSize.Small);
        Assert.That(CFBodySize.Clamp(CFSize.Small, 0f, 0f), Is.EqualTo((small.Middle, 1f)));
        Assert.That(CFBodySize.Clamp(CFSize.Small, 2f, 3f), Is.EqualTo((small.MaxHeight, CFBodySize.MaxWidth)));
        Assert.That(CFBodySize.Clamp(CFSize.Small, 0.1f, 0.1f), Is.EqualTo((small.MinHeight, CFBodySize.MinWidth)));
    }

    [Test]
    public void CentimetresAndKilogramsGoBothWays()
    {
        var medium = CFBodySize.For(CFSize.Medium);
        Assert.That(CFBodySize.Centimetres(CFSize.Medium, medium.Middle), Is.EqualTo(medium.StandardCm).Within(0.01f));
        Assert.That(CFBodySize.Kilograms(CFSize.Medium, medium.Middle, 1f), Is.EqualTo(medium.StandardKg).Within(0.01f));

        var height = CFBodySize.HeightFromCentimetres(CFSize.Medium, 180f);
        Assert.That(CFBodySize.Centimetres(CFSize.Medium, height), Is.EqualTo(180f).Within(0.01f));
        var width = CFBodySize.WidthFromKilograms(CFSize.Medium, height, 80f);
        Assert.That(CFBodySize.Kilograms(CFSize.Medium, height, width), Is.EqualTo(80f).Within(0.01f));
    }
}

[TestFixture]
[TestOf(typeof(CFBodySizeComponent))]
public sealed class CFBodySizeTest : GameTest
{
    private static readonly Box2i Footprint = new(-1, -1, 2, 2);

    public override PoolSettings PoolSettings => new() { Connected = false };

    [Test]
    public async Task ASpawnedCharacterIsKeptWithinItsSize()
    {
        var map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            // A goblin is Small, so a client asking for a giant one gets the tallest Small body.
            var goblin = SEntMan.SpawnAttachedTo("MobHuman", map.Local(0, 0));
            var build = new CFCharacterBuildData { Height = 2f, Width = 0.5f };
            SEntMan.System<CFCharacterSpawnSystem>().ApplyBuild(goblin, HumanoidCharacterProfile.DefaultWithSpecies("CF-Goblin").WithCFBuild(build));

            var size = SEntMan.GetComponent<CFBodySizeComponent>(goblin);
            Assert.That(size.Height, Is.EqualTo(CFBodySize.For(CFSize.Small).MaxHeight));
            Assert.That(size.Width, Is.EqualTo(CFBodySize.MinWidth));

            // An untouched human is the middle of Medium.
            var human = SEntMan.SpawnAttachedTo("MobHuman", map.Local(1, 0));
            SEntMan.System<CFCharacterSpawnSystem>().ApplyBuild(human, HumanoidCharacterProfile.DefaultWithSpecies("Human").WithCFBuild(new CFCharacterBuildData()));
            Assert.That(SEntMan.GetComponent<CFBodySizeComponent>(human).Height, Is.EqualTo(CFBodySize.For(CFSize.Medium).Middle));
        });
    }
}

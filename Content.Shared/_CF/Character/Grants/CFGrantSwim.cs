using Content.Shared.CF.Terrain;
using Robust.Shared.Prototypes;

namespace Content.Shared.CF.Character.Grants;

/// <summary>A swim Speed, the ability to breathe water, or the ability to cross a calm surface.</summary>
public sealed partial class CFGrantSwim : CFGrant
{
    [DataField]
    public int Feet;

    [DataField] public int Bonus;
    [DataField] public bool RiverSwimmer;
    [DataField] public bool ConvergentTides;
    [DataField] public bool MarshRunner;
    [DataField] public bool Murkeyed;

    [DataField]
    public ProtoId<CFHeritagePrototype>? Heritage;

    [DataField]
    public int HeritageFeet;

    [DataField]
    public bool UnderwaterMarauder;

    [DataField]
    public bool MarinersFire;

    [DataField] public bool DivingArmor;
    [DataField] public bool AquaticWarrior;
    [DataField] public bool StudentOfWater;
    [DataField] public bool WaterSprint;

    [DataField]
    public bool WaterBreathing;

    [DataField]
    public bool WalkOnWater;

    [DataField]
    public int BreathMultiplier = 1;

    public override void Apply(IEntityManager entities, CFGrantArgs args)
    {
        var walker = entities.EnsureComponent<CFTerrainWalkerComponent>(args.Mob);
        var speed = Feet;
        if (Heritage != null && entities.TryGetComponent(args.Mob, out CFExperienceComponent? xp)
            && xp.Build?.Heritage == Heritage)
            speed = HeritageFeet;

        walker.SwimFeet = Math.Max(walker.SwimFeet, speed);
        walker.SwimBonus = Math.Max(walker.SwimBonus, Bonus);
        walker.RiverSwimmer |= RiverSwimmer;
        walker.ConvergentTides |= ConvergentTides;
        walker.MarshRunner |= MarshRunner;
        walker.Murkeyed |= Murkeyed;
        walker.UnderwaterMarauder |= UnderwaterMarauder;
        walker.MarinersFire |= MarinersFire;
        walker.DivingArmor |= DivingArmor;
        walker.AquaticWarrior |= AquaticWarrior;
        walker.StudentOfWater |= StudentOfWater;
        walker.WaterSprint |= WaterSprint;
        walker.WaterBreathing |= WaterBreathing;
        walker.WalkOnWater |= WalkOnWater;
        walker.BreathMultiplier = Math.Max(walker.BreathMultiplier, BreathMultiplier);
        entities.Dirty(args.Mob, walker);
        entities.System<CFTerrainSystem>().Recheck(args.Mob);
    }
}

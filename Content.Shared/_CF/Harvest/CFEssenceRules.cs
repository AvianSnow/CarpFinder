using System.Linq;
using Content.Shared.CF.Traits;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.FixedPoint;
using Robust.Shared.Prototypes;

namespace Content.Shared.CF.Harvest;

/// <summary>
/// What a monster's parts refine into: an essence by its traits, then by what its attacks deal, else vital essence.
/// Every unit is worth 10 copper, and aether 100, so the reagents are worth what the parts were.
/// </summary>
public static class CFEssenceRules
{
    public const int CopperPerUnit = 10;
    public const int CopperPerAether = 100;

    /// <summary>Monsters of this level and up also give aether, the catalyst stronger brews need.</summary>
    public const int AetherLevel = 3;

    private const float AetherShare = 0.4f;

    /// <summary>The share of the rest that is the essence itself. The base elements it comes with split what is left.</summary>
    private const float EssenceShare = 0.8f;

    public static readonly ProtoId<ReagentPrototype> Aether = "CFAetherCatalyst";

    private static readonly Essence Vital = new("CFVitalEssence");
    private static readonly Essence Pyro = new("CFPyroExtract", "Sulfur", "Phosphorus");
    private static readonly Essence Cryo = new("CFCryoExtract", "Hydrogen");
    private static readonly Essence Voltaic = new("CFVoltaicSalts", "Mercury");
    private static readonly Essence Acid = new("CFAcid", "Sulfur");
    private static readonly Essence Poison = new("CFPoison", "Carbon");
    private static readonly Essence Shadow = new("CFShadowSuspension", "Mercury");
    private static readonly Essence Stone = new("CFStoneSuspension", "Carbon");

    /// <summary>First match wins: an energy says more about a creature than its kind does.</summary>
    private static readonly (string Trait, Essence Essence)[] ByTrait =
    {
        ("Fire", Pyro), ("Cold", Cryo), ("Electricity", Voltaic), ("Acid", Acid), ("Poison", Poison),
        ("Undead", Shadow), ("Shadow", Shadow), ("Aberration", Shadow),
        ("Ooze", Acid), ("Fungus", Poison), ("Water", Cryo), ("Air", Voltaic),
        ("Earth", Stone), ("Construct", Stone), ("Metal", Stone),
        ("Plant", Vital), ("Fey", Vital), ("Celestial", Vital),
    };

    private static readonly Dictionary<string, Essence> ByAttack = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Fire"] = Pyro, ["Cold"] = Cryo, ["Electricity"] = Voltaic, ["Acid"] = Acid, ["Poison"] = Poison, ["Void"] = Shadow,
    };

    public static Dictionary<ProtoId<ReagentPrototype>, FixedPoint2> Yields(
        IReadOnlySet<ProtoId<CFTraitPrototype>> traits,
        IEnumerable<string> attackTypes,
        int level,
        int copper)
    {
        var essence = Find(traits, attackTypes);
        var yields = new Dictionary<ProtoId<ReagentPrototype>, FixedPoint2>();
        var left = (float) copper;
        if (level >= AetherLevel)
        {
            Add(yields, Aether, left * AetherShare / CopperPerAether);
            left *= 1f - AetherShare;
        }

        var units = left / CopperPerUnit;
        var main = essence.Elements.Length == 0 ? units : units * EssenceShare;
        Add(yields, essence.Main, main);
        foreach (var element in essence.Elements)
        {
            Add(yields, element, (units - main) / essence.Elements.Length);
        }

        return yields;
    }

    private static Essence Find(IReadOnlySet<ProtoId<CFTraitPrototype>> traits, IEnumerable<string> attackTypes)
    {
        foreach (var (trait, essence) in ByTrait)
        {
            if (traits.Contains(trait))
                return essence;
        }

        // A dragon that breathes nothing we can tell from its traits or attacks is a fire-breather.
        return attackTypes.Where(ByAttack.ContainsKey).Select(t => ByAttack[t]).FirstOrDefault()
               ?? (traits.Contains("Dragon") ? Pyro : Vital);
    }

    private static void Add(Dictionary<ProtoId<ReagentPrototype>, FixedPoint2> yields, ProtoId<ReagentPrototype> reagent, float units)
    {
        // To a tenth, rounded down, so nobody reads 13.44 units.
        var amount = FixedPoint2.New(MathF.Floor(units * 10f) / 10f);
        if (amount > FixedPoint2.Zero)
            yields[reagent] = amount;
    }

    private sealed class Essence(string main, params string[] elements)
    {
        public readonly ProtoId<ReagentPrototype> Main = main;
        public readonly string[] Elements = elements;
    }
}

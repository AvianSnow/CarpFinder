using Content.Shared.CF.Character;

namespace Content.Shared.CF.Companions;

/// <summary>Changes to the young pet's printed numbers. Each stage already includes the previous one.</summary>
public readonly record struct CFCompanionGrowth(bool Mature, bool Nimble = false, bool Savage = false)
{
    public bool Advanced => Nimble || Savage;
    public int Constitution => Advanced ? 2 : Mature ? 1 : 0;
    public int Wisdom => Constitution;
    public int Dexterity => Constitution + (Nimble ? 1 : 0);
    public int Strength => Constitution + (Savage ? 1 : 0);
    public int ExtraDamage => Savage ? 3 : Nimble ? 2 : 0;

    public static CFCompanionGrowth For(CFPetPrototype pet, CFCharacterBuildData build)
    {
        if (!CFPetMath.IsMature(pet, build))
            return new CFCompanionGrowth(CFPetMath.IsAdvancedConstruct(pet, build));

        var feat = build.Class?.Id switch
        {
            "Druid" => "CFIncredibleCompanionDruid",
            "Ranger" => "CFIncredibleCompanionRanger",
            "Champion" => "CFImposingDestrier",
            "Commander" => "CFBattleHardenedCompanion",
            _ => null,
        };
        if (feat != null)
        {
            var start = build.Class?.Id == "Druid" ? 8 : 10;
            for (var level = start; level <= Math.Min(build.Level, CFExperienceComponent.MaxLevel); level += 2)
            {
                if (CFLevelUp.Pick(build, CFLevelSlot.ClassFeat, level) != feat)
                    continue;

                var pick = build.OptionPicks.Find(p => p.Source == feat && p.Slot == 0)?.Value;
                return new CFCompanionGrowth(true, pick == "pick:CompanionNimble", pick == "pick:CompanionSavage");
            }
        }

        return new CFCompanionGrowth(true);
    }
}

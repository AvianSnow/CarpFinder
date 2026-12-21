using Content.Shared.CF.Scent;

namespace Content.Shared.CF.Character;

public sealed partial class CFCharacterFeatureSystem
{
    /// <summary>Read the pet sheet once when the companion or familiar spawns.</summary>
    public void GrantPetSenses(EntityUid pet, IReadOnlyList<string> senses)
    {
        foreach (var sense in senses)
        {
            if (sense == "blood scent")
            {
                var shark = EnsureComp<CFSensesComponent>(pet);
                shark.BloodScent = true;
                Dirty(pet, shark);
                continue;
            }

            if (sense is "low-light vision" or "darkvision")
            {
                GrantSense(pet, sense == "darkvision" ? CFSense.Darkvision : CFSense.LowLightVision);
                continue;
            }

            // Ranged entries are written as "scent (imprecise, 30 feet)" on the pet sheet.
            var start = sense.IndexOf(" (", StringComparison.Ordinal);
            var comma = sense.IndexOf(", ", StringComparison.Ordinal);
            var units = sense.IndexOf(" feet)", StringComparison.Ordinal);
            if (start < 0 || comma <= start + 2 || units <= comma + 2
                || !int.TryParse(sense[(comma + 2)..units], out var feet) || feet <= 0)
                continue;

            var precise = sense[(start + 2)..comma] == "precise";
            var state = EnsureComp<CFSensesComponent>(pet);
            switch (sense[..start])
            {
                case "echolocation":
                    if (precise)
                        state.EcholocationFeet = Math.Max(state.EcholocationFeet, feet);
                    else
                        state.ImpreciseEchoFeet = Math.Max(state.ImpreciseEchoFeet, feet);
                    break;
                case "foe scent":
                    state.FoeScentFeet = Math.Max(state.FoeScentFeet, feet);
                    EnsureComp<CFSmellerComponent>(pet);
                    break;
                case "scent" when precise:
                    state.PreciseScentFeet = Math.Max(state.PreciseScentFeet, feet);
                    EnsureComp<CFSmellerComponent>(pet);
                    break;
                case "scent":
                    GrantSense(pet, CFSense.Scent, feet);
                    break;
                case "tremorsense":
                case "motion sense":
                    GrantSense(pet, CFSense.Tremorsense, feet);
                    break;
            }
            Dirty(pet, state);
        }
    }
}

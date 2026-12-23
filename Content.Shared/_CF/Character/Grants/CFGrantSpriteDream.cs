namespace Content.Shared.CF.Character.Grants;

public enum CFSpriteDream : byte
{
    CharmedSleep,
    ObjectReading,
}

/// <summary>Passive abilities triggered by falling asleep or examining a nearby object.</summary>
public sealed partial class CFGrantSpriteDream : CFGrant
{
    [DataField(required: true)]
    public CFSpriteDream Ability;

    public override void Apply(IEntityManager entities, CFGrantArgs args)
    {
        entities.System<CFCharacterFeatureSystem>().GrantDream(args.Mob, args.Source, Ability);
    }
}

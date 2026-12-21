using Content.Shared.CF.Character;
using Content.Shared.DoAfter;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared.CF.Spells;

[Serializable, NetSerializable]
public sealed partial class CFReadSpellPageEvent : SimpleDoAfterEvent;

[Serializable, NetSerializable]
public sealed partial class CFLearnSpellEvent : SimpleDoAfterEvent
{
    public string Entry = string.Empty;
    public ProtoId<CFSpellPrototype> Spell;
    public int Price;
}

[Serializable, NetSerializable]
public sealed partial class CFScribeSpellEvent : SimpleDoAfterEvent
{
    public string Entry = string.Empty;
    public ProtoId<CFSpellPrototype> Spell;
}

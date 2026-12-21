using Content.Shared.DoAfter;
using Robust.Shared.Serialization;

namespace Content.Shared.CF.Spells;

[Serializable, NetSerializable]
public sealed partial class CFReadSpellPageEvent : SimpleDoAfterEvent;

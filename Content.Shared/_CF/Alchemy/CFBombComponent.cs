using Content.Shared.CF.DamageTypes;
using Content.Shared.CF.Effects;
using Robust.Shared.Prototypes;

namespace Content.Shared.CF.Alchemy;

/// <summary>
/// An alchemical bomb: a thrown weapon (<c>CFWeapon</c> with the thrown trait) that breaks on its Strike. On a
/// failure, a success or a critical success every creature within 5 feet of the target takes <see cref="Splash"/>
/// damage of the bomb's type; on a hit the target also takes <see cref="Persistent"/> persistent damage and is
/// off-guard for <see cref="OffGuardSeconds"/>. A critical failure splashes nobody. A throw that comes down on the
/// floor splashes round where it breaks. What it spills, every time, is its <see cref="CFShatterComponent"/>.
/// </summary>
[RegisterComponent]
public sealed partial class CFBombComponent : Component
{
    /// <summary>Splash damage, of the weapon's damage type.</summary>
    [DataField]
    public int Splash = 1;

    /// <summary>Flat persistent damage on a hit. A critical hit doubles it, and the dice below.</summary>
    [DataField]
    public int Persistent;

    [DataField]
    public int PersistentDice;

    [DataField]
    public int PersistentDie = 6;

    /// <summary>The persistent damage's type. The weapon's own when unset.</summary>
    [DataField]
    public ProtoId<CFDamageTypePrototype>? PersistentType;

    /// <summary>On a hit, the target is off-guard this long (bottled lightning).</summary>
    [DataField]
    public float OffGuardSeconds;

    /// <summary>What else a hit does to the target (a frost vial's cold, a dread ampoule's fear).</summary>
    [DataField]
    public List<CFEffect> OnHit = new();

    /// <summary>In place of <see cref="OnHit"/> on a critical hit. Empty means the same.</summary>
    [DataField]
    public List<CFEffect> OnCritical = new();
}

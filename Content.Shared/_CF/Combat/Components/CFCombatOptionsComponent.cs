using Content.Shared.CF.Classes;
using Robust.Shared.GameStates;

namespace Content.Shared.CF.Combat;

/// <summary>
/// Class features and chosen feats that change a Strike. Granted at spawn.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class CFCombatOptionsComponent : Component
{
    [DataField, AutoNetworkedField]
    public bool SneakAttack;

    /// <summary>Finesse melee Strikes may add Dexterity to damage instead of Strength (the Thief racket).</summary>
    [DataField, AutoNetworkedField]
    public bool FinesseDexterity;

    /// <summary>Sneak Attack works with any weapon within the die limits (Ruffian).</summary>
    [DataField, AutoNetworkedField]
    public bool AnyWeaponSneak;

    /// <summary>The first hit on your prey each turn deals 1d8 precision (Precision edge).</summary>
    [DataField, AutoNetworkedField]
    public bool PreyPrecision;

    /// <summary>Multiple attack penalty is smaller against your prey (Flurry edge).</summary>
    [DataField, AutoNetworkedField]
    public bool PreyFlurry;

    /// <summary>+1 circumstance AC against your prey (Outwit edge).</summary>
    [DataField, AutoNetworkedField]
    public bool PreyOutwit;

    /// <summary>Frightened is 1 lower whenever you gain it.</summary>
    [DataField, AutoNetworkedField]
    public bool Bravery;

    /// <summary>Not off-guard to flanking creatures of your level or lower.</summary>
    [DataField, AutoNetworkedField]
    public bool DenyAdvantage;

    /// <summary>Frightened creatures are off-guard to you.</summary>
    [DataField, AutoNetworkedField]
    public bool DreadStriker;

    /// <summary>A critical hit that deals damage frightens the target.</summary>
    [DataField, AutoNetworkedField]
    public bool BrutalBeating;

    /// <summary>A critical hit that deals damage leaves the target off-guard to you.</summary>
    [DataField, AutoNetworkedField]
    public bool UnbalancingBlow;

    /// <summary>Range increments are doubled.</summary>
    [DataField, AutoNetworkedField]
    public bool FarShot;

    /// <summary>Thrown range increments are 10 feet longer.</summary>
    [DataField, AutoNetworkedField]
    public bool StrongArm;

    /// <summary>Walking out of reach needs no action (Mobility).</summary>
    [DataField, AutoNetworkedField]
    public bool FreeStep;

    /// <summary>A successful Grapple also deals the grappler's Strength modifier in bludgeoning damage.</summary>
    [DataField, AutoNetworkedField]
    public bool CrushingGrab;

    /// <summary>Crossbow Strikes deal 2 extra precision damage.</summary>
    [DataField, AutoNetworkedField]
    public bool SlingerPrecision;

    /// <summary>A successful Shove also deals the shover's Strength modifier in bludgeoning damage.</summary>
    [DataField, AutoNetworkedField]
    public bool PunishingShove;

    /// <summary>A simple weapon's damage die is one step larger.</summary>
    [DataField, AutoNetworkedField]
    public bool HumbleStrikes;

    /// <summary>
    /// Bespell Strikes and the like: after casting a spell, the next Strike that hits deals one die of this size more.
    /// 0 means the character has no such feat.
    /// </summary>
    [DataField]
    public int BespellDie;

    /// <summary>The damage type of <see cref="BespellDie"/>.</summary>
    [DataField]
    public string BespellType = "Force";

    /// <summary>A cantrip sets it off too, as Psi Strikes allows.</summary>
    [DataField]
    public bool BespellCantrips;

    /// <summary>A spell has been cast, and the next Strike before this time gets <see cref="BespellDie"/>.</summary>
    [DataField]
    public TimeSpan BespellUntil;

    /// <summary>A creature identified with Recall Knowledge is off-guard to this one: 6 seconds, or a minute on a critical success (Mastermind).</summary>
    [DataField]
    public bool MastermindRecall;

    /// <summary>Hunt Prey comes with a free Recall Knowledge about the prey (Monster Hunter).</summary>
    [DataField]
    public bool MonsterHunter;

    [DataField]
    public bool MasterMonsterHunter;

    [DataField]
    public bool MonsterWarden;

    /// <summary>A Guardian clears a line of fire for their allies.</summary>
    [DataField, AutoNetworkedField]
    public bool PhalanxFormation;

    [DataField, AutoNetworkedField]
    public bool QuickDisguise;

    [DataField, AutoNetworkedField]
    public bool MagicalShorthand;

    /// <summary>Improved Religion checks for sacred writings and tenets of faith.</summary>
    [DataField]
    public bool StudentOfTheCanon;

    [DataField, AutoNetworkedField]
    public bool QuickIdentification;

    [DataField, AutoNetworkedField]
    public bool AssuredIdentification;

    [DataField, AutoNetworkedField]
    public bool Songbird;

    [DataField, AutoNetworkedField]
    public bool LengthyDiversion;

    [DataField, AutoNetworkedField]
    public bool ImpressivePerformance;

    [DataField, AutoNetworkedField]
    public bool Hobnobber;

    [DataField, AutoNetworkedField]
    public bool CharmingLiar;

    [DataField, AutoNetworkedField]
    public bool LastingCoercion;

    [DataField, AutoNetworkedField]
    public bool CooperativeNature;

    [DataField, AutoNetworkedField]
    public bool HaughtyObstinacy;

    [DataField, AutoNetworkedField]
    public bool SenseAllies;

    [DataField, AutoNetworkedField]
    public bool VulpineScamper;

    [DataField, AutoNetworkedField]
    public bool QuickCoercion;

    [DataField, AutoNetworkedField]
    public bool GroupCoercion;

    [DataField, AutoNetworkedField]
    public bool GroupImpression;

    [DataField, AutoNetworkedField]
    public bool GladHand;

    [DataField]
    public bool LieToMe;

    // General skill feats, each read by the action it changes.
    [DataField]
    public bool Streetwise;

    [DataField]
    public bool DubiousKnowledge;

    [DataField]
    public bool ExperiencedProfessional;

    [DataField]
    public bool CraftersAppraisal;

    [DataField]
    public bool ExperiencedTracker;

    [DataField]
    public bool CombatClimber;

    [DataField]
    public bool RiskySurgery;

    [DataField]
    public bool BargainHunter;

    [DataField]
    public bool RecognizeSpell;

    [DataField]
    public bool OddityIdentification;

    [DataField]
    public bool TrainAnimal;

    [DataField]
    public bool CourtlyGraces;

    [DataField]
    public bool ExperiencedSmuggler;
    [DataField, AutoNetworkedField] public bool ScoundrelsSurprise;
    [DataField, AutoNetworkedField] public bool AnthropomorphicShape;
    [DataField, AutoNetworkedField] public bool StormBorn;

    [DataField, AutoNetworkedField]
    public bool ForestCover;

    /// <summary>Devise a Stratagem comes with a free Recall Knowledge about the target (Known Weaknesses).</summary>
    [DataField]
    public bool KnownWeaknesses;

    /// <summary>What this creature summons is a thing of thought: it resists physical damage and is weak to force and mental (Thoughtform Summoning).</summary>
    [DataField]
    public bool ThoughtformSummoning;

    /// <summary>An enemy that fails its save against this creature's emotion spell is off-guard to it for 6 seconds (Emotional Push).</summary>
    [DataField]
    public bool EmotionalPush;

    /// <summary>Rages for free as a fight begins (Quick-Tempered). See <see cref="CFFightSystem"/>.</summary>
    [DataField]
    public bool QuickTempered;

    /// <summary>A creature that has not acted yet is off-guard to this one when it starts the fight (Surprise Attack).</summary>
    [DataField]
    public bool SurpriseAttack;

    /// <summary>A raised shield that gives +1 to AC, which is a buckler, gives +2 (Elegant Buckler).</summary>
    [DataField]
    public bool ElegantBuckler;

    /// <summary>A shield bash rolls a damage die one step larger (Shield Warfare).</summary>
    [DataField]
    public bool ShieldWarfare;

    /// <summary>Flurry of Blows that hurts its target may stun it (Stunning Blows).</summary>
    [DataField]
    public bool StunningBlows;

    /// <summary>A critical hit with a stored Devise a Stratagem roll that deals piercing or slashing damage also bleeds (Scalpel's Point).</summary>
    [DataField]
    public bool ScalpelsPoint;

    /// <summary>What a Gunslinger's way does as a fight begins.</summary>
    [DataField]
    public CFInitialDeed InitialDeed;

    /// <summary>One Shot, One Kill: the next firearm or crossbow Strike that hits deals 1d6 more.</summary>
    [DataField]
    public bool OneShotReady;

    /// <summary>Energy Shot: this many more firearm or crossbow Strikes deal 1 fire damage per weapon die.</summary>
    [DataField]
    public int EnergyShots;

    /// <summary>When a jammed firearm misfires, drop it and draw another weapon as a reaction (Instant Backup).</summary>
    [DataField]
    public bool InstantBackup;

    /// <summary>A crossbow reaches 10 feet further per increment, and once every 6 seconds deals 1 more per weapon die (Crossbow Crack Shot).</summary>
    [DataField]
    public bool CrossbowCrackShot;

    /// <summary>When Crossbow Crack Shot's extra damage is next ready.</summary>
    [DataField]
    public TimeSpan CrackShotAt;

    /// <summary>A hit with a one-handed firearm or crossbow on an enemy in reach leaves it off-guard to the next melee attack (Sword and Pistol).</summary>
    [DataField]
    public bool SwordAndPistol;

    /// <summary>A one-handed ranged weapon can be loaded with a one-handed weapon in the other hand (Dual-Weapon Reload).</summary>
    [DataField]
    public bool DualWeaponReload;

    /// <summary>A stored Devise a Stratagem roll can use Intelligence with a one-handed weapon of the club group too (Takedown Expert).</summary>
    [DataField]
    public bool TakedownExpert;

    /// <summary>A hit with a stored Devise a Stratagem roll leaves the target off-guard to the nearest ally (Shared Stratagem).</summary>
    [DataField]
    public bool SharedStratagem;

    /// <summary>An untrained skill adds the creature's level to Recall Knowledge (Keen Recollection).</summary>
    [DataField]
    public bool KeenRecollection;

    /// <summary>Battle Medicine restores the user's level more (Forensic Medicine).</summary>
    [DataField]
    public bool ForensicMedicine;

    /// <summary>Person of Interest: Devise a Stratagem against this creature costs nothing until <see cref="PersonOfInterestUntil"/>.</summary>
    [DataField]
    public EntityUid? PersonOfInterest;

    [DataField]
    public TimeSpan PersonOfInterestUntil;

    /// <summary>+4 circumstance to AC against reactions set off by this creature's movement (Guarded Movement).</summary>
    [DataField]
    public bool GuardedMovement;

    /// <summary>A Leap goes 5 feet further (Dancing Leaf).</summary>
    [DataField]
    public bool DancingLeaf;

    /// <summary>Shield Block against an enemy in reach also shoves it 5 feet away (Aggressive Block).</summary>
    [DataField, AutoNetworkedField]
    public bool AggressiveBlock;

    [DataField, AutoNetworkedField] public bool PowerfulShove;

    /// <summary>The deity's favored weapon, when it is a simple weapon, has a damage die one step larger.</summary>
    [DataField, AutoNetworkedField]
    public bool DeadlySimplicity;

    /// <summary>In medium or heavy armor, physical damage is reduced by 1 + half the creature's level.</summary>
    [DataField, AutoNetworkedField]
    public bool GuardianArmor;

    [DataField, AutoNetworkedField]
    public bool EverReady;

    [DataField, AutoNetworkedField]
    public bool ReactionTime;

    [DataField, AutoNetworkedField]
    public bool WeaponSpecialization;

    [DataField, AutoNetworkedField]
    public bool SpiritStriking;

    [DataField, AutoNetworkedField]
    public bool RunicOptimization;

    [DataField, AutoNetworkedField]
    public bool MasterOverdrive;


    /// <summary>Guardian reactions left until the next turn. Spend these before the ordinary reaction.</summary>
    [AutoNetworkedField]
    public int GuardianReactions;

    /// <summary>Strikes deal 2 extra damage per weapon die with an implement in hand.</summary>
    [DataField, AutoNetworkedField]
    public bool ImplementEmpowerment;

    /// <summary>Any one-handed weapon held counts as this creature's weapon implement.</summary>
    [DataField, AutoNetworkedField]
    public bool WeaponImplement;

    [DataField, AutoNetworkedField]
    public bool ShieldImplement;

    [DataField, AutoNetworkedField]
    public CFImplementKind? AdeptImplement;

    /// <summary>When this creature last cast a spell. Unleash Psyche needs a recent one.</summary>
    [DataField]
    public TimeSpan LastSpellCast;

    /// <summary>Unleash Psyche cannot be used again before this time.</summary>
    [DataField]
    public TimeSpan NextUnleash;

    /// <summary>Overdrive adds 1 more damage.</summary>
    [DataField, AutoNetworkedField]
    public bool ExpertOverdrive;

    /// <summary>A finisher that drops its target gives panache back.</summary>
    [DataField, AutoNetworkedField]
    public bool FinishingFollowThrough;

    /// <summary>A Strike using a stored Devise a Stratagem roll deals extra precision damage.</summary>
    [DataField, AutoNetworkedField]
    public bool StrategicStrike;

    /// <summary>Spells cast from a slot add their rank to damage and healing.</summary>
    [DataField, AutoNetworkedField]
    public bool SorcerousPotency;

    /// <summary>Successful Grapples, Shoves, Disarms and Repositions give panache (Gymnast style).</summary>
    [DataField, AutoNetworkedField]
    public bool PanacheManeuvers;

    /// <summary>Panache from a successful Disarm, whatever the style (Disarming Flair).</summary>
    [DataField]
    public bool PanacheDisarm;

    /// <summary>Panache from a successful Create a Diversion (the Fencer style).</summary>
    [DataField]
    public bool PanacheDiversion;

    [DataField, AutoNetworkedField]
    public bool Battledancer;

    [DataField, AutoNetworkedField]
    public bool WitPanache;

    [DataField, AutoNetworkedField]
    public bool RascalPanache;

    [DataField, AutoNetworkedField]
    public bool FocusedFascination;

    /// <summary>Precise Strike also counts for thrown weapon Strikes (Flying Blade).</summary>
    [DataField]
    public bool FlyingBlade;

    /// <summary>Who this creature's reaction marked for extra damage. Only the server reads these.</summary>
    [DataField]
    public EntityUid? MarkedTarget;

    [DataField]
    public int MarkedDamage;

    /// <summary>One die of this size is also added to Strikes against <see cref="MarkedTarget"/>.</summary>
    [DataField]
    public int MarkedDamageDie;

    [DataField]
    public TimeSpan MarkedUntil;

    /// <summary>Walking out of reach needs no action while your shield is raised (Shielded Stride).</summary>
    [DataField, AutoNetworkedField]
    public bool FreeStepWithShield;

    /// <summary>The heal spell rolls d10s instead of d8s.</summary>
    [DataField, AutoNetworkedField]
    public bool HealingHands;

    /// <summary>The harm spell rolls d10s instead of d8s.</summary>
    [DataField, AutoNetworkedField]
    public bool HarmingHands;

    /// <summary>Frightened eases by 2 each turn instead of 1 (Dwarven Doughtiness).</summary>
    [DataField, AutoNetworkedField]
    public bool ShakesOffFear;

    /// <summary>Worn armor does not reduce Speed (Unburdened Iron).</summary>
    [DataField, AutoNetworkedField]
    public bool IgnoresArmorSpeed;

    [DataField, AutoNetworkedField]
    public bool CanRage;

    [DataField, AutoNetworkedField]
    public bool Raging;

    /// <summary>When a Rage next gives temporary Hit Points.</summary>
    [DataField]
    public TimeSpan RageTempHpReadyAt;

    /// <summary>Second Wind: a Rage gives temporary Hit Points without waiting a minute.</summary>
    [DataField, AutoNetworkedField]
    public bool SecondWind;

    /// <summary>What Rage adds to melee damage. Half of it counts with an agile attack.</summary>
    [DataField, AutoNetworkedField]
    public int RageDamage = 2;

    /// <summary>The die of the unarmed attack a rage brings, as Animal instinct's jaws do. 0 means none.</summary>
    [DataField, AutoNetworkedField]
    public int RageAttackDie;

    [DataField, AutoNetworkedField]
    public string RageAttackType = string.Empty;

    /// <summary>
    /// Rage's extra damage is dealt as this type, apart from the weapon's own (a Dragon instinct's breath type, Spirit
    /// instinct's spirit). Empty means it is part of the weapon's damage.
    /// </summary>
    [DataField, AutoNetworkedField]
    public string RageDamageType = string.Empty;

    /// <summary>What Rage adds against a creature that cast a spell in the last hour, in place of <see cref="RageDamage"/> (Superstition). 0 means no change.</summary>
    [DataField, AutoNetworkedField]
    public int RageCasterDamage;

    /// <summary>What Rage adds with an oversized weapon, in place of <see cref="RageDamage"/> (Giant). 0 means no change.</summary>
    [DataField, AutoNetworkedField]
    public int RageOversizedDamage;

    /// <summary>Entering a Rage also restores Hit Points equal to the temporary ones it gives, once per 10 minutes (Superstition).</summary>
    [DataField]
    public bool RageHeals;

    [DataField]
    public TimeSpan RageHealReadyAt;

    /// <summary>Darkvision while raging (Acute Vision).</summary>
    [DataField]
    public bool RageDarkvision;

    /// <summary>Scent while raging (Acute Scent).</summary>
    [DataField]
    public bool RageScent;

    /// <summary>What a Rage switched on, to switch it off again when it ends.</summary>
    [DataField]
    public bool RageGaveVision, RageGaveScent;

    /// <summary>While raging, the flat check against a concealed target is DC 3 and against a hidden one DC 9 (Supernatural Senses).</summary>
    [DataField, AutoNetworkedField]
    public bool RageKeenSenses;

    /// <summary>While raging, the Bulk limits are this much higher (Adrenaline Rush).</summary>
    [DataField, AutoNetworkedField]
    public int RageBulk;

    /// <summary>Thrown weapon Strikes also get the damage from Rage.</summary>
    [DataField, AutoNetworkedField]
    public bool RagingThrower;

    [DataField, AutoNetworkedField]
    public bool ReactiveStrike;

    /// <summary>
    /// Pack Attack, from a stat block: Strikes deal 1 die of this size extra against a creature within reach of at least
    /// two of this creature's allies. 0 is none. <see cref="CFFlankingSystem.AlliesThreatening"/> counts the allies.
    /// </summary>
    [DataField, AutoNetworkedField]
    public int PackAttackDie;

    [DataField, AutoNetworkedField]
    public bool ShieldBlock;

    /// <summary>Dies at dying 5 instead of 4.</summary>
    [DataField, AutoNetworkedField]
    public bool Diehard;

    /// <summary>Bulk limits count as 2 higher.</summary>
    [DataField, AutoNetworkedField]
    public bool HeftyHauler;

    /// <summary>High Jump and Long Jump cost 1 action (Quick Jump).</summary>
    [DataField]
    public bool QuickJump;

    /// <summary>A Leap and a Long Jump carry 5 feet farther (Powerful Leap).</summary>
    [DataField]
    public bool PowerfulLeap;

    [DataField, AutoNetworkedField] public bool Ride;
    [DataField, AutoNetworkedField] public bool RoughRider;
    [DataField, AutoNetworkedField] public bool TitanWrestler;
    [DataField, AutoNetworkedField] public bool LargerThanLife;

    [DataField, AutoNetworkedField] public bool RagingAthlete;
    [DataField, AutoNetworkedField] public bool FlamboyantAthlete;

    public bool AthleticMovement => RagingAthlete && Raging || FlamboyantAthlete && Panache;

    /// <summary>Demoralize needs no shared language (Intimidating Glare).</summary>
    [DataField]
    public bool IntimidatingGlare;

    /// <summary>Steal takes from a pocket without the -5 (Pickpocket).</summary>
    [DataField]
    public bool Pickpocket;

    [DataField, AutoNetworkedField] public bool PlantEvidence;
    [DataField, AutoNetworkedField] public bool Mug;
    [DataField, AutoNetworkedField] public bool Sabotage;

    /// <summary>Subsist never does worse than a success, and finds twice as much (Forager).</summary>
    [DataField]
    public bool Forager;

    [DataField]
    public bool Warmarch;

    /// <summary>Repair takes 3 seconds (Quick Repair).</summary>
    [DataField]
    public bool QuickRepair;

    [DataField]
    public bool QuickSqueeze;

    [DataField]
    public bool AnimalEmpathy;

    [DataField]
    public bool PlantEmpathy;

    [DataField]
    public bool ZoophonicCommunication;

    [DataField]
    public bool WolfInSheepsClothing;

    [DataField, AutoNetworkedField]
    public bool ZoophonicComposition;

    [AutoNetworkedField]
    public bool FreeAnimalCommand;

    [AutoNetworkedField]
    public bool UsedZoophonicComposition;

    /// <summary>Perform with Acrobatics when it is the better skill (Acrobatic Performer).</summary>
    [DataField]
    public bool AcrobaticPerformer;

    /// <summary>A success at Treat Poison or Treat Disease gives +4 (Robust Recovery).</summary>
    [DataField]
    public bool RobustRecovery;

    /// <summary>Treat Wounds with Nature when it is the better skill (Natural Medicine).</summary>
    [DataField]
    public bool NaturalMedicine;

    /// <summary>A patient can have Treat Wounds again after 10 minutes, not an hour (Continual Recovery).</summary>
    [DataField]
    public bool ContinualRecovery;

    /// <summary>Nine Lives Catfolk: the dying value does not raise the recovery check's DC.</summary>
    [DataField, AutoNetworkedField]
    public bool NineLives;

    /// <summary>The Guardian's Tough to Kill: once a day, the first time dying would reach 3 or more it stays at 2.</summary>
    [DataField, AutoNetworkedField]
    public bool ToughToKill;

    /// <summary>Whether Tough to Kill has been used since the last long rest.</summary>
    [DataField, AutoNetworkedField]
    public bool ToughToKillUsed;

    /// <summary>Recovery checks are 1 easier.</summary>
    [DataField, AutoNetworkedField]
    public bool Toughness;

    [DataField, AutoNetworkedField]
    public bool Flurry;

    [DataField, AutoNetworkedField]
    public bool PowerfulFist;

    [DataField, AutoNetworkedField]
    public bool PanacheStyle;

    [DataField, AutoNetworkedField]
    public bool Panache;

    [DataField, AutoNetworkedField]
    public bool Spellstrike;

    /// <summary>Spellstrike has been used and has to be recharged first.</summary>
    [DataField, AutoNetworkedField]
    public bool SpellstrikeSpent;

    [DataField, AutoNetworkedField]
    public bool Devise;

    [DataField, AutoNetworkedField]
    public bool Exploit;

    [DataField, AutoNetworkedField]
    public bool ReactiveShield;

    [DataField, AutoNetworkedField]
    public bool YoureNext;

    /// <summary>A healer's toolkit used in hand in combat mode heals for one action.</summary>
    [DataField, AutoNetworkedField]
    public bool BattleMedicine;

    /// <summary>A successful Tumble Through leaves the enemy off-guard to the tumbler.</summary>
    [DataField, AutoNetworkedField]
    public bool TumbleBehind;

    /// <summary>Playing a held instrument performs Courageous Anthem.</summary>
    [DataField, AutoNetworkedField]
    public bool Anthem;

    /// <summary>Server-only. When a Bard still playing pays for the next anthem.</summary>
    public TimeSpan NextAnthem;

    /// <summary>A hit with a hand free leaves the target off-guard.</summary>
    [DataField, AutoNetworkedField]
    public bool SnaggingStrike;

    /// <summary>A plain miss with a multiple attack penalty does not add to it.</summary>
    [DataField, AutoNetworkedField]
    public bool ExactingStrike;

    /// <summary>A wide swing at one creature with a weapon in each hand Strikes with both.</summary>
    [DataField, AutoNetworkedField]
    public bool DoubleSlice;

    /// <summary>A wide swing at one creature with a weapon in each hand Strikes with both, and the second finds it off-guard.</summary>
    [DataField, AutoNetworkedField]
    public bool TwinFeint;

    /// <summary>A wide swing at one creature adds a weapon die.</summary>
    [DataField, AutoNetworkedField]
    public bool ViciousSwing;

    /// <summary>The Scoundrel racket's Feint: off-guard for 6 seconds on a success, to everyone on a critical success, and a free Step with an agile or finesse weapon.</summary>
    [DataField, AutoNetworkedField]
    public bool ScoundrelFeint;

    /// <summary>A creature off-guard from this creature's Feint also takes -2 circumstance to Perception and Reflex saves (Distracting Feint).</summary>
    [DataField, AutoNetworkedField]
    public bool DistractingFeint;

    /// <summary>When both Twin Feint Strikes deal damage, the target saves against stupefied 1 (Twin Distraction).</summary>
    [DataField, AutoNetworkedField]
    public bool TwinDistraction;

    /// <summary>A heal spell on one creature also heals another for the spell's rank (Communal Healing).</summary>
    [DataField, AutoNetworkedField]
    public bool CommunalHealing;

    /// <summary>An undead that fails its save against this creature's heal spell is frightened 1 (Panic the Dead).</summary>
    [DataField, AutoNetworkedField]
    public bool PanicTheDead;

    /// <summary>A harm spell that hurts a living creature heals this creature for the spell's rank (Sap Life).</summary>
    [DataField, AutoNetworkedField]
    public bool SapLife;

    /// <summary>Touch of the Void can be cast with 2 actions to enfeeble (Cruelty). The mode menu reads it, so it is networked.</summary>
    [DataField, AutoNetworkedField]
    public bool Cruelty;

    /// <summary>Exploit Vulnerability also wards the Thaumaturge: +1 status to AC and saves for 6 seconds (Esoteric Warden).</summary>
    [DataField]
    public bool EsotericWarden;

    /// <summary>Exploit Vulnerability comes with a free Recall Knowledge about the creature (Diverse Lore).</summary>
    [DataField]
    public bool DiverseLore;

    /// <summary>Recall Knowledge can use Esoteric Lore: Charisma, trained, and expert from level 3.</summary>
    [DataField]
    public bool EsotericLore;

    /// <summary>The Inexorable Iron hybrid study: temporary Hit Points on entering Arcane Cascade with a two-handed weapon.</summary>
    [DataField]
    public bool InexorableIron;

    /// <summary>The Laughing Shadow hybrid study: a status bonus to Speed in Arcane Cascade.</summary>
    [DataField]
    public bool LaughingShadow;

    /// <summary>Entering Arcane Cascade deals its extra damage to enemies within 5 feet (Burning Cascade).</summary>
    [DataField]
    public bool BurningCascade;

    /// <summary>The Bomber research field: bombs do not splash allies, a vial can be cold, electricity or fire, and from level 5 the splash is at least the Intelligence modifier. The mode menu reads it.</summary>
    [DataField, AutoNetworkedField]
    public bool BomberField;

    /// <summary>The Toxicologist research field: a vial can deal poison damage. The mode menu reads it.</summary>
    [DataField, AutoNetworkedField]
    public bool ToxicologistField;

    /// <summary>The Chirurgeon research field: a vial can heal, and Crafting stands in for Medicine. The mode menu reads it.</summary>
    [DataField, AutoNetworkedField]
    public bool ChirurgeonField;

    /// <summary>Bombs have a range increment of 30 feet (Far Lobber).</summary>
    [DataField]
    public bool FarLobber;

    /// <summary>An elixir made with Quick Alchemy lasts twice as long before it goes inert (Enduring Alchemy).</summary>
    [DataField]
    public bool EnduringAlchemy;

    /// <summary>What a 2-action Lay on Hands can end (Mercy). Empty means the character has no Mercy. The mode menu reads it.</summary>
    [DataField, AutoNetworkedField]
    public List<CFConditionKind> MercyConditions = new();

    /// <summary>A Champion's Blessed Shield: 3 more Hardness on a Shield Block, up to 8.</summary>
    [DataField]
    public bool BlessedShield;

    /// <summary>Heal and Harm's area can be a 60-foot cone (Directed Channel). The mode menu reads it, so it is networked.</summary>
    [DataField, AutoNetworkedField]
    public bool DirectedChannel;

    /// <summary>Demoralize uses Performance when it is better than Intimidation (Versatile Performance).</summary>
    [DataField, AutoNetworkedField]
    public bool VersatilePerformance;

    /// <summary>The tick Sap Life last healed on, so one cast heals once.</summary>
    public uint SapLifeTick;

    /// <summary>Divine Infusion: melee Strikes deal this many extra dice of <see cref="InfusionType"/> until <see cref="InfusionUntil"/>.</summary>
    [DataField]
    public int InfusionDice;

    [DataField]
    public int InfusionDie;

    [DataField]
    public string InfusionType = string.Empty;

    [DataField]
    public TimeSpan InfusionUntil;

    /// <summary>What pointing at an enemy does: a Ranger's prey, a Thaumaturge's or Investigator's mark.</summary>
    [DataField, AutoNetworkedField]
    public CFPointMark PointMark;

    [DataField, AutoNetworkedField]
    public bool BladeBrake;

    [DataField, AutoNetworkedField]
    public bool CheatersAlwaysProsper;

    [DataField, AutoNetworkedField]
    public bool QuickShieldBlock;

    [DataField, AutoNetworkedField]
    public bool CrashingSlam;

    [DataField, AutoNetworkedField]
    public bool TacticalReflexes;

    /// <summary>Which single-purpose reactions were used since the last refill.</summary>
    [AutoNetworkedField]
    public int RestrictedReactionsSpent;

    /// <summary>Non-zero after this creature has used its ordinary reaction. Cleared when the pool refills.</summary>
    [DataField, AutoNetworkedField]
    public int ReactionSpent;

    [DataField, AutoNetworkedField]
    public bool NoReactions;

    /// <summary>Server-only. The ranger's hunted creature.</summary>
    public EntityUid? Prey;

    /// <summary>Galloping Launch remembers which mount approached which prey this turn.</summary>
    public EntityUid? ApproachedPrey;
    public EntityUid? ApproachingMount;
    public TimeSpan ApproachExpires;

    public bool PreyHitThisTurn;

    /// <summary>0 when Devise a Stratagem has not stored a d20.</summary>
    public int StratagemRoll;

    public EntityUid? StratagemTarget;

    public EntityUid? Exploited;
    public TimeSpan NextExploit;
    public int ExploitWeakness;
    public string? ExploitedKind;

    [DataField, AutoNetworkedField]
    public int NaturalDice;

    [DataField, AutoNetworkedField]
    public int NaturalDie;

    [DataField, AutoNetworkedField]
    public string NaturalType = "";

    [DataField, AutoNetworkedField]
    public bool NaturalFinesse;

    [DataField, AutoNetworkedField]
    public bool NaturalAgile = true;

    [DataField, AutoNetworkedField]
    public bool NaturalTrip;

    [DataField, AutoNetworkedField]
    public bool NaturalDisarm;

    /// <summary>The deadly die of the natural attack, or 0.</summary>
    [DataField, AutoNetworkedField]
    public int NaturalDeadly;

    /// <summary>A damage type the natural attack can deal instead (the versatile trait), or empty.</summary>
    [DataField, AutoNetworkedField]
    public string NaturalVersatile = "";

    /// <summary>Strong-Blooded Dwarf: a successful save against a poison lowers its stage by one more.</summary>
    [DataField, AutoNetworkedField]
    public bool StrongBlooded;

    /// <summary>The flat check DC to end persistent fire damage, or 0 for the usual 15 (Charhide Goblin: 10).</summary>
    [DataField, AutoNetworkedField]
    public int PersistentFireDc;

    /// <summary>The flat check DC to end persistent bleed damage, or 0 for the usual 15 (Scar-Thick Skin: 10).</summary>
    [DataField, AutoNetworkedField]
    public int PersistentBleedDc;

    /// <summary>Defy Death: recovery checks are 1 easier.</summary>
    [DataField, AutoNetworkedField]
    public bool DefyDeath;

    /// <summary>A circumstance bonus to Athletics checks to Climb.</summary>
    [DataField, AutoNetworkedField]
    public int ClimbBonus;

    /// <summary>A climb Speed: climbing is a plain move, with no check.</summary>
    [DataField, AutoNetworkedField]
    public bool ClimbSpeed;

    /// <summary>A printed climb Speed in feet, when the creature has one.</summary>
    [DataField, AutoNetworkedField]
    public int ClimbFeet;

    /// <summary>A climb Speed until this time (Mountaineering Training).</summary>
    [DataField, AutoNetworkedField]
    public TimeSpan ClimbSpeedUntil;

    /// <summary>When this creature last dropped an enemy to 0 Hit Points. End It! needs a recent one.</summary>
    [DataField]
    public TimeSpan LastDroppedEnemyAt;

    /// <summary>Officer's Medical Training: Medicine checks use Intelligence when it is better.</summary>
    [DataField, AutoNetworkedField]
    public bool MedicineWithIntelligence;

    /// <summary>Shielded Recovery: Battle Medicine with a shield in hand gives the patient +1 AC and Reflex for 6 seconds.</summary>
    [DataField, AutoNetworkedField]
    public bool ShieldedRecovery;

    /// <summary>Armor Regiment Training: worn heavy armor counts 1 Bulk less.</summary>
    [DataField, AutoNetworkedField]
    public bool ArmorRegimentTraining;

    /// <summary>Observational Analysis: +2 to a Recall Knowledge that is part of another action, as Combat Assessment's.</summary>
    [DataField, AutoNetworkedField]
    public bool ObservationalAnalysis;

    /// <summary>Rapid Assessment: a free Recall Knowledge about the opponent as a fight begins.</summary>
    [DataField, AutoNetworkedField]
    public bool RapidAssessment;

    /// <summary>Bodyguard: a Taunt's penalty is -2 against the Guardian's charge.</summary>
    [DataField, AutoNetworkedField]
    public bool Bodyguard;

    /// <summary>The ally a Bodyguard has sworn to protect.</summary>
    [DataField, AutoNetworkedField]
    public EntityUid? Charge;

    /// <summary>
    /// Mastery of Life and Death: a spell that deals void or vitality damage deals whichever of the two hurts each enemy, so
    /// an enemy is never healed by Heal or Harm.
    /// </summary>
    [DataField, AutoNetworkedField]
    public bool MasteryOfLifeAndDeath;

    /// <summary>Invert Harm: Harm heals living allies as though they were undead.</summary>
    [DataField, AutoNetworkedField]
    public bool InvertHarm;

    /// <summary>Overwhelming Harm: the 3-action Harm can be a 60-foot emanation.</summary>
    [DataField, AutoNetworkedField]
    public bool OverwhelmingHarm;

    /// <summary>
    /// Channeled Protection: a spell cast from a slot in Channeler's Stance gives the caster and allies beside it +1 status to
    /// AC and Reflex for 6 seconds.
    /// </summary>
    [DataField, AutoNetworkedField]
    public bool ChanneledProtection;

    /// <summary>A success on a check to Climb is a critical success.</summary>
    [DataField, AutoNetworkedField]
    public bool ClimbSuccessCritical;

    /// <summary>Venomtail Kobold: until this time, the next Strike that hits with a piercing or slashing weapon poisons.</summary>
    [DataField, AutoNetworkedField]
    public TimeSpan TailToxinUntil;

    /// <summary>The persistent poison the venom deals, as dice. 0 dice means the creature's level.</summary>
    [DataField, AutoNetworkedField]
    public int ToxinDice;

    [DataField, AutoNetworkedField]
    public int ToxinDie;

    /// <summary>The venom is on the creature's fangs, so only an unarmed hit delivers it.</summary>
    [DataField, AutoNetworkedField]
    public bool ToxinUnarmedOnly;

    /// <summary>The poison is on a held weapon, so any hit with a weapon delivers it, whatever damage it deals.</summary>
    [DataField]
    public bool ToxinAnyWeapon;

    /// <summary>Spark Fist: until this time a fist hit is lethal, and deals fire damage to the target and to this creature.</summary>
    [DataField]
    public TimeSpan SparkFistUntil;
}

/// <summary>Use the most restricted reaction first, saving the ordinary reaction for other triggers.</summary>
public static class CFReactions
{
    public const int Strike = 1;
    public const int Block = 2;
    /// <summary>Any reaction from <see cref="CFReactionSystem"/>.</summary>
    public const int Granted = 4;
    public const int Raise = 8;
    public const int Next = 32;
    /// <summary>Grab an Edge, which every creature knows.</summary>
    public const int Edge = 64;

    public static bool CanSpend(CFCombatOptionsComponent opt, int bit, bool guardian = false)
    {
        return !opt.NoReactions && (opt.ReactionSpent == 0 || CanUseRestricted(opt, bit)
            || CanUseGuardianReaction(opt, bit, guardian));
    }

    public static void Spend(CFCombatOptionsComponent opt, int bit, bool guardian = false)
    {
        if (CanUseRestricted(opt, bit))
            opt.RestrictedReactionsSpent |= bit;
        else if (CanUseGuardianReaction(opt, bit, guardian))
            opt.GuardianReactions--;
        else
            opt.ReactionSpent = bit;
    }

    private static bool CanUseRestricted(CFCombatOptionsComponent opt, int bit)
    {
        return (opt.RestrictedReactionsSpent & bit) == 0
            && (bit == Block && opt.QuickShieldBlock || bit == Strike && opt.TacticalReflexes);
    }

    public static void Forfeit(CFCombatOptionsComponent opt)
    {
        opt.ReactionSpent = Granted;
        opt.GuardianReactions = 0;
        opt.RestrictedReactionsSpent = Block | Strike;
    }

    private static bool CanUseGuardianReaction(CFCombatOptionsComponent opt, int bit, bool guardian)
    {
        return opt.GuardianReactions > 0 && (guardian || bit is Block or Raise);
    }

    public static bool Knows(CFCombatOptionsComponent opt, int bit)
    {
        return bit switch
        {
            Strike => opt.ReactiveStrike,
            Block => opt.ShieldBlock,
            Raise => opt.ReactiveShield,
            Next => opt.YoureNext,
            Edge => true,
            _ => false,
        };
    }
}

/// <summary>The flags on <see cref="CFCombatOptionsComponent"/> that a <c>CFGrantOption</c> can set.</summary>
public enum CFCombatOption : byte
{
    EsotericWarden,
    DiverseLore,
    EsotericLore,
    InexorableIron,
    LaughingShadow,
    BurningCascade,
    BomberField,
    ToxicologistField,
    ChirurgeonField,
    FarLobber,
    EnduringAlchemy,
    InstantBackup,
    CrossbowCrackShot,
    SwordAndPistol,
    DualWeaponReload,
    TakedownExpert,
    SharedStratagem,
    KeenRecollection,
    ForensicMedicine,
    PanacheDisarm,
    PanacheDiversion,
    Battledancer,
    WitPanache,
    RascalPanache,
    FocusedFascination,
    FlyingBlade,
    Cruelty,
    BlessedShield,
    SneakAttack,
    CanRage,
    ReactiveStrike,
    ShieldBlock,
    Flurry,
    PowerfulFist,
    PanacheStyle,
    Spellstrike,
    Devise,
    Exploit,
    Anthem,
    BattleMedicine,
    ReactiveShield,
    YoureNext,
    TumbleBehind,
    SnaggingStrike,
    ExactingStrike,
    DoubleSlice,
    TwinFeint,
    ViciousSwing,
    FinesseDexterity,
    ShakesOffFear,
    IgnoresArmorSpeed,
    HealingHands,
    HarmingHands,
    AnyWeaponSneak,
    PreyPrecision,
    PreyFlurry,
    PreyOutwit,
    Bravery,
    DenyAdvantage,
    DreadStriker,
    BrutalBeating,
    UnbalancingBlow,
    FarShot,
    StrongArm,
    FreeStep,
    FreeStepWithShield,
    RagingThrower,
    Diehard,
    HeftyHauler,
    NineLives,
    ToughToKill,
    StrongBlooded,
    EasierBurning,
    EasierBleeding,
    DefyDeath,
    Toughness,
    SecondWind,
    CrushingGrab,
    FinishingFollowThrough,
    StrategicStrike,
    SorcerousPotency,
    PanacheManeuvers,
    SlingerPrecision,
    PunishingShove,
    HumbleStrikes,
    GuardianArmor,
    ImplementEmpowerment,
    WeaponImplement,
    ShieldImplement,
    ExpertOverdrive,
    DeadlySimplicity,
    AggressiveBlock,
    PowerfulShove,
    GuardedMovement,
    DancingLeaf,
    StunningBlows,
    ScalpelsPoint,
    ElegantBuckler,
    ShieldWarfare,
    QuickTempered,
    SurpriseAttack,
    MastermindRecall,
    MonsterHunter,
    MasterMonsterHunter,
    MonsterWarden,
    PhalanxFormation,
    QuickDisguise,
    MagicalShorthand,
    QuickIdentification,
    AssuredIdentification,
    Songbird,
    LengthyDiversion,
    ImpressivePerformance,
    Hobnobber,
    CharmingLiar,
    LastingCoercion,
    QuickCoercion,
    GroupCoercion,
    GroupImpression,
    GladHand,
    LieToMe,
    ScoundrelsSurprise,
    AnthropomorphicShape,
    StormBorn,
    ForestCover,
    KnownWeaknesses,
    EmotionalPush,
    ThoughtformSummoning,
    ScoundrelFeint,
    DistractingFeint,
    TwinDistraction,
    CommunalHealing,
    PanicTheDead,
    SapLife,
    DirectedChannel,
    VersatilePerformance,
    MedicineWithIntelligence,
    ShieldedRecovery,
    ArmorRegimentTraining,
    ObservationalAnalysis,
    RapidAssessment,
    Bodyguard,
    MasteryOfLifeAndDeath,
    InvertHarm,
    OverwhelmingHarm,
    ChanneledProtection,
    QuickJump,
    PowerfulLeap,
    TitanWrestler,
    LargerThanLife,
    RagingAthlete,
    FlamboyantAthlete,
    Pickpocket,
    PlantEvidence,
    Mug,
    Sabotage,
    Forager,
    Warmarch,
    QuickRepair,
    QuickSqueeze,
    AnimalEmpathy,
    PlantEmpathy,
    ZoophonicCommunication,
    WolfInSheepsClothing,
    ZoophonicComposition,
    AcrobaticPerformer,
    RobustRecovery,
    NaturalMedicine,
    ContinualRecovery,
    IntimidatingGlare,
    EverReady,
    ReactionTime,
    WeaponSpecialization,
    SpiritStriking,
    RunicOptimization,
    MasterOverdrive,
    Ride,
    RoughRider,
    CooperativeNature,
    HaughtyObstinacy,
    SenseAllies,
    VulpineScamper,
    StudentOfTheCanon,
    QuickShieldBlock,
    TacticalReflexes,
    CrashingSlam,
    BladeBrake,
    CheatersAlwaysProsper,
    Streetwise,
    DubiousKnowledge,
    ExperiencedProfessional,
    CraftersAppraisal,
    ExperiencedTracker,
    CombatClimber,
    RiskySurgery,
    BargainHunter,
    RecognizeSpell,
    OddityIdentification,
    TrainAnimal,
    CourtlyGraces,
    ExperiencedSmuggler,
}

public enum CFPointMark : byte
{
    None,
    Prey,
    Exploit,
    Stratagem,
}

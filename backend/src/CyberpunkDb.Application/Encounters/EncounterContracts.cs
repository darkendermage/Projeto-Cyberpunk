using CyberpunkDb.Application.Characters;
using CyberpunkDb.Application.Encounters.Combat;
using CyberpunkDb.Application.Encounters.Rules;
using CyberpunkDb.Domain.Enums;

namespace CyberpunkDb.Application.Encounters;

public sealed record CreateEncounterRequest(string? Name);
public sealed record EncounterVersionRequest(int Version);

// Show: null = automatic (name while the players see the token), true = always the name, false = "???"
public sealed record CombatantQueueNameRequest(int Version, bool? Show);

// NPC Solo's Combat Awareness points (CP:R p.146), same keys as the sheet's Role split
public sealed record CombatantAwarenessRequest(int Version, Dictionary<string, int> Split);
public sealed record UpdateEncounterRequest(int Version, string Name, string? Notes);

// empty fields take the combat-rules.json defaults
public sealed record GenericRequest(
    string Name, int? Ref = null, int? Dex = null, int? Body = null, int? Will = null, int? Move = null, int? Hp = null,
    int? SpBody = null, int? SpHead = null, int? EvasionBase = null, int? AttackBase = null, string? WeaponName = null,
    WeaponClass? WeaponClass = null, string? Damage = null, int? Rof = null);

// One of CharacterId, NpcId, Generate, CompendiumNpcId, Generic or TeamMember. Count copies NPCs.
public sealed record AddCombatantsRequest(
    int Version, CombatSide Side, int? CharacterId = null, int? NpcId = null, Npcs.Generation.NpcGenerationRequest? Generate = null,
    GenericRequest? Generic = null, int Count = 1, string? Name = null, string? CompendiumNpcId = null, TeamMemberRef? TeamMember = null);

// an Exec's Team Member, kept on the Exec's sheet (CP:R p.154)
public sealed record TeamMemberRef(int CharacterId, string MemberId);

// Lawman Backup: d10 at or under the Rank answers, 1d6 Rounds to arrive (CP:R p.158). Typed dice win.
public sealed record BackupRequest(int Version, int? Roll = null, int? ArrivalRoll = null);

// typed d10s win over rolled ones
public sealed record InitiativeRequest(int Version, Dictionary<string, int>? Rolls = null, List<string>? Only = null);
public sealed record SetInitiativeRequest(int Version, int Initiative);
// null BeforeId = bottom
public sealed record MoveInQueueRequest(int Version, string? BeforeId = null);

// CP:R p.170-178. Weapon is a weapon key, "brawling", a Martial Arts key or "thrown". Empty dice get rolled.
public sealed record AttackRequest(
    int Version, string AttackerId, List<string> TargetIds, string Weapon, AttackMode Mode = AttackMode.Single, int? Range = null,
    bool Dodge = false, int Modifier = 0, int? AttackRoll = null, Dictionary<string, int>? DefenseRolls = null,
    List<int>? DamageDice = null, string? ThrownDamage = null, bool IgnoreCover = false, int? CritRoll = null,
    // extra d10 on a natural 10 or 1 (CP:R p.130)
    int? AttackExtra = null,
    // REF 8+: their Evasion roll is the DV (CP:R p.172)
    List<string>? DodgeTargets = null,
    // the crit 2d6 when rolled step by step (CritRoll is the sum)
    List<int>? CritDice = null,
    // wait for dodge / crit roll instead of rolling them right away
    bool Interactive = false,
    // weapon-rules.json mode (Slug/Shell, Burst, Throw...); null = the weapon's current one
    string? WeaponMode = null,
    // LUCK a PC spends on the attack before rolling, +1 each (CP:R p.130)
    int Luck = 0,
    // Cut the Bullet (Kendo, Interface RED 4 p.79): target -> Resolution total against the attack
    Dictionary<string, int>? CutTheBullet = null,
    // 1 more LUCK paid with the attack for one reroll of the attacker's d10 (house rule); RerollOf: the attack it replaces
    bool RerollLuck = false, int? RerollOf = null);

// the attack (its Seq) whose reserved LUCK pays for the reroll
public sealed record AttackRerollRequest(int Seq);

public sealed record ManualDamageRequest(
    int Version, int Amount, InjuryLocation Location = InjuryLocation.Body, bool BypassArmor = false, bool HalveArmor = false,
    bool Critical = false, string? Description = null);
public sealed record EnvironmentDamageRequest(int Version, string EnvironmentId, List<int>? Dice = null);
public sealed record HealCombatantRequest(int Version, int Amount);
// an Action (CP:R p.344)
public sealed record UnjamRequest(int Version, string Weapon);
// an Action (CP:R p.171). Magazine: an extra one from weapon-rules.json, null = the main one.
public sealed record ReloadCombatantRequest(int Version, string Weapon, string? Magazine = null);
// modes that stay on the weapon (Hypurrburst, AVAR railgun...): an Action, a Move Action or a minute
public sealed record WeaponModeSwitchRequest(int Version, string Weapon, string Mode);
// ablate or repair, within full SP
public sealed record CombatantArmorRequest(int Version, Npcs.ArmorSlot Location, int Delta);
public sealed record DeathSaveCombatantRequest(int Version, int? Roll = null);
public sealed record ConditionRequest(int Version, string Condition, bool On);

// a Critical Injury from the tables applied by hand; BonusDamage = the +5 straight to HP of a hit (CP:R p.187)
public sealed record CombatantInjuryRequest(int Version, InjuryLocation Location, string Name, bool BonusDamage = true);
public sealed record CoverRequest(int Version, string Label, string Material, bool Thick, int? Hp = null);
public sealed record TakeCoverRequest(int Version, string? CoverId);
public sealed record CoverDamageRequest(int Version, int Amount);

// for the log and the result panel
public sealed record TargetResult(
    string TargetId, string TargetName, bool Hit, int Attack, int? Dv, int? DefenseRoll, string Defense,
    IReadOnlyList<int> DamageDice, int Damage, string Location, int? CoverAbsorbed, bool CoverDestroyed,
    int? SpBefore, int? Through, bool Critical, string? CriticalInjury, string? WoundState, IReadOnlyList<string> Notes);

public sealed record AttackResult(string Attacker, string Weapon, AttackMode Mode, int? AttackRoll, int AttackTotal, IReadOnlyList<TargetResult> Targets, IReadOnlyList<string> Notes,
    string AttackerId = "", int Seq = 0, bool Melee = false, int? AttackExtra = null, IReadOnlyList<int>? CritDice = null,
    bool RerollReady = false, int? RerollOf = null);

public sealed record CombatantDto(FighterView View, CombatantKind Kind, bool Active);

public sealed record EncounterDetailDto(
    int Id, string Name, int Version, EncounterStatus Status, int Round, string? ActiveId, DateTime CreatedAt, DateTime UpdatedAt,
    IReadOnlyList<FighterView> Queue, IReadOnlyList<CoverPiece> Covers, IReadOnlyList<CombatLogEntry> Log, string? Notes,
    AttackResult? LastAttack, IReadOnlyList<string> Notices, int? UndoneAttack = null, PendingView? Pending = null);

public sealed record EncounterSummaryDto(int Id, string Name, EncounterStatus Status, int Round, int Allies, int Enemies, int Down, DateTime UpdatedAt);

public sealed record EncounterRulesDto(CombatRulesDocument Rules, object CharacterCombat);

// an implant switched on (character-rules.json cyberwareEffects.activate); Targets/Rolls for the ones that hit someone
// (Flashbulb, Gang Jazzler): the target's d10, typed or rolled by the server
public sealed record CyberActivateRequest(int Version, string Slug, List<string>? Targets = null, Dictionary<string, int>? Rolls = null);

// a no-damage effect on the targets (combat-rules.json areaEffects: Flashbang, EMP, Sleep...); Source names what caused it
public sealed record AreaEffectRequest(int Version, string Effect, List<string> TargetIds, Dictionary<string, int>? Rolls = null, string? Source = null);

// the GM switches an implant off (EMP, Microwaver) or back on; Rounds: how long (a minute = 20)
public sealed record DisableCyberRequest(int Version, string Slug, bool Off = true, int? Rounds = null);

// dodge (Evasion roll as DV) or take the range DV
// Move: a defensive Special Move instead ("cut-the-bullet")

public sealed record PendingDefenseRequest(int Version, string TargetId, bool Dodge, string? Move = null);

public sealed record PendingCriticalRequest(int Version, string TargetId);

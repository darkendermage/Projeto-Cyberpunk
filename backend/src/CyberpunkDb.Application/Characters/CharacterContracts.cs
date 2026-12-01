using CyberpunkDb.Application.Characters.Calculation;
using CyberpunkDb.Application.Characters.Validation;
using CyberpunkDb.Application.Npcs;
using CyberpunkDb.Domain.Enums;

namespace CyberpunkDb.Application.Characters;

// Writes carry the Version the client last saw, so a stale tab gets a 409 instead of overwriting.

public sealed record CharacterSummaryDto(
    int Id, string Name, string? Handle, string? Role, int? RoleRank, CreationMethod Method, CharacterStatus Status,
    int ErrorCount, int WarningCount, int MaxHp, int CurrentHp, int Humanity, int HumanityMax, int Balance,
    bool HasPortrait, DateTime CreatedAt, DateTime UpdatedAt, PortraitFocus? PortraitFocus = null);

public sealed record CharacterDetailDto(
    int Id, int Version, CharacterStatus Status, bool HasPortrait, DateTime CreatedAt, DateTime UpdatedAt,
    CharacterSheet Sheet, CharacterReport Report, CharacterValidationReport Validation,
    // e.g. "roll a Critical Injury"
    IReadOnlyList<string> Notices);

// CanUndo: IP spend that's still the latest step. Undone: its IP came back.
public sealed record CharacterEventDto(
    long Id, CharacterEventKind Kind, string Action, int? Amount, string? Before, string? After, string Description,
    bool IsManual, DateTime CreatedAt, bool CanUndo = false, bool Undone = false);

public sealed record CreateCharacterRequest
{
    public string Name { get; init; } = "";
    public string? Handle { get; init; }
    public CreationMethod Method { get; init; }
    public string Role { get; init; } = "";
    public string? NativeLanguage { get; init; }
    // CP:R p.45, drives the native language suggestions
    public string? CulturalRegion { get; init; }
    public string? Home { get; init; }
    public CampaignOverrides? Overrides { get; init; }
}

// see CharacterService.SaveSheetAsync
// New = always a new sheet (a copy when the Uid is taken); Update = overwrite the sheet with the file's Uid
public enum ImportMode { New, Update }

public sealed record CharacterMatchDto(int Id, string Name, string? Handle, DateTime UpdatedAt);

public sealed record SaveSheetRequest(int Version, CharacterSheet Sheet, string? ManualReason = null);

public sealed record VersionRequest(int Version);

public sealed record ResetCreationRequest(int Version, CreationMethod Method, string Role);

public sealed record TemplateRowRequest(int Version, int? Row);

// missing STATs are rolled on the server
public sealed record StatRollsRequest(int Version, Dictionary<string, int>? Rolls);

public sealed record SkillChoiceRequest(int Version, string SkillId, string Specialization);

// Cyberware is installed on purchase during creation or with Install. Equip for weapons/armor (armor needs Worn).
// Received (Trade/Gift/Loot) skips payment, only after creation.
public sealed record PurchaseRequest(
    int Version, int ItemId, int Quantity = 1, Caliber? Caliber = null, BudgetPool? Pool = null,
    bool? Install = null, bool MeatLimb = false, string? HostInstanceId = null, bool Acknowledge = false,
    bool Equip = false, ArmorSlot? Worn = null, ItemOrigin? Received = null, string? Note = null,
    // Skill Chip: the skill it was made for (CP:R p.358)
    string? SkillKey = null,
    // a vehicle upgrade goes straight onto this garage vehicle
    string? VehicleId = null,
    // a table Night Market sale: the market's price instead of the catalog's
    int? UnitPrice = null);

// Acknowledge confirms requirements we can only show as text.
public sealed record InstallCyberwareRequest(
    int Version, int? ItemId = null, string? FromInventory = null, bool MeatLimb = false, string? HostInstanceId = null,
    bool Acknowledge = false, BudgetPool? Pool = null,
    // preview only: pretend this piece was removed first (replacement)
    string? Replacing = null,
    // side picked on the body, pieces on that side come first
    BodySide? Side = null,
    // Skill Chip: the skill it was made for (CP:R p.358)
    string? SkillKey = null);

public sealed record RemoveCyberwareRequest(int Version, string InstanceId, bool Keep = true);

// InstanceId: the Popup Melee / Ranged Weapon; WeaponInstanceId: the inventory weapon to put in it, null takes it out
// garage (vehicle-rules.json)
public enum VehicleAcquisition { Moto, Buy, Crew, Gift }

public sealed record AddVehicleRequest(int Version, int ItemId, VehicleAcquisition Mode, string? Nickname = null);

public sealed record RemoveVehicleRequest(int Version, string VehicleId);

public sealed record VehicleRefRequest(int Version, string VehicleId);

public sealed record VehicleUpgradeRequest(int Version, string VehicleId, int ItemId, Vehicles.UpgradeMode Mode, int? FreeWeaponItemId = null);

public sealed record RemoveVehicleUpgradeRequest(int Version, string VehicleId, string UpgradeId);

// null = unchanged; "" clears the nickname/notes
// images: a media id from POST api/table/media, "" removes it
public sealed record VehicleStateRequest(int Version, string VehicleId, bool? Out = null, string? Nickname = null, string? Notes = null,
    bool? Damaged = null, bool? Maintained = null, string? ImageMediaId = null, string? TokenMediaId = null);

// Amount > 0 = damage past SP, < 0 = repair
public sealed record VehicleDamageRequest(int Version, string VehicleId, int Amount, bool Glass = false);

public sealed record VehicleMountRequest(int Version, string VehicleId, int Index, string? WeaponInstanceId);

public sealed record VehicleFromInventoryRequest(int Version, string InstanceId);

public sealed record HostWeaponRequest(int Version, string InstanceId, string? WeaponInstanceId);

public sealed record ReplaceCyberwareRequest(
    int Version, string InstanceId, int ItemId, bool MeatLimb = false, string? HostInstanceId = null, bool Acknowledge = false, bool Keep = true,
    BodySide? Side = null);

// Kind: "standard", "extreme"
public sealed record TherapyRequest(int Version, string Kind, string Payment = "clinic", int? Roll = null);

public sealed record AttachRequest(int Version, string WeaponInstanceId, string AttachmentInstanceId);

public sealed record WearableInstallRequest(int Version, string WearableInstanceId, int? ItemId = null, string? OptionInstanceId = null, BudgetPool? Pool = null);

public sealed record WearableOptionRequest(int Version, string WearableInstanceId, string OptionInstanceId);

public sealed record WearableSideRequest(int Version, string WearableInstanceId, BodySide? Side);

public sealed record PreviewPieceDto(
    string InstanceId, string Name, string Slug, int Price, int HumanityLoss, string? HumanityLossDice, string? Host,
    BodySide? Side, bool MeatLimb, string Region);

public sealed record InstallPreviewDto(
    bool CanInstall,
    string? Error,
    IReadOnlyList<PreviewPieceDto> Pieces,
    int Price,
    BudgetPool Pool,
    int Available,
    int AvailableAfter,
    int HumanityNow,
    int HumanityLossMin,
    int HumanityLossMax,
    bool HumanityLossRolled,
    int EmpNow,
    int EmpAfterWorst,
    int TherapyCapAfter,
    IReadOnlyList<string> TextRequirements,
    IReadOnlyList<string> Warnings);

public sealed record InstanceRequest(int Version, string InstanceId);

public sealed record EquipRequest(int Version, string InstanceId, ItemState State, ArmorSlot? Worn = null);

// HalveArmor: melee and Martial Arts (CP:R p.176)
public sealed record DamageRequest(
    int Version, int Amount, InjuryLocation Location = InjuryLocation.Body, bool BypassArmor = false, string? Description = null,
    bool HalveArmor = false,
    // weapon-rules.json: Unconscious at 1 HP instead of lower, no ablation, ablation other than 1
    bool Knockout = false, bool NoAblation = false, int? Ablation = null);

public sealed record HealRequest(int Version, int Amount, string? Description = null);

// Roll == null -> server rolls
public sealed record DeathSaveRequest(int Version, int? Roll = null);

public sealed record AblateRequest(int Version, ArmorSlot Location, int Amount = 1, string? Description = null);

// Location: for implant armor (Subdermal, Skin Weave), which side to repair; null = both
public sealed record RepairArmorRequest(int Version, string InstanceId, int? Sp = null, ArmorSlot? Location = null);

public sealed record AddInjuryRequest(
    int Version, InjuryLocation Location, string Name, string? Detail = null, bool ApplyBonusDamage = true);

public sealed record UpdateInjuryRequest(int Version, InjuryStatus Status, string? Note = null);

// Dv: the tier paid (CP:R p.225); Paid false = a Medtech of the crew did it, nothing is charged
public sealed record TreatInjuriesRequest(int Version, int Dv, bool Paid = true, string? Note = null);

[System.Text.Json.Serialization.JsonConverter(typeof(System.Text.Json.Serialization.JsonStringEnumConverter))]
public enum FireMode { Single, Autofire, Suppressive }

// Rounds wins over the mode's default (the combat table sends what the attack used). Magazine: an extra one.
public sealed record FireRequest(int Version, string InstanceId, FireMode Mode = FireMode.Single, int? Rounds = null, string? Magazine = null);

// weapon-rules.json modes that stay on the weapon
public sealed record WeaponModeRequest(int Version, string InstanceId, string Mode);

// clears Destroyed once the weapon has been rebuilt (or replaced)
public sealed record WeaponRepairRequest(int Version, string InstanceId);

public sealed record RoleSplitRequest(int Version, string Role, Dictionary<string, int> Split);

// CP:R p.344
public sealed record WeaponQualityRequest(int Version, string InstanceId, WeaponQuality Quality);

public sealed record ReloadRequest(int Version, string InstanceId, string? AmmoInstanceId = null, string? Magazine = null);

public sealed record AdjustBalanceRequest(int Version, int Amount, string Reason);
// Bulletproof Shield HP by hand (+ repairs, - damage); InstanceId null = the shield in hand
public sealed record AdjustShieldRequest(int Version, int Amount, string? InstanceId = null);

// Humanity by hand (GM ruling, a scene); negative loses
public sealed record AdjustHumanityRequest(int Version, int Amount, string Reason);

public sealed record LuckRequest(int Version, int Spent);

public sealed record PayMonthsRequest(int Version, int Months = 1);

// negative = correction
public sealed record AwardIpRequest(int Version, int Amount, string Reason);

public sealed record ImproveSkillRequest(int Version, string SkillKey);
public sealed record UndoProgressionRequest(int Version, long EventId);

public sealed record ImproveRoleRequest(int Version, string Role);

// multiclassing (CP:R p.142)
public sealed record AddRoleRequest(int Version, string Role);

// Quantity in units, or rounds for ammo
public sealed record RemoveItemRequest(int Version, string InstanceId, int? Quantity = null, int? SaleAmount = null, string? Reason = null);

// all from the rules files
public sealed record CharacterRulesDto(
    string About,
    IReadOnlyDictionary<string, string> Books,
    IReadOnlyList<string> StatOrder,
    IReadOnlyList<CreationMethodDto> Methods,
    IReadOnlyList<RoleDto> Roles,
    IReadOnlyList<SkillDto> Skills,
    IReadOnlyList<string> BasicSkills,
    int OriginLanguageLevel,
    IReadOnlyList<CulturalOriginDto> CulturalOrigins,
    IReadOnlyList<string> Homes,
    IReadOnlyList<LifepathTableDto> LifepathTables,
    LifepathRelationsDto Relations,
    IReadOnlyList<CriticalInjuryDto> CriticalInjuries,
    IReadOnlyList<NamedValueDto> Lifestyles,
    IReadOnlyList<HousingDto> Housing,
    IReadOnlyList<RuleFactDto> Facts,
    CyberwareRulesDto Cyberware,
    // forms and Special Moves (martial-arts-rules.json)
    IReadOnlyList<Rules.MartialArtFormDto> MartialArts,
    IReadOnlyList<Rules.SpecialMoveDto> SharedMoves,
    // garage (vehicle-rules.json)
    Vehicles.VehicleRulesDto? Vehicles = null,
    // treating Critical Injuries at the hospital (CP:R p.225)
    HospitalRulesDto? Hospital = null,
    // a week of side work by Role (CP:R p.381-385)
    HustleRulesDto? Hustle = null,
    // Role Abilities with mechanics and the campaign clock (CP:R p.126, 144-162)
    Rules.RoleAbilityRules? RoleAbilities = null);

public sealed record HustleRulesDto(int Days, int Die, IReadOnlyList<Rules.HustleBand> Bands, string? Note, IReadOnlyList<Rules.HustleTable> Roles, string Source);

// Role: which of the character's Roles works (multiclass), the current one by default. Roll: a die rolled at the table.
// ToTable: the table's sheet popup also posts the result in the table chat.
public sealed record HustleRequest(int Version, string? Role = null, int? Roll = null, bool ToTable = false);

public sealed record HustleResultDto(string Role, int Rank, int Roll, string Text, int Pay, string Source);

public sealed record HustleResponse(CharacterDetailDto Character, HustleResultDto Result);

public sealed record HospitalRulesDto(IReadOnlyList<Rules.HospitalTier> Tiers, string Source);

public sealed record CreationMethodDto(
    CreationMethod Method, string Label, string Summary, string Source,
    int? StatPoints, int? StatMin, int? StatMax, int? SkillPoints, int? SkillMin, int? SkillMax,
    int? GearBudget, int? FashionBudget, int? StartingCash, IReadOnlyList<Rules.StatPreset> StatPresets);

public sealed record RoleDto(
    string Id, string Ability, int AbilityPage, IReadOnlyList<int[]> StatTable, string StatTableSource,
    IReadOnlyDictionary<string, int> Skills, string SkillsSource, IReadOnlyList<string> ChoiceSkills,
    IReadOnlyList<StartingSectionDto> Starting, IReadOnlyList<LifepathQuestionDto> Lifepath, string LifepathSource,
    RoleAbilityDto AbilityInfo);

public sealed record RoleAbilityDto(string Name, string Source, string Summary, IReadOnlyList<string> Points, Rules.RoleSplitRule? Split = null);

public sealed record StartingSectionDto(string Key, string Label, string Source, int? HumanityLoss, IReadOnlyList<StartingGroupDto> Groups);

public sealed record StartingGroupDto(int Index, IReadOnlyList<StartingOptionDto> Options);

public sealed record StartingOptionDto(int Index, string Label, IReadOnlyList<StartingItemDto> Items);

public sealed record StartingItemDto(string Slug, int? ItemId, string Name, int Qty, Caliber? Caliber, int? Rounds, ArmorSlot? Worn, bool MeatArm);

public sealed record LifepathQuestionDto(string Id, string Label, string LabelPt, string Dice, IReadOnlyList<string> Options, string? ShowIfQuestion, string? ShowIfValue);

public sealed record CulturalOriginDto(string Region, IReadOnlyList<string> Languages);

public sealed record LifepathTableDto(string Id, string Label, string LabelPt, string Dice, int Page, IReadOnlyList<string> Options);

public sealed record LifepathRelationsDto(
    IReadOnlyList<string> FriendRelationship, IReadOnlyList<string> EnemyWho, IReadOnlyList<string> EnemyCause,
    IReadOnlyList<string> EnemyResources, IReadOnlyList<string> EnemyRevenge, IReadOnlyList<string> LoveOutcome, string Source);

public sealed record CriticalInjuryDto(
    InjuryLocation Location, int Roll, string Name, string Effect, string? QuickFix, string Treatment, bool DeathSave, bool QuickFixHeals,
    int TreatmentDv = 17);

public sealed record NamedValueDto(string Id, string Label, int Value);

public sealed record StoreItemDto(
    int Id, string Slug, string Name, ItemCategory Category, int? Price, string? Source, int? Page,
    bool Fashion, bool Cyberware, IReadOnlyList<Caliber> Calibers, int? PerPack, string? Summary,
    CyberwareType? CyberType = null, BodyLocation? BodyLocation = null, int? HumanityLoss = null, string? HumanityLossDice = null,
    bool Foundational = false, string? Requirements = null, string? Description = null, string? Effect = null);

public enum StoreSort { Category, Name, Price }

public sealed record StorePageDto(IReadOnlyList<StoreItemDto> Items, int Total, int Page, int PageSize);

public sealed record CyberwareRulesDto(
    IReadOnlyList<string> MeatArmOptions, IReadOnlyList<string> MeatLegOptions, IReadOnlyList<string> AnyLimbOptions,
    IReadOnlyList<string> Coverings, IReadOnlyList<TherapyKindDto> Therapies, IReadOnlyList<string> TherapyPayments, string TherapySource,
    // the Skill Chip asks for its skill and costs by it (CP:R p.358)
    Rules.SkillChipRule? SkillChip = null);

public sealed record TherapyKindDto(string Id, string Label, int Cost, string Recovery, int Dv, int Materials, string Source);

public sealed record HousingDto(string Id, string Label, int? Rent, int? Buy, bool Corporate);

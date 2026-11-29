namespace CyberpunkDb.Application.Characters.Vehicles;

// The Vehicles tab: Moto picks, each vehicle with its numbers and what can still go on it.
public sealed record GarageReport(
    bool Nomad,
    int MotoRank,
    int PicksUsed,
    // Rank 10: every Family vehicle out at once (CP:R p.162)
    bool AllOut,
    IReadOnlyList<VehicleLine> Vehicles,
    // every catalog vehicle; CanPick = a Nomad can take it now through Moto / Nomad Access
    IReadOnlyList<VehicleChoice> Catalog,
    IReadOnlyList<string> Warnings,
    // what each Moto pick went to, oldest first
    IReadOnlyList<MotoPickLine> Picks)
{
    public int PicksFree => Math.Max(0, MotoRank - PicksUsed);
}

// Stock = a Family Motorpool vehicle of the core table (CP:R p.162); the others are named vehicles (Nomad Access)
public sealed record VehicleChoice(
    int ItemId, string Slug, string Name, string ClassLabel, int? MotoRank, int? Price, int? Sdp, int? Move, int? Seats, int? Sp,
    bool CanPick, string? Reason, string? Source, string Type, bool Stock);

// Kind: "vehicle" or "upgrade"
public sealed record MotoPickLine(string Kind, string Name, string VehicleId, string VehicleName, int? Rank);

public sealed record VehicleLine(
    string Id,
    int ItemId,
    string Slug,
    // nickname, else the catalog name
    string Name,
    string CatalogName,
    VehicleOrigin Origin,
    string Class,
    string ClassLabel,
    int SdpMax,
    int Sdp,
    int Sp,
    int Seats,
    int? Move,
    int? Mph,
    int? Rooms,
    // Bulletproof Glass HP (0 = ordinary glass, no cover)
    int GlassMax,
    int Glass,
    // with the character now (bought and crew vehicles always are)
    bool Out,
    DateOnly? InShopUntil,
    bool Destroyed,
    bool Damaged,
    int? PickedAtRank,
    int? Price,
    string? Source,
    IReadOnlyList<VehicleUpgradeLine> Upgrades,
    IReadOnlyList<VehicleWeaponLine> Weapons,
    IReadOnlyList<VehicleMountLine> Mounts,
    IReadOnlyList<WeaponChoice> MountCandidates,
    IReadOnlyList<UpgradeChoice> UpgradeOptions,
    IReadOnlyList<string> Traits,
    VehicleUpkeep Upkeep,
    IReadOnlyList<string> Warnings,
    DateOnly? LastMaintenance,
    string? Notes,
    // VehicleType (catalog art), Nomad Access, the player's picture and token
    string Type,
    int? MotoRank,
    string? ImageUrl,
    string? TokenUrl);

// Origin: "Included" (comes with the vehicle) or a VehicleUpgradeOrigin
public sealed record VehicleUpgradeLine(string? Id, int ItemId, string Slug, string Name, string Origin, int? PricePaid, int? PickedAtRank,
    int? MotoRank = null, string? Effect = null);

// onboard weapons fired by the driver with their Action (CP:R p.163-164)
public sealed record VehicleWeaponLine(string Upgrade, int? WeaponItemId, string Weapon, string? Damage, int? Rof, int? Magazine, string Operator, string? Note);

public sealed record VehicleMountLine(int Index, string? WeaponInstanceId, string? WeaponName);

public sealed record WeaponChoice(string InstanceId, string Name);

public sealed record CatalogChoice(int ItemId, string Name);

// Blocker = why it can't go on at all; MotoReason = why not through Moto
public sealed record UpgradeChoice(
    int ItemId, string Slug, string Name, int? MotoRank, int BuyPrice, int TechPrice, int TechDv,
    bool Moto, bool Buy, bool Tech, string? Blocker, string? MotoReason, int Count, bool Invented,
    IReadOnlyList<CatalogChoice> FreeWeapons, string? Source);

// Interface RED 5: Value = what needs upkeep; Covered = the Lifestyle pays for it; else a Vehicle Tech check at Dv.
// Lifestyle = the label of the Lifestyle that would cover it
public sealed record VehicleUpkeep(int Value, bool Exempt, bool Covered, int? Dv, string? Time, string? Lifestyle);

// what the Vehicles tab explains (served with GET characters/rules)
public sealed record VehicleRulesDto(
    string MotoNote, string MotoSource, string? OneOutNote, int AllOutRank, int Rank10UpgradePrice,
    int FamilyRepairFee, int FamilyRepairDays, string FamilyRepairSource, IReadOnlyList<MotoTierDto> Tiers,
    int MarketRank1, int MarketOther, string MarketSource,
    string RepairNote, string RepairSource, IReadOnlyList<RepairLevelDto> RepairLevels,
    string TechNote, string TechSource, string TechTime, int TechDv,
    string MaintenanceNote, string MaintenanceSource, IReadOnlyList<MalfunctionDto> Malfunctions,
    string HqGarageNote, string HqGarageSource, int? HqGarageItemId)
{
    public static VehicleRulesDto From(VehicleRuleBook book, Npcs.NpcCatalog catalog)
    {
        var d = book.Document;
        return new VehicleRulesDto(
            d.Moto.Note.ToString(), d.Moto.Source, d.Moto.OneOut.Note, d.Moto.AllOutRank, d.Moto.Rank10UpgradePrice.Value,
            d.Moto.FamilyRepair.Fee, d.Moto.FamilyRepair.Days, d.Moto.FamilyRepair.Source,
            d.Moto.Tiers.Select(t => new MotoTierDto(t.Min, t.Max, t.Vehicles.Select(s => catalog.Find(s)?.Name ?? s).ToList())).ToList(),
            d.Market.Rank1, d.Market.Other, d.Market.Source,
            d.Repair.Note.ToString(), d.Repair.Source, d.Repair.Levels.Select(l => new RepairLevelDto(l.Id, l.Label.ToString(), l.Dv, l.Time.ToString())).ToList(),
            d.Tech.Note.ToString(), d.Tech.Source, d.Tech.Time.ToString(), d.Tech.Dv,
            d.Maintenance.Note.ToString(), d.Maintenance.Source, d.Maintenance.Malfunctions.Select(m => new MalfunctionDto(m.Roll, m.Text.ToString())).ToList(),
            d.HqGarage.Note.ToString(), d.HqGarage.Source, catalog.Find(d.HqGarage.Vehicle)?.Id);
    }
}

public sealed record MotoTierDto(int Min, int Max, IReadOnlyList<string> Vehicles);

public sealed record RepairLevelDto(string Id, string Label, int Dv, string Time);

public sealed record MalfunctionDto(int Roll, string Text);

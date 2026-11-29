using System.Text.Json;
using System.Text.Json.Serialization;
using CyberpunkDb.Application.Encounters.Rules;
using CyberpunkDb.Application.Npcs.Rules;

namespace CyberpunkDb.Application.Characters.Vehicles;

// vehicle-rules.json: Nomad Family Motorpool (CP:R p.161-165), Nomad Access (Black Chrome p.9), upgrade limits,
// repair, Tech upgrades, optional upkeep (Interface RED 5) and the HQ Garage (No Place Like Home).
public sealed record VehicleDocument
{
    public string About { get; init; } = "";
    public VehicleClasses Classes { get; init; } = new();
    public MotoRule Moto { get; init; } = new();
    public MarketRule Market { get; init; } = new();
    public List<string> DefaultUpgradeTypes { get; init; } = [];
    public Dictionary<string, UpgradeRule> Upgrades { get; init; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, VehicleRule> Vehicles { get; init; } = new(StringComparer.OrdinalIgnoreCase);
    public RepairRule Repair { get; init; } = new();
    public TechUpgradeRule Tech { get; init; } = new();
    public MaintenanceRule Maintenance { get; init; } = new();
    public HqGarageRule HqGarage { get; init; } = new();
}

public sealed record VehicleClasses
{
    public string Source { get; init; } = "";
    public Dictionary<string, string> ByType { get; init; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, string> BySlug { get; init; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, List<string>> Domains { get; init; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, Text> Labels { get; init; } = new(StringComparer.OrdinalIgnoreCase);
}

public sealed record MotoRule
{
    public string Role { get; init; } = "Nomad";
    public string Source { get; init; } = "";
    public Text Note { get; init; } = new("", "");
    public Ruled<bool> OneOut { get; init; } = new();
    public int AllOutRank { get; init; } = 10;
    public Ruled<int> Rank10UpgradePrice { get; init; } = new();
    public FamilyRepairRule FamilyRepair { get; init; } = new();
    public List<string> Excluded { get; init; } = [];
    public List<MotoTier> Tiers { get; init; } = [];
}

public sealed record FamilyRepairRule(int Fee = 500, int Days = 7, string Source = "");

public sealed record MotoTier(int Min, int Max, List<string> Vehicles);

public sealed record MarketRule(int Rank1 = 1000, int Other = 5000, string Source = "");

// max: 1 by default (CP:R p.163 "an option can only be taken once per vehicle"), 0 = no limit; maxOn overrides it
// per vehicle class; unlimitedWith lifts the limit when the vehicle has that upgrade (Heavy Weapon Mount + Housing).
public sealed record UpgradeRule
{
    public List<string> Allow { get; init; } = ["all"];
    public List<string> Deny { get; init; } = [];
    public int Max { get; init; } = 1;
    public Dictionary<string, int> MaxOn { get; init; } = new(StringComparer.OrdinalIgnoreCase);
    public string? UnlimitedWith { get; init; }
    public List<string> Requires { get; init; } = [];
    // vehicle slug -> upgrades it needs first (Housing on a Compact Groundcar needs Heavy Chassis)
    public Dictionary<string, List<string>> RequiresFor { get; init; } = new(StringComparer.OrdinalIgnoreCase);
    public List<string> Conflicts { get; init; } = [];
    public UpgradeEffects? Effects { get; init; }
    public MountedWeaponRule? Weapon { get; init; }
    public bool Mount { get; init; }
    public List<string> FreeWeapons { get; init; } = [];
    public bool TechOnly { get; init; }
    public int? TechDv { get; init; }
    public string Source { get; init; } = "";
}

public sealed record UpgradeEffects(int Sp = 0, int Sdp = 0, int Seats = 0, int Move = 0, int Rooms = 0, List<int>? GlassHp = null, List<RoomSdp>? SdpByRooms = null);

public sealed record RoomSdp(int Min, int Sdp);

// operator: driver (with their Action) or passenger
public sealed record MountedWeaponRule(string Slug, string Operator = "driver", int? Magazine = null, Text? Note = null);

public sealed record VehicleRule
{
    public List<IncludedUpgrade> Included { get; init; } = [];
    public List<string> Incompatible { get; init; } = [];
    // null = defaultUpgradeTypes; [] = takes no upgrades (JetBoy)
    public List<string>? UpgradeTypes { get; init; }
    public int? Rooms { get; init; }
    public List<Text> Traits { get; init; } = [];
}

public sealed record IncludedUpgrade(string Slug, int Count = 1);

public sealed record RepairRule
{
    public string Source { get; init; } = "";
    public Text Note { get; init; } = new("", "");
    public List<RepairLevel> Levels { get; init; } = [];
}

public sealed record RepairLevel(string Id, Text Label, int Dv, Text Time);

public sealed record TechUpgradeRule
{
    public string Source { get; init; } = "";
    public int Dv { get; init; } = 24;
    public int Materials { get; init; } = 1000;
    public int MaxRank { get; init; } = 1;
    public bool OnePerVehicle { get; init; } = true;
    public Text Time { get; init; } = new("", "");
    public Text Note { get; init; } = new("", "");
}

public sealed record MaintenanceRule
{
    public string Source { get; init; } = "";
    public Text Note { get; init; } = new("", "");
    public List<MaintenanceTier> Tiers { get; init; } = [];
    public List<Malfunction> Malfunctions { get; init; } = [];
}

public sealed record MaintenanceTier(int Min, int Dv, Text Time, string Lifestyle);

public sealed record Malfunction(int Roll, Text Text);

public sealed record HqGarageRule
{
    public string Vehicle { get; init; } = "";
    public string Source { get; init; } = "";
    public Text Note { get; init; } = new("", "");
}

public sealed class VehicleRuleBook
{
    private const string Resource = "CyberpunkDb.Application.Characters.Rules.vehicle-rules.json";
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    private static readonly Lazy<VehicleRuleBook> EmbeddedBook = new(() =>
    {
        using var stream = typeof(VehicleRuleBook).Assembly.GetManifestResourceStream(Resource)
                           ?? throw new InvalidOperationException($"Recurso {Resource} não encontrado.");
        return new VehicleRuleBook(JsonSerializer.Deserialize<VehicleDocument>(stream, Json)
                                   ?? throw new InvalidOperationException("vehicle-rules.json vazio."));
    });

    public VehicleRuleBook(VehicleDocument document) => Document = document;

    public static VehicleRuleBook Embedded => EmbeddedBook.Value;

    public VehicleDocument Document { get; }

    public UpgradeRule? Upgrade(string slug) => Document.Upgrades.GetValueOrDefault(slug);

    public VehicleRule Vehicle(string slug) => Document.Vehicles.GetValueOrDefault(slug) ?? new VehicleRule();
}

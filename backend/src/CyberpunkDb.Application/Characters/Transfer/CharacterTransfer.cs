using System.Text.RegularExpressions;
using CyberpunkDb.Application.Common;
using CyberpunkDb.Application.Npcs;
using CyberpunkDb.Domain.Enums;
using CyberpunkDb.Application.Localization;

namespace CyberpunkDb.Application.Characters.Transfer;

// Moves one character between installs: sheet, history and portrait (derived values get recomputed). Item ids
// differ between databases, so the file maps each id to its slug and the import matches by slug.
public sealed record CharacterExportFile
{
    public const string FormatName = "night-city-character";
    public const int CurrentVersion = 1;

    public string Format { get; init; } = "";
    public int FormatVersion { get; init; }
    public DateTime ExportedAt { get; init; }
    // same character on another install; absent in files from older versions
    public Guid? Uid { get; init; }
    public CharacterSheet? Sheet { get; init; }
    public Dictionary<int, ExportedItem>? Items { get; init; }
    public List<ExportedEvent>? History { get; init; }
    public ExportedPortrait? Portrait { get; init; }
}

public sealed record ExportedItem(string Slug, string Name);

public sealed record ExportedEvent(
    CharacterEventKind Kind, string? Action, int? Amount, string? Before, string? After, string? Description, bool IsManual, DateTime CreatedAt);

public sealed record ExportedPortrait(string ContentType, string Data);

public static partial class CharacterTransfer
{
    // keeps the most recent ones
    public const int MaxHistory = 5000;

    public static Dictionary<int, ExportedItem> ReferencedItems(CharacterSheet sheet, NpcCatalog catalog) =>
        sheet.Inventory.Select(e => e.ItemId)
            .Concat(sheet.Cyberware.Select(c => c.ItemId))
            .Concat(sheet.Inventory.Select(e => e.Weapon?.LoadedAmmoItemId).OfType<int>())
            .Concat(sheet.Vehicles.Select(v => v.ItemId))
            .Concat(sheet.Vehicles.SelectMany(v => v.Upgrades).Select(u => u.ItemId))
            .Distinct()
            .Select(catalog.Find)
            .OfType<CatalogItem>()
            .ToDictionary(i => i.Id, i => new ExportedItem(i.Slug, i.Name));

    // Items missing here are dropped (with their options) and reported, never matched to something else.
    public static (CharacterSheet Sheet, List<string> Missing) Rebind(CharacterSheet sheet, IReadOnlyDictionary<int, ExportedItem> items, NpcCatalog catalog)
    {
        var missing = new List<string>();
        int? Map(int id) => items.TryGetValue(id, out var item) && catalog.Find(item.Slug) is { } found ? found.Id : null;
        string Label(int id) => items.TryGetValue(id, out var item) ? item.Name : $"item #{id}";

        var inventory = new List<InventoryEntry>();
        foreach (var e in sheet.Inventory)
        {
            if (Map(e.ItemId) is { } id) inventory.Add(e with { ItemId = id });
            else missing.Add(Label(e.ItemId));
        }
        var owned = inventory.Select(e => e.InstanceId).ToHashSet();
        inventory = inventory.Select(e =>
        {
            if (e.Wearable is { } worn) e = e with { Wearable = worn with { Options = (worn.Options ?? []).Where(owned.Contains).ToList() } };
            if (e.Weapon is not { } w) return e;
            int? ammo = null;
            if (w.LoadedAmmoItemId is { } loaded)
            {
                ammo = Map(loaded);
                if (ammo is null) missing.Add(L.T($"{Label(loaded)} (munição carregada)", $"{Label(loaded)} (loaded ammo)"));
            }
            return e with { Weapon = w with { LoadedAmmoItemId = ammo, Attachments = (w.Attachments ?? []).Where(owned.Contains).ToList() } };
        }).ToList();

        var dropped = sheet.Cyberware.Where(c => Map(c.ItemId) is null).Select(c => c.InstanceId).ToHashSet();
        missing.AddRange(sheet.Cyberware.Where(c => dropped.Contains(c.InstanceId)).Select(c => Label(c.ItemId)));
        for (var grew = true; grew;)
        {
            var orphans = sheet.Cyberware.Where(c => !dropped.Contains(c.InstanceId) && c.ParentInstanceId is { } p && dropped.Contains(p)).ToList();
            foreach (var o in orphans)
            {
                dropped.Add(o.InstanceId);
                missing.Add(L.T($"{Label(o.ItemId)} (instalado numa peça que ficou de fora)", $"{Label(o.ItemId)} (installed in a piece that was left out)"));
            }
            grew = orphans.Count > 0;
        }
        var cyberware = sheet.Cyberware.Where(c => !dropped.Contains(c.InstanceId)).Select(c => c with { ItemId = Map(c.ItemId)!.Value }).ToList();

        var vehicles = new List<CharacterVehicle>();
        foreach (var v in sheet.Vehicles)
        {
            if (Map(v.ItemId) is not { } vehicleId)
            {
                missing.Add(Label(v.ItemId));
                continue;
            }
            var upgrades = new List<VehicleUpgradeEntry>();
            foreach (var u in v.Upgrades)
            {
                if (Map(u.ItemId) is { } upgradeId) upgrades.Add(u with { ItemId = upgradeId });
                else missing.Add(L.T($"{Label(u.ItemId)} (upgrade de veículo)", $"{Label(u.ItemId)} (vehicle upgrade)"));
            }
            vehicles.Add(v with { ItemId = vehicleId, Upgrades = upgrades, MountedWeaponIds = v.MountedWeaponIds.Select(id => owned.Contains(id) ? id : "").ToList() });
        }

        return (sheet with
        {
            Inventory = inventory,
            Cyberware = cyberware,
            Vehicles = vehicles,
            Style = sheet.Style with { OutfitItems = (sheet.Style.OutfitItems ?? []).Where(owned.Contains).ToList() },
        }, missing);
    }

    // "Suzu-Neon.cyberpunk.json", no accents or symbols
    public static string FileName(CharacterIdentity identity)
    {
        static string Part(string? s) => NonAlphanumeric().Replace(TextNormalizer.Normalize(s), "-").Trim('-');
        var name = string.Join("-", new[] { Part(identity.Name), Part(identity.Handle) }.Where(p => p.Length > 0));
        return $"{(name.Length == 0 ? "personagem" : name)}.cyberpunk.json";
    }

    [GeneratedRegex("[^a-z0-9]+")]
    private static partial Regex NonAlphanumeric();
}

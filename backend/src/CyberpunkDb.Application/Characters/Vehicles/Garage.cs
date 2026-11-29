using CyberpunkDb.Application.Localization;
using CyberpunkDb.Application.Npcs;
using CyberpunkDb.Domain.Enums;

namespace CyberpunkDb.Application.Characters.Vehicles;

public enum UpgradeMode { Moto, Buy, Tech, Gift }

// Pure garage rules: vehicle classes, what an upgrade needs, effective stats and the sheet report.
// lifestyles = character-rules.json economy.lifestyles, from the cheapest up.
public sealed class Garage(VehicleRuleBook book, NpcCatalog catalog, IReadOnlyList<Rules.LifestyleOption> lifestyles)
{
    private VehicleDocument Doc => book.Document;

    public static int MotoRank(CharacterSheet sheet, VehicleRuleBook book) =>
        sheet.Roles.FirstOrDefault(r => r.Role.Equals(book.Document.Moto.Role, StringComparison.OrdinalIgnoreCase))?.Rank ?? 0;

    // a Family vehicle or a Moto upgrade each took one pick (CP:R p.161)
    public static int PicksUsed(CharacterSheet sheet) =>
        sheet.Vehicles.Count(v => v.Origin == VehicleOrigin.Family)
        + sheet.Vehicles.Sum(v => v.Upgrades.Count(u => u.Origin == VehicleUpgradeOrigin.Moto));

    public bool AllOut(CharacterSheet sheet) => MotoRank(sheet, book) >= Doc.Moto.AllOutRank;

    public string ClassOf(CatalogItem vehicle) =>
        Doc.Classes.BySlug.GetValueOrDefault(vehicle.Slug)
        ?? (vehicle.Vehicle is { } v ? Doc.Classes.ByType.GetValueOrDefault(v.Type.ToString()) : null)
        ?? "groundcar";

    public string ClassLabel(string cls) => Doc.Classes.Labels.TryGetValue(cls, out var t) ? t.ToString() : cls;

    // "all", a domain (land/sea/air) or a class
    private bool Matches(string token, string cls) =>
        token.Equals("all", StringComparison.OrdinalIgnoreCase) || token.Equals(cls, StringComparison.OrdinalIgnoreCase)
        || (Doc.Classes.Domains.TryGetValue(token, out var members) && members.Contains(cls, StringComparer.OrdinalIgnoreCase));

    // what a named vehicle comes with (already in its catalog stats)
    public IEnumerable<(string Slug, int Count)> Included(CatalogItem vehicle) =>
        book.Vehicle(vehicle.Slug).Included.Select(i => (i.Slug, i.Count));

    public int Count(CharacterVehicle v, CatalogItem vehicle, string slug) =>
        Included(vehicle).Where(i => i.Slug.Equals(slug, StringComparison.OrdinalIgnoreCase)).Sum(i => i.Count)
        + v.Upgrades.Count(u => catalog.Find(u.ItemId)?.Slug.Equals(slug, StringComparison.OrdinalIgnoreCase) == true);

    private bool Has(CharacterVehicle v, CatalogItem vehicle, string slug) => Count(v, vehicle, slug) > 0;

    private IEnumerable<string> AllSlugs(CharacterVehicle v, CatalogItem vehicle) =>
        Included(vehicle).Select(i => i.Slug).Concat(v.Upgrades.Select(u => catalog.Find(u.ItemId)?.Slug).OfType<string>());

    // can the vehicle class take it at all? (hidden from the options when not)
    public bool Fits(CatalogItem vehicle, CatalogItem upgrade)
    {
        if (upgrade.VehicleUpgrade is not { } info) return false;
        var types = book.Vehicle(vehicle.Slug).UpgradeTypes ?? Doc.DefaultUpgradeTypes;
        if (!types.Contains(info.Type.ToString(), StringComparer.OrdinalIgnoreCase)) return false;
        var rule = book.Upgrade(upgrade.Slug) ?? new UpgradeRule();
        var cls = ClassOf(vehicle);
        return rule.Allow.Any(a => Matches(a, cls)) && !rule.Deny.Any(d => Matches(d, cls));
    }

    // why this upgrade can't go on this vehicle now, whatever the way to get it; null = it can
    public string? Blocker(CharacterVehicle v, CatalogItem vehicle, CatalogItem upgrade)
    {
        if (!Fits(vehicle, upgrade))
            return L.T($"{vehicle.Name} não aceita {upgrade.Name} ({Doc.Classes.Source}).", $"{vehicle.Name} can't take {upgrade.Name} ({Doc.Classes.Source}).");
        var rule = book.Upgrade(upgrade.Slug) ?? new UpgradeRule();
        if (book.Vehicle(vehicle.Slug).Incompatible.Contains(upgrade.Slug, StringComparer.OrdinalIgnoreCase))
            return L.T($"{vehicle.Name} é incompatível com {upgrade.Name} (Black Chrome p.9).", $"{vehicle.Name} is incompatible with {upgrade.Name} (Black Chrome p.9).");
        var installed = AllSlugs(v, vehicle).ToList();
        var conflict = installed.FirstOrDefault(s => rule.Conflicts.Contains(s, StringComparer.OrdinalIgnoreCase)
                                                     || (book.Upgrade(s)?.Conflicts.Contains(upgrade.Slug, StringComparer.OrdinalIgnoreCase) ?? false));
        if (conflict is not null)
            return L.T($"{upgrade.Name} não combina com {Name(conflict)}.", $"{upgrade.Name} doesn't go with {Name(conflict)}.");
        var needs = rule.Requires.Concat(rule.RequiresFor.GetValueOrDefault(vehicle.Slug) ?? []).Where(r => !Has(v, vehicle, r)).ToList();
        if (needs.Count > 0)
            return L.T($"{upgrade.Name} precisa de {string.Join(", ", needs.Select(Name))} antes ({rule.Source}).", $"{upgrade.Name} needs {string.Join(", ", needs.Select(Name))} first ({rule.Source}).");
        var limit = Limit(rule, v, vehicle);
        if (limit > 0 && Count(v, vehicle, upgrade.Slug) >= limit)
            return limit == 1
                ? L.T($"{vehicle.Name} já tem {upgrade.Name}: só uma vez por veículo (CP:R p.163).", $"{vehicle.Name} already has {upgrade.Name}: once per vehicle (CP:R p.163).")
                : L.T($"{vehicle.Name} já tem {upgrade.Name} x{limit}, o máximo.", $"{vehicle.Name} already has {upgrade.Name} x{limit}, the maximum.");
        return null;
    }

    private int Limit(UpgradeRule rule, CharacterVehicle v, CatalogItem vehicle)
    {
        if (rule.UnlimitedWith is { } with && Has(v, vehicle, with)) return 0;
        return rule.MaxOn.TryGetValue(ClassOf(vehicle), out var max) ? max : rule.Max;
    }

    // a Moto pick needs a free pick and the Rank (CP:R p.161); invented upgrades never come from Moto
    public string? MotoBlocker(CharacterSheet sheet, CharacterVehicle v, CatalogItem upgrade)
    {
        if (v.Origin != VehicleOrigin.Family)
            return L.T("Upgrades pelo Moto só vão em veículos da família (CP:R p.161).", "Moto upgrades only go on Family vehicles (CP:R p.161).");
        if ((book.Upgrade(upgrade.Slug)?.TechOnly ?? false) || upgrade.VehicleUpgrade?.MotoRank is null)
            return L.T($"{upgrade.Name} não sai pelo Moto.", $"{upgrade.Name} doesn't come from Moto.");
        var rank = MotoRank(sheet, book);
        if (upgrade.VehicleUpgrade.MotoRank > rank)
            return L.T($"{upgrade.Name} pede Moto {upgrade.VehicleUpgrade.MotoRank} (você tem {rank}).", $"{upgrade.Name} needs Moto {upgrade.VehicleUpgrade.MotoRank} (you have {rank}).");
        return PicksUsed(sheet) >= rank
            ? L.T("Sem escolhas de Moto livres: cada Rank dá uma (CP:R p.161).", "No free Moto picks: each Rank gives one (CP:R p.161).")
            : null;
    }

    public string? VehicleMotoBlocker(CharacterSheet sheet, CatalogItem vehicle)
    {
        if (Doc.Moto.Excluded.Contains(vehicle.Slug, StringComparer.OrdinalIgnoreCase) || vehicle.Vehicle?.MotoRank is null)
            return L.T($"{vehicle.Name} não sai pelo Moto (Nomad Access N/A).", $"{vehicle.Name} doesn't come from Moto (Nomad Access N/A).");
        var rank = MotoRank(sheet, book);
        if (rank == 0) return L.T("Só Nomads têm o Family Motorpool (CP:R p.161).", "Only Nomads have the Family Motorpool (CP:R p.161).");
        if (vehicle.Vehicle.MotoRank > rank)
            return L.T($"{vehicle.Name} pede Moto {vehicle.Vehicle.MotoRank} (você tem {rank}).", $"{vehicle.Name} needs Moto {vehicle.Vehicle.MotoRank} (you have {rank}).");
        return PicksUsed(sheet) >= rank
            ? L.T("Sem escolhas de Moto livres: cada Rank dá uma (CP:R p.161).", "No free Moto picks: each Rank gives one (CP:R p.161).")
            : null;
    }

    // open market: catalog price, else Very Expensive for Rank 1 and Luxury above (CP:R p.163); a Rank 10 Nomad pays
    // 1,000eb for upgrades on Family vehicles (CP:R p.162)
    public int BuyPrice(CharacterSheet sheet, CharacterVehicle v, CatalogItem upgrade)
    {
        if (v.Origin == VehicleOrigin.Family && MotoRank(sheet, book) >= Doc.Moto.AllOutRank && !(book.Upgrade(upgrade.Slug)?.TechOnly ?? false))
            return Doc.Moto.Rank10UpgradePrice.Value;
        return upgrade.Price ?? (upgrade.VehicleUpgrade?.MotoRank is 1 ? Doc.Market.Rank1 : Doc.Market.Other);
    }

    public string? TechBlocker(CharacterVehicle v, CatalogItem upgrade)
    {
        var invented = book.Upgrade(upgrade.Slug)?.TechOnly ?? false;
        if (!invented && (upgrade.VehicleUpgrade?.MotoRank is not { } rank || rank > Doc.Tech.MaxRank))
            return L.T($"Um Tech só instala upgrades de Moto Rank {Doc.Tech.MaxRank} ou inventados ({Doc.Tech.Source}).", $"A Tech only installs Moto Rank {Doc.Tech.MaxRank} or invented upgrades ({Doc.Tech.Source}).");
        if (Doc.Tech.OnePerVehicle && v.Upgrades.Any(u => u.Origin == VehicleUpgradeOrigin.Tech))
            return L.T($"O veículo já tem um upgrade de Tech: só um por item ({Doc.Tech.Source}).", $"The vehicle already has a Tech upgrade: one per item ({Doc.Tech.Source}).");
        return null;
    }

    // Upgrade Expertise: 1,000eb of materials; invented ones: Cost #1 (the upgrade it goes in, 1,000eb) + Cost #2
    public int TechPrice(CatalogItem upgrade) =>
        (book.Upgrade(upgrade.Slug)?.TechOnly ?? false) ? Doc.Market.Rank1 + (upgrade.Price ?? 0) : Doc.Tech.Materials;

    public int TechDv(CatalogItem upgrade) => book.Upgrade(upgrade.Slug)?.TechDv ?? Doc.Tech.Dv;

    // effective numbers: catalog stats (named vehicles already count their upgrades) plus the ones added on the sheet
    public VehicleStats Stats(CharacterVehicle v, CatalogItem vehicle)
    {
        var info = vehicle.Vehicle;
        var added = v.Upgrades.Select(u => catalog.Find(u.ItemId)).OfType<CatalogItem>()
            .Select(u => (Item: u, Effects: book.Upgrade(u.Slug)?.Effects)).ToList();
        var rooms = book.Vehicle(vehicle.Slug).Rooms is { } baseRooms ? baseRooms + added.Sum(a => a.Effects?.Rooms ?? 0) : (int?)null;
        var sdp = (info?.Sdp ?? 0) + added.Sum(a => a.Effects?.Sdp ?? 0)
                  + added.Sum(a => a.Effects?.SdpByRooms is { } table ? table.LastOrDefault(t => (rooms ?? 0) >= t.Min)?.Sdp ?? 0 : 0);
        var sp = (info?.Sp ?? 0) + added.Sum(a => a.Effects?.Sp ?? 0);
        var seats = (info?.Seats ?? 0) + added.Sum(a => a.Effects?.Seats ?? 0);
        int? move = info?.Move is { } m ? Math.Max(0, m + added.Sum(a => a.Effects?.Move ?? 0)) : null;
        // Thin then Thick Bulletproof Glass (CP:R p.163)
        var glass = AllSlugs(v, vehicle).GroupBy(s => s, StringComparer.OrdinalIgnoreCase)
            .Select(g => book.Upgrade(g.Key)?.Effects?.GlassHp is { Count: > 0 } hp ? hp[Math.Min(g.Count(), hp.Count) - 1] : 0)
            .DefaultIfEmpty(0).Max();
        return new VehicleStats(sdp, sp, seats, move, info?.Mph, rooms, glass);
    }

    public int MountSlots(CharacterVehicle v, CatalogItem vehicle) =>
        AllSlugs(v, vehicle).Count(s => book.Upgrade(s)?.Mount ?? false);

    // two-handed ranged weapons from the inventory that aren't on another mount (CP:R p.164)
    public IReadOnlyList<WeaponChoice> MountCandidates(CharacterSheet sheet, CharacterVehicle v)
    {
        var elsewhere = sheet.Vehicles.Where(o => o.Id != v.Id).SelectMany(o => o.MountedWeaponIds).ToHashSet();
        return sheet.Inventory
            .Where(e => !elsewhere.Contains(e.InstanceId) && catalog.Find(e.ItemId) is { Weapon: { } w } && w.Hands >= 2 && w.Calibers.Count > 0)
            .Select(e => new WeaponChoice(e.InstanceId, catalog.Find(e.ItemId)!.Name))
            .ToList();
    }

    // Interface RED 5: upkeep of what wasn't lent by the Family
    public VehicleUpkeep Upkeep(CharacterSheet sheet, CharacterVehicle v, CatalogItem vehicle)
    {
        var value = (v.Origin == VehicleOrigin.Family ? 0 : v.PricePaid ?? vehicle.Price ?? 0)
                    + v.Upgrades.Where(u => u.Origin != VehicleUpgradeOrigin.Moto).Sum(u => u.PricePaid ?? catalog.Find(u.ItemId)?.Price ?? 0);
        if (value == 0) return new VehicleUpkeep(0, true, true, null, null, null);
        var tier = Doc.Maintenance.Tiers.LastOrDefault(t => value >= t.Min);
        if (tier is null) return new VehicleUpkeep(value, false, true, null, null, null);
        var mine = sheet.Housing.LifestyleId is { } id ? lifestyles.ToList().FindIndex(l => l.Id.Equals(id, StringComparison.OrdinalIgnoreCase)) : -1;
        // Techs count their Lifestyle as one level higher
        if (mine >= 0 && sheet.Roles.Any(r => r.Role.Equals("Tech", StringComparison.OrdinalIgnoreCase))) mine++;
        var needed = lifestyles.ToList().FindIndex(l => l.Id.Equals(tier.Lifestyle, StringComparison.OrdinalIgnoreCase));
        return new VehicleUpkeep(value, false, mine >= needed && needed >= 0, tier.Dv, tier.Time.ToString(),
            needed >= 0 ? lifestyles[needed].Label : tier.Lifestyle);
    }

    private string Name(string slug) => catalog.Find(slug)?.Name ?? slug;

    public GarageReport Report(CharacterSheet sheet)
    {
        var rank = MotoRank(sheet, book);
        var used = PicksUsed(sheet);
        var nomad = rank > 0 || sheet.Roles.Any(r => r.Role.Equals(Doc.Moto.Role, StringComparison.OrdinalIgnoreCase));
        var upgrades = catalog.Items.Where(i => i.VehicleUpgrade is { Type: not VehicleUpgradeType.Consumable }).OrderBy(i => i.VehicleUpgrade!.MotoRank ?? 99).ThenBy(i => i.Name).ToList();

        var lines = sheet.Vehicles.Select(v => Line(sheet, v, upgrades)).OfType<VehicleLine>().ToList();
        var warnings = new List<string>();
        if (used > rank && nomad)
            warnings.Add(L.T($"{used} escolhas de Moto para Rank {rank}: desfaça {used - rank} (CP:R p.161).", $"{used} Moto picks for Rank {rank}: undo {used - rank} (CP:R p.161)."));

        var stock = Doc.Moto.Tiers.SelectMany(t => t.Vehicles).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var choices = catalog.Items.Where(i => i.Vehicle is not null)
            .OrderBy(i => i.Vehicle!.MotoRank ?? 99).ThenBy(i => i.Name)
            .Select(i =>
            {
                var blocked = VehicleMotoBlocker(sheet, i);
                return new VehicleChoice(i.Id, i.Slug, i.Name, ClassLabel(ClassOf(i)), i.Vehicle!.MotoRank, i.Price, i.Vehicle.Sdp, i.Vehicle.Move, i.Vehicle.Seats,
                    i.Vehicle.Sp, blocked is null, blocked, Source(i), i.Vehicle.Type.ToString(), stock.Contains(i.Slug));
            })
            .ToList();

        var picks = sheet.Vehicles.Where(v => v.Origin == VehicleOrigin.Family)
            .Select(v => (At: v.AcquiredAt, Line: new MotoPickLine("vehicle", Display(v), v.Id, Display(v), v.PickedAtRank)))
            .Concat(sheet.Vehicles.SelectMany(v => v.Upgrades.Where(u => u.Origin == VehicleUpgradeOrigin.Moto)
                .Select(u => (At: u.InstalledAt, Line: new MotoPickLine("upgrade", catalog.Find(u.ItemId)?.Name ?? "?", v.Id, Display(v), u.PickedAtRank)))))
            .OrderBy(p => p.At ?? DateTime.MinValue)
            .Select(p => p.Line)
            .ToList();
        return new GarageReport(nomad, rank, used, AllOut(sheet), lines, choices, warnings, picks);
    }

    private VehicleLine? Line(CharacterSheet sheet, CharacterVehicle v, IReadOnlyList<CatalogItem> upgrades)
    {
        if (catalog.Find(v.ItemId) is not { } item) return null;
        var rule = book.Vehicle(item.Slug);
        var stats = Stats(v, item);
        var cls = ClassOf(item);
        var sdp = Math.Clamp(v.CurrentSdp ?? stats.Sdp, 0, stats.Sdp);
        var glass = Math.Clamp(v.CurrentGlassHp ?? stats.Glass, 0, stats.Glass);

        var installed = Included(item)
            .SelectMany(i => Enumerable.Repeat(i.Slug, i.Count))
            .Select(slug => catalog.Find(slug) is { } u ? new VehicleUpgradeLine(null, u.Id, u.Slug, u.Name, "Included", null, null, u.VehicleUpgrade?.MotoRank, u.VehicleUpgrade?.Effect) : null)
            .OfType<VehicleUpgradeLine>()
            .Concat(v.Upgrades.Select(u => catalog.Find(u.ItemId) is { } ui
                ? new VehicleUpgradeLine(u.Id, ui.Id, ui.Slug, ui.Name, u.Origin.ToString(), u.PricePaid, u.PickedAtRank, ui.VehicleUpgrade?.MotoRank, ui.VehicleUpgrade?.Effect)
                : null).OfType<VehicleUpgradeLine>())
            .ToList();

        var weapons = installed
            .Select(u => (Upgrade: u, Rule: book.Upgrade(u.Slug)?.Weapon))
            .Where(x => x.Rule is not null)
            .Select(x =>
            {
                var weapon = catalog.Find(x.Rule!.Slug);
                return new VehicleWeaponLine(x.Upgrade.Name, weapon?.Id, weapon?.Name ?? x.Rule.Slug, weapon?.Weapon?.Damage, weapon?.Weapon?.Rof,
                    x.Rule.Magazine ?? weapon?.Weapon?.Magazine, x.Rule.Operator, x.Rule.Note?.ToString());
            })
            .ToList();

        var slots = MountSlots(v, item);
        var mounts = Enumerable.Range(0, slots).Select(i =>
        {
            var id = i < v.MountedWeaponIds.Count ? v.MountedWeaponIds[i] : null;
            var entry = id is null ? null : sheet.Inventory.FirstOrDefault(e => e.InstanceId == id);
            return new VehicleMountLine(i, entry?.InstanceId, entry is null ? null : catalog.Find(entry.ItemId)?.Name);
        }).ToList();

        var options = upgrades.Where(u => Fits(item, u)).Select(u =>
        {
            var urule = book.Upgrade(u.Slug) ?? new UpgradeRule();
            var blocker = Blocker(v, item, u);
            var moto = blocker ?? MotoBlocker(sheet, v, u);
            var tech = blocker ?? TechBlocker(v, u);
            var buy = blocker ?? (urule.TechOnly ? L.T("Upgrade inventado: só um Tech instala.", "Invented upgrade: only a Tech installs it.") : null);
            var free = urule.Mount && Count(v, item, u.Slug) == 0
                ? urule.FreeWeapons.Select(s => catalog.Find(s)).OfType<CatalogItem>().Select(w => new CatalogChoice(w.Id, w.Name)).ToList()
                : [];
            return new UpgradeChoice(u.Id, u.Slug, u.Name, u.VehicleUpgrade!.MotoRank, BuyPrice(sheet, v, u), TechPrice(u), TechDv(u),
                moto is null, buy is null, tech is null, blocker, moto, Count(v, item, u.Slug), urule.TechOnly, free, Source(u));
        }).ToList();

        var warnings = new List<string>();
        if (v.Origin == VehicleOrigin.Family && v.PickedAtRank is { } picked && picked > MotoRank(sheet, book))
            warnings.Add(L.T($"Escolhido no Moto {picked}, acima do Rank atual.", $"Picked at Moto {picked}, above the current Rank."));
        foreach (var u in v.Upgrades)
        {
            if (catalog.Find(u.ItemId) is not { } ui) continue;
            // re-check what was added before (rules or the vehicle changed)
            var other = v with { Upgrades = v.Upgrades.Where(o => o.Id != u.Id).ToList() };
            if (Blocker(other, item, ui) is { } reason) warnings.Add(reason);
        }
        if (v.MountedWeaponIds.Count > slots)
            warnings.Add(L.T("Há armas montadas sem suporte.", "There are mounted weapons without a mount."));

        return new VehicleLine(
            v.Id, item.Id, item.Slug, v.Nickname ?? item.Name, item.Name, v.Origin, cls, ClassLabel(cls),
            stats.Sdp, sdp, stats.Sp, stats.Seats, stats.Move, stats.Mph, stats.Rooms, stats.Glass, glass,
            v.Origin != VehicleOrigin.Family || v.Out || AllOut(sheet), v.InShopUntil, sdp <= 0, v.Damaged, v.PickedAtRank,
            v.PricePaid ?? (v.Origin == VehicleOrigin.Family ? null : item.Price), Source(item),
            installed, weapons, mounts, slots > 0 ? MountCandidates(sheet, v) : [], options,
            rule.Traits.Select(t => t.ToString()).ToList(), Upkeep(sheet, v, item), warnings, v.LastMaintenance, v.Notes,
            item.Vehicle?.Type.ToString() ?? "Car", item.Vehicle?.MotoRank,
            v.ImageMediaId is { } image ? Table.MediaService.UrlOf(image) : null, v.TokenMediaId is { } token ? Table.MediaService.UrlOf(token) : null);
    }

    private string Display(CharacterVehicle v) => v.Nickname ?? catalog.Find(v.ItemId)?.Name ?? "?";

    private static string? Source(CatalogItem i) => i.SourceBook is null ? null : i.Page is { } p ? $"{i.SourceBook} p.{p}" : i.SourceBook;
}

public sealed record VehicleStats(int Sdp, int Sp, int Seats, int? Move, int? Mph, int? Rooms, int Glass);

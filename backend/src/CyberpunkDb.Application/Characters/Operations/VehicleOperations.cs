using CyberpunkDb.Application.Characters.Calculation;
using CyberpunkDb.Application.Characters.Rules;
using CyberpunkDb.Application.Characters.Validation;
using CyberpunkDb.Application.Characters.Vehicles;
using CyberpunkDb.Application.Localization;
using CyberpunkDb.Domain.Enums;

namespace CyberpunkDb.Application.Characters.Operations;

// The garage: Family vehicles through Moto (CP:R p.161-165), bought or given vehicles, the HQ crew car
// (No Place Like Home p.3), upgrades, damage and repair, mounts and the optional upkeep (Interface RED 5).
public sealed class VehicleOperations(CharacterRuleBook rules, CharacterCalculator calculator)
{
    private static VehicleDocument Doc => VehicleRuleBook.Embedded.Document;

    private Garage Garage(CharacterChange change) => calculator.Garage(change.Catalog);

    public CharacterSheet Add(CharacterSheet sheet, AddVehicleRequest request, CharacterChange change)
    {
        var item = change.Item(request.ItemId);
        if (item.Vehicle is null) throw CharacterChange.Refuse("itemId", L.T($"{item.Name} não é um veículo.", $"{item.Name} isn't a vehicle."));
        change.Sheet = sheet;
        var garage = Garage(change);
        var rank = Vehicles.Garage.MotoRank(sheet, VehicleRuleBook.Embedded);
        var nickname = CharacterIdentity.Blank(request.Nickname);
        int? paid = null;
        string what;
        switch (request.Mode)
        {
            case VehicleAcquisition.Moto:
                if (garage.VehicleMotoBlocker(sheet, item) is { } reason) throw CharacterChange.Refuse("itemId", reason);
                what = L.T($"{item.Name} entra na frota da família (Moto {rank}).", $"{item.Name} joins the Family Motorpool (Moto {rank}).");
                break;
            case VehicleAcquisition.Buy:
                RequireFinalized(L.T("Veículos são Super Luxury e só se compram depois da criação, com um Fixer ou Night Market (CP:R p.385).", "Vehicles are Super Luxury and are bought after creation, through a Fixer or a Night Market (CP:R p.385)."));
                if (item.Price is not { } price) throw CharacterChange.Refuse("itemId", L.T($"{item.Name} não tem preço de catálogo.", $"{item.Name} has no catalog price."));
                sheet = Payments.Charge(rules, sheet, BudgetPool.Balance, price, item.Name, change);
                paid = price;
                what = L.T($"{item.Name} comprado.", $"{item.Name} bought.");
                break;
            case VehicleAcquisition.Crew:
                what = L.T($"{item.Name} da Garagem do QG ({Doc.HqGarage.Source}).", $"{item.Name} from the HQ Garage ({Doc.HqGarage.Source}).");
                break;
            default:
                what = L.T($"{item.Name} recebido sem custo.", $"{item.Name} received at no cost.");
                break;
        }

        var origin = request.Mode switch
        {
            VehicleAcquisition.Moto => VehicleOrigin.Family,
            VehicleAcquisition.Crew => VehicleOrigin.Crew,
            _ => VehicleOrigin.Owned,
        };
        change.Sheet = sheet;
        var vehicle = new CharacterVehicle
        {
            Id = change.NewId("veh"),
            ItemId = item.Id,
            Origin = origin,
            Nickname = nickname,
            // the first Family vehicle goes out with the Nomad
            Out = origin == VehicleOrigin.Family && !sheet.Vehicles.Any(v => v.Origin == VehicleOrigin.Family && v.Out),
            PickedAtRank = origin == VehicleOrigin.Family ? rank : null,
            PricePaid = paid,
            AcquiredAt = change.Now,
        };
        change.Log(CharacterEventKind.Edit, "vehicle-add", what, manual: request.Mode == VehicleAcquisition.Gift);
        return sheet with { Vehicles = [.. sheet.Vehicles, vehicle] };

        void RequireFinalized(string message)
        {
            if (!sheet.Creation.Finalized) throw CharacterChange.Refuse("mode", message);
        }
    }

    // Family vehicle = undoing a Moto pick (they can't be sold, CP:R p.162); the others just leave the garage
    public CharacterSheet Remove(CharacterSheet sheet, RemoveVehicleRequest request, CharacterChange change)
    {
        var vehicle = Find(sheet, request.VehicleId);
        var name = Name(vehicle, change);
        var what = vehicle.Origin == VehicleOrigin.Family
            ? L.T($"Escolha de Moto desfeita: {name} volta para a família.", $"Moto pick undone: {name} goes back to the Family.")
            : L.T($"{name} saiu da garagem.", $"{name} left the garage.");
        change.Log(CharacterEventKind.Edit, "vehicle-remove", what, manual: true);
        return sheet with { Vehicles = sheet.Vehicles.Where(v => v.Id != vehicle.Id).ToList() };
    }

    public CharacterSheet AddUpgrade(CharacterSheet sheet, VehicleUpgradeRequest request, CharacterChange change)
    {
        var vehicle = Find(sheet, request.VehicleId);
        var item = change.Item(vehicle.ItemId);
        var upgrade = change.Item(request.ItemId);
        change.Sheet = sheet;
        var garage = Garage(change);
        if (garage.Blocker(vehicle, item, upgrade) is { } blocked) throw CharacterChange.Refuse("itemId", blocked);
        var rank = Vehicles.Garage.MotoRank(sheet, VehicleRuleBook.Embedded);
        var firstMount = (VehicleRuleBook.Embedded.Upgrade(upgrade.Slug)?.Mount ?? false) && garage.Count(vehicle, item, upgrade.Slug) == 0;
        int? paid = null;
        string what;
        VehicleUpgradeOrigin origin;
        switch (request.Mode)
        {
            case UpgradeMode.Moto:
                if (garage.MotoBlocker(sheet, vehicle, upgrade) is { } reason) throw CharacterChange.Refuse("mode", reason);
                origin = VehicleUpgradeOrigin.Moto;
                what = L.T($"{upgrade.Name} em {Name(vehicle, change)} (escolha de Moto {rank}).", $"{upgrade.Name} on {Name(vehicle, change)} (Moto {rank} pick).");
                break;
            case UpgradeMode.Buy:
                if (!sheet.Creation.Finalized) throw CharacterChange.Refuse("mode", L.T("Upgrades se compram depois da criação; na criação use as escolhas de Moto.", "Upgrades are bought after creation; during creation use the Moto picks."));
                if (VehicleRuleBook.Embedded.Upgrade(upgrade.Slug)?.TechOnly ?? false)
                    throw CharacterChange.Refuse("mode", L.T("Upgrade inventado: só um Tech instala.", "Invented upgrade: only a Tech installs it."));
                paid = garage.BuyPrice(sheet, vehicle, upgrade);
                sheet = Payments.Charge(rules, sheet, BudgetPool.Balance, paid.Value, $"{upgrade.Name} ({Name(vehicle, change)})", change);
                origin = VehicleUpgradeOrigin.Bought;
                what = L.T($"{upgrade.Name} instalado em {Name(vehicle, change)}.", $"{upgrade.Name} installed on {Name(vehicle, change)}.");
                break;
            case UpgradeMode.Tech:
                if (!sheet.Creation.Finalized) throw CharacterChange.Refuse("mode", L.T("Upgrades de Tech entram depois da criação.", "Tech upgrades come after creation."));
                if (garage.TechBlocker(vehicle, upgrade) is { } techReason) throw CharacterChange.Refuse("mode", techReason);
                paid = garage.TechPrice(upgrade);
                sheet = Payments.Charge(rules, sheet, BudgetPool.Balance, paid.Value, L.T($"material de {upgrade.Name}", $"{upgrade.Name} materials"), change);
                origin = VehicleUpgradeOrigin.Tech;
                what = L.T($"{upgrade.Name} instalado por um Tech em {Name(vehicle, change)} (DV{garage.TechDv(upgrade)}, {Doc.Tech.Time.Pt}).",
                    $"{upgrade.Name} installed by a Tech on {Name(vehicle, change)} (DV{garage.TechDv(upgrade)}, {Doc.Tech.Time.En}).");
                break;
            default:
                origin = VehicleUpgradeOrigin.Gift;
                what = L.T($"{upgrade.Name} em {Name(vehicle, change)}, sem custo.", $"{upgrade.Name} on {Name(vehicle, change)}, at no cost.");
                break;
        }

        change.Sheet = sheet;
        var entry = new VehicleUpgradeEntry
        {
            Id = change.NewId("vup"), ItemId = upgrade.Id, Origin = origin, PricePaid = paid, InstalledAt = change.Now,
            PickedAtRank = origin == VehicleUpgradeOrigin.Moto ? rank : null,
        };
        change.Log(CharacterEventKind.Edit, "vehicle-upgrade", what, manual: origin == VehicleUpgradeOrigin.Gift);
        var updated = vehicle with { Upgrades = [.. vehicle.Upgrades, entry] };
        var inventory = sheet.Inventory;

        // the first Heavy Weapon Mount comes with a weapon from the Family (CP:R p.164)
        if (request.FreeWeaponItemId is { } freeId)
        {
            var free = VehicleRuleBook.Embedded.Upgrade(upgrade.Slug)?.FreeWeapons ?? [];
            var weapon = change.Item(freeId);
            if (!firstMount || !free.Contains(weapon.Slug, StringComparer.OrdinalIgnoreCase))
                throw CharacterChange.Refuse("freeWeaponItemId", L.T("Essa arma não vem com o suporte.", "That weapon doesn't come with the mount."));
            change.Sheet = sheet with { Vehicles = sheet.Vehicles.Select(v => v.Id == vehicle.Id ? updated : v).ToList() };
            var weaponId = change.NewId("it");
            inventory = [.. inventory, new InventoryEntry { InstanceId = weaponId, ItemId = weapon.Id, Origin = ItemOrigin.Gift, PricePaid = 0, Notes = upgrade.Name }];
            updated = updated with { MountedWeaponIds = [.. updated.MountedWeaponIds, weaponId] };
            change.Log(CharacterEventKind.Edit, "vehicle-mount", L.T($"{weapon.Name} vem com o suporte (CP:R p.164).", $"{weapon.Name} comes with the mount (CP:R p.164)."));
        }
        return sheet with { Inventory = inventory, Vehicles = sheet.Vehicles.Select(v => v.Id == vehicle.Id ? updated : v).ToList() };
    }

    // a Moto upgrade gives the pick back; money spent is not refunded
    public CharacterSheet RemoveUpgrade(CharacterSheet sheet, RemoveVehicleUpgradeRequest request, CharacterChange change)
    {
        var vehicle = Find(sheet, request.VehicleId);
        var entry = vehicle.Upgrades.FirstOrDefault(u => u.Id == request.UpgradeId)
                    ?? throw CharacterChange.Refuse("upgradeId", L.T("Upgrade não encontrado (os de fábrica não saem).", "Upgrade not found (built-in ones can't be removed)."));
        var name = change.Item(entry.ItemId).Name;
        change.Log(CharacterEventKind.Edit, "vehicle-upgrade-remove", entry.Origin == VehicleUpgradeOrigin.Moto
            ? L.T($"Escolha de Moto desfeita: {name} sai de {Name(vehicle, change)}.", $"Moto pick undone: {name} comes off {Name(vehicle, change)}.")
            : L.T($"{name} retirado de {Name(vehicle, change)}.", $"{name} removed from {Name(vehicle, change)}."), manual: true);
        var updated = vehicle with { Upgrades = vehicle.Upgrades.Where(u => u.Id != entry.Id).ToList() };
        // weapons left without a mount come off
        var slots = Garage(change).MountSlots(updated, change.Item(vehicle.ItemId));
        if (updated.MountedWeaponIds.Count > slots) updated = updated with { MountedWeaponIds = updated.MountedWeaponIds.Take(slots).ToList() };
        return Replace(sheet, updated);
    }

    public CharacterSheet SetState(CharacterSheet sheet, VehicleStateRequest request, CharacterChange change)
    {
        var vehicle = Find(sheet, request.VehicleId);
        var name = Name(vehicle, change);
        var updated = vehicle;
        var vehicles = sheet.Vehicles;
        if (request.Out is { } wantOut && wantOut != vehicle.Out)
        {
            if (vehicle.Origin != VehicleOrigin.Family)
                throw CharacterChange.Refuse("out", L.T("Só veículos da família ficam guardados com ela.", "Only Family vehicles stay with the Family."));
            if (wantOut && vehicle.InShopUntil is { } shop && shop > DateOnly.FromDateTime(change.Now))
                throw CharacterChange.Refuse("out", L.T($"{name} está na oficina da família até {shop:dd/MM}.", $"{name} is in the Family shop until {shop:MM/dd}."));
            updated = updated with { Out = wantOut };
            var allOut = Garage(change).AllOut(sheet);
            // one Family vehicle out at a time below Rank 10; the swap arrives the next morning (CP:R p.162)
            if (wantOut && !allOut)
                vehicles = vehicles.Select(v => v.Origin == VehicleOrigin.Family && v.Id != vehicle.Id ? v with { Out = false } : v).ToList();
            change.Log(CharacterEventKind.Edit, "vehicle-out", wantOut
                ? L.T(allOut ? $"{name} saiu com o Nomad." : $"{name} pedido à família: chega na manhã seguinte se ela estiver perto (CP:R p.162).",
                      allOut ? $"{name} is out with the Nomad." : $"{name} asked from the Family: it arrives the next morning if they're close by (CP:R p.162).")
                : L.T($"{name} voltou para a família.", $"{name} went back to the Family."));
        }
        if (request.Nickname is not null) updated = updated with { Nickname = CharacterIdentity.Blank(request.Nickname) };
        if (request.Notes is not null) updated = updated with { Notes = CharacterIdentity.Blank(request.Notes) };
        if (request.Damaged is { } damaged && damaged != vehicle.Damaged)
        {
            updated = updated with { Damaged = damaged };
            change.Log(CharacterEventKind.Edit, "vehicle-damaged", damaged
                ? L.T($"{name} ficou Danificado (Interface RED 5 p.4).", $"{name} is Damaged (Interface RED 5 p.4).")
                : L.T($"{name} não está mais Danificado.", $"{name} is no longer Damaged."));
        }
        if (request.ImageMediaId is not null) updated = updated with { ImageMediaId = Media(request.ImageMediaId, "imageMediaId") };
        if (request.TokenMediaId is not null) updated = updated with { TokenMediaId = Media(request.TokenMediaId, "tokenMediaId") };
        if (request.Maintained == true)
        {
            updated = updated with { LastMaintenance = DateOnly.FromDateTime(change.Now) };
            change.Log(CharacterEventKind.Edit, "vehicle-maintenance", L.T($"Manutenção do mês feita em {name}.", $"Monthly upkeep done on {name}."));
        }
        return sheet with { Vehicles = vehicles.Select(v => v.Id == vehicle.Id ? updated : v).ToList() };
    }

    // Amount > 0 = damage that got past SP; < 0 = repair. Glass = the Bulletproof Glass HP instead of the SDP.
    public CharacterSheet Damage(CharacterSheet sheet, VehicleDamageRequest request, CharacterChange change)
    {
        if (request.Amount == 0) return sheet;
        var vehicle = Find(sheet, request.VehicleId);
        var stats = Garage(change).Stats(vehicle, change.Item(vehicle.ItemId));
        var name = Name(vehicle, change);
        if (request.Glass)
        {
            if (stats.Glass == 0) throw CharacterChange.Refuse("glass", L.T($"{name} não tem Bulletproof Glass: o vidro comum não tem HP (CP:R p.191).", $"{name} has no Bulletproof Glass: ordinary glass has no HP (CP:R p.191)."));
            var before = vehicle.CurrentGlassHp ?? stats.Glass;
            var after = Math.Clamp(before - request.Amount, 0, stats.Glass);
            change.Log(CharacterEventKind.Combat, "vehicle-glass", L.T($"Vidro de {name}: {before} → {after} HP.", $"{name} glass: {before} → {after} HP."), -request.Amount, before.ToString(), after.ToString(), manual: true);
            return Replace(sheet, vehicle with { CurrentGlassHp = after >= stats.Glass ? null : after });
        }
        var sdpBefore = Math.Min(vehicle.CurrentSdp ?? stats.Sdp, stats.Sdp);
        var sdpAfter = Math.Clamp(sdpBefore - request.Amount, 0, stats.Sdp);
        var line = request.Amount > 0
            ? L.T($"{name} levou {request.Amount} de dano: {sdpBefore} → {sdpAfter} SDP.", $"{name} took {request.Amount} damage: {sdpBefore} → {sdpAfter} SDP.")
            : L.T($"{name} consertado: {sdpBefore} → {sdpAfter} SDP.", $"{name} repaired: {sdpBefore} → {sdpAfter} SDP.");
        if (sdpAfter == 0 && sdpBefore > 0)
            line += L.T(" Destruído: não anda nem serve de cobertura até ser consertado (CP:R p.191).", " Destroyed: it can't move or give cover until repaired (CP:R p.191).");
        change.Log(CharacterEventKind.Combat, "vehicle-damage", line, -request.Amount, sdpBefore.ToString(), sdpAfter.ToString(), manual: true);
        return Replace(sheet, vehicle with { CurrentSdp = sdpAfter >= stats.Sdp ? null : sdpAfter });
    }

    // a destroyed Family vehicle: the Family fixes it in a week for 500eb (CP:R p.162)
    public CharacterSheet FamilyRepair(CharacterSheet sheet, VehicleRefRequest request, CharacterChange change)
    {
        var vehicle = Find(sheet, request.VehicleId);
        var name = Name(vehicle, change);
        if (vehicle.Origin != VehicleOrigin.Family)
            throw CharacterChange.Refuse("vehicleId", L.T("Só a família conserta os veículos dela.", "Only the Family fixes its own vehicles."));
        var stats = Garage(change).Stats(vehicle, change.Item(vehicle.ItemId));
        if ((vehicle.CurrentSdp ?? stats.Sdp) > 0)
            throw CharacterChange.Refuse("vehicleId", L.T($"{name} não está destruído: o conserto do dia a dia é com o Nomad (CP:R p.162).", $"{name} isn't destroyed: day-to-day repairs are the Nomad's job (CP:R p.162)."));
        var fee = Doc.Moto.FamilyRepair;
        sheet = Payments.Charge(rules, sheet, BudgetPool.Balance, fee.Fee, L.T($"conserto de {name} pela família", $"Family repair of {name}"), change);
        var ready = DateOnly.FromDateTime(change.Now).AddDays(fee.Days);
        change.Log(CharacterEventKind.Edit, "vehicle-family-repair", L.T($"{name} na oficina da família até {ready:dd/MM} ({fee.Source}).", $"{name} in the Family shop until {ready:MM/dd} ({fee.Source})."));
        return Replace(sheet, vehicle with { CurrentSdp = null, CurrentGlassHp = null, InShopUntil = ready, Out = false, Damaged = false });
    }

    // Vehicle Heavy Weapon Mount: a two-handed ranged weapon from the inventory (CP:R p.164); null takes it off
    public CharacterSheet Mount(CharacterSheet sheet, VehicleMountRequest request, CharacterChange change)
    {
        var vehicle = Find(sheet, request.VehicleId);
        var garage = Garage(change);
        var slots = garage.MountSlots(vehicle, change.Item(vehicle.ItemId));
        if (request.Index < 0 || request.Index >= slots)
            throw CharacterChange.Refuse("index", L.T("Esse veículo não tem esse suporte de arma.", "That vehicle doesn't have that weapon mount."));
        var mounted = vehicle.MountedWeaponIds.ToList();
        while (mounted.Count <= request.Index) mounted.Add("");
        if (request.WeaponInstanceId is { } id)
        {
            if (garage.MountCandidates(sheet, vehicle).All(c => c.InstanceId != id))
                throw CharacterChange.Refuse("weaponInstanceId", L.T("Escolha uma arma de fogo de duas mãos do inventário que não esteja em outro suporte (CP:R p.164).", "Pick a two-handed ranged weapon from the inventory that isn't on another mount (CP:R p.164)."));
            mounted = mounted.Select(m => m == id ? "" : m).ToList();
            mounted[request.Index] = id;
            var weaponName = change.Item(sheet.Inventory.First(e => e.InstanceId == id).ItemId).Name;
            change.Log(CharacterEventKind.Edit, "vehicle-mount", L.T($"{weaponName} no suporte de {Name(vehicle, change)}.", $"{weaponName} on {Name(vehicle, change)}'s mount."));
        }
        else
        {
            mounted[request.Index] = "";
            change.Log(CharacterEventKind.Edit, "vehicle-mount", L.T($"Arma retirada do suporte de {Name(vehicle, change)}.", $"Weapon taken off {Name(vehicle, change)}'s mount."));
        }
        // trailing empty slots are dropped; empty ones in between keep the order
        while (mounted.Count > 0 && mounted[^1] == "") mounted.RemoveAt(mounted.Count - 1);
        return Replace(sheet, vehicle with { MountedWeaponIds = mounted });
    }

    // HQ Garage upgrade: one week of downtime re-specs every Moto pick, with all vehicles intact (No Place Like Home p.3)
    public CharacterSheet Respec(CharacterSheet sheet, VersionRequest request, CharacterChange change)
    {
        var garage = Garage(change);
        var hurt = sheet.Vehicles.FirstOrDefault(v =>
            v.Origin == VehicleOrigin.Family && (v.CurrentSdp is not null && v.CurrentSdp < garage.Stats(v, change.Item(v.ItemId)).Sdp || v.Damaged || v.InShopUntil > DateOnly.FromDateTime(change.Now)));
        if (hurt is not null)
            throw CharacterChange.Refuse("vehicles", L.T($"{Name(hurt, change)} precisa estar inteiro e funcionando para refazer as escolhas ({Doc.HqGarage.Source}).", $"{Name(hurt, change)} must be at full SDP and working to re-spec ({Doc.HqGarage.Source})."));
        var picks = Vehicles.Garage.PicksUsed(sheet);
        if (picks == 0) return sheet;
        change.Log(CharacterEventKind.Edit, "vehicle-respec", L.T($"Escolhas de Moto refeitas: {picks} liberadas ({Doc.HqGarage.Source}).", $"Moto picks re-specced: {picks} freed ({Doc.HqGarage.Source})."), manual: true);
        return sheet with
        {
            Vehicles = sheet.Vehicles.Where(v => v.Origin != VehicleOrigin.Family)
                .Select(v => v with { Upgrades = v.Upgrades.Where(u => u.Origin != VehicleUpgradeOrigin.Moto).ToList() }).ToList(),
        };
    }

    // a vehicle bought before the garage existed sits in the inventory as plain gear
    public CharacterSheet FromInventory(CharacterSheet sheet, VehicleFromInventoryRequest request, CharacterChange change)
    {
        var entry = sheet.Inventory.FirstOrDefault(e => e.InstanceId == request.InstanceId)
                    ?? throw CharacterChange.Refuse("instanceId", L.T("Item não encontrado no inventário.", "Item not found in the inventory."));
        var item = change.Item(entry.ItemId);
        if (item.Vehicle is null) throw CharacterChange.Refuse("instanceId", L.T($"{item.Name} não é um veículo.", $"{item.Name} isn't a vehicle."));
        change.Sheet = sheet;
        var vehicles = sheet.Vehicles.ToList();
        for (var n = 0; n < Math.Max(1, entry.Quantity); n++)
        {
            change.Sheet = sheet with { Vehicles = vehicles };
            vehicles.Add(new CharacterVehicle
            {
                Id = change.NewId("veh"), ItemId = item.Id, Origin = VehicleOrigin.Owned,
                PricePaid = entry.PricePaid is { } p ? p / Math.Max(1, entry.Quantity) : null, AcquiredAt = change.Now, Notes = entry.Notes,
            });
        }
        change.Log(CharacterEventKind.Edit, "vehicle-from-inventory", L.T($"{item.Name} foi do inventário para a garagem.", $"{item.Name} moved from the inventory to the garage."));
        return sheet with { Inventory = sheet.Inventory.Where(e => e.InstanceId != entry.InstanceId).ToList(), Vehicles = vehicles };
    }

    private static Guid? Media(string value, string field) =>
        value.Length == 0 ? null
        : Guid.TryParse(value, out var id) ? id
        : throw CharacterChange.Refuse(field, L.T("Imagem inválida.", "Invalid image."));

    private static CharacterVehicle Find(CharacterSheet sheet, string id) =>
        sheet.Vehicles.FirstOrDefault(v => v.Id == id) ?? throw CharacterChange.Refuse("vehicleId", L.T("Veículo não encontrado.", "Vehicle not found."));

    private static string Name(CharacterVehicle v, CharacterChange change) => v.Nickname ?? change.Item(v.ItemId).Name;

    private static CharacterSheet Replace(CharacterSheet sheet, CharacterVehicle updated) =>
        sheet with { Vehicles = sheet.Vehicles.Select(v => v.Id == updated.Id ? updated : v).ToList() };
}

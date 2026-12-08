using CyberpunkDb.Application.Characters.Calculation;
using CyberpunkDb.Application.Characters.Creation;
using CyberpunkDb.Application.Characters.Rules;
using CyberpunkDb.Application.Characters.Validation;
using CyberpunkDb.Application.Encounters.Rules;
using CyberpunkDb.Application.Npcs;
using CyberpunkDb.Domain.Enums;
using CyberpunkDb.Application.Localization;

namespace CyberpunkDb.Application.Characters.Operations;

public sealed class InventoryOperations(CharacterRuleBook rules, CyberwareOperations cyberware, VehicleOperations? vehicles = null)
{
    private readonly VehicleOperations _vehicles = vehicles ?? new VehicleOperations(rules, new CharacterCalculator(rules));

    // purchases

    // Nothing gets equipped/installed unless asked. Cyberware installs on purchase during creation (default there)
    // or with Install.
    public CharacterSheet Purchase(CharacterSheet sheet, PurchaseRequest request, CharacterChange change)
    {
        var item = change.Item(request.ItemId);
        var received = request.Received;
        if (received is { } how)
        {
            // trade/gift/loot: no money. Creation budgets can't be dodged this way.
            if (how is not (ItemOrigin.Trade or ItemOrigin.Gift or ItemOrigin.Loot))
                throw CharacterChange.Refuse("received", L.T("Sem custo, o item vem de troca, presente ou saque.", "At no cost, the item comes from a trade, gift or loot."));
            if (!sheet.Creation.Finalized)
                throw CharacterChange.Refuse("received", L.T("Itens sem custo só entram depois da criação: na criação o equipamento sai do orçamento.", "Free items only come in after creation: during creation gear comes out of the budget."));
        }
        else if (item.Price is null && request.UnitPrice is null) throw CharacterChange.Refuse("itemId", L.T($"{item.Name} não tem preço de catálogo.", $"{item.Name} has no catalog price."));
        if (request.Quantity < 1 || request.Quantity > 999) throw CharacterChange.Refuse("quantity", L.T("Quantidade inválida.", "Invalid quantity."));

        // vehicles go to the garage; an upgrade with a vehicle goes onto it
        if (item.Vehicle is not null)
            return _vehicles.Add(sheet, new AddVehicleRequest(request.Version, item.Id, received is null ? VehicleAcquisition.Buy : VehicleAcquisition.Gift), change);
        if (item.VehicleUpgrade is not null && request.VehicleId is { } vehicleId)
            return _vehicles.AddUpgrade(sheet, new VehicleUpgradeRequest(request.Version, vehicleId, item.Id,
                received is null ? Vehicles.UpgradeMode.Buy : Vehicles.UpgradeMode.Gift), change);

        var creating = !sheet.Creation.Finalized;
        var install = item.Cyber is not null && item.Ammo is null && (request.Install ?? creating);
        if (install && received is null)
            return cyberware.Install(sheet, new InstallCyberwareRequest(request.Version, item.Id, null, request.MeatLimb,
                request.HostInstanceId, request.Acknowledge, request.Pool, SkillKey: request.SkillKey), change);

        var pool = received is null ? Payments.PoolFor(rules, sheet, CharacterValidator.IsFashion(item), request.Pool) : BudgetPool.Balance;

        Caliber? caliber = null;
        int? rounds = null;
        if (item.Ammo is { } ammo)
        {
            caliber = request.Caliber ?? (ammo.Calibers.Count == 1 ? ammo.Calibers[0] : null);
            if (ammo.Calibers.Count > 1 && (caliber is null || !ammo.Calibers.Contains(caliber.Value)))
                throw CharacterChange.Refuse("caliber", L.T($"Escolha o calibre de {item.Name}.", $"Pick the caliber for {item.Name}."));
            // grenades and rockets load one by one like rounds (CP:R p.345: grenades are ammunition bought per unit)
            rounds = ammo.Kind is AmmoKind.Round or AmmoKind.Grenade or AmmoKind.Explosive ? (ammo.PerPack ?? 1) * request.Quantity : null;
        }

        ArmorSlot? worn = null;
        var equip = request.Equip && (item.Weapon is not null || item.Armor is not null);
        if (equip && item.Armor is { Type: ArmorType.BodyArmor })
            worn = request.Worn ?? throw CharacterChange.Refuse("worn", L.T("Escolha onde vestir a armadura: cabeça ou corpo.", "Pick where to wear the armor: head or body."));

        // a Skill Chip is made for one skill, which sets its price (CP:R p.358)
        var chip = SkillChips.Resolve(rules, item, request.SkillKey, required: true);
        var what = (request.Quantity > 1 ? $"{item.Name} x{request.Quantity}" : item.Name) + (chip is null ? "" : $" ({chip.Label})");
        var origin = received ?? ItemOrigin.Purchase;
        var cost = received is null ? (request.UnitPrice ?? chip?.Price ?? item.Price!.Value) * request.Quantity : 0;
        if (received is null) sheet = Payments.Charge(rules, sheet, pool, cost, what, change);
        else
            change.Log(CharacterEventKind.Ledger, "receive", L.T($"{OriginLabel(origin)}: {what}, sem custo", $"{OriginLabel(origin)}: {what}, free") +
                                                             (request.Note is { Length: > 0 } n ? $" ({n.Trim()})." : "."), 0, manual: true);

        var inventory = new List<InventoryEntry>(sheet.Inventory);
        var stack = equip || install ? -1 : inventory.FindIndex(e => e.ItemId == item.Id && e.PaidFrom == pool && e.Origin == origin && e.State != ItemState.Equipped
                                                          && e.Caliber == caliber && e.SkillKey == chip?.Key && item.Weapon is null && item.Armor is null && item.Attachment is null);
        if (stack >= 0)
        {
            var e = inventory[stack];
            inventory[stack] = e with
            {
                Quantity = rounds is null ? e.Quantity + request.Quantity : 1,
                Rounds = rounds is null ? e.Rounds : (e.Rounds ?? 0) + rounds,
                PricePaid = (e.PricePaid ?? 0) + cost,
            };
        }
        else
        {
            change.Sheet = sheet with { Inventory = inventory };
            var instanceId = change.NewId("it");
            inventory.Add(new InventoryEntry
            {
                InstanceId = instanceId,
                ItemId = item.Id,
                Quantity = rounds is null ? request.Quantity : 1,
                Caliber = caliber,
                Rounds = rounds,
                State = equip ? ItemState.Equipped : ItemState.Carried,
                Worn = worn,
                Origin = origin,
                PaidFrom = pool,
                PricePaid = cost,
                Notes = (received is not null || request.UnitPrice is not null) && request.Note?.Trim() is { Length: > 0 } note ? note : null,
                SkillKey = chip?.Key,
                Weapon = Preloaded(item, change.Catalog),
            });
            // the piece itself is free, but not its Humanity Loss or the foundation it needs
            if (install)
                return cyberware.Install(sheet with { Inventory = inventory }, new InstallCyberwareRequest(request.Version, null, instanceId,
                    request.MeatLimb, request.HostInstanceId, request.Acknowledge, request.Pool, SkillKey: chip?.Key), change);
        }
        if (equip) change.Log(CharacterEventKind.Edit, "equip", $"{item.Name} equipado {(received is null ? "na compra" : "ao receber")}.");
        return sheet with { Inventory = inventory };
    }

    private static string OriginLabel(ItemOrigin origin) => origin switch
    {
        ItemOrigin.Trade => L.T("Recebido em troca", "Received in a trade"),
        ItemOrigin.Gift => L.T("Recebido de presente", "Received as a gift"),
        ItemOrigin.Loot => "Saque",
        _ => "Recebido",
    };

    // weapon attachments

    // Exotic weapons only take attachments that allow them; other ranged weapons have 3 slots (CP:R p.95).
    // weapon-rules.json overrides both for a few weapons (Weapon Rebalance).
    public CharacterSheet Attach(CharacterSheet sheet, AttachRequest request, CharacterChange change)
    {
        var weaponEntry = Find(sheet, request.WeaponInstanceId);
        var weapon = change.Item(weaponEntry.ItemId);
        if (weapon.Weapon is not { } w) throw CharacterChange.Refuse("weaponInstanceId", L.T($"{weapon.Name} não é uma arma.", $"{weapon.Name} isn't a weapon."));
        var entry = Find(sheet, request.AttachmentInstanceId);
        var item = change.Item(entry.ItemId);
        if (item.Attachment is not { } a) throw CharacterChange.Refuse("attachmentInstanceId", L.T($"{item.Name} não é um acessório de arma.", $"{item.Name} isn't a weapon attachment."));
        if (entry.Quantity <= 1 && sheet.Inventory.Any(e => e.Weapon?.Attachments.Contains(entry.InstanceId) == true))
            throw CharacterChange.Refuse("attachmentInstanceId", L.T($"{item.Name} já está instalado em outra arma.", $"{item.Name} is already installed on another weapon."));

        if (a.Classes.Count > 0 && !a.Classes.Contains(w.Class))
            throw CharacterChange.Refuse("attachmentInstanceId", L.T($"{item.Name} não serve em {weapon.Name}: só em {string.Join(", ", a.Classes)}.", $"{item.Name} doesn't fit {weapon.Name}: only {string.Join(", ", a.Classes)}."));
        var weaponRules = WeaponRuleBook.Embedded;
        if (!weaponRules.AttachmentFits(weapon.Slug, w.Exotic, a.Type, a.ExoticAllowed, a.SlotsRequired))
            throw CharacterChange.Refuse("attachmentInstanceId", weaponRules.For(weapon.Slug)?.Attachments is { Note: { } note } rule
                ? L.T($"{item.Name} não serve em {weapon.Name}: {note.Pt} ({rule.Source}).", $"{item.Name} doesn't fit {weapon.Name}: {note.En} ({rule.Source}).")
                : L.T($"{weapon.Name} é exótica e {item.Name} não pode ser instalado nela.", $"{weapon.Name} is exotic and {item.Name} can't be installed on it."));

        var state = weaponEntry.Weapon ?? new WeaponState();
        var installed = state.Attachments.Select(id => sheet.Inventory.FirstOrDefault(e => e.InstanceId == id))
            .Where(e => e is not null).Select(e => change.Item(e!.ItemId)).ToList();
        if (installed.Any(i => i.Id == item.Id))
            throw CharacterChange.Refuse("attachmentInstanceId", L.T($"{weapon.Name} já tem {item.Name}.", $"{weapon.Name} already has {item.Name}."));
        var capacity = weaponRules.AttachmentSlots(weapon.Slug, w.Calibers.Count > 0, w.Exotic, rules.Document.Combat.AttachmentSlots.Value);
        var used = installed.Sum(i => i.Attachment?.SlotsRequired ?? 0);
        if (a.SlotsRequired > 0 && used + a.SlotsRequired > capacity)
            throw CharacterChange.Refuse("attachmentInstanceId",
                L.T($"{weapon.Name} tem {capacity} Attachment Slots, {used} em uso; {item.Name} ocupa {a.SlotsRequired} ({CharacterRuleBook.Page(rules.Document.Combat.AttachmentSlots.Reference)}).", $"{weapon.Name} has {capacity} Attachment Slots, {used} in use; {item.Name} takes {a.SlotsRequired} ({CharacterRuleBook.Page(rules.Document.Combat.AttachmentSlots.Reference)})."));

        // split one off the stack
        if (entry.Quantity > 1)
        {
            sheet = Replace(sheet, entry with { Quantity = entry.Quantity - 1 });
            change.Sheet = sheet;
            var single = entry with { InstanceId = change.NewId("it"), Quantity = 1, PricePaid = null };
            sheet = sheet with { Inventory = [.. sheet.Inventory, single] };
            entry = single;
        }
        change.Log(CharacterEventKind.Edit, "attach", L.T($"{item.Name} instalado em {weapon.Name}", $"{item.Name} installed on {weapon.Name}") +
                                                      (a.Conditions is { Length: > 0 } c ? L.T($" (condições: {c}).", $" (conditions: {c}).") : "."));
        sheet = Replace(sheet, entry with { State = ItemState.Equipped });
        return Replace(sheet, Find(sheet, weaponEntry.InstanceId) with { Weapon = state with { Attachments = [.. state.Attachments, entry.InstanceId] } });
    }

    public CharacterSheet Detach(CharacterSheet sheet, AttachRequest request, CharacterChange change)
    {
        var weaponEntry = Find(sheet, request.WeaponInstanceId);
        var state = weaponEntry.Weapon ?? new WeaponState();
        if (!state.Attachments.Contains(request.AttachmentInstanceId))
            throw CharacterChange.Refuse("attachmentInstanceId", L.T("Esse acessório não está nessa arma.", "That attachment isn't on that weapon."));
        var entry = Find(sheet, request.AttachmentInstanceId);
        change.Log(CharacterEventKind.Edit, "detach", L.T($"{change.Item(entry.ItemId).Name} retirado de {change.Item(weaponEntry.ItemId).Name}.", $"{change.Item(entry.ItemId).Name} taken off {change.Item(weaponEntry.ItemId).Name}."));
        sheet = Replace(sheet, entry with { State = ItemState.Carried });
        return Replace(sheet, Find(sheet, weaponEntry.InstanceId) with { Weapon = state with { Attachments = state.Attachments.Where(a => a != entry.InstanceId).ToList() } });
    }

    // Full refund (Humanity too for cyberware). During creation anything goes; afterwards only balance purchases
    // still as bought (no ablation, unloaded, all rounds). Otherwise sell or discard it.
    public CharacterSheet UndoPurchase(CharacterSheet sheet, string instanceId, CharacterChange change)
    {
        var creating = !sheet.Creation.Finalized;
        var entry = sheet.Inventory.FirstOrDefault(e => e.InstanceId == instanceId);
        if (entry is not null)
        {
            if (entry.Origin != ItemOrigin.Purchase) throw CharacterChange.Refuse("instanceId", L.T("Só compras podem ser desfeitas.", "Only purchases can be undone."));
            if (!creating) RequireRefundable(entry, change.Item(entry.ItemId));
            sheet = Refund(sheet, entry.PaidFrom, entry.PricePaid ?? 0, change.Item(entry.ItemId).Name, change);
            var inventory = WearableOperations.Unlink(sheet.Inventory, instanceId).Where(e => e.InstanceId != instanceId)
                .Select(e => e.Weapon is { } w && w.Attachments.Contains(instanceId) ? e with { Weapon = w with { Attachments = w.Attachments.Where(a => a != instanceId).ToList() } } : e)
                .ToList();
            return sheet with { Inventory = inventory };
        }

        var piece = sheet.Cyberware.FirstOrDefault(c => c.InstanceId == instanceId)
                    ?? throw CharacterChange.Refuse("instanceId", L.T("Item não encontrado no personagem.", "Item not found on the character."));
        if (piece.Origin != ItemOrigin.Purchase) throw CharacterChange.Refuse("instanceId", L.T("Só compras podem ser desfeitas.", "Only purchases can be undone."));
        var removed = Descendants(sheet, piece.InstanceId).Prepend(piece).ToList();
        if (removed.Any(r => r.Origin != ItemOrigin.Purchase))
            throw CharacterChange.Refuse("instanceId", L.T("Há implantes do pacote inicial instalados nessa peça.", "There are starting package implants installed in that piece."));
        if (!creating && removed.Any(r => r.PaidFrom != BudgetPool.Balance))
            throw CharacterChange.Refuse("instanceId", CreationBudgetClosed);
        foreach (var r in removed)
            sheet = Refund(sheet, r.PaidFrom, r.PricePaid ?? 0, change.Item(r.ItemId).Name, change);
        var hl = removed.Sum(r => r.HumanityLossApplied);
        change.Log(CharacterEventKind.Humanity, "undo-cyberware", creating
            ? L.T($"Compra de cyberware desfeita na criação: {hl} de Humanidade devolvidos.", $"Cyberware purchase undone during creation: {hl} Humanity returned.")
            : L.T($"Compra de cyberware reembolsada: {hl} de Humanidade devolvidos.", $"Cyberware purchase refunded: {hl} Humanity returned."), hl);
        var ids = removed.Select(r => r.InstanceId).ToHashSet();
        return sheet with
        {
            Cyberware = sheet.Cyberware.Where(c => !ids.Contains(c.InstanceId)).ToList(),
            Humanity = sheet.Humanity with { Lost = sheet.Humanity.Lost - hl },
        };
    }

    private static readonly string CreationBudgetClosed = L.T(
        "Comprado com o orçamento da criação, que já foi fechado: venda ou descarte pelo inventário.",
        "Bought with the creation budget, which is already closed: sell or discard it from the inventory.");

    private static void RequireRefundable(InventoryEntry entry, CatalogItem item)
    {
        if (entry.PaidFrom != BudgetPool.Balance) throw CharacterChange.Refuse("instanceId", CreationBudgetClosed);
        if (entry.CurrentSp is { } sp && item.Armor?.Sp is { } max && sp < max)
            throw CharacterChange.Refuse("instanceId", L.T($"{item.Name} está danificada (SP {sp}/{max}): conserte, venda ou descarte.", $"{item.Name} is damaged (SP {sp}/{max}): repair, sell or discard it."));
        if (entry.Weapon is { LoadedRounds: > 0 })
            throw CharacterChange.Refuse("instanceId", L.T($"Descarregue {item.Name} antes do reembolso.", $"Unload {item.Name} before the refund."));
        if (entry.Rounds is { } rounds && item.Ammo is { PerPack: { } perPack } && item.Price is > 0 and var price
            && rounds < (entry.PricePaid ?? 0) / price * perPack)
            throw CharacterChange.Refuse("instanceId", L.T("Parte dessa munição já foi usada: venda ou descarte pelo inventário.", "Some of that ammunition is already used: sell or discard it from the inventory."));
    }

    private static CharacterSheet Refund(CharacterSheet sheet, BudgetPool pool, int amount, string what, CharacterChange change)
    {
        change.Log(CharacterEventKind.Ledger, "refund", L.T($"Compra desfeita: {what}.", $"Purchase undone: {what}."), amount);
        return pool == BudgetPool.Balance ? sheet with { Wallet = sheet.Wallet with { Balance = sheet.Wallet.Balance + amount } } : sheet;
    }

    private static IEnumerable<CharacterCyberware> Descendants(CharacterSheet sheet, string id) =>
        sheet.Cyberware.Where(c => c.ParentInstanceId == id).SelectMany(c => Descendants(sheet, c.InstanceId).Prepend(c));

    // equipment

    public CharacterSheet Equip(CharacterSheet sheet, EquipRequest request, CharacterChange change)
    {
        var entry = Find(sheet, request.InstanceId);
        var item = change.Item(entry.ItemId);
        ArmorSlot? worn = null;
        if (request.State == ItemState.Equipped && item.Armor is { Type: ArmorType.BodyArmor })
            worn = request.Worn ?? throw CharacterChange.Refuse("worn", L.T("Escolha onde vestir a armadura: cabeça ou corpo.", "Pick where to wear the armor: head or body."));
        else if (request.Worn is not null)
            throw CharacterChange.Refuse("worn", L.T($"{item.Name} não é uma armadura de corpo ou cabeça.", $"{item.Name} isn't body or head armor."));

        change.Log(CharacterEventKind.Edit, "equip",
            $"{item.Name}: {StateLabel(request.State)}{(worn is null ? "" : worn == ArmorSlot.Head ? " (cabeça)" : " (corpo)")}.");
        return Replace(sheet, entry with { State = request.State, Worn = worn });
    }

    // weapons

    // Autofire / Suppressive Fire cost 10 bullets (CP:R p.173-174) unless the combat table says how many the attack
    // used. Magazine: an extra one from weapon-rules.json.
    public CharacterSheet Fire(CharacterSheet sheet, FireRequest request, CharacterChange change)
    {
        var entry = Find(sheet, request.InstanceId);
        var item = change.Item(entry.ItemId);
        if (item.Weapon is not { } w || w.Calibers.Count == 0) throw CharacterChange.Refuse("instanceId", L.T($"{item.Name} não usa munição.", $"{item.Name} doesn't use ammo."));
        var state = entry.Weapon ?? new WeaponState();
        var weaponRule = WeaponRuleBook.Embedded.For(item.Slug);

        int rounds;
        if (request.Mode == FireMode.Single)
            rounds = request.Rounds ?? 1;
        else
        {
            // a mode can add Autofire (ModFire 10X as an SMG)
            if (w.AutofireMultiplier is null && weaponRule?.Modes.Any(m => m.AutofireMultiplier is not null) != true)
                throw CharacterChange.Refuse("mode", L.T($"{item.Name} não tem Autofire, então não faz {ModeLabel(request.Mode)}.", $"{item.Name} has no Autofire, so it can't do {ModeLabel(request.Mode)}."));
            var rule = request.Mode == FireMode.Autofire ? rules.Document.Combat.Autofire : null;
            rounds = request.Rounds ?? rule?.Value.Bullets ?? rules.Document.Combat.SuppressiveFire.Value.Bullets;
        }
        if (rounds < 1) throw CharacterChange.Refuse("rounds", L.T("Informe quantas balas foram usadas.", "Enter how many rounds were used."));
        if (request.Magazine is { } magazineId)
        {
            var magazine = WeaponRuleBook.Embedded.Magazine(item.Slug, magazineId)
                           ?? throw CharacterChange.Refuse("magazine", L.T($"{item.Name} não tem esse pente.", $"{item.Name} has no such magazine."));
            var have = ExtraRounds(state, magazine);
            if (have < rounds)
                throw CharacterChange.Refuse("rounds", L.T($"{item.Name} ({magazine.Label}): precisa de {rounds}, há {have}.", $"{item.Name} ({magazine.Label}): needs {rounds}, there are {have}."));
            change.Log(CharacterEventKind.Combat, "fire", $"{item.Name} ({magazine.Label}): {ModeLabel(request.Mode)} ({rounds}).", -rounds, have.ToString(), (have - rounds).ToString());
            return Replace(sheet, entry with { Weapon = state with { Magazines = new Dictionary<string, int>(state.Magazines) { [magazineId] = have - rounds } } });
        }
        if (state.LoadedRounds < rounds)
            throw CharacterChange.Refuse("rounds", L.T($"{ModeLabel(request.Mode)} precisa de {rounds} bala(s); há {state.LoadedRounds} no pente ", $"{ModeLabel(request.Mode)} needs {rounds} round(s); there are {state.LoadedRounds} in the magazine ") +
                                                   $"({(request.Mode == FireMode.Single ? "CP:R p.170" : rules.Document.Combat.Autofire.Reference)}).");

        change.Log(CharacterEventKind.Combat, "fire", $"{item.Name}: {ModeLabel(request.Mode)} ({rounds} bala(s)).",
            -rounds, state.LoadedRounds.ToString(), (state.LoadedRounds - rounds).ToString());
        return Replace(sheet, entry with { Weapon = state with { LoadedRounds = state.LoadedRounds - rounds } });
    }

    // Excellent: +1 to attacks. Poor: jams on a natural 1 (CP:R p.344)
    public static CharacterSheet SetQuality(CharacterSheet sheet, WeaponQualityRequest request, CharacterChange change)
    {
        var entry = Find(sheet, request.InstanceId);
        var item = change.Item(entry.ItemId);
        if (item.Weapon is null) throw CharacterChange.Refuse("instanceId", L.T($"{item.Name} não é uma arma.", $"{item.Name} isn't a weapon."));
        var before = entry.Quality ?? item.Weapon.Quality;
        if (before == request.Quality) return sheet;
        change.Log(CharacterEventKind.Edit, "weapon-quality", L.T($"{item.Name}: qualidade {before} → {request.Quality}.", $"{item.Name}: quality {before} → {request.Quality}."),
            null, before.ToString(), request.Quality.ToString());
        return Replace(sheet, entry with { Quality = request.Quality });
    }

    // batteries and nets come full, ammo magazines start empty
    private static int ExtraRounds(WeaponState state, MagazineRule magazine) =>
        state.Magazines.TryGetValue(magazine.Id, out var rounds) ? rounds : magazine.Refill ? magazine.Capacity : 0;

    // weapon-rules.json modes that stay on the weapon (Hypurrburst, AVAR railgun...)
    public static CharacterSheet SetMode(CharacterSheet sheet, string instanceId, string mode, CharacterChange change)
    {
        var entry = Find(sheet, instanceId);
        var item = change.Item(entry.ItemId);
        var rule = WeaponRuleBook.Embedded.For(item.Slug)?.Modes.FirstOrDefault(m => m.Id == mode && m.Switch is not (null or "free"))
                   ?? throw CharacterChange.Refuse("mode", L.T($"{item.Name} não tem o modo '{mode}' para ligar.", $"{item.Name} has no '{mode}' mode to switch to."));
        var state = entry.Weapon ?? new WeaponState();
        if (state.Mode == mode) return sheet;
        var label = rule.Label?.ToString() ?? mode;
        change.Log(CharacterEventKind.Combat, "weapon-mode", L.T($"{item.Name}: modo {label}.", $"{item.Name}: {label} mode."), null, state.Mode, mode);
        return Replace(sheet, entry with { Weapon = state with { Mode = mode } });
    }

    public static CharacterSheet SetDestroyed(CharacterSheet sheet, string instanceId, bool destroyed, CharacterChange change)
    {
        var entry = Find(sheet, instanceId);
        var item = change.Item(entry.ItemId);
        if (item.Weapon is null) throw CharacterChange.Refuse("instanceId", L.T($"{item.Name} não é uma arma.", $"{item.Name} isn't a weapon."));
        var state = entry.Weapon ?? new WeaponState();
        if (state.Destroyed == destroyed) return sheet;
        change.Log(CharacterEventKind.Combat, destroyed ? "weapon-destroyed" : "weapon-repaired",
            destroyed ? L.T($"{item.Name} foi destruída.", $"{item.Name} was destroyed.") : L.T($"{item.Name} consertada.", $"{item.Name} repaired."));
        return Replace(sheet, entry with { Weapon = state with { Destroyed = destroyed, Jammed = destroyed && state.Jammed } });
    }

    public static CharacterSheet SetJammed(CharacterSheet sheet, string instanceId, bool jammed, CharacterChange change)
    {
        var entry = Find(sheet, instanceId);
        var item = change.Item(entry.ItemId);
        var state = entry.Weapon ?? new WeaponState();
        if (state.Jammed == jammed) return sheet;
        change.Log(CharacterEventKind.Combat, jammed ? "jam" : "unjam",
            jammed ? L.T($"{item.Name} travou (Poor Quality).", $"{item.Name} jammed (Poor Quality).") : L.T($"{item.Name} destravada.", $"{item.Name} unjammed."));
        return Replace(sheet, entry with { Weapon = state with { Jammed = jammed } });
    }

    // disposable weapons (weapon-rules.json noReload) leave the shop with a full magazine of basic ammo
    public static WeaponState? Preloaded(CatalogItem item, NpcCatalog catalog) =>
        item.Weapon is { Magazine: { } magazine } && WeaponRuleBook.Embedded.NoReload(item.Slug)
            ? new WeaponState { LoadedRounds = magazine, LoadedAmmoItemId = catalog.Find("basic-ammo")?.Id }
            : null;

    public CharacterSheet Reload(CharacterSheet sheet, ReloadRequest request, CharacterChange change)
    {
        var entry = Find(sheet, request.InstanceId);
        var item = change.Item(entry.ItemId);
        if (WeaponRuleBook.Embedded.NoReload(item.Slug))
            throw CharacterChange.Refuse("instanceId", L.T($"{item.Name} é descartável e não pode ser recarregada.", $"{item.Name} is disposable and can't be reloaded."));
        if (request.Magazine is { } extra) return ReloadExtra(sheet, entry, item, request, extra, change);
        if (item.Weapon is not { } w || w.Calibers.Count == 0 || w.Magazine is not { } magazine)
            throw CharacterChange.Refuse("instanceId", L.T($"{item.Name} não tem pente para recarregar.", $"{item.Name} has no magazine to reload."));

        // calibers an extra magazine takes (Tommyknocker shells) don't go in the main one
        var claimed = WeaponRuleBook.Embedded.For(item.Slug)?.Magazines.SelectMany(m => m.Calibers).ToHashSet() ?? [];
        var calibers = w.Calibers.Where(c => !claimed.Contains(c)).ToList() is { Count: > 0 } own ? own : w.Calibers.ToList();
        var compatible = sheet.Inventory
            .Where(e => change.Catalog.Find(e.ItemId)?.Ammo is { } a && Loose(e, a) > 0
                        && (e.Caliber is { } c ? calibers.Contains(c) : a.Calibers.Any(calibers.Contains)))
            .Select(e => Counted(e, change.Catalog))
            .ToList();
        var ammo = request.AmmoInstanceId is { } id
            ? compatible.FirstOrDefault(e => e.InstanceId == id) ?? throw CharacterChange.Refuse("ammoInstanceId", L.T($"Essa munição não serve em {item.Name}.", $"That ammo doesn't fit {item.Name}."))
            : compatible.OrderByDescending(e => e.ItemId == entry.Weapon?.LoadedAmmoItemId).ThenByDescending(e => e.Rounds).FirstOrDefault()
              ?? throw CharacterChange.Refuse("ammoInstanceId", L.T($"Sem munição compatível com {item.Name} no inventário.", $"No ammo compatible with {item.Name} in the inventory."));
        sheet = Replace(sheet, ammo);

        var state = entry.Weapon ?? new WeaponState();
        if (state.LoadedRounds > 0 && state.LoadedAmmoItemId is { } loaded && loaded != ammo.ItemId)
        {
            sheet = ReturnRounds(sheet, loaded, ammo.Caliber, state.LoadedRounds, change);
            state = state with { LoadedRounds = 0 };
            ammo = sheet.Inventory.First(e => e.InstanceId == ammo.InstanceId);
        }
        var take = Math.Min(magazine - state.LoadedRounds, ammo.Rounds ?? 0);
        if (take <= 0) throw CharacterChange.Refuse("instanceId", L.T($"{item.Name} já está com o pente cheio.", $"{item.Name} already has a full magazine."));

        sheet = Replace(sheet, ammo with { Rounds = ammo.Rounds - take });
        change.Log(CharacterEventKind.Combat, "reload", L.T($"{item.Name} recarregada com {take} bala(s) de {change.Item(ammo.ItemId).Name}.", $"{item.Name} reloaded with {take} round(s) of {change.Item(ammo.ItemId).Name}."),
            take, state.LoadedRounds.ToString(), (state.LoadedRounds + take).ToString());
        return Replace(sheet, Find(sheet, entry.InstanceId) with
        {
            Weapon = state with { LoadedRounds = state.LoadedRounds + take, LoadedAmmoItemId = ammo.ItemId },
        });
    }

    // Extra magazine from weapon-rules.json: a battery (or nets) just refills, ammo comes from the inventory.
    private static CharacterSheet ReloadExtra(CharacterSheet sheet, InventoryEntry entry, CatalogItem item, ReloadRequest request, string id, CharacterChange change)
    {
        var magazine = WeaponRuleBook.Embedded.Magazine(item.Slug, id)
                       ?? throw CharacterChange.Refuse("magazine", L.T($"{item.Name} não tem esse pente.", $"{item.Name} has no such magazine."));
        var state = entry.Weapon ?? new WeaponState();
        var have = ExtraRounds(state, magazine);
        if (have >= magazine.Capacity)
            throw CharacterChange.Refuse("magazine", L.T($"{item.Name}: {magazine.Label} já está cheio.", $"{item.Name}: {magazine.Label} is already full."));
        if (magazine.Refill)
        {
            change.Log(CharacterEventKind.Combat, "reload", L.T($"{item.Name}: {magazine.Label} recarregada.", $"{item.Name}: {magazine.Label} reloaded."),
                magazine.Capacity - have, have.ToString(), magazine.Capacity.ToString());
            return Replace(sheet, entry with { Weapon = state with { Magazines = new Dictionary<string, int>(state.Magazines) { [id] = magazine.Capacity } } });
        }

        var compatible = sheet.Inventory
            .Where(e => change.Catalog.Find(e.ItemId)?.Ammo is { } a && Loose(e, a) > 0
                        && (e.Caliber is { } c ? magazine.Calibers.Contains(c) : a.Calibers.Any(magazine.Calibers.Contains)))
            .Select(e => Counted(e, change.Catalog))
            .ToList();
        var loadedItem = state.MagazineAmmo.TryGetValue(id, out var loadedId) ? loadedId : (int?)null;
        var ammo = request.AmmoInstanceId is { } ammoId
            ? compatible.FirstOrDefault(e => e.InstanceId == ammoId) ?? throw CharacterChange.Refuse("ammoInstanceId", L.T($"Essa munição não serve em {item.Name} ({magazine.Label}).", $"That ammo doesn't fit {item.Name} ({magazine.Label})."))
            : compatible.OrderByDescending(e => e.ItemId == loadedItem).ThenByDescending(e => e.Rounds).FirstOrDefault()
              ?? throw CharacterChange.Refuse("ammoInstanceId", L.T($"Sem munição para {item.Name} ({magazine.Label}) no inventário.", $"No ammo for {item.Name} ({magazine.Label}) in the inventory."));
        if (have > 0 && loadedItem is { } previous && previous != ammo.ItemId)
        {
            sheet = ReturnRounds(sheet, previous, ammo.Caliber, have, change);
            have = 0;
            ammo = sheet.Inventory.First(e => e.InstanceId == ammo.InstanceId);
        }
        var take = Math.Min(magazine.Capacity - have, ammo.Rounds ?? 0);
        sheet = Replace(sheet, ammo with { Rounds = ammo.Rounds - take });
        change.Log(CharacterEventKind.Combat, "reload", L.T($"{item.Name} ({magazine.Label}) recarregada com {take} de {change.Item(ammo.ItemId).Name}.", $"{item.Name} ({magazine.Label}) reloaded with {take} of {change.Item(ammo.ItemId).Name}."),
            take, have.ToString(), (have + take).ToString());
        var current = Find(sheet, entry.InstanceId).Weapon ?? state;
        return Replace(sheet, Find(sheet, entry.InstanceId) with
        {
            Weapon = current with
            {
                Magazines = new Dictionary<string, int>(current.Magazines) { [id] = have + take },
                MagazineAmmo = new Dictionary<string, int>(current.MagazineAmmo) { [id] = ammo.ItemId },
            },
        });
    }

    private static CharacterSheet ReturnRounds(CharacterSheet sheet, int ammoItemId, Caliber? caliber, int rounds, CharacterChange change)
    {
        var target = sheet.Inventory.FirstOrDefault(e => e.ItemId == ammoItemId && e.Caliber == caliber);
        if (target is not null) return Replace(sheet, target with { Rounds = (target.Rounds ?? 0) + rounds });
        change.Sheet = sheet;
        return sheet with
        {
            Inventory =
            [
                .. sheet.Inventory,
                new InventoryEntry { InstanceId = change.NewId("it"), ItemId = ammoItemId, Caliber = caliber, Rounds = rounds, Origin = ItemOrigin.Manual, PricePaid = 0 },
            ],
        };
    }

    // Bulletproof Shield (CP:R p.184): 10 HP, works like cover. At 0 it breaks and leaves the hand.
    public CharacterSheet AdjustShield(CharacterSheet sheet, int amount, string? instanceId, CharacterChange change)
    {
        // a Popup Shield lives on the implant (CP:R p.365)
        var popup = sheet.Cyberware.FirstOrDefault(c => instanceId is null ? IsPopupShield(c, change) : c.InstanceId == instanceId && IsPopupShield(c, change));
        var heldShield = sheet.Inventory.Any(e => e.State == ItemState.Equipped && change.Catalog.Find(e.ItemId)?.Armor?.Type == ArmorType.Shield);
        if (popup is not null && (instanceId is not null || !heldShield))
        {
            var popMax = PopupShieldHp(change);
            var popBefore = popup.CurrentHp ?? popMax;
            var popAfter = Math.Clamp(popBefore + amount, 0, popMax);
            if (popAfter == popBefore) return sheet;
            var name = change.Item(popup.ItemId).Name;
            change.Log(CharacterEventKind.Combat, amount < 0 ? "shield-damage" : "shield-repair",
                popAfter == 0 ? L.T($"{name} quebrou (0 HP).", $"{name} broke (0 HP).") : L.T($"{name}: {popBefore} → {popAfter} HP.", $"{name}: {popBefore} → {popAfter} HP."),
                popAfter - popBefore, popBefore.ToString(), popAfter.ToString());
            return sheet with { Cyberware = sheet.Cyberware.Select(c => c.InstanceId == popup.InstanceId ? c with { CurrentHp = popAfter } : c).ToList() };
        }
        var entry = (instanceId is null
                        ? sheet.Inventory.FirstOrDefault(e => e.State == ItemState.Equipped && change.Catalog.Find(e.ItemId)?.Armor?.Type == ArmorType.Shield)
                        : sheet.Inventory.FirstOrDefault(e => e.InstanceId == instanceId))
                    ?? throw CharacterChange.Refuse("instanceId", L.T("Nenhum escudo em mãos.", "No shield in hand."));
        var item = change.Item(entry.ItemId);
        if (item.Armor?.Type != ArmorType.Shield) throw CharacterChange.Refuse("instanceId", L.T($"{item.Name} não é um escudo.", $"{item.Name} isn't a shield."));
        var max = rules.Document.Combat.ShieldHp.Value;
        var before = entry.CurrentHp ?? max;
        var after = Math.Clamp(before + amount, 0, max);
        if (after == before) return sheet;
        var broken = after == 0;
        change.Log(CharacterEventKind.Combat, amount < 0 ? "shield-damage" : "shield-repair",
            broken ? L.T($"{item.Name} quebrou (0 HP).", $"{item.Name} broke (0 HP).") : L.T($"{item.Name}: {before} → {after} HP.", $"{item.Name}: {before} → {after} HP."),
            after - before, before.ToString(), after.ToString());
        return Replace(sheet, entry with { CurrentHp = after, State = broken && entry.State == ItemState.Equipped ? ItemState.Carried : entry.State });
    }

    private bool IsPopupShield(CharacterCyberware c, CharacterChange change) =>
        rules.Document.CyberwareEffects.Effects.Any(e => e.Kind == "shield" && e.Items.Contains(change.Catalog.Find(c.ItemId)?.Slug ?? "", StringComparer.OrdinalIgnoreCase));

    private int PopupShieldHp(CharacterChange change) =>
        rules.Document.CyberwareEffects.Effects.FirstOrDefault(e => e.Kind == "shield")?.Value ?? rules.Document.Combat.ShieldHp.Value;

    // money and luck

    public static CharacterSheet AdjustBalance(CharacterSheet sheet, AdjustBalanceRequest request, CharacterChange change)
    {
        if (string.IsNullOrWhiteSpace(request.Reason)) throw CharacterChange.Refuse("reason", L.T("Explique o motivo do ajuste.", "Explain the reason for the adjustment."));
        var after = sheet.Wallet.Balance + request.Amount;
        if (after < 0) throw CharacterChange.Refuse("amount", L.T("O saldo não pode ficar negativo.", "The balance can't go negative."));
        change.Log(CharacterEventKind.Ledger, "manual-adjustment", request.Reason.Trim(), request.Amount,
            sheet.Wallet.Balance.ToString(), after.ToString(), manual: true);
        return sheet with { Wallet = sheet.Wallet with { Balance = after } };
    }

    public static CharacterSheet SetLuckSpent(CharacterSheet sheet, int spent, CharacterChange change)
    {
        var luck = sheet.Stat("LUCK");
        if (spent < 0 || spent > luck) throw CharacterChange.Refuse("spent", L.T($"Use entre 0 e {luck} pontos de LUCK.", $"Use between 0 and {luck} LUCK points."));
        change.Log(CharacterEventKind.Combat, "luck", L.T($"LUCK gasta na sessão: {spent} de {luck}.", $"LUCK spent this session: {spent} of {luck}."), spent - sheet.Combat.LuckSpent,
            sheet.Combat.LuckSpent.ToString(), spent.ToString(), manual: true);
        return sheet with { Combat = sheet.Combat with { LuckSpent = spent } };
    }

    // helpers

    // Grenades bought before they counted as rounds kept only a quantity: each one is a round.
    private static int Loose(InventoryEntry e, AmmoInfo ammo) => e.Rounds ?? (ammo.Kind == AmmoKind.Round ? 0 : e.Quantity);

    private static InventoryEntry Counted(InventoryEntry e, NpcCatalog catalog) =>
        e.Rounds is null && catalog.Find(e.ItemId)?.Ammo is { } a ? e with { Rounds = Loose(e, a), Quantity = 1 } : e;

    private static InventoryEntry Find(CharacterSheet sheet, string instanceId) =>
        sheet.Inventory.FirstOrDefault(e => e.InstanceId == instanceId)
        ?? throw CharacterChange.Refuse("instanceId", L.T("Item não encontrado no inventário.", "Item not found in the inventory."));

    private static CharacterSheet Replace(CharacterSheet sheet, InventoryEntry entry) =>
        sheet with { Inventory = sheet.Inventory.Select(e => e.InstanceId == entry.InstanceId ? entry : e).ToList() };

    private static string StateLabel(ItemState state) => state switch
    {
        ItemState.Equipped => "equipado",
        ItemState.Stored => "guardado",
        _ => "carregado",
    };

    private static string ModeLabel(FireMode mode) => mode switch
    {
        FireMode.Autofire => "Autofire",
        FireMode.Suppressive => "Suppressive Fire",
        _ => "Disparo",
    };
}

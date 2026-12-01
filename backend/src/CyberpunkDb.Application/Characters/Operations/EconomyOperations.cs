using CyberpunkDb.Application.Characters.Rules;
using CyberpunkDb.Application.Characters.Calculation;
using CyberpunkDb.Application.Characters.Validation;
using CyberpunkDb.Domain.Enums;
using CyberpunkDb.Application.Localization;

namespace CyberpunkDb.Application.Characters.Operations;

// only charged when the player records it
public sealed class EconomyOperations(CharacterCalculator calculator, CharacterRuleBook rules, IDiceRoller dice)
{
    // CP:R p.381: 7 free days, 1d6 on the Role's table, the Role Ability Rank picks the column. The pay goes to the balance.
    public CharacterSheet Hustle(CharacterSheet sheet, HustleRequest request, CharacterChange change, out HustleResultDto result)
    {
        if (!sheet.Creation.Finalized) throw CharacterChange.Refuse("creation", L.T("Conclua a criação antes de fazer um Hustle.", "Finish creation before doing a Hustle."));
        var h = rules.Document.Economy.Hustle;
        var role = request.Role is { Length: > 0 } wanted
            ? sheet.Roles.FirstOrDefault(r => r.Role.Equals(wanted, StringComparison.OrdinalIgnoreCase))
              ?? throw CharacterChange.Refuse("role", L.T($"O personagem não tem a Role {wanted}.", $"The character doesn't have the {wanted} Role."))
            : sheet.PrimaryRole ?? throw CharacterChange.Refuse("role", L.T("O personagem não tem Role.", "The character has no Role."));
        var table = h.Roles.FirstOrDefault(t => t.Role.Equals(role.Role, StringComparison.OrdinalIgnoreCase))
                    ?? throw CharacterChange.Refuse("role", L.T($"Não há tabela de Hustle para {role.Role}.", $"There's no Hustle table for {role.Role}."));
        if (request.Roll is { } typed && (typed < 1 || typed > h.Die))
            throw CharacterChange.Refuse("roll", L.T($"O dado vai de 1 a {h.Die}.", $"The die goes from 1 to {h.Die}."));
        var roll = request.Roll ?? dice.Roll(h.Die);
        var row = table.Rows.First(r => r.Roll == roll);
        var band = Array.FindIndex(h.Bands, b => role.Rank >= b.Min && role.Rank <= b.Max);
        if (band < 0) band = role.Rank < h.Bands[0].Min ? 0 : h.Bands.Length - 1;
        var pay = row.Pay[band];
        var source = CharacterRuleBook.Page(table.Source);
        var text = L.D(row.Text);

        var after = sheet.Wallet.Balance + pay;
        change.Log(CharacterEventKind.Ledger, "hustle",
            L.T($"Hustle de {role.Role} (Rank {role.Rank}, d{h.Die} = {roll}): {text} +{pay}eb ({source}).",
                $"{role.Role} Hustle (Rank {role.Rank}, d{h.Die} = {roll}): {text} +{pay}eb ({source})."),
            pay, sheet.Wallet.Balance.ToString(), after.ToString());
        result = new HustleResultDto(role.Role, role.Rank, roll, text, pay, source);
        return sheet with { Wallet = sheet.Wallet with { Balance = after } };
    }

    // CP:R p.377. Paid-until moves forward from where it was, so paying an overdue month doesn't skip the debt.
    public CharacterSheet PayMonths(CharacterSheet sheet, PayMonthsRequest request, CharacterChange change)
    {
        if (!sheet.Creation.Finalized) throw CharacterChange.Refuse("creation", L.T("Conclua a criação antes de registrar pagamentos.", "Finish creation before recording payments."));
        if (request.Months is < 1 or > 12) throw CharacterChange.Refuse("months", L.T("Pague de 1 a 12 meses por vez.", "Pay 1 to 12 months at a time."));
        var today = DateOnly.FromDateTime(change.Now);
        var housing = calculator.ComputeHousing(sheet, today);
        if (housing.MonthlyTotal <= 0) throw CharacterChange.Refuse("months", L.T("Não há aluguel nem lifestyle com custo para pagar.", "There's no rent or paid lifestyle to pay."));

        var cost = housing.MonthlyTotal * request.Months;
        var balance = sheet.Wallet.Balance;
        if (cost > balance)
            throw CharacterChange.Refuse("months", L.T($"O mês custa {CharacterValidator.Eb(cost)} e o saldo é {CharacterValidator.Eb(balance)}.", $"The month costs {CharacterValidator.Eb(cost)} and the balance is {CharacterValidator.Eb(balance)}."));

        var from = sheet.Housing.PaidUntil ?? today;
        var until = from.AddMonths(request.Months);
        change.Log(CharacterEventKind.Ledger, "monthly-payment",
            L.T($"{request.Months} mês(es) de {housing.Housing ?? "moradia"} ({CharacterValidator.Eb(housing.Rent)}) e lifestyle {housing.Lifestyle ?? "—"} ", $"{request.Months} month(s) of {housing.Housing ?? "housing"} ({CharacterValidator.Eb(housing.Rent)}) and lifestyle {housing.Lifestyle ?? "—"} ") +
            L.T($"({CharacterValidator.Eb(housing.LifestyleCost)}); pago até {until:dd/MM/yyyy}.", $"({CharacterValidator.Eb(housing.LifestyleCost)}); paid until {until:yyyy-MM-dd}."),
            -cost, balance.ToString(), (balance - cost).ToString());
        return sheet with
        {
            Wallet = sheet.Wallet with { Balance = balance - cost },
            Housing = sheet.Housing with { PaidUntil = until },
        };
    }

    // The Core has no resale price ("worth what its purchaser will pay", CP:R p.385), so the amount is decided at
    // the table and logged as manual.
    public static CharacterSheet RemoveItem(CharacterSheet sheet, RemoveItemRequest request, CharacterChange change)
    {
        if (!sheet.Creation.Finalized)
            throw CharacterChange.Refuse("creation", L.T("Durante a criação, desfaça a compra em vez de remover o item.", "During creation, undo the purchase instead of removing the item."));
        var entry = sheet.Inventory.FirstOrDefault(e => e.InstanceId == request.InstanceId)
                    ?? throw CharacterChange.Refuse("instanceId", L.T("Item não encontrado no inventário.", "Item not found in the inventory."));
        var item = change.Item(entry.ItemId);
        if (request.SaleAmount is < 0) throw CharacterChange.Refuse("saleAmount", L.T("O valor da venda não pode ser negativo.", "The sale amount can't be negative."));
        if (request.SaleAmount > 0 && string.IsNullOrWhiteSpace(request.Reason))
            throw CharacterChange.Refuse("reason", L.T("Diga para quem e por que foi vendido.", "Say to whom and why it was sold."));

        var held = entry.Rounds ?? entry.Quantity;
        var amount = request.Quantity ?? held;
        if (amount < 1 || amount > held) throw CharacterChange.Refuse("quantity", L.T($"Quantidade entre 1 e {held}.", $"Quantity between 1 and {held}."));

        var inventory = sheet.Inventory.ToList();
        var remaining = held - amount;
        if (remaining == 0)
        {
            inventory = WearableOperations.Unlink(inventory, entry.InstanceId);
            inventory.RemoveAll(e => e.InstanceId == entry.InstanceId);
            inventory = inventory.Select(e => e.Weapon is { } w && w.Attachments.Contains(entry.InstanceId)
                ? e with { Weapon = w with { Attachments = w.Attachments.Where(a => a != entry.InstanceId).ToList() } }
                : e).ToList();
        }
        else
        {
            var i = inventory.FindIndex(e => e.InstanceId == entry.InstanceId);
            inventory[i] = entry.Rounds is not null ? entry with { Rounds = remaining } : entry with { Quantity = remaining };
        }

        var what = $"{item.Name}{(amount > 1 ? $" x{amount}" : "")}";
        var reason = request.Reason?.Trim();
        var balance = sheet.Wallet.Balance;
        if (request.SaleAmount is > 0 and var sale)
        {
            change.Log(CharacterEventKind.Ledger, "sale", L.T($"Venda de {what}: {reason}", $"Sale of {what}: {reason}"), sale, balance.ToString(), (balance + sale).ToString(), manual: true);
            balance += sale;
        }
        else
            change.Log(CharacterEventKind.Edit, "discard", L.T($"{what} removido do inventário{(reason is { Length: > 0 } ? $": {reason}" : ".")}", $"{what} removed from the inventory{(reason is { Length: > 0 } ? $": {reason}" : ".")}"), manual: true);

        return sheet with
        {
            Inventory = inventory,
            Wallet = sheet.Wallet with { Balance = balance },
            Style = sheet.Style with { OutfitItems = sheet.Style.OutfitItems.Where(id => remaining > 0 || id != entry.InstanceId).ToList() },
        };
    }
}

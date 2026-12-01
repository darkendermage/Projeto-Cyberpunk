using CyberpunkDb.Application.Characters;
using CyberpunkDb.Application.Common;
using CyberpunkDb.Application.Localization;
using CyberpunkDb.Application.NightMarkets;
using CyberpunkDb.Domain.Entities;
using CyberpunkDb.Domain.Enums;
using MarketBuy = CyberpunkDb.Application.NightMarkets.PurchaseRequest;
using SheetBuy = CyberpunkDb.Application.Characters.PurchaseRequest;

namespace CyberpunkDb.Application.Table;

// null closes it for the players
public sealed record TableMarketShareRequest(int? MarketId);

public sealed record TableMarketStateDto(int? MarketId, string? Name);

// BuyerRolls/SellerRolls/DealId: the dice of a haggle already shown to the player (market/haggle) and the deal picked
public sealed record TableMarketBuyRequest(int ListingId, int Quantity = 1, int[]? BuyerRolls = null, int[]? SellerRolls = null, string? DealId = null);

public sealed record TableMarketHaggleRequest(int ListingId, int Quantity = 1);

// what the players see: prices asked, no GM notes, hidden damage stays hidden
public sealed record PlayerMarketListingDto(
    int Id, string Stall, int? ItemId, string Name, string? CategoryKey, string? Manufacturer, string? Description,
    string? Book, int? Page, int Price, PriceCategory PriceCategory, WeaponQuality? Quality, ItemCondition Condition, int? Stock);

public sealed record PlayerMarketDto(
    int Id, string Name, string Preset, string Organizer, bool Open, IReadOnlyList<StallDto> Stalls,
    IReadOnlyList<PlayerMarketListingDto> Listings,
    // the seat character's Operator Rank: a Fixer can haggle (CP:R p.160)
    int HaggleRank = 0);

public sealed record TableMarketBuyResult(string Item, int Delivered, int Total, PlayerMarketDto Market);

// A Night Market the GM opens at the table. Players buy with their own sheet's money: the sale goes to the market
// ledger and the item to the sheet at the market price (no haggling here, that stays with the GM).
public sealed class TableMarketService(
    TableSettingsService settings, NightMarketService markets, CharacterService characters, ChatService chat, ITableNotifier notifier)
{
    public const string SharedMarket = "sharedMarket";

    public async Task<TableMarketStateDto> StateAsync(CancellationToken ct)
    {
        var market = await SharedAsync(ct);
        return new TableMarketStateDto(market?.Id, market?.Name);
    }

    public async Task<TableMarketStateDto> ShareAsync(TableMarketShareRequest r, CancellationToken ct)
    {
        if (r.MarketId is { } id)
        {
            var market = await markets.GetAsync(id, ct);
            await settings.SetAsync(SharedMarket, id.ToString(), ct);
            await chat.SendAsync(null, new SendMessageRequest(L.T($"🛒 Night Market aberto: {market.Name}. Veja na aba Mercado.",
                $"🛒 Night Market open: {market.Name}. See the Market tab.")), ct);
        }
        else
        {
            var was = await SharedAsync(ct);
            await settings.SetAsync(SharedMarket, null, ct);
            if (was is not null)
                await chat.SendAsync(null, new SendMessageRequest(L.T($"🛒 Night Market fechado: {was.Name}.", $"🛒 Night Market closed: {was.Name}.")), ct);
        }
        await notifier.MarketAsync(ct);
        return await StateAsync(ct);
    }

    public async Task<PlayerMarketDto?> ForPlayersAsync(TableSeat seat, CancellationToken ct) =>
        await SharedAsync(ct) is { } market ? ForPlayers(market) with { HaggleRank = (await BuyerAsync(seat, ct))?.Rank ?? 0 } : null;

    // COOL + Trading + Operator Rank against the organizer's (CP:R p.160); only a Fixer makes deals
    public async Task<HaggleResult> HaggleAsync(TableSeat seat, TableMarketHaggleRequest r, CancellationToken ct)
    {
        var market = await SharedAsync(ct) ?? throw new ConflictException(L.T("O mestre não abriu nenhum Night Market.", "The GM hasn't opened a Night Market."));
        var buyer = await BuyerAsync(seat, ct);
        if (buyer is not { Rank: > 0 }) throw new ConflictException(L.T("Só um Fixer pechincha no mercado.", "Only a Fixer haggles at the market."));
        _ = market.Listings.FirstOrDefault(l => l.Id == r.ListingId) ?? throw new NotFoundException(L.T("Item não encontrado no mercado.", "Item not found in the market."));
        return markets.Haggle(new HaggleRequest(buyer, Seller(market)));
    }

    private static HaggleSide Seller(NightMarketDetailDto m) => new(m.Organizer.Trading ?? 0, m.Organizer.OperatorRank ?? 0);

    private async Task<HaggleSide?> BuyerAsync(TableSeat seat, CancellationToken ct)
    {
        if (seat.CharacterId is not { } id) return null;
        var c = await characters.GetAsync(id, ct);
        var rank = c.Sheet.Roles.FirstOrDefault(x => x.Role.Equals("Fixer", StringComparison.OrdinalIgnoreCase))?.Rank ?? 0;
        var cool = c.Report.Stats.FirstOrDefault(s => s.Key == "COOL")?.Effective ?? 0;
        var trading = c.Report.Skills.FirstOrDefault(s => s.SkillId == "trading")?.Level ?? 0;
        return new HaggleSide(cool + trading, rank);
    }

    public async Task<TableMarketBuyResult> BuyAsync(TableSeat seat, TableMarketBuyRequest r, CancellationToken ct)
    {
        if (seat.CharacterId is not { } characterId)
            throw new ConflictException(L.T("Seu lugar ainda não tem personagem.", "Your seat has no character yet."));
        var market = await SharedAsync(ct) ?? throw new ConflictException(L.T("O mestre não abriu nenhum Night Market.", "The GM hasn't opened a Night Market."));
        var listing = market.Listings.FirstOrDefault(l => l.Id == r.ListingId)
                      ?? throw new NotFoundException(L.T("Item não encontrado no mercado.", "Item not found in the market."));
        if (listing.ItemId is not { } itemId)
            throw new ConflictException(L.T("Este item não está no catálogo: peça ao mestre.", "This item isn't in the catalog: ask the GM."));

        var sheet = await characters.GetAsync(characterId, ct);
        var buyer = sheet.Sheet.Identity.Handle ?? sheet.Sheet.Identity.Name;
        HaggleRequest? haggle = null;
        if (r.BuyerRolls is { Length: > 0 } && r.SellerRolls is { Length: > 0 } && await BuyerAsync(seat, ct) is { Rank: > 0 } side)
            haggle = new HaggleRequest(side, Seller(market), r.BuyerRolls, r.SellerRolls);
        var sold = await markets.PurchaseAsync(market.Id, new MarketBuy(market.Version, listing.Id, r.Quantity, buyer, haggle, haggle is null ? null : r.DealId), ct);
        var sale = sold.Sales[^1];
        try
        {
            // "buy 5, get 1" delivers more than paid for and "half now" leaves a debt: what's paid now is charged
            var unit = sale.Delivered > 0 ? (int)Math.Ceiling(sale.PaidNow / (double)sale.Delivered) : sale.UnitPrice;
            await characters.PurchaseAsync(characterId, new SheetBuy(sheet.Version, itemId, sale.Delivered, UnitPrice: unit,
                Note: market.Name), ct);
        }
        catch
        {
            // the sheet refused (money, caliber…): the market gets its item back
            await markets.UndoSaleAsync(market.Id, sale.Id, new MarketVersionRequest(sold.Version), ct);
            throw;
        }

        await chat.SendAsync(null, new SendMessageRequest(L.T($"🛒 {buyer} comprou {sale.Delivered}× {L.D(listing.Name)} por {sale.Total} eb.",
            $"🛒 {buyer} bought {sale.Delivered}× {L.D(listing.Name)} for {sale.Total} eb.")), ct);
        await notifier.MarketAsync(ct);
        await notifier.PartyAsync(characterId, ct);
        return new TableMarketBuyResult(listing.Name, sale.Delivered, sale.Total, ForPlayers(sold) with { HaggleRank = (await BuyerAsync(seat, ct))?.Rank ?? 0 });
    }

    private async Task<NightMarketDetailDto?> SharedAsync(CancellationToken ct)
    {
        if (!int.TryParse(await settings.GetAsync(SharedMarket, ct), out var id)) return null;
        try
        {
            return await markets.GetAsync(id, ct);
        }
        catch (NotFoundException)
        {
            return null; // deleted on the market page
        }
    }

    private static PlayerMarketDto ForPlayers(NightMarketDetailDto m)
    {
        var listings = m.Listings.Where(l => l.ForSale && l.Stock is not 0)
            .Select(l => new PlayerMarketListingDto(l.Id, l.Stall, l.ItemId, l.Name, l.CategoryKey, l.Manufacturer, l.Description,
                l.Book, l.Page, l.Price, l.PriceCategory, l.Quality, l.ConditionHidden ? ItemCondition.Normal : l.Condition, l.Stock))
            .ToList();
        var stalls = m.Stalls.Where(s => listings.Any(l => l.Stall == s.Code)).ToList();
        return new PlayerMarketDto(m.Id, m.Name, m.Preset.Name, m.Organizer.Name, m.Status != NightMarketStatus.Closed, stalls, listings);
    }
}

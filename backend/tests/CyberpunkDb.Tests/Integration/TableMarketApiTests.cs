using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using CyberpunkDb.Application.Characters;
using CyberpunkDb.Application.Table;
using FluentAssertions;

namespace CyberpunkDb.Tests.Integration;

// A Night Market opened at the table: players see it and buy with their own sheet's money
[Collection(ApiCollection.Name)]
public class TableMarketApiTests(ApiFactory factory)
{
    private readonly TableScenario _t = new(factory);

    private async Task<int> NewMarket(int seed) =>
        (await _t.Send<JsonNode>(_t.Gm, HttpMethod.Post, "/api/night-markets", new { presetId = "core", seed, name = $"Feira {seed}" },
            expected: HttpStatusCode.Created))["id"]!.GetValue<int>();

    [Fact]
    public async Task Players_see_the_shared_market_and_buy_into_their_sheet()
    {
        var own = await _t.FinalizedSolo("Comprador");
        var seat = await _t.Send<SeatDto>(_t.Gm, HttpMethod.Post, "/api/table/seats", new CreateSeatRequest("Lugar Mercado", own.Id), expected: HttpStatusCode.Created);
        var marketId = await NewMarket(77);
        try
        {
            (await _t.Raw(_t.Player, HttpMethod.Get, "/api/table/play/market", seat: seat.Token)).StatusCode.Should().Be(HttpStatusCode.NoContent);

            var state = await _t.Send<TableMarketStateDto>(_t.Gm, HttpMethod.Put, "/api/table/market", new TableMarketShareRequest(marketId));
            state.MarketId.Should().Be(marketId);
            var market = await _t.Send<PlayerMarketDto>(_t.Player, HttpMethod.Get, "/api/table/play/market", seat: seat.Token);
            market.Listings.Should().NotBeEmpty();

            // some lines need a choice at the sheet (caliber, skill): the first plain one is bought
            TableMarketBuyResult? bought = null;
            foreach (var listing in market.Listings.Where(l => l.ItemId != null && l.Price <= own.Sheet.Wallet.Balance && l.CategoryKey != "vehicles"))
            {
                var response = await _t.Raw(_t.Player, HttpMethod.Post, "/api/table/play/market/buy", new TableMarketBuyRequest(listing.Id), seat.Token);
                if (response.StatusCode != HttpStatusCode.OK) continue;
                bought = (await response.Content.ReadFromJsonAsync<TableMarketBuyResult>(TableScenario.Json))!;
                break;
            }
            bought.Should().NotBeNull();

            var after = await _t.Send<CharacterDetailDto>(_t.Gm, HttpMethod.Get, $"/api/characters/{own.Id}");
            after.Sheet.Wallet.Balance.Should().Be(own.Sheet.Wallet.Balance - bought!.Total);
            var ledger = await _t.Send<JsonNode>(_t.Gm, HttpMethod.Get, $"/api/night-markets/{marketId}");
            ledger["sales"]!.AsArray().Where(s => !s!["undone"]!.GetValue<bool>()).Should().ContainSingle()
                .Which!["buyer"]!.GetValue<string>().Should().Be("Comprador");
            var chat = await _t.Send<List<TableMessageDto>>(_t.Gm, HttpMethod.Get, "/api/table/messages");
            chat.Last().Text.Should().Contain("Comprador").And.Contain($"{bought.Total} eb");
        }
        finally
        {
            await _t.Send<TableMarketStateDto>(_t.Gm, HttpMethod.Put, "/api/table/market", new TableMarketShareRequest(null));
        }
        (await _t.Raw(_t.Player, HttpMethod.Get, "/api/table/play/market", seat: seat.Token)).StatusCode.Should().Be(HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task Players_cannot_open_a_market_and_a_seat_without_character_cannot_buy()
    {
        var marketId = await NewMarket(78);
        var seat = await _t.Send<SeatDto>(_t.Gm, HttpMethod.Post, "/api/table/seats", new CreateSeatRequest("Sem ficha", null), expected: HttpStatusCode.Created);

        (await _t.Raw(_t.Player, HttpMethod.Put, "/api/table/market", new TableMarketShareRequest(marketId), seat.Token))
            .IsSuccessStatusCode.Should().BeFalse();
        await _t.Send<TableMarketStateDto>(_t.Gm, HttpMethod.Put, "/api/table/market", new TableMarketShareRequest(marketId));
        try
        {
            var market = await _t.Send<PlayerMarketDto>(_t.Player, HttpMethod.Get, "/api/table/play/market", seat: seat.Token);
            var response = await _t.Raw(_t.Player, HttpMethod.Post, "/api/table/play/market/buy", new TableMarketBuyRequest(market.Listings[0].Id), seat.Token);
            response.StatusCode.Should().Be(HttpStatusCode.Conflict);
        }
        finally
        {
            await _t.Send<TableMarketStateDto>(_t.Gm, HttpMethod.Put, "/api/table/market", new TableMarketShareRequest(null));
        }
    }
}

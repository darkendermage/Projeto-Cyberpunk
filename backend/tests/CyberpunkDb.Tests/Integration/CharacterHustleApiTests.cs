using System.Net;
using CyberpunkDb.Application.Characters;
using CyberpunkDb.Application.Table;
using FluentAssertions;

namespace CyberpunkDb.Tests.Integration;

// The Hustle (CP:R p.381-385): a free week of Role work, 1d6 on the Role's table, the Rank picks the column
[Collection(ApiCollection.Name)]
public class CharacterHustleApiTests(ApiFactory factory)
{
    private readonly TableScenario _t = new(factory);

    [Fact]
    public async Task A_typed_roll_pays_the_rank_column_into_the_balance()
    {
        var solo = await _t.FinalizedSolo("Hustler");
        var rank = solo.Sheet.Roles[0].Rank;

        var done = await _t.Send<HustleResponse>(_t.Gm, HttpMethod.Post, $"/api/characters/{solo.Id}/hustle", new HustleRequest(solo.Version, Roll: 3));

        // Solo Hustle row 3: Difficult hit or extraction, 200/300/600eb (CP:R p.382)
        var expected = rank <= 4 ? 200 : rank <= 7 ? 300 : 600;
        done.Result.Role.Should().Be("Solo");
        done.Result.Roll.Should().Be(3);
        done.Result.Pay.Should().Be(expected);
        done.Result.Source.Should().Contain("382");
        done.Character.Sheet.Wallet.Balance.Should().Be(solo.Sheet.Wallet.Balance + expected);
    }

    [Fact]
    public async Task A_server_roll_lands_on_the_table_and_the_popup_posts_it_in_the_chat()
    {
        var solo = await _t.FinalizedSolo("Hustle Mesa");

        var done = await _t.Send<HustleResponse>(_t.Gm, HttpMethod.Post, $"/api/characters/{solo.Id}/hustle", new HustleRequest(solo.Version, ToTable: true));

        done.Result.Roll.Should().BeInRange(1, 6);
        done.Character.Sheet.Wallet.Balance.Should().Be(solo.Sheet.Wallet.Balance + done.Result.Pay);
        var chat = await _t.Send<List<TableMessageDto>>(_t.Gm, HttpMethod.Get, "/api/table/messages");
        chat.Last().Text.Should().Contain("Hustle").And.Contain("Hustle Mesa").And.Contain($"+{done.Result.Pay} eb");
    }

    [Theory]
    [InlineData(0, null)]
    [InlineData(7, null)]
    [InlineData(3, "Netrunner")]
    public async Task Bad_roll_or_a_role_the_character_lacks_is_refused(int roll, string? role)
    {
        var solo = await _t.FinalizedSolo("Hustle Inválido");

        var response = await _t.Raw(_t.Gm, HttpMethod.Post, $"/api/characters/{solo.Id}/hustle", new HustleRequest(solo.Version, role, roll));

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Rules_carry_the_ten_role_tables()
    {
        var rules = await _t.Send<CharacterRulesDto>(_t.Gm, HttpMethod.Get, "/api/characters/rules");

        rules.Hustle!.Roles.Should().HaveCount(10);
        rules.Hustle.Roles.Should().OnlyContain(r => r.Rows.Length == 6 && r.Rows.All(x => x.Pay.Length == 3));
        rules.Hustle.Bands.Should().HaveCount(3);
    }
}

using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using CyberpunkDb.Application.Characters;
using CyberpunkDb.Domain.Enums;
using FluentAssertions;

namespace CyberpunkDb.Tests.Integration;

// Meat-arm fallback, checked Linear Frame requirements and the hospital treatment of Critical Injuries
[Collection(ApiCollection.Name)]
public class RoundNineApiTests(ApiFactory factory)
{
    private readonly TableScenario _t = new(factory);

    private async Task<int> ItemId(string slug) =>
        (await _t.Gm.GetFromJsonAsync<JsonNode>($"/api/items/by-slug/{slug}"))!["item"]!["id"]!.GetValue<int>();

    private async Task<CharacterDetailDto> Rich(string name)
    {
        var c = await _t.FinalizedSolo(name);
        return await _t.Send<CharacterDetailDto>(_t.Gm, HttpMethod.Post, $"/api/characters/{c.Id}/balance", new AdjustBalanceRequest(c.Version, 50_000, "teste"));
    }

    private static int Body(CharacterDetailDto c) => c.Report.Stats.Single(s => s.Key == "BODY").Effective;

    [Fact]
    public async Task Wolvers_bought_in_the_store_go_into_a_meat_arm()
    {
        var c = await Rich("Garras");
        var before = c.Report.Cyberware.Count(l => l.Slug == "wolvers");
        var arms = c.Report.Cyberware.Count(l => l.Slug == "cyberarm");

        c = await _t.Send<CharacterDetailDto>(_t.Gm, HttpMethod.Post, $"/api/characters/{c.Id}/purchase",
            new PurchaseRequest(c.Version, await ItemId("wolvers")) { Install = true, MeatLimb = true, Acknowledge = true });

        var wolvers = c.Report.Cyberware.Where(l => l.Slug == "wolvers").ToList();
        wolvers.Should().HaveCount(before + 1);
        wolvers.Last().MeatLimb.Should().BeTrue("CP:R p.115: the only piece of a meat arm");
        c.Report.Cyberware.Count(l => l.Slug == "cyberarm").Should().Be(arms, "no Cyberarm comes with it");
    }

    [Fact]
    public async Task The_Linear_Frame_checks_BODY_and_Grafted_Muscle_itself()
    {
        var c = await Rich("Frame");
        var frame = await ItemId("implanted-linear-frame-sigma");

        var refused = await _t.Raw(_t.Gm, HttpMethod.Post, $"/api/characters/{c.Id}/cyberware/install", new InstallCyberwareRequest(c.Version, frame, Acknowledge: true));
        refused.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await refused.Content.ReadAsStringAsync()).Should().Contain("Grafted Muscle");

        c = await _t.Send<CharacterDetailDto>(_t.Gm, HttpMethod.Post, $"/api/characters/{c.Id}/cyberware/install",
            new InstallCyberwareRequest(c.Version, await ItemId("grafted-muscle-and-bone-lace"), Acknowledge: true));
        var body = Body(c);
        var preview = await _t.Send<JsonNode>(_t.Gm, HttpMethod.Post, $"/api/characters/{c.Id}/cyberware/preview", new InstallCyberwareRequest(c.Version, frame));
        if (body >= 6)
        {
            preview["textRequirements"]!.AsArray().Should().BeEmpty("BODY and Grafted Muscle are checked, nothing left to confirm");
            c = await _t.Send<CharacterDetailDto>(_t.Gm, HttpMethod.Post, $"/api/characters/{c.Id}/cyberware/install", new InstallCyberwareRequest(c.Version, frame));
            Body(c).Should().Be(12);
        }
        else
        {
            var low = await _t.Raw(_t.Gm, HttpMethod.Post, $"/api/characters/{c.Id}/cyberware/install", new InstallCyberwareRequest(c.Version, frame, Acknowledge: true));
            (await low.Content.ReadAsStringAsync()).Should().Contain("BODY 6");
        }
    }

    [Fact]
    public async Task The_hospital_charges_the_highest_DV_and_treats_everything_at_or_below_it()
    {
        var c = await Rich("Hospital");
        c = await _t.Send<CharacterDetailDto>(_t.Gm, HttpMethod.Post, $"/api/characters/{c.Id}/injuries", new AddInjuryRequest(c.Version, InjuryLocation.Body, "Broken Arm", ApplyBonusDamage: false));
        c = await _t.Send<CharacterDetailDto>(_t.Gm, HttpMethod.Post, $"/api/characters/{c.Id}/injuries", new AddInjuryRequest(c.Version, InjuryLocation.Body, "Collapsed Lung", ApplyBonusDamage: false));
        var balance = c.Sheet.Wallet.Balance;

        c = await _t.Send<CharacterDetailDto>(_t.Gm, HttpMethod.Post, $"/api/characters/{c.Id}/injuries/treat", new TreatInjuriesRequest(c.Version, 13));
        c.Sheet.Wallet.Balance.Should().Be(balance - 100);
        c.Sheet.Injuries.Single(i => i.Name == "Broken Arm").Status.Should().Be(InjuryStatus.Healed);
        c.Sheet.Injuries.Single(i => i.Name == "Collapsed Lung").Status.Should().NotBe(InjuryStatus.Healed, "it needs DV15");

        c = await _t.Send<CharacterDetailDto>(_t.Gm, HttpMethod.Post, $"/api/characters/{c.Id}/injuries/treat", new TreatInjuriesRequest(c.Version, 15, Paid: false));
        c.Sheet.Wallet.Balance.Should().Be(balance - 100, "a crew Medtech costs nothing");
        c.Sheet.Injuries.Should().OnlyContain(i => i.Status == InjuryStatus.Healed);
    }
}

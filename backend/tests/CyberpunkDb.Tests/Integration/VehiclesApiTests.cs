using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using CyberpunkDb.Application.Characters;
using CyberpunkDb.Application.Characters.Vehicles;
using CyberpunkDb.Domain.Enums;
using FluentAssertions;

namespace CyberpunkDb.Tests.Integration;

// The garage: Moto picks (CP:R p.161-165), upgrade limits, store purchases, damage/repair, mounts and export
[Collection(ApiCollection.Name)]
public class VehiclesApiTests(ApiFactory factory)
{
    private readonly TableScenario _t = new(factory);

    private async Task<int> ItemId(string slug) =>
        (await _t.Gm.GetFromJsonAsync<JsonNode>($"/api/items/by-slug/{slug}"))!["item"]!["id"]!.GetValue<int>();

    private async Task<CharacterDetailDto> Nomad(string name)
    {
        var c = await _t.Send<CharacterDetailDto>(_t.Gm, HttpMethod.Post, "/api/characters",
            new CreateCharacterRequest { Name = name, Method = CreationMethod.Streetrat, Role = "Nomad", NativeLanguage = "English", Home = "Watson" },
            expected: HttpStatusCode.Created);
        return await _t.Send<CharacterDetailDto>(_t.Gm, HttpMethod.Post, $"/api/characters/{c.Id}/creation/template-row", new TemplateRowRequest(c.Version, 3));
    }

    private async Task<CharacterDetailDto> Rich(string name)
    {
        var c = await _t.FinalizedSolo(name);
        return await _t.Send<CharacterDetailDto>(_t.Gm, HttpMethod.Post, $"/api/characters/{c.Id}/balance", new AdjustBalanceRequest(c.Version, 200_000, "teste"));
    }

    private Task<CharacterDetailDto> AddVehicle(CharacterDetailDto c, int itemId, VehicleAcquisition mode) =>
        _t.Send<CharacterDetailDto>(_t.Gm, HttpMethod.Post, $"/api/characters/{c.Id}/vehicles/add", new AddVehicleRequest(c.Version, itemId, mode));

    private Task<CharacterDetailDto> Upgrade(CharacterDetailDto c, string vehicleId, int itemId, UpgradeMode mode, int? freeWeapon = null) =>
        _t.Send<CharacterDetailDto>(_t.Gm, HttpMethod.Post, $"/api/characters/{c.Id}/vehicles/upgrade", new VehicleUpgradeRequest(c.Version, vehicleId, itemId, mode, freeWeapon));

    private Task<HttpResponseMessage> TryUpgrade(CharacterDetailDto c, string vehicleId, int itemId, UpgradeMode mode) =>
        _t.Raw(_t.Gm, HttpMethod.Post, $"/api/characters/{c.Id}/vehicles/upgrade", new VehicleUpgradeRequest(c.Version, vehicleId, itemId, mode));

    [Fact]
    public async Task A_starting_Nomad_has_four_Moto_picks_for_vehicles_or_upgrades()
    {
        var c = await Nomad("Gina");
        c.Report.Garage!.Nomad.Should().BeTrue();
        c.Report.Garage.MotoRank.Should().Be(4);
        c.Report.Garage.PicksFree.Should().Be(4);

        c = await AddVehicle(c, await ItemId("roadbike-moto"), VehicleAcquisition.Moto);
        var bike = c.Report.Garage!.Vehicles.Single();
        bike.Origin.Should().Be(VehicleOrigin.Family);
        bike.Out.Should().BeTrue("the first Family vehicle goes out with the Nomad");

        var glass = await ItemId("bulletproof-glass");
        c = await Upgrade(c, bike.Id, glass, UpgradeMode.Moto);
        c = await Upgrade(c, bike.Id, glass, UpgradeMode.Moto);
        c = await Upgrade(c, bike.Id, await ItemId("nos-nitro"), UpgradeMode.Moto);
        bike = c.Report.Garage!.Vehicles.Single();
        bike.GlassMax.Should().Be(30, "the second Bulletproof Glass makes it Thick (CP:R p.163)");
        c.Report.Garage.PicksFree.Should().Be(0);

        (await TryUpgrade(c, bike.Id, await ItemId("seating-upgrade"), UpgradeMode.Moto)).StatusCode.Should().Be(HttpStatusCode.BadRequest, "no picks left");
        (await _t.Raw(_t.Gm, HttpMethod.Post, $"/api/characters/{c.Id}/vehicles/add", new AddVehicleRequest(c.Version, await ItemId("superbike"), VehicleAcquisition.Moto)))
            .StatusCode.Should().Be(HttpStatusCode.BadRequest, "a Superbike needs Moto 7");

        var nos = bike.Upgrades.Single(u => u.Slug == "nos-nitro");
        c = await _t.Send<CharacterDetailDto>(_t.Gm, HttpMethod.Post, $"/api/characters/{c.Id}/vehicles/upgrade/remove", new RemoveVehicleUpgradeRequest(c.Version, bike.Id, nos.Id!));
        c.Report.Garage!.PicksFree.Should().Be(1, "undoing a Moto upgrade gives the pick back");
    }

    [Fact]
    public async Task Upgrades_follow_vehicle_types_prerequisites_and_limits()
    {
        var c = await Rich("Mecanica");
        c = await AddVehicle(c, await ItemId("roadbike-moto"), VehicleAcquisition.Gift);
        var bike = c.Report.Garage!.Vehicles.Single();
        (await TryUpgrade(c, bike.Id, await ItemId("heavy-chassis"), UpgradeMode.Gift)).StatusCode.Should().Be(HttpStatusCode.BadRequest, "bikes can't take a Heavy Chassis");
        bike.UpgradeOptions.Should().NotContain(u => u.Slug == "heavy-chassis");

        c = await AddVehicle(c, await ItemId("compact-groundcar"), VehicleAcquisition.Gift);
        var car = c.Report.Garage!.Vehicles.Single(v => v.Slug == "compact-groundcar");
        var pod = await ItemId("onboard-rocket-pod");
        (await TryUpgrade(c, car.Id, pod, UpgradeMode.Gift)).StatusCode.Should().Be(HttpStatusCode.BadRequest, "a Rocket Pod needs a Heavy Chassis");
        c = await Upgrade(c, car.Id, await ItemId("heavy-chassis"), UpgradeMode.Gift);
        c = await Upgrade(c, car.Id, pod, UpgradeMode.Gift);
        car = c.Report.Garage!.Vehicles.Single(v => v.Id == car.Id);
        car.SdpMax.Should().Be(70, "Heavy Chassis adds 20 SDP (CP:R p.164)");
        car.Weapons.Should().Contain(w => w.Upgrade == "Onboard Rocket Pod" && w.Magazine == 3);
        (await TryUpgrade(c, car.Id, await ItemId("heavy-chassis"), UpgradeMode.Gift)).StatusCode.Should().Be(HttpStatusCode.BadRequest, "once per vehicle");
        (await _t.Raw(_t.Gm, HttpMethod.Post, $"/api/characters/{c.Id}/vehicles/upgrade", new VehicleUpgradeRequest(c.Version, car.Id, await ItemId("armored-chassis"), UpgradeMode.Moto)))
            .StatusCode.Should().Be(HttpStatusCode.BadRequest, "only Nomads pick through Moto, and only on Family vehicles");
    }

    [Fact]
    public async Task A_vehicle_bought_in_the_store_goes_to_the_garage_and_takes_damage_and_repairs()
    {
        var c = await Rich("Motorista");
        var balance = c.Sheet.Wallet.Balance;
        c = await _t.Send<CharacterDetailDto>(_t.Gm, HttpMethod.Post, $"/api/characters/{c.Id}/purchase",
            new PurchaseRequest(c.Version, await ItemId("compact-groundcar"), Acknowledge: true));
        c.Report.Inventory.Should().NotContain(i => i.Slug == "compact-groundcar");
        var car = c.Report.Garage!.Vehicles.Single();
        car.Origin.Should().Be(VehicleOrigin.Owned);
        c.Sheet.Wallet.Balance.Should().Be(balance - 30_000);

        c = await Upgrade(c, car.Id, await ItemId("seating-upgrade"), UpgradeMode.Buy);
        c.Sheet.Wallet.Balance.Should().Be(balance - 31_000, "Rank 1 upgrades cost 1,000eb (CP:R p.163)");
        c.Report.Garage!.Vehicles.Single().Seats.Should().Be(6);

        c = await _t.Send<CharacterDetailDto>(_t.Gm, HttpMethod.Post, $"/api/characters/{c.Id}/vehicles/damage", new VehicleDamageRequest(c.Version, car.Id, 80));
        c.Report.Garage!.Vehicles.Single().Destroyed.Should().BeTrue();
        (await _t.Raw(_t.Gm, HttpMethod.Post, $"/api/characters/{c.Id}/vehicles/family-repair", new VehicleRefRequest(c.Version, car.Id)))
            .StatusCode.Should().Be(HttpStatusCode.BadRequest, "only the Family fixes Family vehicles");
        c = await _t.Send<CharacterDetailDto>(_t.Gm, HttpMethod.Post, $"/api/characters/{c.Id}/vehicles/damage", new VehicleDamageRequest(c.Version, car.Id, -10));
        c.Report.Garage!.Vehicles.Single().Sdp.Should().Be(10);
    }

    [Fact]
    public async Task The_first_heavy_weapon_mount_comes_with_a_weapon_that_stays_mounted()
    {
        var c = await Rich("Artilheira");
        c = await AddVehicle(c, await ItemId("compact-groundcar"), VehicleAcquisition.Gift);
        var car = c.Report.Garage!.Vehicles.Single();
        c = await Upgrade(c, car.Id, await ItemId("heavy-chassis"), UpgradeMode.Gift);
        var helix = await ItemId("tsunami-arms-helix");
        c = await Upgrade(c, car.Id, await ItemId("onboard-weapon-mount"), UpgradeMode.Gift, helix);

        car = c.Report.Garage!.Vehicles.Single();
        car.Mounts.Single().WeaponName.Should().Be("Tsunami Arms Helix");
        c.Report.Weapons.Single(w => w.ItemId == helix).MountedOn.Should().Be("Compact Groundcar");

        c = await _t.Send<CharacterDetailDto>(_t.Gm, HttpMethod.Post, $"/api/characters/{c.Id}/vehicles/mount", new VehicleMountRequest(c.Version, car.Id, 0, null));
        c.Report.Garage!.Vehicles.Single().Mounts.Single().WeaponInstanceId.Should().BeNull();
    }

    [Fact]
    public async Task Vehicles_travel_with_the_export_file()
    {
        var c = await Rich("Viajante");
        c = await AddVehicle(c, await ItemId("compact-groundcar"), VehicleAcquisition.Gift);
        c = await Upgrade(c, c.Report.Garage!.Vehicles.Single().Id, await ItemId("nos-nitro"), UpgradeMode.Gift);

        var file = await _t.Send<JsonNode>(_t.Gm, HttpMethod.Get, $"/api/characters/{c.Id}/export");
        var copy = await _t.Send<CharacterDetailDto>(_t.Gm, HttpMethod.Post, "/api/characters/import?mode=new", file, expected: HttpStatusCode.Created);
        var car = copy.Report.Garage!.Vehicles.Single();
        car.Slug.Should().Be("compact-groundcar");
        car.Upgrades.Should().Contain(u => u.Slug == "nos-nitro");
    }
}

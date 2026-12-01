using CyberpunkDb.Application.Encounters;
using CyberpunkDb.Application.Characters;
using CyberpunkDb.Application.Characters.Roles;
using CyberpunkDb.Application.Characters.Transfer;
using CyberpunkDb.Application.Localization;
using CyberpunkDb.Application.Table;
using CyberpunkDb.Domain.Enums;
using Microsoft.AspNetCore.Mvc;

namespace CyberpunkDb.Api.Controllers;

// Reads return the sheet with derived values and the validation report. Changes are commands that answer
// with the updated character.
[ApiController]
[Route("api/characters")]
public sealed class CharactersController(CharacterService characters, EncounterService encounters) : ControllerBase
{
    [HttpGet("rules")]
    public Task<CharacterRulesDto> GetRules(CancellationToken ct) => characters.GetRulesAsync(ct);

    [HttpGet]
    public Task<IReadOnlyList<CharacterSummaryDto>> List(CancellationToken ct) => characters.ListAsync(ct);

    [HttpGet("store")]
    public Task<StorePageDto> Store([FromQuery] string? q, [FromQuery] ItemCategory? category, [FromQuery] int page, [FromQuery] int pageSize,
        [FromQuery] StoreSort sort, [FromQuery] bool desc, CancellationToken ct) =>
        characters.StoreAsync(q, category, page == 0 ? 1 : page, pageSize == 0 ? 12 : pageSize, ct, sort, desc);

    [HttpGet("{id:int}")]
    public Task<CharacterDetailDto> Get(int id, CancellationToken ct) => characters.GetAsync(id, ct);

    [HttpGet("{id:int}/events")]
    public Task<IReadOnlyList<CharacterEventDto>> Events(int id, [FromQuery] CharacterEventKind? kind, CancellationToken ct) =>
        characters.EventsAsync(id, kind, ct);

    [HttpPost]
    public async Task<ActionResult<CharacterDetailDto>> Create(CreateCharacterRequest request, CancellationToken ct)
    {
        var created = await characters.CreateAsync(request, ct);
        return CreatedAtAction(nameof(Get), new { id = created.Id }, created);
    }

    [HttpPost("{id:int}/duplicate")]
    public async Task<ActionResult<CharacterDetailDto>> Duplicate(int id, CancellationToken ct)
    {
        var copy = await characters.DuplicateAsync(id, ct);
        return CreatedAtAction(nameof(Get), new { id = copy.Id }, copy);
    }

    // sheet, history and portrait
    [HttpGet("{id:int}/export")]
    public async Task<IActionResult> Export(int id, CancellationToken ct)
    {
        var (content, fileName) = await characters.ExportAsync(id, ct);
        return File(content, "application/json", fileName);
    }

    // mode=update overwrites the sheet with the file's Uid (200); otherwise a new one is created (201)
    [HttpPost("import")]
    [RequestSizeLimit(CharacterService.ImportMaxBytes)]
    public async Task<ActionResult<CharacterDetailDto>> Import(CharacterExportFile file, [FromQuery] ImportMode mode, CancellationToken ct)
    {
        var existed = mode == ImportMode.Update && file.Uid is { } uid && await characters.ExistsAsync(uid, ct);
        var result = await characters.ImportAsync(file, mode, ct);
        return existed ? Ok(result) : CreatedAtAction(nameof(Get), new { id = result.Id }, result);
    }

    // lets the import ask "update or copy?" before sending the file
    [HttpGet("by-uid/{uid:guid}")]
    public Task<CharacterMatchDto> ByUid(Guid uid, CancellationToken ct) => characters.FindByUidAsync(uid, ct);

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id, CancellationToken ct)
    {
        await characters.DeleteAsync(id, ct);
        return NoContent();
    }

    [HttpPut("{id:int}")]
    public Task<CharacterDetailDto> Save(int id, SaveSheetRequest request, CancellationToken ct) => characters.SaveSheetAsync(id, request, ct);

    // creation

    [HttpPost("{id:int}/creation/reset")]
    public Task<CharacterDetailDto> Reset(int id, ResetCreationRequest r, CancellationToken ct) => characters.ResetCreationAsync(id, r, ct);

    [HttpPost("{id:int}/creation/template-row")]
    public Task<CharacterDetailDto> TemplateRow(int id, TemplateRowRequest r, CancellationToken ct) => characters.TemplateRowAsync(id, r, ct);

    [HttpPost("{id:int}/creation/stat-rolls")]
    public Task<CharacterDetailDto> StatRolls(int id, StatRollsRequest r, CancellationToken ct) => characters.StatRollsAsync(id, r, ct);

    [HttpPost("{id:int}/creation/skill-choice")]
    public Task<CharacterDetailDto> SkillChoice(int id, SkillChoiceRequest r, CancellationToken ct) => characters.SkillChoiceAsync(id, r, ct);

    [HttpPost("{id:int}/creation/finalize")]
    public Task<CharacterDetailDto> Finalize(int id, VersionRequest r, CancellationToken ct) => characters.FinalizeAsync(id, r, ct);

    // inventory and money

    [HttpPost("{id:int}/purchase")]
    public Task<CharacterDetailDto> Purchase(int id, PurchaseRequest r, CancellationToken ct) => characters.PurchaseAsync(id, r, ct);

    [HttpPost("{id:int}/purchase/undo")]
    public Task<CharacterDetailDto> UndoPurchase(int id, InstanceRequest r, CancellationToken ct) => characters.UndoPurchaseAsync(id, r, ct);

    [HttpPost("{id:int}/equip")]
    public Task<CharacterDetailDto> Equip(int id, EquipRequest r, CancellationToken ct) => characters.EquipAsync(id, r, ct);

    [HttpPost("{id:int}/weapons/fire")]
    public Task<CharacterDetailDto> Fire(int id, FireRequest r, CancellationToken ct) => characters.FireAsync(id, r, ct);

    [HttpPost("{id:int}/weapons/reload")]
    public Task<CharacterDetailDto> Reload(int id, ReloadRequest r, CancellationToken ct) => characters.ReloadAsync(id, r, ct);

    [HttpPost("{id:int}/weapons/mode")]
    public Task<CharacterDetailDto> WeaponMode(int id, WeaponModeRequest r, CancellationToken ct) => characters.SetWeaponModeAsync(id, r, ct);

    [HttpPost("{id:int}/weapons/repair")]
    public Task<CharacterDetailDto> RepairWeapon(int id, WeaponRepairRequest r, CancellationToken ct) => characters.RepairWeaponAsync(id, r, ct);

    [HttpPost("{id:int}/balance")]
    public Task<CharacterDetailDto> AdjustBalance(int id, AdjustBalanceRequest r, CancellationToken ct) => characters.AdjustBalanceAsync(id, r, ct);

    [HttpPost("{id:int}/shield")]
    public Task<CharacterDetailDto> AdjustShield(int id, AdjustShieldRequest r, CancellationToken ct) => characters.AdjustShieldAsync(id, r, ct);

    [HttpPost("{id:int}/humanity")]
    public Task<CharacterDetailDto> AdjustHumanity(int id, AdjustHumanityRequest r, CancellationToken ct) => characters.AdjustHumanityAsync(id, r, ct);

    // cyberware

    [HttpPost("{id:int}/cyberware/preview")]
    public Task<InstallPreviewDto> PreviewInstall(int id, InstallCyberwareRequest r, CancellationToken ct) => characters.PreviewInstallAsync(id, r, ct);

    [HttpPost("{id:int}/cyberware/install")]
    public Task<CharacterDetailDto> InstallCyberware(int id, InstallCyberwareRequest r, CancellationToken ct) => characters.InstallCyberwareAsync(id, r, ct);

    [HttpPost("{id:int}/cyberware/remove")]
    public Task<CharacterDetailDto> RemoveCyberware(int id, RemoveCyberwareRequest r, CancellationToken ct) => characters.RemoveCyberwareAsync(id, r, ct);

    [HttpPost("{id:int}/cyberware/hosted-weapon")]
    public Task<CharacterDetailDto> HostWeapon(int id, HostWeaponRequest r, CancellationToken ct) => characters.HostWeaponAsync(id, r, ct);

    [HttpPost("{id:int}/vehicles/add")]
    public Task<CharacterDetailDto> AddVehicle(int id, AddVehicleRequest r, CancellationToken ct) => characters.AddVehicleAsync(id, r, ct);

    [HttpPost("{id:int}/vehicles/remove")]
    public Task<CharacterDetailDto> RemoveVehicle(int id, RemoveVehicleRequest r, CancellationToken ct) => characters.RemoveVehicleAsync(id, r, ct);

    [HttpPost("{id:int}/vehicles/upgrade")]
    public Task<CharacterDetailDto> AddVehicleUpgrade(int id, VehicleUpgradeRequest r, CancellationToken ct) => characters.AddVehicleUpgradeAsync(id, r, ct);

    [HttpPost("{id:int}/vehicles/upgrade/remove")]
    public Task<CharacterDetailDto> RemoveVehicleUpgrade(int id, RemoveVehicleUpgradeRequest r, CancellationToken ct) => characters.RemoveVehicleUpgradeAsync(id, r, ct);

    [HttpPost("{id:int}/vehicles/state")]
    public Task<CharacterDetailDto> VehicleState(int id, VehicleStateRequest r, CancellationToken ct) => characters.VehicleStateAsync(id, r, ct);

    [HttpPost("{id:int}/vehicles/damage")]
    public Task<CharacterDetailDto> VehicleDamage(int id, VehicleDamageRequest r, CancellationToken ct) => characters.VehicleDamageAsync(id, r, ct);

    [HttpPost("{id:int}/vehicles/family-repair")]
    public Task<CharacterDetailDto> VehicleFamilyRepair(int id, VehicleRefRequest r, CancellationToken ct) => characters.VehicleFamilyRepairAsync(id, r, ct);

    [HttpPost("{id:int}/vehicles/mount")]
    public Task<CharacterDetailDto> VehicleMount(int id, VehicleMountRequest r, CancellationToken ct) => characters.VehicleMountAsync(id, r, ct);

    [HttpPost("{id:int}/vehicles/respec")]
    public Task<CharacterDetailDto> VehicleRespec(int id, VersionRequest r, CancellationToken ct) => characters.VehicleRespecAsync(id, r, ct);

    [HttpPost("{id:int}/vehicles/from-inventory")]
    public Task<CharacterDetailDto> VehicleFromInventory(int id, VehicleFromInventoryRequest r, CancellationToken ct) => characters.VehicleFromInventoryAsync(id, r, ct);

    [HttpPost("{id:int}/cyberware/replace")]
    public Task<CharacterDetailDto> ReplaceCyberware(int id, ReplaceCyberwareRequest r, CancellationToken ct) => characters.ReplaceCyberwareAsync(id, r, ct);

    [HttpPost("{id:int}/therapy")]
    public Task<CharacterDetailDto> Therapy(int id, TherapyRequest r, CancellationToken ct) => characters.TherapyAsync(id, r, ct);

    [HttpPost("{id:int}/weapons/attach")]
    public Task<CharacterDetailDto> Attach(int id, AttachRequest r, CancellationToken ct) => characters.AttachAsync(id, r, ct);

    [HttpPost("{id:int}/weapons/detach")]
    public Task<CharacterDetailDto> Detach(int id, AttachRequest r, CancellationToken ct) => characters.DetachAsync(id, r, ct);

    // Smart Glasses, Battleglove, Smart Ears... no Cybereye/Cyberarm needed
    [HttpPost("{id:int}/wearables/install")]
    public Task<CharacterDetailDto> WearableInstall(int id, WearableInstallRequest r, CancellationToken ct) => characters.WearableInstallAsync(id, r, ct);

    [HttpPost("{id:int}/wearables/remove")]
    public Task<CharacterDetailDto> WearableRemove(int id, WearableOptionRequest r, CancellationToken ct) => characters.WearableRemoveAsync(id, r, ct);

    [HttpPost("{id:int}/wearables/side")]
    public Task<CharacterDetailDto> WearableSide(int id, WearableSideRequest r, CancellationToken ct) => characters.WearableSideAsync(id, r, ct);

    // progression

    [HttpPost("{id:int}/progression/ip")]
    public Task<CharacterDetailDto> AwardIp(int id, AwardIpRequest r, CancellationToken ct) => characters.AwardIpAsync(id, r, ct);

    [HttpPost("{id:int}/progression/skill")]
    public Task<CharacterDetailDto> ImproveSkill(int id, ImproveSkillRequest r, CancellationToken ct) => characters.ImproveSkillAsync(id, r, ct);

    [HttpPost("{id:int}/progression/role")]
    public Task<CharacterDetailDto> ImproveRole(int id, ImproveRoleRequest r, CancellationToken ct) => characters.ImproveRoleAsync(id, r, ct);

    [HttpPost("{id:int}/weapon-quality")]
    public Task<CharacterDetailDto> SetWeaponQuality(int id, WeaponQualityRequest r, CancellationToken ct) => characters.SetWeaponQualityAsync(id, r, ct);

    [HttpPost("{id:int}/role-split")]
    public async Task<CharacterDetailDto> RoleSplit(int id, RoleSplitRequest r, CancellationToken ct)
    {
        var detail = await characters.SetRoleSplitAsync(id, r, ct);
        // moving Combat Awareness mid-fight costs an Action (CP:R p.146), so the fight logs it
        if (r.Role.Equals("Solo", StringComparison.OrdinalIgnoreCase)) await encounters.LogAwarenessAsync(id, ct);
        return detail;
    }

    [HttpPost("{id:int}/progression/undo")]
    public Task<CharacterDetailDto> UndoProgression(int id, UndoProgressionRequest r, CancellationToken ct) => characters.UndoProgressionAsync(id, r, ct);

    [HttpPost("{id:int}/progression/multiclass")]
    public Task<CharacterDetailDto> AddRole(int id, AddRoleRequest r, CancellationToken ct) => characters.AddRoleAsync(id, r, ct);

    [HttpPost("{id:int}/housing/pay")]
    public Task<CharacterDetailDto> PayMonths(int id, PayMonthsRequest r, CancellationToken ct) => characters.PayMonthsAsync(id, r, ct);

    [HttpPost("{id:int}/inventory/remove")]
    public Task<CharacterDetailDto> RemoveItem(int id, RemoveItemRequest r, CancellationToken ct) => characters.RemoveItemAsync(id, r, ct);

    [HttpPost("{id:int}/luck")]
    public Task<CharacterDetailDto> Luck(int id, LuckRequest r, CancellationToken ct) => characters.LuckAsync(id, r, ct);

    // combat

    [HttpPost("{id:int}/combat/damage")]
    public Task<CharacterDetailDto> Damage(int id, DamageRequest r, CancellationToken ct) => characters.DamageAsync(id, r, ct);

    [HttpPost("{id:int}/combat/heal")]
    public Task<CharacterDetailDto> Heal(int id, HealRequest r, CancellationToken ct) => characters.HealAsync(id, r, ct);

    [HttpPost("{id:int}/combat/stabilize")]
    public Task<CharacterDetailDto> Stabilize(int id, VersionRequest r, CancellationToken ct) => characters.StabilizeAsync(id, r, ct);

    [HttpPost("{id:int}/combat/death-save")]
    public Task<CharacterDetailDto> DeathSave(int id, DeathSaveRequest r, CancellationToken ct) => characters.DeathSaveAsync(id, r, ct);

    [HttpPost("{id:int}/combat/conditions/clear")]
    public Task<CharacterDetailDto> ClearConditions(int id, VersionRequest r, CancellationToken ct) => characters.ClearConditionsAsync(id, r, ct);

    [HttpPost("{id:int}/armor/ablate")]
    public Task<CharacterDetailDto> Ablate(int id, AblateRequest r, CancellationToken ct) => characters.AblateAsync(id, r, ct);

    [HttpPost("{id:int}/armor/repair")]
    public Task<CharacterDetailDto> Repair(int id, RepairArmorRequest r, CancellationToken ct) => characters.RepairArmorAsync(id, r, ct);

    [HttpPost("{id:int}/injuries")]
    public Task<CharacterDetailDto> AddInjury(int id, AddInjuryRequest r, CancellationToken ct) => characters.AddInjuryAsync(id, r, ct);

    // campaign clock (effects and cooldowns count on it); the table moves it
    [HttpGet("clock")]
    public async Task<GameClockDto> Clock([FromServices] GameClockStore clock, CancellationToken ct) => GameClockStore.Dto(await clock.NowAsync(ct));

    [HttpPost("{id:int}/rest")]
    public Task<RoleActionResponse> Rest(int id, RestRequest r, [FromServices] RoleAbilityService roles, CancellationToken ct) => roles.RestAsync(id, r, ct);

    // Role Abilities (CP:R p.144-162)
    [HttpPost("{id:int}/role/rockerboy/fans")]
    public Task<RoleActionResponse> WinFans(int id, WinFansRequest r, [FromServices] RoleAbilityService roles, CancellationToken ct) => roles.WinFansAsync(id, r, ct);
    [HttpPost("{id:int}/role/rockerboy/favor")]
    public Task<RoleActionResponse> Favor(int id, FavorRequest r, [FromServices] RoleAbilityService roles, CancellationToken ct) => roles.FavorAsync(id, r, ct);
    [HttpPost("{id:int}/role/rockerboy/fans/remove")]
    public Task<RoleActionResponse> RemoveFans(int id, RoleEntryRequest r, [FromServices] RoleAbilityService roles, CancellationToken ct) => roles.RemoveFansAsync(id, r, ct);

    [HttpPost("{id:int}/role/media/rumor-check")]
    public Task<RoleActionResponse> RumorCheck(int id, RumorCheckRequest r, [FromServices] RoleAbilityService roles, CancellationToken ct) => roles.RumorCheckAsync(id, r, ct);
    [HttpPost("{id:int}/role/media/rumors")]
    public Task<RoleActionResponse> AddRumor(int id, AddRumorRequest r, [FromServices] RoleAbilityService roles, CancellationToken ct) => roles.AddRumorAsync(id, r, ct);
    [HttpPost("{id:int}/role/media/rumors/remove")]
    public Task<RoleActionResponse> RemoveRumor(int id, RoleEntryRequest r, [FromServices] RoleAbilityService roles, CancellationToken ct) => roles.RemoveRumorAsync(id, r, ct);
    [HttpPost("{id:int}/role/media/publish")]
    public Task<RoleActionResponse> Publish(int id, PublishRequest r, [FromServices] RoleAbilityService roles, CancellationToken ct) => roles.PublishAsync(id, r, ct);

    [HttpPost("{id:int}/role/exec/hire")]
    public Task<RoleActionResponse> Hire(int id, HireRequest r, [FromServices] RoleAbilityService roles, CancellationToken ct) => roles.HireAsync(id, r, ct);
    [HttpPost("{id:int}/role/exec/loyalty")]
    public Task<RoleActionResponse> Loyalty(int id, LoyaltyRequest r, [FromServices] RoleAbilityService roles, CancellationToken ct) => roles.LoyaltyAsync(id, r, ct);
    [HttpPost("{id:int}/role/exec/loyalty-save")]
    public Task<RoleActionResponse> LoyaltySave(int id, LoyaltySaveRequest r, [FromServices] RoleAbilityService roles, CancellationToken ct) => roles.LoyaltySaveAsync(id, r, ct);
    [HttpPost("{id:int}/role/exec/member")]
    public Task<RoleActionResponse> UpdateMember(int id, UpdateMemberRequest r, [FromServices] RoleAbilityService roles, CancellationToken ct) => roles.UpdateMemberAsync(id, r, ct);
    [HttpPost("{id:int}/role/exec/end-session")]
    public Task<RoleActionResponse> EndTeamSession(int id, RoleEntryRequest r, [FromServices] RoleAbilityService roles, CancellationToken ct) => roles.EndSessionAsync(id, r, ct);
    [HttpPost("{id:int}/role/exec/replace")]
    public Task<RoleActionResponse> ReplaceMember(int id, MemberRequest r, [FromServices] RoleAbilityService roles, CancellationToken ct) => roles.ReplaceAsync(id, r, ct);
    [HttpPost("{id:int}/role/exec/dismiss")]
    public Task<RoleActionResponse> DismissMember(int id, MemberRequest r, [FromServices] RoleAbilityService roles, CancellationToken ct) => roles.DismissAsync(id, r, ct);
    [HttpPost("{id:int}/role/exec/suit")]
    public Task<RoleActionResponse> Suit(int id, RoleEntryRequest r, [FromServices] RoleAbilityService roles, CancellationToken ct) => roles.SuitAsync(id, r, ct);
    [HttpPost("{id:int}/role/exec/housing")]
    public Task<RoleActionResponse> CorporateHousing(int id, ExecHousingRequest r, [FromServices] RoleAbilityService roles, CancellationToken ct) => roles.HousingAsync(id, r, ct);

    [HttpPost("{id:int}/role/fixer/contacts")]
    public Task<RoleActionResponse> Contact(int id, ContactRequest r, [FromServices] RoleAbilityService roles, CancellationToken ct) => roles.ContactAsync(id, r, ct);
    [HttpPost("{id:int}/role/fixer/contacts/remove")]
    public Task<RoleActionResponse> RemoveContact(int id, RoleEntryRequest r, [FromServices] RoleAbilityService roles, CancellationToken ct) => roles.RemoveContactAsync(id, r, ct);
    [HttpPost("{id:int}/role/fixer/grease")]
    public Task<RoleActionResponse> Grease(int id, GreaseRequest r, [FromServices] RoleAbilityService roles, CancellationToken ct) => roles.GreaseAsync(id, r, ct);
    [HttpPost("{id:int}/role/fixer/night-market")]
    public Task<Application.NightMarkets.NightMarketDetailDto> OrganizeMarket(int id, OrganizeMarketRequest r, [FromServices] RoleAbilityService roles, CancellationToken ct) => roles.OrganizeMarketAsync(id, r, ct);

    [HttpPost("{id:int}/role/medtech/known")]
    public Task<RoleActionResponse> KnownPharma(int id, KnownPharmaRequest r, [FromServices] RoleAbilityService roles, CancellationToken ct) => roles.KnownPharmaAsync(id, r, ct);
    [HttpPost("{id:int}/role/medtech/synthesize")]
    public Task<RoleActionResponse> Synthesize(int id, SynthesizeRequest r, [FromServices] RoleAbilityService roles, CancellationToken ct) => roles.SynthesizeAsync(id, r, ct);
    [HttpPost("{id:int}/role/medtech/dose")]
    public Task<RoleActionResponse> Dose(int id, DoseRequest r, [FromServices] RoleAbilityService roles, CancellationToken ct) => roles.DoseAsync(id, r, ct);
    [HttpGet("{id:int}/role/medtech/targets")]
    public Task<IReadOnlyList<DoseTargetDto>> DoseTargets(int id, [FromServices] RoleAbilityService roles, CancellationToken ct) => roles.DoseTargetsAsync(id, ct);

    // the table's popup sends ToTable: the result also goes to the table chat
    [HttpPost("{id:int}/hustle")]
    public async Task<HustleResponse> Hustle(int id, HustleRequest r, [FromServices] ChatService chat, CancellationToken ct)
    {
        var done = await characters.HustleAsync(id, r, ct);
        if (r.ToTable)
        {
            var who = done.Character.Sheet.Identity.Handle ?? done.Character.Sheet.Identity.Name;
            var x = done.Result;
            await chat.SendAsync(null, new SendMessageRequest(L.T(
                $"💼 Hustle de {who} ({x.Role} Rank {x.Rank}, d6 = {x.Roll}): {x.Text} +{x.Pay} eb ({x.Source}).",
                $"💼 {who}’s Hustle ({x.Role} Rank {x.Rank}, d6 = {x.Roll}): {x.Text} +{x.Pay} eb ({x.Source}).")), ct);
        }
        return done;
    }

    [HttpPost("{id:int}/injuries/treat")]
    public Task<CharacterDetailDto> TreatInjuries(int id, TreatInjuriesRequest r, CancellationToken ct) => characters.TreatInjuriesAsync(id, r, ct);

    [HttpPost("{id:int}/injuries/{injuryId}")]
    public Task<CharacterDetailDto> UpdateInjury(int id, string injuryId, UpdateInjuryRequest r, CancellationToken ct) =>
        characters.UpdateInjuryAsync(id, injuryId, r, ct);

    [HttpPost("{id:int}/injuries/{injuryId}/remove")]
    public Task<CharacterDetailDto> RemoveInjury(int id, string injuryId, VersionRequest r, CancellationToken ct) =>
        characters.RemoveInjuryAsync(id, injuryId, r, ct);

    // portrait

    [HttpGet("{id:int}/portrait")]
    public async Task<IActionResult> Portrait(int id, CancellationToken ct)
    {
        var (data, type, updated) = await characters.GetPortraitAsync(id, ct);
        Response.Headers.CacheControl = "no-cache";
        return File(data, type, lastModified: updated, entityTag: new Microsoft.Net.Http.Headers.EntityTagHeaderValue($"\"{updated.Ticks}\""));
    }

    [HttpPut("{id:int}/portrait")]
    [RequestSizeLimit(CharacterService.PortraitMaxBytes + 64 * 1024)]
    public async Task<IActionResult> SetPortrait(int id, IFormFile file, CancellationToken ct)
    {
        await using var stream = file.OpenReadStream();
        await characters.SetPortraitAsync(id, file.ContentType, stream, file.Length, ct);
        return NoContent();
    }

    [HttpDelete("{id:int}/portrait")]
    public async Task<IActionResult> DeletePortrait(int id, CancellationToken ct)
    {
        await characters.DeletePortraitAsync(id, ct);
        return NoContent();
    }
}

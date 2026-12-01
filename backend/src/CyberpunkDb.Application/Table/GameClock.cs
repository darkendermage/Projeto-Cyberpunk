using CyberpunkDb.Application.Characters;
using CyberpunkDb.Application.Common;
using CyberpunkDb.Application.Localization;

namespace CyberpunkDb.Application.Table;

// Day = campaign day (1 = the first), Time = hh:mm:ss
public sealed record GameClockDto(long Seconds, long Day, string Time);

// Advance: seconds to add (a Round is 3 s, CP:R p.126); Set: absolute campaign second
public sealed record ClockRequest(long? Advance = null, long? Set = null);

// The campaign clock in seconds since the start, kept with the table settings. Effects and cooldowns count on it.
public sealed class GameClockStore(TableSettingsService settings)
{
    public const string Key = "gameClock";

    public async Task<long> NowAsync(CancellationToken ct) =>
        long.TryParse(await settings.GetAsync(Key, ct), out var s) ? s : 0;

    public Task SetAsync(long seconds, CancellationToken ct) => settings.SetAsync(Key, Math.Max(0, seconds).ToString(), ct);

    public static GameClockDto Dto(long seconds)
    {
        var t = TimeSpan.FromSeconds(seconds % 86400);
        return new GameClockDto(seconds, seconds / 86400 + 1, $"{t.Hours:00}:{t.Minutes:00}:{t.Seconds:00}");
    }
}

// Moving the clock ends the effects that ran out on every sheet and tells the table.
public sealed class GameClockService(GameClockStore store, CharacterService characters, ITableNotifier notifier)
{
    public async Task<GameClockDto> GetAsync(CancellationToken ct) => GameClockStore.Dto(await store.NowAsync(ct));

    public async Task<GameClockDto> ChangeAsync(ClockRequest r, CancellationToken ct)
    {
        var now = await store.NowAsync(ct);
        long next;
        if (r.Set is { } set) next = set;
        else if (r.Advance is { } add)
        {
            if (add <= 0) throw RequestValidationException.For("advance", L.T("Avance pelo menos 1 segundo.", "Advance at least 1 second."));
            next = now + add;
        }
        else throw RequestValidationException.For("advance", L.T("Diga quanto avançar ou para quando ir.", "Say how much to advance or where to go."));
        if (next < 0) throw RequestValidationException.For("set", L.T("O relógio começa no zero.", "The clock starts at zero."));
        await store.SetAsync(next, ct);
        await characters.ExpireEffectsAsync(next, ct);
        var dto = GameClockStore.Dto(next);
        await notifier.ClockAsync(dto, ct);
        return dto;
    }

    public Task<GameClockDto> AdvanceAsync(long seconds, CancellationToken ct) => ChangeAsync(new ClockRequest(Advance: seconds), ct);
}

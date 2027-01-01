using System;
using System.Numerics;
using Content.Moshpit.Server.NPC.Hunting;
using Content.Moshpit.Server.Structures.LongMarch;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;
using Robust.Shared.Localization;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Player;

namespace Content.Moshpit.Server.LongMarch;

public sealed partial class LongMarchRuleSystem
{
    [Dependency] private MarchHunterSystem _hunters = default!;
    [Dependency] private SharedAudioSystem _audio = default!;

    private void Announce(string message, SoundSpecifier? sound = null)
    {
        _chat.DispatchServerAnnouncement(message);
        if (sound != null)
            _audio.PlayGlobal(sound, Filter.Broadcast(), true);
    }

    private void StartDay(LongMarchRuleComponent match)
    {
        var waves = match.Waves;
        match.NextNight = Timing.CurTime + waves.Day;
        match.NextDawn = match.NextNight + waves.Night;
        match.NextWarning = 0;
        while (match.NextWarning < waves.Warnings.Length && waves.Warnings[match.NextWarning] >= waves.Day)
            match.NextWarning++;
        match.Night = false;
    }

    private void EndAssault(MarchAssault assault)
    {
        foreach (var uid in assault.Hunters)
        {
            if (!TerminatingOrDeleted(uid))
                _hunters.EndWave(uid);
        }
        assault.Hunters.Clear();
        assault.Pending.Clear();
        assault.RetryAt = TimeSpan.Zero;
        assault.Entry = null;
    }

    private void UpdateNight(LongMarchRuleComponent match, bool dawn)
    {
        var waves = match.Waves;
        var assault = match.NightAttack;
        if (dawn)
        {
            EndAssault(assault);
            match.Nights++;
            StartDay(match);
            Announce(Loc.GetString("long-march-dawn"), waves.DawnSound);
            return;
        }

        var elapsed = Timing.CurTime - match.NextNight;
        if (elapsed < TimeSpan.Zero)
        {
            if (match.NextWarning < waves.Warnings.Length && -elapsed <= waves.Warnings[match.NextWarning])
            {
                match.NextWarning++;
                Announce(Loc.GetString("long-march-warning", ("seconds", (int) Math.Ceiling(-elapsed.TotalSeconds))),
                    waves.WarningSound);
            }
            return;
        }
        if (!match.Night)
        {
            match.Night = true;
            var wave = waves.Nights[Math.Min(match.Nights, waves.Nights.Length - 1)];
            var total = (int) Math.Ceiling(_survivors.Count * wave.PerExplorer);
            var light = Math.Max(1, (int) Math.Round((double) total / waves.LightDivisor, MidpointRounding.AwayFromZero));
            // Preserve a mixed pair in the middle even on short solo schedules.
            var closing = total - 2 * light >= 2 ? light : 0;
            var main = total - light - closing;
            assault.Limit = Math.Max(light, main);
            assault.Schedule(TimeSpan.Zero, light);
            var groups = Math.Min(wave.Groups, Math.Max(1, main - 1));
            for (var i = 0; i < groups && main > 0; i++)
            {
                var size = main / groups + (i < main % groups ? 1 : 0);
                assault.Schedule(waves.MainAt + i * waves.GroupSpacing, size, i == 0 ? wave.Runners : 0, i != 0);
            }
            if (closing > 0)
                assault.Schedule(waves.ClosingAt, closing);
            Announce(Loc.GetString("long-march-night", ("number", match.Nights + 1)), waves.NightSound);
        }
        Dispatch(match, assault, elapsed, extraction: false);
    }

    private void ScheduleExtraction(LongMarchRuleComponent match, int players)
    {
        foreach (var wave in match.Waves.Extraction)
        {
            var size = (int) Math.Ceiling(players * wave.PerExplorer);
            var groups = Math.Min(size, wave.Groups);
            for (var i = 0; i < groups; i++)
            {
                var count = size / groups + (i < size % groups ? 1 : 0);
                match.ExtractionAttack.Schedule(wave.At, count, i == 0 ? wave.Runners : 0);
            }
        }
    }

    private void Dispatch(LongMarchRuleComponent match, MarchAssault assault, TimeSpan elapsed, bool extraction)
    {
        var waves = match.Waves;
        // Short rounds must not spend the next group's turn retrying a blocked entry.
        var retryScale = Math.Min(1, assault.TimeScale);
        while (assault.Pending.TryPeek(out var pack) && pack.At <= elapsed)
        {
            // Even a compressed wave needs one simulation tick to be dispatched.
            var window = waves.RetryWindow * retryScale;
            if (window < Timing.TickPeriod)
                window = Timing.TickPeriod;
            if (elapsed > pack.At + window || !extraction && match.Charging)
            {
                assault.Pending.Dequeue();
                assault.RetryAt = TimeSpan.Zero;
                continue;
            }
            if (elapsed < assault.RetryAt)
                return;

            var size = pack.Size;
            if (!extraction)
            {
                for (var i = assault.Hunters.Count - 1; i >= 0; i--)
                {
                    var hunter = assault.Hunters[i];
                    if (!TerminatingOrDeleted(hunter))
                    {
                        if (!_mobs.IsDead(hunter))
                            continue;

                        // A hunter removed from this list will miss the cleanup at dawn if revived.
                        _hunters.EndWave(hunter);
                    }
                    assault.Hunters.RemoveAt(i);
                }
                size = Math.Min(size, assault.Limit - assault.Hunters.Count);
            }
            if (size > 0 && !SpawnPack(match, assault, pack, size, extraction))
            {
                assault.RetryAt = elapsed + waves.RetryInterval * retryScale;
                return;
            }
            assault.Pending.Dequeue();
            assault.RetryAt = TimeSpan.Zero;
            // Split attacks can have the same timestamp. Spread route searches across ticks.
            return;
        }
    }

    private bool SpawnPack(LongMarchRuleComponent match, MarchAssault assault, MarchPack pack, int size, bool extraction)
    {
        var waves = match.Waves;
        var target = extraction ? match.Beacon : LargestGroup(match, _survivors.Count);
        var focus = _transform.GetWorldPosition(target).Floored();
        var seed = unchecked(match.Seed + ++match.SpawnSequence * 73856093);
        if (!_hunters.TryWaveEntry(match.Grid, waves.Drone, focus, _survivors, waves.MinRange, waves.MaxRange,
                waves.Clearance, seed, assault.Entry, pack.Reuse, out var entry))
            return false;

        var cells = _hunters.WavePack(match.Grid, entry, _survivors, waves.Clearance, size);
        if (cells.Count == 0)
            return false;
        assault.Entry = entry;
        var runners = Math.Min(pack.Runners, cells.Count - 1);
        for (var i = 0; i < cells.Count; i++)
        {
            var position = new EntityCoordinates(match.Grid, (Vector2) cells[i] + Start);
            var hunter = SpawnAttachedTo(i < runners ? waves.Runner : waves.Drone, position);
            assault.Hunters.Add(hunter);
        }
        var origin = new EntityCoordinates(match.Grid, (Vector2) entry + Start);
        var nearby = Filter.Empty().AddInRange(_transform.ToMapCoordinates(origin), waves.ApproachSound.Params.MaxDistance);
        _audio.PlayStatic(waves.ApproachSound, nearby, origin, true);
        return true;
    }

    private EntityUid LargestGroup(LongMarchRuleComponent match, int candidates)
    {
        // Reservoir sample tied centers, retaining the previous one whenever it remains tied.
        var random = new MarchRandom(match.Seed ^ match.SpawnSequence);
        var radius = match.Waves.GroupRadius;
        var best = 0;
        var ties = 0;
        var choice = _survivors[0];
        for (var i = 0; i < candidates; i++)
        {
            var candidate = _survivors[i];
            var center = _transform.GetWorldPosition(candidate);
            var count = 0;
            foreach (var other in _survivors)
            {
                if (Vector2.DistanceSquared(center, _transform.GetWorldPosition(other)) <= radius * radius)
                    count++;
            }
            if (count < best)
                continue;
            if (count > best)
            {
                choice = candidate;
                best = count;
                ties = 1;
            }
            else if (candidate == match.Focus || choice != match.Focus && random.Next() * ++ties < 1)
                choice = candidate;
        }
        match.Focus = choice;
        return choice;
    }
}

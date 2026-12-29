using Windows.Media.Control;

namespace PhoneBox.Agent;

/// <summary>Watches and controls the current Windows media session (Spotify, browsers, ...).</summary>
public sealed class MediaMonitor(ILogger<MediaMonitor> log, ConfigStore? config = null) : BackgroundService
{
    private GlobalSystemMediaTransportControlsSessionManager? _mgr;
    private volatile MediaSnapshot? _snap;
    private readonly MediaArtworkCache _art = new();
    private readonly SemaphoreSlim _pollGate = new(1, 1);
    private readonly object _selectGate = new();
    private GlobalSystemMediaTransportControlsSession? _observed;
    private volatile GlobalSystemMediaTransportControlsSession? _control;
    private long _revision;
    private long _sessionRevision;
    private long _publishedRevision;
    // the player picked by a swipe on Now Playing (its app id); null: Windows' current one
    private volatile string? _selected;

    public AlbumArt? Art => _art.Current;

    // which apps count (Settings › Now playing, #1826): read on every reading, so a change applies within a second
    private MediaAppsConfig? Apps => config?.Get().MediaApps;
    private static (string Key, string Name) Of(GlobalSystemMediaTransportControlsSession s) =>
        (s.SourceAppUserModelId, MediaAppName.Friendly(s.SourceAppUserModelId));

    /// <summary>Whether an app (its media session's id) counts for Now playing.</summary>
    internal bool Counts(string id) => MediaApps.Counts(Apps, id, MediaAppName.Friendly(id));

    /// <summary>The apps with a media session now, for Settings to offer (GET /api/media/apps, local only).</summary>
    public IReadOnlyList<(string Key, string Name)> Players()
    {
        try { return _mgr?.GetSessions().Select(Of).DistinctBy(p => p.Key).ToList() ?? []; }
        catch (Exception ex) { log.LogDebug("media players: {Msg}", ex.Message); return []; }
    }
    public MediaSnapshot? Snapshot() => _snap;
    /// <summary>The same as Snapshot here: Windows hears about changes, it does not poll (see Unix/MediaMonitor).</summary>
    public MediaSnapshot? Peek() => _snap;

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        try
        {
            while (!ct.IsCancellationRequested)
            {
                if (AnbyDemand.Sleeping)
                {
                    // Unsubscribe without pausing or changing the user's player. The next
                    // active poll reacquires the current session, artwork and controls.
                    await _pollGate.WaitAsync(ct);
                    try
                    {
                        _snap = null;
                        _control = null;
                        _art.Clear();
                        Observe(null);
                        if (_mgr is not null) _mgr.CurrentSessionChanged -= SessionChanged;
                    }
                    catch (Exception ex) { log.LogDebug("media standby: {Msg}", ex.Message); }
                    finally { _observed = null; _mgr = null; _pollGate.Release(); }
                    await AnbyDemand.WaitActiveAsync(ct);
                }
                try
                {
                    if (_mgr is null)
                    {
                        _mgr = await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
                        _mgr.CurrentSessionChanged += SessionChanged;
                    }
                    await Poll(ct);
                }
                catch (OperationCanceledException) when (ct.IsCancellationRequested) { break; }
                catch (Exception ex)
                {
                    log.LogDebug("media: {Msg}", ex.Message);
                }
                if (!AnbyDemand.Sleeping) await AnbyDemand.DelayAsync(1000, ct);
            }
        }
        finally
        {
            if (_mgr is not null) _mgr.CurrentSessionChanged -= SessionChanged;
            Observe(null);
            _art.Clear();
        }
    }

    private void SessionChanged(GlobalSystemMediaTransportControlsSessionManager sender, CurrentSessionChangedEventArgs args)
    {
        Interlocked.Increment(ref _revision);
        Interlocked.Increment(ref _sessionRevision);
    }
    private void PropertiesChanged(GlobalSystemMediaTransportControlsSession sender, MediaPropertiesChangedEventArgs args) => Interlocked.Increment(ref _revision);
    private void Observe(GlobalSystemMediaTransportControlsSession? session)
    {
        if (ReferenceEquals(session, _observed)) return;
        if (_observed is not null) _observed.MediaPropertiesChanged -= PropertiesChanged;
        _observed = session;
        if (_observed is not null) _observed.MediaPropertiesChanged += PropertiesChanged;
    }

    private async Task Poll(CancellationToken ct = default)
    {
        await _pollGate.WaitAsync(ct);
        var before = _snap;
        try { await PollCore(ct); }
        catch
        {
            // Clear the snapshot and its control session under the same gate.
            _snap = null;
            _control = null;
            throw;
        }
        finally
        {
            _pollGate.Release();
            // a new track, a pause or a seek reaches the phone now, not at its next whole-second state
            if (StateSignal.MediaChanged(before, _snap)) StateSignal.Poke();
        }
    }

    /// <summary>The player Now playing follows: the one picked by a swipe while it is still there, else Windows' current one.</summary>
    private GlobalSystemMediaTransportControlsSession? Shown()
    {
        if (_mgr is null) return null;
        var apps = Apps;
        var current = _mgr.GetCurrentSession();
        // every app counts and nothing is swiped: Windows' current session itself, the same path as before #1826
        if (!MediaApps.Filters(apps) && _selected is null) return current;
        var all = _mgr.GetSessions().ToList();
        // the current session is the one returned where it is the pick: two sessions can share an app id, and Observe
        // compares by reference
        var i = MediaApps.Pick(apps, all.Select(Of).ToList(), _selected, current is null ? null : Of(current));
        var picked = i == MediaApps.CurrentOne ? current : i >= 0 ? all[i] : null;
        // the picked player closed, or no longer counts: back to Windows' choice among the ones that do
        if (_selected is { } id && picked?.SourceAppUserModelId != id) _selected = null;
        return picked; // null while only apps that don't count play: as if nothing played
    }

    /// <summary>The media sessions of the apps that count, in Windows' order.</summary>
    private List<GlobalSystemMediaTransportControlsSession> Counted()
    {
        var apps = Apps;
        return _mgr?.GetSessions().Where(x => MediaApps.Counts(apps, x.SourceAppUserModelId, MediaAppName.Friendly(x.SourceAppUserModelId))).ToList() ?? [];
    }

    /// <summary>Shows the next (step 1) or previous (step -1) player that has a media session, in Windows' order.</summary>
    public async Task<bool> Select(int step)
    {
        if (_mgr is null) return false;
        string target;
        string? previous;
        lock (_selectGate)
        {
            var all = Counted(); // a swipe steps over the apps that don't count
            if (all.Count < 2) return false;
            var now = Shown();
            var i = Math.Max(0, all.FindIndex(x => x.SourceAppUserModelId == now?.SourceAppUserModelId));
            previous = _selected;
            target = all[((i + Math.Sign(step == 0 ? 1 : step)) % all.Count + all.Count) % all.Count].SourceAppUserModelId;
            _selected = target;
        }
        Interlocked.Increment(ref _revision);
        try { await Poll(); }
        catch
        {
            // the new player could not be read: keep the pair that is published (snapshot A, controls A)
            lock (_selectGate) { if (_selected == target) _selected = previous; }
            return false;
        }
        if (_snap?.SourceId != target)
        {
            // the snapshot did not switch to the picked player: do not leave the controls on another one
            lock (_selectGate) { if (_selected == target) _selected = previous; }
            return false;
        }
        return true;
    }

    private async Task PollCore(CancellationToken ct)
    {
        var generation = Interlocked.Read(ref _sessionRevision);
        var s = Shown();
        Observe(s);
        if (s is null) { _snap = null; _control = null; _art.Clear(); return; }
        var revision = Interlocked.Read(ref _revision);

        var props = await s.TryGetMediaPropertiesAsync();
        var pb = s.GetPlaybackInfo();
        var sampledMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        var tl = s.GetTimelineProperties();
        var playing = pb.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;

        // the title and the timeline are read together, before the artwork can take a while
        var sampledAt = System.Diagnostics.Stopwatch.GetTimestamp();
        var rate = MediaTimeline.NormalizePlaybackRate(pb.PlaybackRate);
        var elapsedMs = tl.LastUpdatedTime.Year > 2000
            ? (DateTimeOffset.Now - tl.LastUpdatedTime).TotalMilliseconds
            : 0;
        var durMs = (long)Math.Max(0, (tl.EndTime - tl.StartTime).TotalMilliseconds);
        var posMs = MediaTimeline.AdvancePositionMs((long)tl.Position.TotalMilliseconds, elapsedMs, playing, rate, durMs);
        var timeline = StreamTimelines.Shared.Read(s.SourceAppUserModelId, props.Title, props.Artist, posMs, durMs, playing);

        var key = $"{s.SourceAppUserModelId}|{props.Title}|{props.Artist}";
        // Refresh after metadata events and while a new track's thumbnail is still settling.
        try
        {
            await _art.UpdateAsync(key, revision, props.Thumbnail is { } thumb ? async token =>
            {
                using var stream = await thumb.OpenReadAsync();
                if (stream.Size > 8 * 1024 * 1024) return null;
                using var ms = new MemoryStream();
                await stream.AsStreamForRead().CopyToAsync(ms, token);
                return ms.Length > 0 ? new AlbumArt(ms.ToArray(), string.IsNullOrEmpty(stream.ContentType) ? "image/png" : stream.ContentType) : null;
            } : null, ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (Exception ex) { log.LogDebug("cover art: {Msg}", ex.Message); }

        var players = Counted(); // for the "1 / 2" on Now playing and its swipe: the apps that count
        var previous = _snap;
        bool sameSource = previous?.SourceId == s.SourceAppUserModelId
            && (ReferenceEquals(s, _control) || _selected is not null || _publishedRevision == generation);
        var id = sameSource && previous?.ControlId is { } currentId ? currentId : Guid.NewGuid().ToString("N");
        var keys = pb.Controls;
        _publishedRevision = generation;
        _control = s; // the session Control/PauseAsync use is published with the snapshot that describes it
        _snap = new MediaSnapshot(
            App: MediaAppName.Friendly(s.SourceAppUserModelId),
            Title: props.Title ?? "",
            Artist: props.Artist ?? "",
            Album: props.AlbumTitle ?? "",
            Playing: playing,
            PosMs: timeline.PosMs,
            DurMs: timeline.DurMs,
            ArtId: Art is null ? 0 : _art.Id,
            CanSeek: pb.Controls.IsPlaybackPositionEnabled,
            PlaybackRate: rate)
        {
            PosKnown = timeline.PositionKnown,
            SampledAt = sampledAt, SourceId = s.SourceAppUserModelId,
            SampleTimeMs = sampledMs, ControlId = id, CanPrev = keys.IsPreviousEnabled, CanNext = keys.IsNextEnabled,
            CanPlayPause = AnbyMedia.PlayAction(playing, keys.IsPlayEnabled, keys.IsPauseEnabled, keys.IsPlayPauseToggleEnabled) is not null,
            Players = players.Count, PlayerIndex = Math.Max(0, players.FindIndex(x => x.SourceAppUserModelId == s.SourceAppUserModelId)),
        };
    }

    public async Task<bool> Control(string action, long? ms) =>
        (await ControlDisplayed(action, ms, Snapshot(), CancellationToken.None)).Ok;

    // Polls and commands share one gate. Never fall back to a global key if
    // a player vanished or an application refused an operation.
    internal async Task<(bool Ok, bool Changed, bool Pending)> ControlDisplayed(
        string action, long? ms, MediaSnapshot? expected, CancellationToken ct)
    {
        await _pollGate.WaitAsync(ct);
        var before = _snap;
        try
        {
            var s = _control;
            if (s is null || expected is null || before is null || !AnbyMedia.Matches(expected.ControlId, before.ControlId))
                return (false, true, false);
            var latest = Shown();
            bool same = ReferenceEquals(s, latest);
            if (!AnbyMedia.SessionMatches(expected.SourceId, s.SourceAppUserModelId, latest?.SourceAppUserModelId,
                    same, !same && Counted().Count(p => p.SourceAppUserModelId == expected.SourceId) > 1,
                    _selected is null && Interlocked.Read(ref _sessionRevision) != _publishedRevision))
                return (false, true, false);
            var info = s.GetPlaybackInfo();
            var keys = info.Controls;
            bool playing = info.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
            var toggle = AnbyMedia.PlayAction(playing, keys.IsPlayEnabled, keys.IsPauseEnabled, keys.IsPlayPauseToggleEnabled);
            if (action == "playpause" && expected.Playing != playing) return (false, true, false);
            if (!AnbyMedia.Can(action, before.ReadOnly, toggle is not null, keys.IsPreviousEnabled, keys.IsNextEnabled,
                    keys.IsPlaybackPositionEnabled)) return (false, false, false);
            ct.ThrowIfCancellationRequested();
            var ok = (action == "playpause" ? toggle : action) switch
            {
                "pause" => await s.TryPauseAsync(),
                "play" => await s.TryPlayAsync(),
                "toggle" => await s.TryTogglePlayPauseAsync(),
                "next" => await s.TrySkipNextAsync(),
                "prev" => await s.TrySkipPreviousAsync(),
                "seek" when ms is >= 0 && ms <= Math.Max(before.DurMs, 86_400_000) =>
                    await s.TryChangePlaybackPositionAsync(TimeSpan.FromMilliseconds(ms.Value + StreamTimelines.Shared.StartOf(s.SourceAppUserModelId)).Ticks),
                _ => false,
            };
            if (!ok) return (false, false, false);

            // The WinRT acknowledgement can precede the actual state. Delay
            // the reply briefly, never return the old song as confirmation.
            foreach (int wait in new[] { 40, 120, 220 })
            {
                await Task.Delay(wait, ct);
                try { await PollCore(ct); }
                catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
                catch { return (true, false, true); }
                var after = _snap;
                if (after is null || after.ControlId != before.ControlId) return (true, false, true);
                if (action == "playpause" ? after.Playing != playing
                    : action == "seek" || after.Title != before.Title || after.Artist != before.Artist || after.Album != before.Album)
                    return (true, false, false);
            }
            return (true, false, true);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch { return (false, false, false); }
        finally
        {
            _pollGate.Release();
            if (StateSignal.MediaChanged(before, _snap)) StateSignal.Poke();
        }
    }

    public async Task<bool> PauseAsync()
    {
        var s = _control;
        if (s is null || s.GetPlaybackInfo().PlaybackStatus != GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing)
            return false;
        var ok = await s.TryPauseAsync();
        try { await Poll(); } catch { }
        return ok;
    }
}

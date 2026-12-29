namespace PhoneBox.Agent;

// Source identifiers are opaque and local to one service lifetime. Never
// expose a player AppUserModelId or the configured radio path to the phone.
internal static class AnbyMedia
{
    internal static bool Matches(string? expected, string? current) =>
        expected is null || (expected.Length > 0 && string.Equals(expected, current, StringComparison.Ordinal));

    internal static bool Can(string action, bool readOnly, bool canPlayPause, bool canPrev, bool canNext, bool canSeek) =>
        !readOnly && (action switch
        {
            "playpause" => canPlayPause,
            "next" => canNext,
            "prev" => canPrev,
            "seek" => canSeek,
            _ => false
        });

    internal static string? PlayAction(bool playing, bool canPlay, bool canPause, bool toggle) =>
        playing && canPause ? "pause" : !playing && canPlay ? "play" : toggle ? "toggle" : null;

    internal static bool SessionMatches(string? expected, string? published, string? shown, bool sameInstance,
        bool ambiguous, bool sessionChanged) =>
        !string.IsNullOrEmpty(expected) && expected == published && expected == shown
        && (sameInstance || (!ambiguous && !sessionChanged));
}

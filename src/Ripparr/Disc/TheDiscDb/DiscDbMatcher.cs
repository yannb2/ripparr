using System.Globalization;
using Arrkit.Library;

namespace Ripparr.Disc.TheDiscDb;

/// <summary>
/// Puts TheDiscDB's titles on Ripparr's playlists, and says what each means for the extras card:
/// the kind of extra (Jellyfin's folder) and its name.
/// </summary>
public static class DiscDbMatcher
{
    /// <summary>MakeMKV and the playlist round lengths their own way: this much apart is still the same title.</summary>
    public static readonly TimeSpan LengthSlack = TimeSpan.FromSeconds(3);

    /// <summary>
    /// The clips TheDiscDB names that need a playlist made for them: MakeMKV lists a clip on its own
    /// ("00014.m2ts") when no playlist plays just that clip. Ripparr makes one from its CLIPINF file,
    /// as for a film no playlist plays.
    /// </summary>
    public static HashSet<string> WantedClips(DiscDbDisc? disc) =>
        disc == null
            ? []
            : disc.Titles.Where(t => t.Identified && t.ClipName != null).Select(t => t.ClipName!).ToHashSet(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Places each identified title on the playlist that plays it: a Blu-ray playlist by its name
    /// (checked against the clips it plays, or its length), a clip by the playlist made for it or
    /// one that plays only it, a DVD title by its number and length. A playlist Ripparr lists as the
    /// same as another one takes the other one's name.
    /// </summary>
    public static DiscDbResult Place(DiscAnalysis analysis, DiscDbResult result)
    {
        if (result.Disc == null)
        {
            return result;
        }

        foreach (var title in result.Disc.Titles.Where(t => t.Identified))
        {
            var (playlist, why) = Find(analysis, title);
            if (playlist == null)
            {
                result.Unplaced.Add((title, why ?? "no playlist plays it"));
                continue;
            }

            if (playlist.DuplicateOf != null && analysis.Playlists.FirstOrDefault(p => p.Name == playlist.DuplicateOf) is { } original)
            {
                playlist = original;
            }

            // Two titles on one playlist (the same content listed twice): the first named one stays.
            if (!result.Placed.TryAdd(playlist.Name, title))
            {
                continue;
            }

            if (title.IsMainMovie && result.MainPlaylist == null)
            {
                result.MainPlaylist = playlist.Name;
            }
        }

        return result;
    }

    private static (PlaylistInfo? Playlist, string? Why) Find(DiscAnalysis analysis, DiscDbTitle title)
    {
        var own = analysis.Playlists.Where(p => p.PartOf == null).ToList();
        if (title.PlaylistName is { } name)
        {
            var playlist = own.FirstOrDefault(p => p.FromClip == null && string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase));
            if (playlist == null)
            {
                return (null, $"{title.SourceFile} is not on this disc");
            }

            return Same(playlist, title) ? (playlist, null) : (null, $"{title.SourceFile} plays other clips or runs {Format(playlist.Duration)}, not {Format(title.Duration)}");
        }

        if (title.ClipName is { } clip)
        {
            var playlist = own.FirstOrDefault(p => string.Equals(p.FromClip, clip, StringComparison.OrdinalIgnoreCase))
                           ?? own.FirstOrDefault(p => p.FromClip == null && p.Mpls.Clips.Count == 1
                                                                       && string.Equals(p.Mpls.Clips[0], clip, StringComparison.OrdinalIgnoreCase)
                                                                       && CloseEnough(p.Duration, title.Duration));
            return playlist != null ? (playlist, null) : (null, $"no playlist could be made for clip {clip}");
        }

        if (analysis.IsDvd && title.DvdTitle is { } number)
        {
            var playlist = own.FirstOrDefault(p => p.Name == DvdDisc.Name(number));
            if (playlist == null)
            {
                return (null, $"the DVD has no title {number}");
            }

            return CloseEnough(playlist.Duration, title.Duration)
                ? (playlist, null)
                : (null, $"title {number} runs {Format(playlist.Duration)}, not {Format(title.Duration)}");
        }

        return (null, $"\"{title.SourceFile}\" is not a playlist, clip or DVD title Ripparr knows");
    }

    /// <summary>A Blu-ray playlist is TheDiscDB's title when it plays the same clips, or (no clip list) runs as long.</summary>
    internal static bool Same(PlaylistInfo playlist, DiscDbTitle title)
    {
        if (title.SegmentClips is { Count: > 0 } clips)
        {
            var mine = playlist.Mpls.Clips
                .Select(c => int.TryParse(c, NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n : -1)
                .ToList();
            if (mine.SequenceEqual(clips))
            {
                return true;
            }
        }

        return CloseEnough(playlist.Duration, title.Duration);
    }

    private static bool CloseEnough(TimeSpan duration, TimeSpan? other) =>
        other is { } d && (duration - d).Duration() <= LengthSlack;

    private static string Format(TimeSpan? duration) => Media.Format.Duration(duration);

    /// <summary>
    /// The extras folder a title goes in: TheDiscDB's kind where it has one, else what the name says
    /// ("Theatrical Trailer"), else featurettes. Menus, logos and warnings (TheDiscDB's "Other") go in
    /// other, and are not ticked.
    /// </summary>
    public static string ExtraFolder(DiscDbTitle title) => title.ItemType switch
    {
        "Trailer" => "trailers",
        "DeletedScene" => "deleted scenes",
        "Interview" => "interviews",
        "Short" => "shorts",
        "Scene" => "scenes",
        "Music" or "Other" => "other",
        "Featurette" => ExtraTypes.Guess(AsFileName(title)) == "behind the scenes" ? "behind the scenes" : "featurettes",
        _ => ExtraTypes.Guess(AsFileName(title)) ?? ExtraTypes.Default
    };

    private static string AsFileName(DiscDbTitle title) => (title.ItemTitle ?? "").Replace('/', ' ').Replace('\\', ' ') + ".mkv";

    /// <summary>Ticked on the extras card: a real extra, not the film, an episode, or a menu, logo or warning.</summary>
    public static bool TickAsExtra(DiscDbTitle title) => title.Identified && !title.IsMainMovie && !title.IsEpisode && title.ItemType != "Other";
}

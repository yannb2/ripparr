using System.Globalization;

namespace Ripparr.Disc.TheDiscDb;

/// <summary>What TheDiscDB (thediscdb.com) knows about one disc: the film or series, the release, and each title on it.</summary>
public sealed class DiscDbDisc
{
    /// <summary>The film's or series' name ("12 Angry Men").</summary>
    public required string Title { get; init; }

    public int? Year { get; init; }

    /// <summary>"Movie" or "Series".</summary>
    public string Type { get; init; } = "";

    public string MediaSlug { get; init; } = "";

    public int? Tmdb { get; init; }

    public string? Imdb { get; init; }

    public int? Tvdb { get; init; }

    /// <summary>The release ("The Criterion Collection 4K").</summary>
    public string ReleaseTitle { get; init; } = "";

    public string ReleaseSlug { get; init; } = "";

    /// <summary>The disc's number in the release, from 1.</summary>
    public int DiscIndex { get; init; }

    /// <summary>The disc's name in the release ("4K UHD", "Disc 2: Special Features").</summary>
    public string DiscName { get; init; } = "";

    public string DiscSlug { get; init; } = "";

    /// <summary>"UHD", "Blu-ray", "DVD".</summary>
    public string Format { get; init; } = "";

    /// <summary>Every other film or series that lists this disc too (a double feature).</summary>
    public List<string> AlsoOn { get; init; } = [];

    public List<DiscDbTitle> Titles { get; init; } = [];

    public bool IsSeries => Type.Equals("Series", StringComparison.OrdinalIgnoreCase);

    /// <summary>The disc's page on the site.</summary>
    public string PageUrl(string site) =>
        $"{site.TrimEnd('/')}/{(IsSeries ? "series" : "movie")}/{Uri.EscapeDataString(MediaSlug)}/releases/{Uri.EscapeDataString(ReleaseSlug)}/discs/{Uri.EscapeDataString(DiscSlug)}";

    /// <summary>"12 Angry Men (1957)".</summary>
    public string TitleAndYear => Year is { } y && y > 0 ? $"{Title} ({y})" : Title;
}

/// <summary>One title of a disc as MakeMKV lists it, with what the contributor said it is (or nothing).</summary>
public sealed class DiscDbTitle
{
    /// <summary>MakeMKV's title number.</summary>
    public int Index { get; init; }

    /// <summary>"00800.mpls", "00014.m2ts", or a DVD's title number ("03").</summary>
    public string SourceFile { get; init; } = "";

    /// <summary>The clips it plays, as MakeMKV writes them ("151,5"); a DVD's cells ("1-19,20").</summary>
    public string? SegmentMap { get; init; }

    public TimeSpan? Duration { get; init; }

    public long Size { get; init; }

    /// <summary>What the title is: its name ("Making 12 Angry Men"), empty when nobody said.</summary>
    public string? ItemTitle { get; init; }

    /// <summary>MainMovie, Episode, Extra, Featurette, DeletedScene, Trailer, Interview, Short, Scene, Music or Other.</summary>
    public string? ItemType { get; init; }

    public string? Season { get; init; }

    public string? Episode { get; init; }

    /// <summary>A note some contributors add ("backdrop", "480p").</summary>
    public string? Description { get; init; }

    /// <summary>Somebody said what it is.</summary>
    public bool Identified => !string.IsNullOrWhiteSpace(ItemType);

    public bool IsMainMovie => ItemType == "MainMovie";

    public bool IsEpisode => ItemType == "Episode";

    /// <summary>A Blu-ray playlist's name without .mpls ("00800"), or null.</summary>
    public string? PlaylistName => SourceFile.EndsWith(".mpls", StringComparison.OrdinalIgnoreCase) ? SourceFile[..^5] : null;

    /// <summary>A clip's name without .m2ts ("00014") when MakeMKV listed a clip no playlist plays on its own, or null.</summary>
    public string? ClipName => SourceFile.EndsWith(".m2ts", StringComparison.OrdinalIgnoreCase) ? SourceFile[..^5] : null;

    /// <summary>A DVD title's number ("03" is 3), or null.</summary>
    public int? DvdTitle => SourceFile.Length is > 0 and <= 3 && int.TryParse(SourceFile, NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n : null;

    /// <summary>The clip numbers of <see cref="SegmentMap"/> ("151,5" is 151 then 5), or null when it is not a plain list.</summary>
    public IReadOnlyList<int>? SegmentClips
    {
        get
        {
            if (string.IsNullOrWhiteSpace(SegmentMap))
            {
                return null;
            }

            var clips = new List<int>();
            foreach (var part in SegmentMap.Split(','))
            {
                if (!int.TryParse(part.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var clip))
                {
                    return null;
                }

                clips.Add(clip);
            }

            return clips;
        }
    }

    /// <summary>"Featurette", "Deleted scene", "Episode S08E01"... for a badge.</summary>
    public string KindLabel => ItemType switch
    {
        "MainMovie" => "Main feature",
        "Episode" => Season is { Length: > 0 } && Episode is { Length: > 0 } && int.TryParse(Season, out var s) && int.TryParse(Episode, out var e)
            ? $"Episode S{s:00}E{e:00}"
            : "Episode",
        "DeletedScene" => "Deleted scene",
        "Extra" => "Extra",
        null or "" => "",
        _ => ItemType
    };
}

public enum DiscDbStatus
{
    /// <summary>The lookup is switched off in Settings.</summary>
    Off,

    /// <summary>Ripparr could not work out the disc's hash (no stream files).</summary>
    NoHash,

    Found,

    /// <summary>TheDiscDB has no disc with this hash.</summary>
    NotFound,

    /// <summary>TheDiscDB could not be asked (no network, an error): the page works as without it.</summary>
    Failed
}

/// <summary>A lookup's answer: found (with the disc), not found, or why it failed.</summary>
public sealed record DiscDbLookup(DiscDbStatus Status, DiscDbDisc? Disc = null, string? Error = null)
{
    /// <summary>The answer came from Ripparr's own copy, not from the site just now.</summary>
    public bool FromCache { get; init; }

    public DateTime Checked { get; init; } = DateTime.UtcNow;
}

/// <summary>A disc's TheDiscDB lookup, with its titles placed on Ripparr's playlists.</summary>
public sealed class DiscDbResult
{
    public DiscDbStatus Status { get; init; }

    /// <summary>TheDiscDB's disc hash for this disc (MD5 of the stream files' sizes).</summary>
    public string? Hash { get; init; }

    public DiscDbDisc? Disc { get; init; }

    public string? Error { get; init; }

    public bool FromCache { get; init; }

    /// <summary>The site the disc page links to.</summary>
    public string Site { get; init; } = Ripparr.Options.DiscDbOptions.DefaultSite;

    /// <summary>Playlist name to the identified title it plays.</summary>
    public Dictionary<string, DiscDbTitle> Placed { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Identified titles that match no playlist here, and why.</summary>
    public List<(DiscDbTitle Title, string Why)> Unplaced { get; } = [];

    /// <summary>The playlist TheDiscDB calls the main feature, once placed.</summary>
    public string? MainPlaylist { get; set; }

    public DiscDbTitle? For(string playlist) => Placed.GetValueOrDefault(playlist);

    /// <summary>Placed titles that are extras (not the film, not an episode).</summary>
    public IEnumerable<KeyValuePair<string, DiscDbTitle>> Extras => Placed.Where(p => !p.Value.IsMainMovie && !p.Value.IsEpisode);
}

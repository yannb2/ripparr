using System.Collections.Concurrent;
using System.Globalization;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Options;
using Ripparr.Options;

namespace Ripparr.Disc.TheDiscDb;

/// <summary>
/// Asks TheDiscDB's GraphQL API (public, no key) for a disc by its hash, and keeps the answers in
/// /config/thediscdb so a disc is asked once: a job's fresh read of the disc finds the same answer
/// without the network, and a page opens fast the second time.
/// </summary>
public sealed class DiscDbClient(LiveSettings settings, IOptions<RipparrOptions> options, ILogger<DiscDbClient> logger)
{
    private static readonly HttpClient Http = MakeHttp();

    /// <summary>A found disc is asked again after this (contributors fix and add names).</summary>
    public static readonly TimeSpan KeepFound = TimeSpan.FromDays(30);

    /// <summary>A disc TheDiscDB did not know is asked again after this (someone may add it).</summary>
    public static readonly TimeSpan KeepNotFound = TimeSpan.FromDays(1);

    /// <summary>After a failure, the site is not asked again for this long (no hammering while it is down).</summary>
    public static readonly TimeSpan WaitAfterFailure = TimeSpan.FromMinutes(2);

    private readonly ConcurrentDictionary<string, DiscDbLookup> _memory = new(StringComparer.OrdinalIgnoreCase);

    private string CacheFolder => Path.Combine(Path.GetDirectoryName(options.Value.DatabasePath) ?? "/config", "thediscdb");

    public DiscDbOptions Options => settings.DiscDb;

    /// <summary>
    /// The disc with this hash: from memory, then from /config/thediscdb, then from the site.
    /// Never throws: a failure comes back as <see cref="DiscDbStatus.Failed"/>.
    /// </summary>
    public async Task<DiscDbLookup> LookupAsync(string hash, CancellationToken cancellationToken)
    {
        var current = Options;
        if (!current.Enabled)
        {
            return new DiscDbLookup(DiscDbStatus.Off);
        }

        hash = hash.ToUpperInvariant();
        if (_memory.TryGetValue(hash, out var known) && Fresh(known))
        {
            return known with { FromCache = known.Status != DiscDbStatus.Failed };
        }

        if (ReadCache(hash) is { } saved && Fresh(saved))
        {
            _memory[hash] = saved;
            return saved with { FromCache = true };
        }

        var answer = await AskAsync(current.GraphQl, hash, cancellationToken);
        _memory[hash] = answer;
        if (answer.Status is DiscDbStatus.Found or DiscDbStatus.NotFound)
        {
            WriteCache(hash, answer);
        }
        else if (ReadCache(hash) is { Status: DiscDbStatus.Found } stale)
        {
            // The site is down but the disc was found before: the old answer beats none.
            return stale with { FromCache = true };
        }

        return answer;
    }

    /// <summary>"Look up again": forgets what is kept for this disc, so the next lookup asks the site.</summary>
    public void Forget(string hash)
    {
        _memory.TryRemove(hash, out _);
        try
        {
            File.Delete(CachePath(hash));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
        }
    }

    /// <summary>The Settings card's Test: a lookup of a disc TheDiscDB is known to have, straight from the site.</summary>
    public async Task<(bool Ok, string Message)> TestAsync(DiscDbOptions candidate, CancellationToken cancellationToken)
    {
        // 12 Angry Men, The Criterion Collection 4K, disc 1 (TheDiscDB's data, November 2026).
        const string knownHash = "1B12B2F3E5B4D0D234026A1B97B9C8DC";
        var answer = await AskAsync(candidate.GraphQl, knownHash, cancellationToken);
        return answer.Status switch
        {
            DiscDbStatus.Found => (true, $"Connected: a test disc came back as {answer.Disc!.TitleAndYear}, {answer.Disc.ReleaseTitle}."),
            DiscDbStatus.NotFound => (true, "Connected, but the test disc was not found: lookups work, the test disc may have been removed."),
            _ => (false, answer.Error ?? "No answer.")
        };
    }

    private static bool Fresh(DiscDbLookup lookup) => DateTime.UtcNow - lookup.Checked < lookup.Status switch
    {
        DiscDbStatus.Found => KeepFound,
        DiscDbStatus.NotFound => KeepNotFound,
        _ => WaitAfterFailure
    };

    internal const string Query = """
        query DiscByHash($hash: String) {
          mediaItems(where: { releases: { some: { discs: { some: { contentHash: { eq: $hash } } } } } }) {
            nodes {
              title year type slug
              externalids { tmdb imdb tvdb }
              releases {
                slug title
                discs {
                  index name slug format contentHash
                  titles(order: { index: ASC }) {
                    index sourceFile segmentMap duration size description
                    item { title type season episode }
                  }
                }
              }
            }
          }
        }
        """;

    private async Task<DiscDbLookup> AskAsync(string endpoint, string hash, CancellationToken cancellationToken)
    {
        try
        {
            var body = new JsonObject { ["query"] = Query, ["variables"] = new JsonObject { ["hash"] = hash } };
            using var request = new HttpRequestMessage(HttpMethod.Post, endpoint)
            {
                Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json")
            };
            using var response = await Http.SendAsync(request, cancellationToken);
            var json = await response.Content.ReadAsStringAsync(cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                return new DiscDbLookup(DiscDbStatus.Failed, Error: $"TheDiscDB answered {(int)response.StatusCode} {response.ReasonPhrase}.");
            }

            return Parse(json, hash);
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or JsonException or InvalidOperationException)
        {
            if (cancellationToken.IsCancellationRequested)
            {
                throw new OperationCanceledException(cancellationToken);
            }

            logger.LogWarning("TheDiscDB lookup failed: {Message}", e.Message);
            return new DiscDbLookup(DiscDbStatus.Failed,
                Error: e is TaskCanceledException ? "TheDiscDB did not answer in time." : $"Could not reach TheDiscDB: {e.Message}");
        }
    }

    /// <summary>Reads the API's answer: the first film or series with a disc of this hash, and the others that list it too.</summary>
    internal static DiscDbLookup Parse(string json, string hash)
    {
        var root = JsonNode.Parse(json);
        if (root?["errors"] is JsonArray { Count: > 0 } errors && root["data"]?["mediaItems"] == null)
        {
            return new DiscDbLookup(DiscDbStatus.Failed, Error: "TheDiscDB: " + (errors[0]?["message"]?.GetValue<string>() ?? "error"));
        }

        var nodes = root?["data"]?["mediaItems"]?["nodes"] as JsonArray ?? [];
        DiscDbDisc? found = null;
        var others = new List<string>();
        foreach (var node in nodes.OfType<JsonObject>())
        {
            var media = Text(node["title"]) ?? "";
            var year = Number(node["year"]);
            foreach (var release in node["releases"] as JsonArray ?? [])
            {
                foreach (var disc in release?["discs"] as JsonArray ?? [])
                {
                    if (!string.Equals(Text(disc?["contentHash"]), hash, StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    if (found != null)
                    {
                        others.Add(year is > 0 ? $"{media} ({year})" : media);
                        continue;
                    }

                    var ids = node["externalids"];
                    found = new DiscDbDisc
                    {
                        Title = media,
                        Year = year is > 0 ? year : null,
                        Type = Text(node["type"]) ?? "",
                        MediaSlug = Text(node["slug"]) ?? "",
                        Tmdb = int.TryParse(Text(ids?["tmdb"]), NumberStyles.None, CultureInfo.InvariantCulture, out var tmdb) ? tmdb : null,
                        Imdb = Text(ids?["imdb"]),
                        Tvdb = int.TryParse(Text(ids?["tvdb"]), NumberStyles.None, CultureInfo.InvariantCulture, out var tvdb) ? tvdb : null,
                        ReleaseTitle = Text(release?["title"]) ?? "",
                        ReleaseSlug = Text(release?["slug"]) ?? "",
                        DiscIndex = Number(disc?["index"]) ?? 0,
                        DiscName = Text(disc?["name"]) ?? "",
                        DiscSlug = Text(disc?["slug"]) ?? "",
                        Format = Text(disc?["format"]) ?? "",
                        Titles = (disc?["titles"] as JsonArray ?? []).OfType<JsonObject>().Select(ParseTitle).ToList()
                    };
                    break;
                }
            }
        }

        if (found == null)
        {
            return new DiscDbLookup(DiscDbStatus.NotFound);
        }

        found.AlsoOn.AddRange(others.Distinct());
        return new DiscDbLookup(DiscDbStatus.Found, found);
    }

    private static DiscDbTitle ParseTitle(JsonObject title)
    {
        var item = title["item"];
        return new DiscDbTitle
        {
            Index = Number(title["index"]) ?? 0,
            SourceFile = Text(title["sourceFile"]) ?? "",
            SegmentMap = Text(title["segmentMap"]),
            Duration = TimeSpan.TryParse(Text(title["duration"]), CultureInfo.InvariantCulture, out var duration) ? duration : null,
            Size = title["size"] is JsonValue size && size.TryGetValue<long>(out var bytes) ? bytes : 0,
            Description = Text(title["description"]),
            ItemTitle = Text(item?["title"])?.Trim(),
            ItemType = Text(item?["type"]),
            Season = Text(item?["season"]),
            Episode = Text(item?["episode"])
        };
    }

    private static string? Text(JsonNode? node) => node is JsonValue value
        ? value.TryGetValue<string>(out var text) ? (text.Length == 0 ? null : text)
        : value.TryGetValue<long>(out var number) ? number.ToString(CultureInfo.InvariantCulture) : null
        : null;

    private static int? Number(JsonNode? node) => node is JsonValue value
        ? value.TryGetValue<int>(out var number) ? number
        : value.TryGetValue<string>(out var text) && int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed) ? parsed : null
        : null;

    private string CachePath(string hash) => Path.Combine(CacheFolder, hash.ToUpperInvariant() + ".json");

    private DiscDbLookup? ReadCache(string hash)
    {
        try
        {
            var path = CachePath(hash);
            return File.Exists(path) ? JsonSerializer.Deserialize<DiscDbLookup>(File.ReadAllText(path), CacheJson) : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            return null;
        }
    }

    private void WriteCache(string hash, DiscDbLookup lookup)
    {
        try
        {
            Directory.CreateDirectory(CacheFolder);
            var path = CachePath(hash);
            var temp = path + ".tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(lookup with { FromCache = false }, CacheJson));
            File.Move(temp, path, overwrite: true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            logger.LogWarning("Could not keep TheDiscDB's answer in {Folder}: {Message}", CacheFolder, e.Message);
        }
    }

    private static readonly JsonSerializerOptions CacheJson = new() { WriteIndented = true };

    private static HttpClient MakeHttp()
    {
        var http = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
        http.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("Ripparr", AppInfo.Version.Split('+')[0]));
        http.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        return http;
    }
}

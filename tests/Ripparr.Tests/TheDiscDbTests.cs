using Ripparr.Disc;
using Ripparr.Disc.TheDiscDb;

namespace Ripparr.Tests;

// TheDiscDB (thediscdb.com): the disc hash, reading the API's answer, and putting its titles on
// Ripparr's playlists. The discs are real ones from TheDiscDB's data (MIT licence).
[TestClass]
public class TheDiscDbTests
{
    // Ant-Man (2015) Blu-ray: BDMV/STREAM as MakeMKV listed it (not in name order).
    private static readonly (string Name, long Size)[] AntManStreams =
    [
        ("00006.m2ts", 112269312), ("00001.m2ts", 688128), ("00002.m2ts", 48936960), ("00004.m2ts", 374784), ("00003.m2ts", 221184),
        ("00005.m2ts", 374784), ("00029.m2ts", 447197184), ("00030.m2ts", 360474624), ("00007.m2ts", 135168), ("00135.m2ts", 202752),
        ("00136.m2ts", 202752), ("00137.m2ts", 245760), ("00139.m2ts", 4245504), ("00140.m2ts", 4245504), ("00141.m2ts", 4245504),
        ("00144.m2ts", 2666496), ("00145.m2ts", 2844672), ("00143.m2ts", 2666496), ("00146.m2ts", 2660352), ("00300.m2ts", 33769586688),
        ("00301.m2ts", 498997248), ("00302.m2ts", 244604928), ("00303.m2ts", 393891840), ("00306.m2ts", 2167019520), ("00307.m2ts", 1206048768),
        ("00308.m2ts", 188934144), ("00309.m2ts", 264148992), ("00310.m2ts", 379588608), ("00312.m2ts", 473886720), ("00311.m2ts", 498069504),
        ("00313.m2ts", 663552), ("00318.m2ts", 2648064), ("00319.m2ts", 12853248), ("00321.m2ts", 326572032), ("00320.m2ts", 10358784),
        ("00322.m2ts", 351467520), ("00323.m2ts", 77764608), ("00324.m2ts", 626688), ("00325.m2ts", 76867584), ("00326.m2ts", 57489408),
        ("00327.m2ts", 79884288), ("00328.m2ts", 95686656), ("00329.m2ts", 60002304), ("00330.m2ts", 244543488), ("00331.m2ts", 193259520)
    ];

    private const string AntManHash = "C67FCB308453B0A0652B4744E5378D41";

    [TestMethod]
    public void BluRayHashIsMd5OfTheStreamSizesInNameOrder()
    {
        Assert.AreEqual(AntManHash, DiscHash.Of(AntManStreams));
        var clipSizes = AntManStreams.ToDictionary(s => s.Name[..^5], s => s.Size);
        Assert.AreEqual(AntManHash, DiscHash.BluRay(clipSizes), "from Ripparr's clip sizes too");

        // 12 Angry Men, The Criterion Collection 4K, disc 1.
        Assert.AreEqual("1B12B2F3E5B4D0D234026A1B97B9C8DC", DiscHash.BluRay(new Dictionary<string, long>
        {
            ["00009"] = 141883392, ["00001"] = 488951808, ["00003"] = 381487104, ["00005"] = 107059200, ["00007"] = 62487287808
        }));
    }

    [TestMethod]
    public void DvdHashCountsEveryVideoTsFile()
    {
        // Doctor Who: The Animation Collection, disc 1.
        (string, long)[] files =
        [
            ("VTS_04_1.VOB", 59879424), ("VIDEO_TS.BUP", 16384), ("VIDEO_TS.IFO", 16384), ("VIDEO_TS.VOB", 8192), ("VTS_01_0.BUP", 139264),
            ("VTS_01_0.IFO", 139264), ("VTS_01_0.VOB", 1447936), ("VTS_01_1.VOB", 1073635328), ("VTS_01_2.VOB", 1073639424),
            ("VTS_01_3.VOB", 1073516544), ("VTS_01_4.VOB", 1073352704), ("VTS_01_5.VOB", 1073627136), ("VTS_01_6.VOB", 1073516544),
            ("VTS_01_7.VOB", 42729472), ("VTS_02_0.BUP", 18432), ("VTS_02_0.IFO", 18432), ("VTS_02_0.VOB", 8192), ("VTS_02_1.VOB", 12529664),
            ("VTS_03_0.BUP", 53248), ("VTS_03_0.IFO", 53248), ("VTS_03_0.VOB", 8192), ("VTS_03_1.VOB", 1073569792), ("VTS_03_2.VOB", 489693184),
            ("VTS_04_0.BUP", 18432), ("VTS_04_0.IFO", 18432), ("VTS_04_0.VOB", 8192)
        ];
        Assert.AreEqual("115F49E8BEC331796320A30692107527", DiscHash.Dvd(files));
        Assert.IsNull(DiscHash.Dvd([]));
    }

    private static string Sample() => File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Samples", "thediscdb", "ant-man-blu-ray.json"));

    [TestMethod]
    public void ReadsTheApisAnswer()
    {
        var lookup = DiscDbClient.Parse(Sample(), AntManHash.ToLowerInvariant());

        Assert.AreEqual(DiscDbStatus.Found, lookup.Status);
        var disc = lookup.Disc!;
        Assert.AreEqual("Ant-Man (2015)", disc.TitleAndYear);
        Assert.AreEqual(102899, disc.Tmdb);
        Assert.AreEqual("tt0478970", disc.Imdb);
        Assert.IsNull(disc.Tvdb);
        Assert.IsFalse(disc.IsSeries);
        Assert.AreEqual(1, disc.DiscIndex);
        Assert.AreEqual("https://thediscdb.com/movie/ant-man-2015/releases/blu-ray/discs/blu-ray", disc.PageUrl("https://thediscdb.com/"));

        var gag = disc.Titles.Single(t => t.SourceFile == "00301.m2ts");
        Assert.AreEqual("Gag Reel", gag.ItemTitle);
        Assert.AreEqual("00301", gag.ClipName);
        Assert.AreEqual(TimeSpan.FromSeconds(205), gag.Duration);
        var reel = disc.Titles.Single(t => t.SourceFile == "00230.mpls");
        CollectionAssert.AreEqual(new[] { 312, 325, 326, 327, 328, 329, 330, 331 }, reel.SegmentClips!.ToArray());
        Assert.AreEqual("Deleted scene", reel.KindLabel);
        Assert.IsTrue(disc.Titles.Any(t => !t.Identified));
    }

    [TestMethod]
    public void AnswersWithoutTheDiscAreNotFoundAndErrorsFail()
    {
        Assert.AreEqual(DiscDbStatus.NotFound, DiscDbClient.Parse(Sample(), "00000000000000000000000000000000").Status);
        Assert.AreEqual(DiscDbStatus.NotFound, DiscDbClient.Parse("""{"data":{"mediaItems":{"nodes":[]}}}""", AntManHash).Status);

        var failed = DiscDbClient.Parse("""{"errors":[{"message":"The query is too complex."}],"data":null}""", AntManHash);
        Assert.AreEqual(DiscDbStatus.Failed, failed.Status);
        StringAssert.Contains(failed.Error, "too complex");
    }

    [TestMethod]
    public void ADiscListedUnderTwoFilmsSaysSo()
    {
        var json = """
            {"data":{"mediaItems":{"nodes":[
              {"title":"Atlantis: The Lost Empire","year":2001,"type":"Movie","slug":"a","externalids":{"tmdb":"10865"},
               "releases":[{"slug":"r","title":"2-Movie Collection","discs":[{"index":1,"name":"Disc 1","slug":"d1","format":"Blu-ray","contentHash":"AB","titles":[]}]}]},
              {"title":"Atlantis: Milo's Return","year":2003,"type":"Movie","slug":"b","externalids":{},
               "releases":[{"slug":"r","title":"2-Movie Collection","discs":[{"index":1,"name":"Disc 1","slug":"d1","format":"Blu-ray","contentHash":"AB","titles":[]}]}]}
            ]}}}
            """;
        var disc = DiscDbClient.Parse(json, "ab").Disc!;
        Assert.AreEqual("Atlantis: The Lost Empire", disc.Title);
        CollectionAssert.AreEqual(new[] { "Atlantis: Milo's Return (2003)" }, disc.AlsoOn);
    }

    private static PlaylistInfo Playlist(string name, params (string Clip, double Seconds)[] clips) =>
        new() { Name = name, Mpls = Mpls.Parse(MplsBuilder.Feature(clips).Build()) };

    private static PlaylistInfo Clip(string clip, double seconds) =>
        new() { Name = PlaylistInfo.ClipPrefix + clip, FromClip = clip, Mpls = Mpls.Parse(MplsBuilder.Feature((clip, seconds)).Build()) };

    /// <summary>Ant-Man's disc as Ripparr reads it: the film, the making-of, two reels, and the playlists made for the clips TheDiscDB names.</summary>
    private static DiscAnalysis AntMan()
    {
        var disc = new DiscAnalysis
        {
            Source = new DiscSource("/x", SourceKind.Folder, "/", 0, DateTime.UtcNow),
            ClipSizes = AntManStreams.ToDictionary(s => s.Name[..^5], s => s.Size),
            Playlists =
            [
                Playlist("00800", ("00300", 7026)),
                Playlist("00801", ("00300", 7026)), // the same film again: Ripparr lists 00800 instead
                Playlist("00210", ("00306", 874)),
                Playlist("00230", ("00312", 191), ("00325", 31), ("00326", 22), ("00327", 31), ("00328", 40), ("00329", 24), ("00330", 98), ("00331", 79)),
                Playlist("00220", ("00308", 81), ("00309", 109), ("00310", 156), ("00311", 205)),
                Playlist("00020", ("00029", 93), ("00030", 73)),
                Clip("00301", 205), Clip("00307", 486), Clip("00310", 156), Clip("00325", 31)
            ]
        };
        disc.Classify(TimeSpan.FromMinutes(2));
        return disc;
    }

    private static DiscDbResult Lookup() => new()
    {
        Status = DiscDbStatus.Found, Hash = AntManHash, Disc = DiscDbClient.Parse(Sample(), AntManHash).Disc
    };

    [TestMethod]
    public void PutsTheTitlesOnThePlaylists()
    {
        var disc = AntMan();
        var result = DiscDbMatcher.Place(disc, Lookup());

        Assert.AreEqual("00800", result.MainPlaylist);
        Assert.IsTrue(result.For("00800")!.IsMainMovie);
        Assert.AreEqual("Making of an Ant-Sized Heist: A How-To Guide", result.For("00210")!.ItemTitle);
        Assert.AreEqual("Deleted & Extended Scenes", result.For("00230")!.ItemTitle);
        Assert.AreEqual("Gag Reel", result.For("clip00301")!.ItemTitle);
        Assert.AreEqual("Damen Cross Interview", result.For("clip00310")!.ItemTitle);
        Assert.IsNull(result.For("00020"), "not named on TheDiscDB");

        // Clips named there that got no playlist here (they were left out of this test disc).
        Assert.IsTrue(result.Unplaced.Any(u => u.Title.SourceFile == "00331.m2ts"));
    }

    [TestMethod]
    public void APlaylistThatDiffersIsNotNamed()
    {
        var disc = AntMan();
        disc.Playlists.RemoveAll(p => p.Name == "00210");
        disc.Playlists.Add(Playlist("00210", ("00999", 300)));
        disc.Classify(TimeSpan.FromMinutes(2));

        var result = DiscDbMatcher.Place(disc, Lookup());

        Assert.IsNull(result.For("00210"));
        StringAssert.Contains(result.Unplaced.Single(u => u.Title.SourceFile == "00210.mpls").Why, "plays other clips");
    }

    [TestMethod]
    public void ANamedDuplicateNamesThePlaylistRipparrLists()
    {
        var disc = AntMan();
        var lookup = Lookup();
        var film = lookup.Disc!.Titles.Single(t => t.IsMainMovie);
        var copy = new DiscDbTitle { Index = 99, SourceFile = "00801.mpls", SegmentMap = "300", Duration = film.Duration, ItemTitle = "Ant-Man", ItemType = "MainMovie" };
        var result = DiscDbMatcher.Place(disc, new DiscDbResult { Status = DiscDbStatus.Found, Hash = AntManHash, Disc = new DiscDbDisc { Title = "Ant-Man", Titles = [copy] } });

        Assert.AreEqual("00800", result.MainPlaylist);
        Assert.IsNotNull(result.For("00800"));
    }

    [TestMethod]
    public void ExtrasGetJellyfinsFoldersAndRealOnesAreTicked()
    {
        DiscDbTitle Title(string type, string name) => new() { SourceFile = "00001.mpls", ItemType = type, ItemTitle = name };

        Assert.AreEqual("trailers", DiscDbMatcher.ExtraFolder(Title("Trailer", "Ant-Man")));
        Assert.AreEqual("deleted scenes", DiscDbMatcher.ExtraFolder(Title("DeletedScene", "Fixing the Cable")));
        Assert.AreEqual("interviews", DiscDbMatcher.ExtraFolder(Title("Interview", "Damen Cross Interview")));
        Assert.AreEqual("shorts", DiscDbMatcher.ExtraFolder(Title("Short", "Lava")));
        Assert.AreEqual("featurettes", DiscDbMatcher.ExtraFolder(Title("Featurette", "The Infinite Six")));
        Assert.AreEqual("behind the scenes", DiscDbMatcher.ExtraFolder(Title("Featurette", "The Making of Ant-Man")));
        // TheDiscDB's plain "Extra": what its name says, else a featurette.
        Assert.AreEqual("trailers", DiscDbMatcher.ExtraFolder(Title("Extra", "Theatrical Trailer")));
        Assert.AreEqual("featurettes", DiscDbMatcher.ExtraFolder(Title("Extra", "Gag Reel")));
        Assert.AreEqual("featurettes", DiscDbMatcher.ExtraFolder(Title("Extra", "WHIH NewsFront")));
        Assert.AreEqual("behind the scenes", DiscDbMatcher.ExtraFolder(Title("Extra", "On Set / Behind the Scenes")));

        Assert.IsTrue(DiscDbMatcher.TickAsExtra(Title("Extra", "Gag Reel")));
        Assert.IsFalse(DiscDbMatcher.TickAsExtra(Title("Other", "Disc 1 Menu")), "menus, logos and warnings are named but not ticked");
        Assert.AreEqual("other", DiscDbMatcher.ExtraFolder(Title("Other", "Disc 1 Menu")));
        Assert.IsFalse(DiscDbMatcher.TickAsExtra(Title("MainMovie", "Ant-Man")));
        Assert.IsFalse(DiscDbMatcher.TickAsExtra(new DiscDbTitle { SourceFile = "00002.mpls" }));
    }

    [TestMethod]
    public void TheDiscDbsMainFeatureBeatsTheLongestPlaylist()
    {
        var disc = new DiscAnalysis
        {
            Source = new DiscSource("/x", SourceKind.Folder, "/", 0, DateTime.UtcNow),
            Playlists = [Playlist("00800", ("00055", 7200)), Playlist("00801", ("00056", 7500))],
            ClipSizes = new Dictionary<string, long> { ["00055"] = 30_000_000_000, ["00056"] = 31_000_000_000 }
        };
        disc.Classify(TimeSpan.FromMinutes(2));
        Assert.AreEqual("00801", disc.MainFeature!.Name);

        disc.DiscDbPick = "00800";
        disc.Classify(TimeSpan.FromMinutes(2));

        Assert.AreEqual("00800", disc.MainFeature!.Name);
        StringAssert.Contains(disc.MainFeature.MainReason, "TheDiscDB");

        disc.MakeMkvPick = "00801";
        disc.Classify(TimeSpan.FromMinutes(2));
        Assert.AreEqual("00801", disc.MainFeature!.Name, "MakeMKV, once asked, still has the last word");
    }

    [TestMethod]
    public void ClipsTheDiscDbNamesGetAPlaylistWhateverTheirSize()
    {
        var folder = Path.Combine(Path.GetTempPath(), "ripparr-discdb-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            foreach (var clip in new[] { "00301", "00302", "00306", "00325" })
            {
                File.WriteAllBytes(Path.Combine(folder, clip + ".clpi"), ClipPlaylistTests.Clpi(200, (0x1011, [0x24, 0x81, 0x30, 0x12, 0x80])));
            }

            var disc = new DiscAnalysis
            {
                Source = new DiscSource("/x", SourceKind.Folder, "/", 0, DateTime.UtcNow),
                Playlists =
                [
                    Playlist("00210", ("00306", 200)),
                    Playlist("00230", ("00312", 191), ("00325", 31), ("00326", 22))
                ],
                ClipSizes = new Dictionary<string, long> { ["00301"] = 498997248, ["00302"] = 244604928, ["00306"] = 2167019520, ["00325"] = 76867584 }
            };

            var wanted = new HashSet<string>(["00301", "00306", "00325"], StringComparer.OrdinalIgnoreCase);
            DiscAnalyzer.AddClipPlaylists(disc, folder, wanted);

            Assert.IsNotNull(disc.Find("clip00301"), "named, played by no playlist");
            Assert.IsTrue(disc.Find("clip00301")!.ClipNamedByDiscDb, "made for TheDiscDB's name, not as a hidden film");
            Assert.IsNotNull(disc.Find("clip00325"), "named, played only inside a reel");
            Assert.IsNull(disc.Find("clip00306"), "a playlist plays just this clip already");
            Assert.IsNull(disc.Find("clip00302"), "not named, under 1 GB");
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [TestMethod]
    public void WantedClipsAreTheNamedM2tsTitles()
    {
        var disc = DiscDbClient.Parse(Sample(), AntManHash).Disc;
        var wanted = DiscDbMatcher.WantedClips(disc);

        Assert.IsTrue(wanted.Contains("00301"));
        Assert.IsTrue(wanted.Contains("00331"));
        Assert.IsFalse(wanted.Contains("00002"), "not named");
        Assert.IsFalse(wanted.Contains("00800"), "a playlist, not a clip");
        Assert.AreEqual(0, DiscDbMatcher.WantedClips(null).Count);
    }
}

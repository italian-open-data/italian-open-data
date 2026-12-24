using System.IO.Compression;
using System.Net;
using System.Text;
using ItalianOpenData.Transit;
using ItalianOpenData.Util;
using ItalianOpenData.Web;
using ItalianOpenData.Yaml;

namespace ItalianOpenData.Tests;

public class TransitTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 24, 9, 0, 0, TimeSpan.Zero);

    /// <summary>Two square municipalities side by side: 001001 west of longitude 10.1, 001002 east of it, which has a hole.</summary>
    private const string Boundaries = """
        {"type":"FeatureCollection","features":[
          {"type":"Feature","properties":{"com_istat_code":"001001"},"geometry":{"type":"Polygon","coordinates":[[[10.0,45.0],[10.1,45.0],[10.1,45.1],[10.0,45.1],[10.0,45.0]]]}},
          {"type":"Feature","properties":{"com_istat_code":"001002"},"geometry":{"type":"MultiPolygon","coordinates":[
            [[[10.1,45.0],[10.2,45.0],[10.2,45.1],[10.1,45.1],[10.1,45.0]],[[10.14,45.04],[10.16,45.04],[10.16,45.06],[10.14,45.06],[10.14,45.04]]],
            [[[11.0,45.0],[11.1,45.0],[11.1,45.1],[11.0,45.1],[11.0,45.0]]]]}}
        ]}
        """;

    private static readonly MunicipalityMap Map = MunicipalityMap.Parse(Encoding.UTF8.GetBytes(Boundaries));

    private static readonly Dictionary<string, string> Files = new()
    {
        // urban: only in 001001. between: in both. abroad: one stop in neither. train: not a bus.
        ["routes.txt"] = "\uFEFFroute_id,route_short_name,route_type\r\nurban,1,3\r\nbetween,\"2, \"\"fast\"\"\",700\r\nabroad,3,\r\ntrain,R,2\r\n",
        ["trips.txt"] = "route_id,service_id,trip_id\nurban,weekdays,u1\nbetween,weekdays,b1\nabroad,christmas,a1\ntrain,trains,t1\n",
        ["stop_times.txt"] = "trip_id,arrival_time,stop_id,stop_sequence\nu1,8:00:00,A,1\nu1,8:05:00,B,2\nb1,9:00:00,B,1\nb1,9:10:00,C,2\na1,9:00:00,A,1\na1,9:30:00,X,2\nt1,7:00:00,S,1\n",
        ["stops.txt"] = "stop_id,stop_name,stop_lat,stop_lon\nA,\"Piazza, 1\",45.05,10.05\nB,\"Via\nRoma\",45.06,10.06\nC,Est,45.02,10.15\nX,Lontano,46.5,8.0\nS,Stazione,45.05,10.05\nunused,Nessuno,45.05,10.05\n",
        ["calendar.txt"] = "service_id,monday,tuesday,wednesday,thursday,friday,saturday,sunday,start_date,end_date\nweekdays,1,1,1,1,1,0,0,20260914,20270610\ntrains,1,1,1,1,1,1,1,20200101,20301231\n",
        ["calendar_dates.txt"] = "service_id,date,exception_type\nchristmas,20271225,1\nweekdays,20280101,2\n",
    };

    [Fact]
    public void Counts_the_buses_and_leaves_out_the_trains()
    {
        var content = GtfsReader.Read(Zip(Files));

        Assert.Equal(3, content.RouteCount);
        Assert.Equal(4, content.Stops.Count);
        Assert.Equal((new DateOnly(2026, 9, 14), new DateOnly(2027, 12, 25)), (content.ValidFrom, content.ValidUntil));
    }

    [Fact]
    public void A_day_that_stands_for_always_is_no_day()
    {
        var files = new Dictionary<string, string>(Files) { ["calendar.txt"] = Files["calendar.txt"].Replace("20260914,20270610", "19700101,20991231", StringComparison.Ordinal) };

        var content = GtfsReader.Read(Zip(files));

        Assert.Equal(((DateOnly?)null, new DateOnly(2099, 12, 31)), (content.ValidFrom, content.ValidUntil));
    }

    [Fact]
    public void Tells_the_lines_of_a_municipality_from_the_ones_that_pass_through()
    {
        var (services, elsewhere) = TransitIndexer.Assign(GtfsReader.Read(Zip(Files)), Map);

        Assert.Equal([new TransitService("001001", 2, 3, 1), new TransitService("001002", 1, 1, 0)], services);
        Assert.Equal(1, elsewhere);
    }

    [Fact]
    public void Reads_the_tables_in_a_folder_of_the_archive() =>
        Assert.Equal(3, GtfsReader.Read(Zip(Files.ToDictionary(f => "gtfs/" + f.Key, f => f.Value))).RouteCount);

    [Theory]
    [InlineData("stop_times.txt", null, "not a GTFS file: stop_times.txt is missing")]
    [InlineData("stops.txt", "id,name\nA,x\n", "not a GTFS file: stops.txt has no stop_id")]
    [InlineData("routes.txt", "route_id,route_type\nurban,2\n", "the file has no bus stops")]
    public void Says_what_is_wrong_with_a_file(string name, string? text, string problem)
    {
        var files = Files.Where(f => f.Key != name || text is not null).ToDictionary(f => f.Key, f => f.Key == name ? text! : f.Value);

        Assert.Equal(problem, Assert.Throws<InvalidDataException>(() => GtfsReader.Read(Zip(files))).Message);
    }

    [Theory]
    [InlineData("3", true)]
    [InlineData("11", true)]
    [InlineData("", true)]
    [InlineData("204", true)]
    [InlineData("714", true)]
    [InlineData("0", false)]
    [InlineData("2", false)]
    [InlineData("1100", false)]
    public void Knows_a_bus(string type, bool bus) => Assert.Equal(bus, GtfsReader.IsBus(type));

    [Theory]
    [InlineData(45.05, 10.05, "001001")]
    [InlineData(45.05, 10.11, "001002")]
    [InlineData(45.05, 11.05, "001002")] // its second polygon
    [InlineData(45.05, 10.15, null)] // the hole, a kilometre deep
    [InlineData(45.102, 10.05, "001001")] // 220 metres out
    [InlineData(45.104, 10.05, null)] // 440 metres out
    [InlineData(0.0, 0.0, null)]
    public void Finds_the_municipality_of_a_point(double latitude, double longitude, string? code) => Assert.Equal(code, Map.Find(latitude, longitude));

    [Fact]
    public async Task Opens_the_edition_that_the_publisher_names()
    {
        var feed = Feed() with { Address = "https://bus.example/get?version={version}", VersionPage = new Uri("https://bus.example/data"), VersionPattern = new("<b>(\\d+)</b>") };
        var site = new Site(new() { ["/data"] = "<html><b>20261201</b></html>"u8.ToArray(), ["/get?version=20261201"] = Zip(Files).ToArray() });

        var state = await ReadAsync(site, feed, null);

        Assert.Equal((null, "https://bus.example/get?version=20261201", 4, 3), (state.Problem, state.Address, state.StopCount, state.RouteCount));
        Assert.Equal("CC-BY-4.0", state.License);
        Assert.Equal(Now, state.ReadAt);
        Assert.DoesNotContain(feed, TransitIndexer.Due(Catalog(feed), new TransitFile { Feeds = [state] }, TimeSpan.FromDays(7), Now.AddDays(1)));
        Assert.Contains(feed, TransitIndexer.Due(Catalog(feed), new TransitFile { Feeds = [state] }, TimeSpan.FromDays(7), Now.AddDays(9)));
    }

    [Fact]
    public async Task A_failure_keeps_what_was_known_and_its_date()
    {
        var known = await ReadAsync(new Site(new() { ["/gtfs.zip"] = Zip(Files).ToArray() }), Feed(), null) with { ReadAt = Now.AddDays(-7) };

        var gone = await ReadAsync(new Site([]), Feed(), known);
        var page = await ReadAsync(new Site(new() { ["/gtfs.zip"] = "<html>Benvenuti</html>"u8.ToArray() }), Feed(), gone);

        Assert.Equal(("not_found", 1, 4, Now.AddDays(-7)), (gone.Reason, gone.Failures, gone.StopCount, gone.ReadAt!.Value));
        Assert.Equal(("unreadable", "the address does not give a ZIP file", 2, 2), (page.Reason, page.Problem, page.Failures, page.Municipalities.Count));
    }

    [Fact]
    public async Task Does_not_open_what_robots_txt_forbids()
    {
        var site = new Site(new() { ["/robots.txt"] = "User-agent: *\nDisallow: /gtfs"u8.ToArray(), ["/gtfs.zip"] = Zip(Files).ToArray() });

        var state = await ReadAsync(site, Feed(), null);

        Assert.Equal(("robots_txt", (DateTimeOffset?)null), (state.Reason, state.ReadAt));
        Assert.DoesNotContain("/gtfs.zip", site.Requested);
    }

    [Fact]
    public async Task A_file_too_large_is_a_failure_and_is_not_cut()
    {
        using var client = new HttpClient(new Site(new() { ["/big"] = new byte[3 * 1024 * 1024] }));
        var web = new PoliteFetcher(client, new FetcherOptions { UserAgent = "test", DelayPerHost = TimeSpan.Zero });

        var file = await web.DownloadAsync(new Uri("https://bus.example/big"), 2 * 1024 * 1024, CancellationToken.None);

        Assert.Equal((false, "the file is larger than 2 MB"), (file.Ok, file.Problem));
        Assert.Null(file.Content);
    }

    [Fact]
    public void A_feed_that_leaves_the_catalog_leaves_the_index()
    {
        TransitFeedState State(string id) => new() { Id = id, Address = "https://bus.example/gtfs.zip", Publisher = "old name", PublisherType = "region", AttemptedAt = Now };

        var merged = TransitIndexer.Merge(Catalog(Feed()), new TransitFile { Feeds = [State("bus"), State("gone")] }, []);

        Assert.Equal([("bus", "Bus", "operator")], merged.Feeds.Select(f => (f.Id, f.Publisher, f.PublisherType)));
    }

    [Theory]
    [InlineData("address: https://bus.example/{version}.zip", "go together")]
    [InlineData("address: ftp://bus.example/a.zip", "is not a web address")]
    [InlineData("address: https://bus.example/{version}.zip\n    version_page: https://bus.example/\n    version_pattern: 'x'", "needs a group")]
    public void The_catalog_refuses_a_feed_it_could_not_read(string address, string error)
    {
        var diagnostics = new Diagnostics();
        var map = YamlMap.Parse(new StringReader($"version: '1'\nfeeds:\n  - id: bus\n    {address}\n    publisher: Bus\n    publisher_type: operator\n"), "test", diagnostics);

        Assert.Null(TransitCatalog.Parse(map!));
        Assert.Contains(diagnostics.Items, d => d.ToString().Contains(error, StringComparison.Ordinal));
    }

    private static TransitFeed Feed() => new("bus", "https://bus.example/gtfs.zip", "Bus", PublisherType.Operator, "CC-BY-4.0");

    private static TransitCatalog Catalog(params TransitFeed[] feeds) => new() { Version = "test", Feeds = feeds };

    private static async Task<TransitFeedState> ReadAsync(Site site, TransitFeed feed, TransitFeedState? known)
    {
        using var client = new HttpClient(site);
        var web = new PoliteFetcher(client, new FetcherOptions { UserAgent = "test", DelayPerHost = TimeSpan.Zero });
        var file = new TransitFile { Feeds = known is null ? [] : [known] };
        return Assert.Single(await new TransitIndexer(web, () => Now, TextWriter.Null).RunAsync([feed], file, Map, () => false, CancellationToken.None));
    }

    private static MemoryStream Zip(IReadOnlyDictionary<string, string> files)
    {
        var stream = new MemoryStream();
        using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (name, text) in files)
            {
                using var entry = archive.CreateEntry(name).Open();
                entry.Write(Encoding.UTF8.GetBytes(text));
            }
        }

        stream.Position = 0;
        return stream;
    }

    private sealed class Site(Dictionary<string, byte[]> files) : HttpMessageHandler
    {
        public List<string> Requested { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var path = request.RequestUri!.PathAndQuery;
            Requested.Add(path);
            return Task.FromResult(files.TryGetValue(path, out var bytes)
                ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(bytes), RequestMessage = request }
                : new HttpResponseMessage(HttpStatusCode.NotFound) { RequestMessage = request });
        }
    }
}

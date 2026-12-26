using System.Net;
using System.Text;
using ItalianOpenData.Transit;
using ItalianOpenData.Util;
using ItalianOpenData.Web;
using ItalianOpenData.Yaml;

namespace ItalianOpenData.Tests;

public class RealtimeTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 26, 9, 0, 0, TimeSpan.Zero);
    private static readonly long Seconds = Now.ToUnixTimeSeconds();

    // ---- A small writer of the binary form: number and kind of the field, then its value ----

    private static byte[] Number(int field, long value) => [.. Varint(field << 3), .. Varint(value)];

    private static byte[] Block(int field, params byte[][] parts) => [.. Varint((field << 3) | 2), .. Varint(parts.Sum(p => p.Length)), .. parts.SelectMany(p => p)];

    private static byte[] Text(int field, string text) => Block(field, Encoding.UTF8.GetBytes(text));

    private static byte[] Varint(long value)
    {
        var bytes = new List<byte>();
        for (; value > 0x7F; value >>= 7)
        {
            bytes.Add((byte)(value | 0x80));
        }

        return [.. bytes, (byte)value];
    }

    private static byte[] Header(long time) => Block(1, Text(1, "2.0"), Number(2, 0), Number(3, time));

    private static byte[] Bus(string id, long time) =>
        Block(2, Text(1, id), Block(4, Block(1, Text(1, "trip")), Block(2, [0x0D, 1, 2, 3, 4], [0x15, 1, 2, 3, 4]), Number(5, time)));

    [Fact]
    public void Of_the_binary_form_it_keeps_the_newest_time_and_how_many()
    {
        byte[] feed = [.. Header(Seconds - 5), .. Bus("1", Seconds - 90), .. Bus("2", Seconds - 60)];
        Assert.Equal(new RealtimeContent("GTFS-RT", Now.AddSeconds(-60), 2), RealtimeReader.Read(feed, Now));

        byte[] trips = [.. Header(Seconds - 5), .. Block(2, Text(1, "1"), Block(3, Block(1, Text(1, "trip")), Block(2, Number(1, 1)), Number(4, Seconds - 30)))];
        Assert.Equal(new RealtimeContent("GTFS-RT", Now.AddSeconds(-30), 1), RealtimeReader.Read(trips, Now));
    }

    [Fact]
    public void An_empty_night_is_a_good_answer_and_a_time_to_come_is_not_believed()
    {
        Assert.Equal(new RealtimeContent("GTFS-RT", Now.AddSeconds(-5), 0), RealtimeReader.Read(Header(Seconds - 5), Now));
        Assert.Equal(new RealtimeContent("GTFS-RT", Now.AddSeconds(-5), 1), RealtimeReader.Read([.. Header(Seconds - 5), .. Bus("1", Seconds + 7200)], Now));
        Assert.Equal(new RealtimeContent("GTFS-RT", null, 0), RealtimeReader.Read(Header(0), Now));
    }

    [Theory]
    [InlineData("""{"header":{"gtfs_realtime_version":"2.0","timestamp":"T-5"},"entity":[{"id":"1","vehicle":{"trip":{"trip_id":"a"},"timestamp":T-40}},{"id":"2","trip_update":{"timestamp":"T-50"}}]}""")]
    [InlineData("""{"Header":{"GtfsRealtimeVersion":"2.0","Timestamp":T-5},"Entities":[{"Id":"1","Vehicle":{"Timestamp":T-40},"TripUpdate":null},{"Id":"2","Vehicle":null,"TripUpdate":{"Timestamp":T-50}}]}""")]
    public void In_json_the_names_can_be_the_ones_of_the_standard_or_not(string json)
    {
        foreach (var ago in new[] { 5, 40, 50 })
        {
            json = json.Replace($"T-{ago}", $"{Seconds - ago}", StringComparison.Ordinal);
        }

        Assert.Equal(new RealtimeContent("JSON", Now.AddSeconds(-40), 2), RealtimeReader.Read(Encoding.UTF8.GetBytes("\uFEFF" + json), Now));
    }

    [Theory]
    [InlineData("")]
    [InlineData("<html><body>Service unavailable</body></html>")]
    [InlineData("{\"error\":\"not found\"}")]
    [InlineData("{\"header\":")]
    [InlineData("[]")]
    [InlineData("OK")]
    public void What_is_not_a_feed_is_not_taken_for_one(string answer) =>
        Assert.Throws<InvalidDataException>(() => RealtimeReader.Read(Encoding.UTF8.GetBytes(answer), Now));

    [Fact]
    public void A_cut_answer_never_goes_past_its_end()
    {
        byte[] feed = [.. Header(Seconds), .. Bus("1", Seconds)];
        for (var length = 0; length < feed.Length; length++)
        {
            try
            {
                RealtimeReader.Read(feed.AsSpan(0, length), Now);
            }
            catch (InvalidDataException)
            {
                // the only way it may stop
            }
        }
    }

    // ---- The catalog and the check ----

    private const string Catalog = """
        version: "1"
        feeds:
          - id: bus
            address: https://bus.example/gtfs.zip
            publisher: Bus
            publisher_type: operator
            realtime:
              vehicle_positions: https://bus.example/positions
              trip_updates: https://bus.example/trips
              license: CC0-1.0
              landing_page: https://bus.example/
          - id: other
            address: https://other.example/gtfs.zip
            publisher: Other
            publisher_type: operator
        """;

    private static (TransitCatalog? Catalog, Diagnostics Diagnostics) Parse(string yaml)
    {
        var diagnostics = new Diagnostics();
        return (TransitCatalog.Parse(YamlMap.Parse(new StringReader(yaml), "feeds.yaml", diagnostics)!), diagnostics);
    }

    private static readonly TransitFile Timetables = new()
    {
        Feeds = [new TransitFeedState { Id = "bus", Address = "https://bus.example/gtfs.zip", Publisher = "Bus", PublisherType = "operator", AttemptedAt = Now }],
    };

    [Theory]
    [InlineData("              vehicle_positions: https://bus.example/positions\n              trip_updates: https://bus.example/trips\n", "")] // no address
    [InlineData("https://bus.example/trips", "ftp://bus.example/trips")]
    [InlineData("              license: CC0-1.0", "              licence: CC0-1.0")]
    public void A_wrong_entry_is_reported(string found, string replaced)
    {
        found = found.Replace("              ", "      ", StringComparison.Ordinal);
        replaced = replaced.Replace("              ", "      ", StringComparison.Ordinal);
        var yaml = Catalog.ReplaceLineEndings("\n");
        Assert.Contains(found, yaml, StringComparison.Ordinal);
        var (catalog, diagnostics) = Parse(yaml.Replace(found, replaced, StringComparison.Ordinal));
        Assert.True(diagnostics.ErrorCount + diagnostics.WarningCount > 0);
        Assert.True(catalog is null || diagnostics.WarningCount > 0);
    }

    [Fact]
    public async Task Each_address_is_asked_once_and_a_failure_keeps_what_was_known()
    {
        var catalog = Parse(Catalog).Catalog!;
        var due = RealtimeChecker.Due(catalog, Timetables, Now);
        Assert.Equal(2, due.Count);

        string? origin = null;
        var trips = HttpStatusCode.OK;
        using var server = new FakeServer(request =>
        {
            if (request.RequestUri!.AbsolutePath == "/robots.txt")
            {
                return new HttpResponseMessage(HttpStatusCode.NotFound);
            }

            origin = request.Headers.TryGetValues("Origin", out var values) ? values.Single() : null;
            var isTrips = request.RequestUri.AbsolutePath == "/trips";
            var response = new HttpResponseMessage(isTrips ? trips : HttpStatusCode.OK) { Content = new ByteArrayContent([.. Header(Seconds - 5), .. Bus("1", Seconds - 60)]) };
            if (!isTrips)
            {
                response.Headers.Add("Access-Control-Allow-Origin", "https://site.example");
            }

            return response;
        });
        using var client = new HttpClient(server);
        var web = new PoliteFetcher(client, new FetcherOptions { UserAgent = "test", DelayPerHost = TimeSpan.Zero, Origin = "https://site.example" });
        var log = new StringWriter();

        Timetables.Realtime = RealtimeChecker.Merge(catalog, Timetables, await new RealtimeChecker(web, () => Now, log).RunAsync(due, Timetables, CancellationToken.None));
        Assert.Equal("https://site.example", origin);
        Assert.Equal(["trip_updates", "vehicle_positions"], Timetables.Realtime.Select(r => r.Kind));
        Assert.Equal([false, true], Timetables.Realtime.Select(r => r.OpenToPages));
        Assert.All(Timetables.Realtime, r => Assert.Equal((Now, Now.AddSeconds(-60), 1, "CC0-1.0", null), (r.AnsweredAt, r.DataAt, r.ItemCount, r.License, r.Problem)));
        Assert.Contains("bus, vehicle_positions: 1 in GTFS-RT, 60 s old", log.ToString(), StringComparison.Ordinal);

        // Not again within the hour; then at every run, and what stopped answering keeps its last good answer.
        Assert.Empty(RealtimeChecker.Due(catalog, Timetables, Now.AddMinutes(30)));
        trips = HttpStatusCode.NotFound;
        var later = Now.AddHours(2);
        Timetables.Realtime = RealtimeChecker.Merge(catalog, Timetables, await new RealtimeChecker(web, () => later, log).RunAsync(RealtimeChecker.Due(catalog, Timetables, later), Timetables, CancellationToken.None));
        Assert.Equal(("not_found", 1, later, Now, 1), (Timetables.Realtime[0].Reason!, Timetables.Realtime[0].Failures, Timetables.Realtime[0].AttemptedAt, Timetables.Realtime[0].AnsweredAt!.Value, Timetables.Realtime[0].ItemCount));
        Assert.Null(Timetables.Realtime[1].Problem);

        // What leaves the catalog leaves the index.
        var without = Parse(Catalog.ReplaceLineEndings("\n").Replace("      trip_updates: https://bus.example/trips\n", "", StringComparison.Ordinal)).Catalog!;
        Assert.Equal(["vehicle_positions"], RealtimeChecker.Merge(without, Timetables, []).Select(r => r.Kind));
    }

    [Fact]
    public void Another_good_answer_is_no_news_until_the_last_check_is_old()
    {
        RealtimeState State(double hours, string? problem = null) => new() { FeedId = "bus", Kind = "trip_updates", Address = "https://bus.example/trips", AttemptedAt = Now.AddHours(hours), Problem = problem };
        var known = new TransitFile { Realtime = [State(0)] };
        Assert.False(RealtimeChecker.IsNews(known, []));
        Assert.False(RealtimeChecker.IsNews(known, [State(2)]));
        Assert.True(RealtimeChecker.IsNews(known, [State(2, "HTTP 500")]));
        Assert.True(RealtimeChecker.IsNews(known, [State(6)]));
        Assert.True(RealtimeChecker.IsNews(new TransitFile(), [State(0)]));
    }

    private sealed class FakeServer(Func<HttpRequestMessage, HttpResponseMessage> answer) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var response = answer(request);
            response.RequestMessage = request;
            return Task.FromResult(response);
        }
    }
}

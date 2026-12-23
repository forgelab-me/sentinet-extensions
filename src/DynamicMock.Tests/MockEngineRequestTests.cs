using System.Text.Json.Nodes;

namespace DynamicMock.Tests
{
    public class MockEngineRequestTests
    {
        private static readonly DateTimeOffset Reference = DateTimeOffset.Parse("2026-12-20T12:00:00Z");

        private const string Definition = """
        {
          "notFound": { "error": "nothing here" },
          "time": { "reference": "2026-12-20T12:00:00Z", "nanos": ["at_nano"] },
          "data": {
            "entries": [
              { "id": 3, "at": "2026-12-20T09:00:00.001Z", "at_nano": 1797757200001000000 },
              { "id": 2, "at": "2026-12-20T08:00:00Z", "at_nano": 1797753600000000000 },
              { "id": 1, "at": "2026-12-20T07:00:00Z", "at_nano": 1797750000000000000 }
            ],
            "logs": [
              { "id": "a", "name": "alpha", "lines": ["2026-12-20T06:40:00Z one", "2026-12-20T06:41:00Z two", "2026-12-20T06:42:00Z three"] }
            ]
          },
          "routes": [
            { "method": "POST", "path": "/login", "status": 201, "when": { "user": "demo", "password": "secret" }, "body": { "token": "t" } },
            { "method": "POST", "path": "/login", "status": 401, "body": { "error": "refused" } },
            { "method": "POST", "path": "/things/{id}/restart", "status": 204 },
            { "path": "/entries", "list": "entries", "wrap": "entries", "page": { "before": "at_nano", "limit": 2 } },
            { "path": "/logs/{id}", "item": "logs", "by": "id", "omit": ["id"],
              "tail": { "param": "tail", "field": "lines", "values": ["1", "2", "all"], "default": "2" },
              "notFound": { "error": "no such log" } },
            { "path": "/text", "body": { "arrow": "a->b", "quote": "it's <b>" } }
          ]
        }
        """;

        private static readonly MockEngine Engine = new(Definition);

        private static JsonNode Body(MockResponse response) => JsonNode.Parse(response.Body)!;

        private static MockResponse Login(string user, string password) =>
            Engine.Respond("POST", "/login", body: $$"""{"user":"{{user}}","password":"{{password}}"}""");

        #region Request body

        [Fact]
        public void A_Route_With_When_Answers_Only_A_Body_That_Has_Those_Values()
        {
            Login("demo", "secret").Status.Should().Be(201);
            Login("demo", "wrong").Status.Should().Be(401);
            Login("nobody", "secret").Status.Should().Be(401);
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("not json")]
        [InlineData("[1, 2]")]
        [InlineData("""{"user":"demo","user":"demo","password":"secret"}""")]
        public void A_Missing_Or_Unreadable_Body_Falls_Through_To_The_Next_Route(string? body)
        {
            Engine.Respond("POST", "/login", body: body).Status.Should().Be(401);
        }

        [Theory]
        [InlineData("""{"user":{"name":"x"}}""", 200)]
        [InlineData("{}", 404)]
        [InlineData("""{"user":{"name":"y"}}""", 404)]
        [InlineData("""{"user":"x"}""", 404)]
        public void A_When_With_An_Object_Needs_That_Object(string body, int status)
        {
            var engine = new MockEngine("""
                { "routes": [ { "method": "POST", "path": "/l", "when": { "user": { "name": "x" } }, "body": {} } ] }
                """);

            engine.Respond("POST", "/l", body: body).Status.Should().Be(status);
        }

        [Fact]
        public void The_Body_Is_Needed_Only_For_A_Method_That_Has_A_When()
        {
            var engine = new MockEngine("""
                { "routes": [ { "method": "PATCH", "path": "/a", "when": { "x": 1 }, "body": {} },
                              { "method": "POST", "path": "/b", "status": 204 } ] }
                """);

            engine.NeedsBody("patch").Should().BeTrue();
            engine.NeedsBody("POST").Should().BeFalse();
            engine.NeedsBody("GET").Should().BeFalse();
        }

        #endregion

        #region Answers without a body, paths

        [Fact]
        public void A_Route_Without_Body_Answers_Its_Status_And_Nothing_Else()
        {
            var response = Engine.Respond("POST", "/things/42/restart");

            response.Status.Should().Be(204);
            response.Body.Should().BeEmpty();
        }

        [Fact]
        public void The_Start_Of_The_Path_Is_Ignored()
        {
            var behindGateway = Engine.Respond("GET", "/some/base/entries");

            behindGateway.Status.Should().Be(200);
            behindGateway.Body.Should().Be(Engine.Respond("GET", "/entries").Body);
            Engine.Respond("GET", "/entries/extra").Status.Should().Be(404);
        }

        [Fact]
        public void Text_Is_Not_Escaped_More_Than_Json_Requires()
        {
            Engine.Respond("GET", "/text").Body.Should().Be("""{"arrow":"a->b","quote":"it's <b>"}""");
        }

        #endregion

        #region Tail and omit

        [Theory]
        [InlineData("1", "1", "three")]
        [InlineData("2", "2", "two,three")]
        [InlineData("all", "all", "one,two,three")]
        [InlineData("7", "2", "two,three")]
        [InlineData(null, "2", "two,three")]
        public void Tail_Keeps_The_Last_Entries_And_Says_Which_It_Kept(string? asked, string kept, string expected)
        {
            var path = asked is null ? "/logs/a" : $"/logs/a?tail={asked}";

            var log = Body(Engine.Respond("GET", path));

            log["tail"]!.GetValue<string>().Should().Be(kept);
            string.Join(",", log["lines"]!.AsArray().Select(x => x!.GetValue<string>()[21..])).Should().Be(expected);
        }

        [Fact]
        public void Omit_Removes_The_Field_Used_To_Find_The_Item()
        {
            var log = Body(Engine.Respond("GET", "/logs/a"));

            log.AsObject().ContainsKey("id").Should().BeFalse();
            log["name"]!.GetValue<string>().Should().Be("alpha");
        }

        [Fact]
        public void A_Route_Can_Have_Its_Own_NotFound()
        {
            Engine.Respond("GET", "/logs/zzz").Body.Should().Be("""{"error":"no such log"}""");
            Engine.Respond("GET", "/nothing").Body.Should().Be("""{"error":"nothing here"}""");
        }

        #endregion

        #region Dates

        [Fact]
        public void Dates_Follow_The_Clock()
        {
            var later = Reference.AddDays(2);

            var entry = Body(Engine.Respond("GET", "/entries?limit=1", later))["entries"]![0]!;

            entry["at"]!.GetValue<string>().Should().Be("2026-12-22T09:00:00.001Z");
            entry["at_nano"]!.GetValue<long>().Should().Be(1797757200001000000L + 2 * 86400 * 1_000_000_000L);
            Body(Engine.Respond("GET", "/logs/a?tail=all", later))["lines"]![0]!.GetValue<string>()
                .Should().StartWith("2026-12-22T06:40:00Z ");
        }

        [Fact]
        public void The_Move_Is_A_Whole_Number_Of_Minutes()
        {
            var twoDays = Engine.Respond("GET", "/entries", Reference.AddDays(2)).Body;

            Engine.Respond("GET", "/entries", Reference.AddDays(2).AddSeconds(59)).Body.Should().Be(twoDays);
            Body(Engine.Respond("GET", "/entries?limit=1", Reference.AddMinutes(1)))["entries"]![0]!["at"]!
                .GetValue<string>().Should().Be("2026-12-20T09:01:00.001Z");
        }

        [Fact]
        public void Without_A_Reference_Dates_Stay_As_Written()
        {
            var plain = new MockEngine("""{ "routes": [ { "path": "/d", "body": { "at": "2026-12-20T09:00:00Z" } } ] }""");

            plain.Respond("GET", "/d", Reference.AddDays(30)).Body.Should().Be("""{"at":"2026-12-20T09:00:00Z"}""");
        }

        [Fact]
        public void Paging_Works_On_Dates_That_Were_Already_Moved()
        {
            var later = Reference.AddDays(2);
            var first = Body(Engine.Respond("GET", "/entries", later))["entries"]!.AsArray();
            var oldest = first[^1]!["at_nano"]!.GetValue<long>();

            var second = Body(Engine.Respond("GET", $"/entries?before={oldest}", later))["entries"]!.AsArray();

            first.Select(x => x!["id"]!.GetValue<int>()).Should().Equal(3, 2);
            second.Select(x => x!["id"]!.GetValue<int>()).Should().Equal(1);
        }

        [Fact]
        public void Paging_On_A_Number_That_Is_Not_A_Date_Ignores_The_Clock()
        {
            var engine = new MockEngine("""
                {
                  "time": { "reference": "2026-12-20T12:00:00Z" },
                  "data": { "rows": [ { "id": 3 }, { "id": 2 }, { "id": 1 } ] },
                  "routes": [ { "path": "/rows", "list": "rows", "wrap": "rows", "page": { "before": "id" } } ]
                }
                """);

            var rows = Body(engine.Respond("GET", "/rows?before=3", Reference.AddDays(2)))["rows"]!.AsArray();

            rows.Select(x => x!["id"]!.GetValue<int>()).Should().Equal(2, 1);
        }

        #endregion
    }
}

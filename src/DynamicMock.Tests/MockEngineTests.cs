using System.Text.Json.Nodes;

namespace DynamicMock.Tests
{
    public class MockEngineTests
    {
        private const string Definition = """
        {
          "notFound": { "error": { "code": "not_found" } },
          "data": {
            "containers": [
              { "id": "c1", "host_id": "a", "state": "running" },
              { "id": "c2", "host_id": "a", "state": "exited" },
              { "id": "c3", "host_id": "b", "state": "running" }
            ],
            "events": [
              { "id": 3, "time_nano": 300 },
              { "id": 2, "time_nano": 200 },
              { "id": 1, "time_nano": 100 }
            ]
          },
          "routes": [
            { "path": "/hosts", "body": { "hosts": [] } },
            { "method": "POST", "path": "/hosts", "status": 201, "body": { "created": true } },
            { "path": "/containers", "list": "containers", "wrap": "containers",
              "filters": { "host": "host_id", "state": "state" } },
            { "path": "/containers/{id}", "item": "containers", "by": "id" },
            { "path": "/events", "list": "events", "wrap": "events",
              "page": { "before": "time_nano", "limit": 2, "max": 3 } }
          ]
        }
        """;

        private static readonly MockEngine Engine = new(Definition);

        private static string[] Ids(MockResponse response, string wrap) =>
            JsonNode.Parse(response.Body)![wrap]!.AsArray().Select(x => x!["id"]!.ToString()).ToArray();

        [Fact]
        public void Fixed_Body_Is_Returned_With_Its_Status()
        {
            var response = Engine.Respond("POST", "/hosts");

            response.Status.Should().Be(201);
            response.Body.Should().Be("""{"created":true}""");
        }

        [Fact]
        public void Method_Is_Part_Of_The_Match()
        {
            Engine.Respond("GET", "/hosts").Body.Should().Be("""{"hosts":[]}""");
            Engine.Respond("DELETE", "/hosts").Status.Should().Be(404);
        }

        [Fact]
        public void Unknown_Path_Gives_The_Configured_NotFound()
        {
            var response = Engine.Respond("GET", "/nothing");

            response.Status.Should().Be(404);
            response.Body.Should().Be("""{"error":{"code":"not_found"}}""");
        }

        [Fact]
        public void Item_Is_Found_By_Path_Variable()
        {
            var response = Engine.Respond("GET", "/containers/c2");

            response.Status.Should().Be(200);
            JsonNode.Parse(response.Body)!["state"]!.ToString().Should().Be("exited");
        }

        [Fact]
        public void Missing_Item_Is_NotFound()
        {
            Engine.Respond("GET", "/containers/zzz").Status.Should().Be(404);
        }

        [Fact]
        public void List_Without_Filter_Returns_Everything_Wrapped()
        {
            Ids(Engine.Respond("GET", "/containers"), "containers").Should().Equal("c1", "c2", "c3");
        }

        [Fact]
        public void List_Is_Filtered_By_Query_Parameters()
        {
            Ids(Engine.Respond("GET", "/containers?host=a"), "containers").Should().Equal("c1", "c2");
            Ids(Engine.Respond("GET", "/containers?host=a&state=running"), "containers").Should().Equal("c1");
            Ids(Engine.Respond("GET", "/containers?host=nobody"), "containers").Should().BeEmpty();
        }

        [Fact]
        public void Empty_Filter_Is_Ignored()
        {
            Ids(Engine.Respond("GET", "/containers?host="), "containers").Should().HaveCount(3);
        }

        [Fact]
        public void Page_Uses_Default_Limit_And_Before()
        {
            Ids(Engine.Respond("GET", "/events"), "events").Should().Equal("3", "2");
            Ids(Engine.Respond("GET", "/events?before=200"), "events").Should().Equal("1");
        }

        [Fact]
        public void Page_Limit_Is_Capped_By_Max()
        {
            Ids(Engine.Respond("GET", "/events?limit=1"), "events").Should().Equal("3");
            Ids(Engine.Respond("GET", "/events?limit=50"), "events").Should().Equal("3", "2", "1");
        }
    }
}

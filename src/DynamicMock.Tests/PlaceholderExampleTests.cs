using System.Text.Json.Nodes;

namespace DynamicMock.Tests
{
    /// <summary>
    /// The requests and answers shown in the README, run against the example definition it describes.
    /// </summary>
    public class PlaceholderExampleTests
    {
        private static readonly MockEngine Engine =
            new(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "placeholder.json")));

        private static readonly DateTimeOffset Now = DateTimeOffset.Parse("2026-12-22T15:00:00Z");

        private static MockResponse Get(string path) => Engine.Respond("GET", "/placeholder" + path, Now);

        private static MockResponse Post(string path, string body) =>
            Engine.Respond("POST", "/placeholder" + path, Now, body);

        private static void Answers(MockResponse response, int status, string json)
        {
            response.Status.Should().Be(status);
            JsonNode.DeepEquals(JsonNode.Parse(response.Body), JsonNode.Parse(json))
                .Should().BeTrue("the answer was {0}", response.Body);
        }

        private static string[] Ids(string path, string wrap) =>
            JsonNode.Parse(Get(path).Body)![wrap]!.AsArray().Select(x => x!["id"]!.ToString()).ToArray();

        [Fact]
        public void Dates_Follow_The_Clock() =>
            Answers(Get("/status"), 200, """{ "status": "ok", "startedAt": "2026-12-22T09:00:00Z" }""");

        [Fact]
        public void A_List_Is_Filtered_By_The_Query()
        {
            Answers(Get("/users?role=editor"), 200, """
                { "users": [ { "id": 2, "name": "Bruno Keller", "username": "bruno", "email": "bruno@example.com",
                               "role": "editor", "lastSeenAt": "2026-12-22T12:00:00Z" } ] }
                """);

            Answers(Get("/todos?userId=1&completed=false"), 200, """
                { "todos": [ { "id": 2, "userId": 1, "title": "Renew the certificate", "completed": false,
                               "dueAt": "2026-12-24T15:00:00Z" } ] }
                """);

            Ids("/comments?postId=6", "comments").Should().Equal("1", "2");
        }

        [Fact]
        public void One_Item_Or_Its_404()
        {
            JsonNode.Parse(Get("/users/1").Body)!["lastSeenAt"]!.ToString().Should().Be("2026-12-22T14:58:00Z");
            Answers(Get("/users/9"), 404, """{ "error": "no such user" }""");
            Answers(Get("/albums"), 404, """{ "error": "no such endpoint" }""");
        }

        [Fact]
        public void Posts_Are_Paged_Newest_First()
        {
            var first = JsonNode.Parse(Get("/posts?limit=2").Body)!["posts"]!.AsArray();

            first.Select(x => x!["id"]!.ToString()).Should().Equal("6", "5");
            first[1]!["createdAt"]!.ToString().Should().Be("2026-12-22T14:00:00Z");
            first[1]!["time_nano"]!.ToString().Should().Be("1797948000000000000");

            Ids("/posts?limit=2&before=1797948000000000000", "posts").Should().Equal("4", "3");
            Ids("/posts", "posts").Should().Equal("6", "5", "4", "3", "2");
            Ids("/posts?userId=1", "posts").Should().Equal("6", "4", "1");
        }

        [Fact]
        public void A_Log_Keeps_Its_Last_Lines() =>
            Answers(Get("/jobs/backup/log?lines=2"), 200, """
                { "lines": [ "2026-12-22T14:44:00Z upload done", "2026-12-22T14:45:00Z backup finished" ], "tail": "2" }
                """);

        [Fact]
        public void A_Sign_In_Depends_On_The_Body()
        {
            Answers(Post("/login", """{ "username": "alice", "password": "demo" }"""), 201,
                """{ "token": "demo-token", "userId": 1 }""");
            Answers(Post("/login", """{ "username": "alice", "password": "nope" }"""), 401,
                """{ "error": "invalid credentials" }""");
        }

        [Fact]
        public void Writes_Are_Answered_And_Forgotten()
        {
            Answers(Post("/posts", """{ "title": "Mine" }"""), 201, """{ "id": 7 }""");
            Get("/posts/7").Status.Should().Be(404);

            Engine.Respond("DELETE", "/placeholder/posts/3", Now).Should().Be(new MockResponse(204, ""));
            Get("/posts/3").Status.Should().Be(200);
        }

        [Fact]
        public void Only_The_End_Of_The_Path_Is_Matched() =>
            Ids("/users/3/posts", "posts").Should().Equal("6", "5", "4", "3", "2");
    }
}

using System.Collections.Specialized;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Web;

namespace DynamicMock
{
    /// <summary>
    /// The answer to a request: an HTTP status and a JSON body.
    /// </summary>
    internal readonly record struct MockResponse(int Status, string Body);

    /// <summary>
    /// Answers requests from a JSON definition, without any backend.
    /// A route is one of: a fixed body, one item of a collection, or a filtered and paged list of a collection.
    /// </summary>
    internal sealed class MockEngine
    {
        private const int DefaultLimit = 100;

        private static readonly JsonSerializerOptions Output = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

        private readonly JsonObject _data;
        private readonly JsonNode? _notFound;
        private readonly DateTimeOffset? _reference;
        private readonly HashSet<string> _nanos = new();
        private readonly List<(string Method, string[] Segments, JsonObject Route)> _routes = new();

        /// <summary>
        /// Reads a definition:
        /// { "notFound": {...}, "time": { "reference": "...", "nanos": ["time_nano"] }, "data": { "name": [...] }, "routes": [...] }.
        /// </summary>
        /// <param name="definition">The definition, as JSON text</param>
        public MockEngine(string definition)
        {
            var root = JsonNode.Parse(definition)?.AsObject()
                ?? throw new ArgumentException("The definition is not a JSON object.", nameof(definition));

            _data = root["data"]?.AsObject() ?? new JsonObject();
            _notFound = root["notFound"];

            if (root["time"] is { } time)
            {
                _reference = DateTimeOffset.Parse(time["reference"]!.GetValue<string>());
                foreach (var name in time["nanos"]?.AsArray() ?? new JsonArray())
                    _nanos.Add(name!.GetValue<string>());
            }

            foreach (var node in root["routes"]?.AsArray() ?? new JsonArray())
            {
                var route = node!.AsObject();
                var method = route["method"]?.GetValue<string>() ?? "GET";
                var path = route["path"]?.GetValue<string>()
                    ?? throw new ArgumentException("A route has no path.", nameof(definition));
                _routes.Add((method, Split(path), route));
            }
        }

        /// <summary>
        /// Answers one request.
        /// </summary>
        /// <param name="method">The HTTP method</param>
        /// <param name="pathAndQuery">The path and the query string, e.g. "/containers?host=a"</param>
        /// <param name="now">
        /// The current time. When the definition has a "time" reference, every date is moved by the whole minutes
        /// between the reference and now. Without it, the dates stay as written.
        /// </param>
        /// <param name="body">The request body, for the routes that have a "when"</param>
        public MockResponse Respond(string method, string pathAndQuery, DateTimeOffset? now = null, string? body = null)
        {
            var parts = pathAndQuery.Split('?', 2);
            var segments = Split(parts[0]);
            var query = HttpUtility.ParseQueryString(parts.Length > 1 ? parts[1] : "");
            var delta = Delta(now);
            var sent = ParseObject(body);

            foreach (var (routeMethod, routeSegments, route) in _routes)
            {
                if (!string.Equals(routeMethod, method, StringComparison.OrdinalIgnoreCase)
                    || !TryMatch(routeSegments, segments, out var variables)
                    || !Sent(route["when"], sent))
                    continue;

                var status = route["status"]?.GetValue<int>() ?? 200;
                if (!route.ContainsKey("body") && !route.ContainsKey("list") && !route.ContainsKey("item"))
                    return new MockResponse(status, "");

                var answer = Answer(route, variables, query, delta);
                if (answer is null)
                    return NotFound(route["notFound"], method, parts[0]);

                if (delta != TimeSpan.Zero)
                    TimeShift.Apply(answer, delta, _nanos);
                return new MockResponse(status, answer.ToJsonString(Output));
            }

            return NotFound(null, method, parts[0]);
        }

        // Whole minutes, so that two requests a few seconds apart see the same dates
        private TimeSpan Delta(DateTimeOffset? now)
        {
            if (_reference is null || now is null)
                return TimeSpan.Zero;

            var ticks = (now.Value - _reference.Value).Ticks;
            return TimeSpan.FromTicks(ticks / TimeSpan.TicksPerMinute * TimeSpan.TicksPerMinute);
        }

        private JsonNode? Answer(JsonObject route, Dictionary<string, string> variables, NameValueCollection query, TimeSpan delta)
        {
            if (route["item"] is { } item)
            {
                // One element of a collection, found by a path variable of the same name as its field
                var field = route["by"]!.GetValue<string>();
                var found = Collection(item).FirstOrDefault(x => Text(x?[field]) == variables.GetValueOrDefault(field));
                return found is null ? null : Item(route, found.DeepClone().AsObject(), query);
            }

            if (route["list"] is { } list)
                return List(route, Collection(list), query, delta);

            return route["body"]?.DeepClone();
        }

        /// <summary>
        /// Whether the body of a request has to be read: only a "when" looks at it.
        /// </summary>
        /// <param name="method">The HTTP method</param>
        public bool NeedsBody(string method) => _routes.Any(x =>
            string.Equals(x.Method, method, StringComparison.OrdinalIgnoreCase) && x.Route.ContainsKey("when"));

        // "when": { "password": "x" } only matches a request whose JSON body has these values
        private static bool Sent(JsonNode? when, JsonObject? body)
        {
            foreach (var (name, expected) in when?.AsObject() ?? new JsonObject())
            {
                if (body is null || !body.TryGetPropertyValue(name, out var sent))
                    return false;

                // A text and a number are compared as texts ("42" is 42), the rest as whole JSON values
                if (expected is JsonValue ? Text(sent) != Text(expected) : !JsonNode.DeepEquals(sent, expected))
                    return false;
            }

            return true;
        }

        // A body with twice the same name is not readable: it would only fail later, when looked into
        private static JsonObject? ParseObject(string? json)
        {
            try
            {
                return string.IsNullOrWhiteSpace(json)
                    ? null
                    : JsonNode.Parse(json, documentOptions: new JsonDocumentOptions { AllowDuplicateProperties = false }) as JsonObject;
            }
            catch (JsonException)
            {
                return null;
            }
        }

        private static JsonObject Item(JsonObject route, JsonObject item, NameValueCollection query)
        {
            // "omit": ["id"] removes the fields that were only there to find the item
            foreach (var name in route["omit"]?.AsArray() ?? new JsonArray())
                item.Remove(name!.GetValue<string>());

            // "tail": { "param": "tail", "field": "lines", "values": ["100", "all"], "default": "100" }
            // keeps the last N elements of the array, and says which N it kept
            if (route["tail"] is { } tail)
            {
                var asked = query[tail["param"]!.GetValue<string>()] ?? "";
                var values = tail["values"]!.AsArray().Select(x => x!.GetValue<string>()).ToList();
                var chosen = values.Contains(asked) ? asked : tail["default"]!.GetValue<string>();

                var field = tail["field"]!.GetValue<string>();
                var all = item[field]!.AsArray().Select(x => x?.DeepClone()).ToList();
                var keep = int.TryParse(chosen, out var n) && n < all.Count ? all.Skip(all.Count - n) : all;

                item[field] = new JsonArray(keep.ToArray());
                item["tail"] = chosen;
            }

            return item;
        }

        private JsonObject List(JsonObject route, IEnumerable<JsonNode?> items, NameValueCollection query, TimeSpan delta)
        {
            // "filters": { "host": "host_id" } keeps the items whose host_id equals the ?host= value
            foreach (var (param, field) in route["filters"]?.AsObject() ?? new JsonObject())
            {
                var wanted = query[param];
                if (!string.IsNullOrEmpty(wanted))
                    items = items.Where(x => Text(x?[field!.GetValue<string>()]) == wanted);
            }

            // "page": { "before": "time_nano", "limit": 100, "max": 200 }: newest first, ?before= and ?limit=
            if (route["page"] is { } page)
            {
                // The caller got its dates already moved: move ?before= back to where the data is.
                // Another number, an id for example, is compared as it is.
                var beforeField = page["before"]?.GetValue<string>();
                if (beforeField != null && long.TryParse(query["before"], out var before))
                {
                    if (_nanos.Contains(beforeField))
                        before -= delta.Ticks * 100;
                    items = items.Where(x => x?[beforeField]?.GetValue<long>() < before);
                }

                var max = page["max"]?.GetValue<int>() ?? int.MaxValue;
                var limit = page["limit"]?.GetValue<int>() ?? DefaultLimit;
                if (int.TryParse(query["limit"], out var asked) && asked > 0)
                    limit = asked;
                items = items.Take(Math.Min(limit, max));
            }

            // "wrap": "containers" gives { "containers": [...] }, as the real API does
            var array = new JsonArray(items.Select(x => x?.DeepClone()).ToArray());
            var wrap = route["wrap"]?.GetValue<string>() ?? "items";
            return new JsonObject { [wrap] = array };
        }

        private IEnumerable<JsonNode?> Collection(JsonNode name) =>
            _data[name.GetValue<string>()]?.AsArray() ?? throw new InvalidOperationException($"No data named '{name}'.");

        // A route can say its own "notFound", e.g. "no such container"
        private MockResponse NotFound(JsonNode? own, string method, string path)
        {
            var body = own ?? _notFound;
            return new(404, body?.ToJsonString(Output) ?? $"{{\"error\":\"no mock for {method} {path}\"}}");
        }

        private static string[] Split(string path) =>
            path.Split('/', StringSplitOptions.RemoveEmptyEntries);

        // "{id}" in a route captures the segment at that place. The start of the request path is ignored:
        // a gateway puts its own base path in front ("/mock/api/v1/hosts" is "/api/v1/hosts").
        private static bool TryMatch(string[] route, string[] request, out Dictionary<string, string> variables)
        {
            variables = new Dictionary<string, string>();
            if (route.Length > request.Length)
                return false;

            var offset = request.Length - route.Length;
            for (var i = 0; i < route.Length; i++)
            {
                if (route[i].StartsWith('{') && route[i].EndsWith('}'))
                    variables[route[i][1..^1]] = Uri.UnescapeDataString(request[offset + i]);
                else if (route[i] != request[offset + i])
                    return false;
            }

            return true;
        }

        private static string? Text(JsonNode? node) =>
            node is JsonValue value ? value.ToString() : null;
    }
}

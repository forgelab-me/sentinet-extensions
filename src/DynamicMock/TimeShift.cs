using System.Globalization;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace DynamicMock
{
    /// <summary>
    /// Moves every date of an answer, so that a fixed dataset never gets old.
    /// A string that starts with a date ("2026-12-20T06:40:00Z ..." or "2026-12-14 14:00:00 +0000 UTC") is moved,
    /// and so are the numbers named as nanoseconds (like "time_nano"). Dates are in UTC, with a precision of 100 ns.
    /// </summary>
    internal static class TimeShift
    {
        private static readonly Regex Stamp = new(
            @"^(\d{4}-\d\d-\d\d)([T ])(\d\d:\d\d:\d\d)(\.\d+)?(Z| \+0000 UTC)",
            RegexOptions.Compiled);

        /// <summary>
        /// Moves the dates of a tree, in place, and returns it.
        /// </summary>
        /// <param name="node">The tree to move</param>
        /// <param name="delta">How far to move the dates</param>
        /// <param name="nanos">The names of the numbers that hold a date in nanoseconds</param>
        public static JsonNode? Apply(JsonNode? node, TimeSpan delta, ISet<string> nanos)
        {
            if (node is JsonObject obj)
            {
                foreach (var key in obj.Select(p => p.Key).ToList())
                    Replace(obj[key], moved => obj[key] = moved, key, delta, nanos);
            }
            else if (node is JsonArray array)
            {
                for (var i = 0; i < array.Count; i++)
                {
                    var index = i;
                    Replace(array[index], moved => array[index] = moved, null, delta, nanos);
                }
            }

            return node;
        }

        /// <summary>
        /// Moves the date at the start of a text, and leaves the rest as it is.
        /// </summary>
        public static string Shift(string text, TimeSpan delta)
        {
            var match = Stamp.Match(text);
            if (!match.Success)
                return text;

            var seconds = DateTime.ParseExact($"{match.Groups[1].Value} {match.Groups[3].Value}", "yyyy-MM-dd HH:mm:ss",
                CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal);
            var fraction = match.Groups[4].Value.Length > 1 ? match.Groups[4].Value[1..] : "";
            var ticks = fraction.Length == 0 ? 0 : long.Parse(fraction.PadRight(7, '0')[..7], CultureInfo.InvariantCulture);

            var moved = seconds.AddTicks(ticks).Add(delta);
            var subsecond = moved.Ticks % TimeSpan.TicksPerSecond;
            var tail = subsecond == 0 ? "" : "." + subsecond.ToString("D7", CultureInfo.InvariantCulture).TrimEnd('0');

            return moved.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + match.Groups[2].Value
                + moved.ToString("HH:mm:ss", CultureInfo.InvariantCulture) + tail + match.Groups[5].Value
                + text[match.Length..];
        }

        private static void Replace(JsonNode? value, Action<JsonNode> set, string? name, TimeSpan delta, ISet<string> nanos)
        {
            if (value is JsonValue scalar)
            {
                if (scalar.TryGetValue<string>(out var text))
                {
                    var moved = Shift(text, delta);
                    if (moved != text)
                        set(JsonValue.Create(moved));
                }
                else if (name != null && nanos.Contains(name) && scalar.TryGetValue<long>(out var nano))
                {
                    set(JsonValue.Create(nano + delta.Ticks * 100));
                }
            }
            else
            {
                Apply(value, delta, nanos);
            }
        }
    }
}

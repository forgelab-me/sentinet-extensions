using System.Text.Json.Nodes;

namespace DynamicMock.Tests
{
    public class TimeShiftTests
    {
        private static readonly TimeSpan TwoDays = TimeSpan.FromDays(2);

        [Theory]
        [InlineData("2026-12-20T11:59:48Z", "2026-12-22T11:59:48Z")]
        [InlineData("2026-12-20T09:00:00.001Z", "2026-12-22T09:00:00.001Z")]
        [InlineData("2026-12-20T09:00:00.5Z", "2026-12-22T09:00:00.5Z")]
        [InlineData("2026-12-14 14:00:00 +0000 UTC", "2026-12-16 14:00:00 +0000 UTC")]
        [InlineData("2026-12-20T06:40:00Z INFO starting", "2026-12-22T06:40:00Z INFO starting")]
        public void A_Date_At_The_Start_Of_A_Text_Is_Moved_And_Keeps_Its_Format(string text, string expected)
        {
            TimeShift.Shift(text, TwoDays).Should().Be(expected);
        }

        [Theory]
        [InlineData("Up 5 days")]
        [InlineData("")]
        [InlineData("2026-12-20")]
        [InlineData("see 2026-12-20T06:40:00Z")]
        public void Any_Other_Text_Is_Left_Alone(string text)
        {
            TimeShift.Shift(text, TwoDays).Should().Be(text);
        }

        [Fact]
        public void The_Move_Can_Cross_A_Year_And_Go_Back()
        {
            TimeShift.Shift("2026-12-31T23:30:00Z", TimeSpan.FromHours(1)).Should().Be("2027-01-01T00:30:00Z");
            TimeShift.Shift("2027-01-01T00:30:00Z", TimeSpan.FromHours(-1)).Should().Be("2026-12-31T23:30:00Z");
        }

        [Fact]
        public void Dates_Are_Moved_Anywhere_In_A_Tree_And_Nanoseconds_Only_By_Name()
        {
            var tree = JsonNode.Parse("""
            {
              "at": "2026-12-20T06:40:00Z",
              "at_nano": 1000,
              "other": 1000,
              "inner": { "lines": ["2026-12-20T06:41:00Z one", "plain"] }
            }
            """)!;

            TimeShift.Apply(tree, TimeSpan.FromSeconds(10), new HashSet<string> { "at_nano" });

            tree["at"]!.GetValue<string>().Should().Be("2026-12-20T06:40:10Z");
            tree["at_nano"]!.GetValue<long>().Should().Be(1000 + 10_000_000_000);
            tree["other"]!.GetValue<long>().Should().Be(1000);
            tree["inner"]!["lines"]![0]!.GetValue<string>().Should().Be("2026-12-20T06:41:10Z one");
            tree["inner"]!["lines"]![1]!.GetValue<string>().Should().Be("plain");
        }
    }
}

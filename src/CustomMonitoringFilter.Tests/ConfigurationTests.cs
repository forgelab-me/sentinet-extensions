using Nevatech.Sentinet.Entities;

namespace CustomMonitoringFilter.Tests
{
    public class ConfigurationTests
    {
        private const string Secrets = """{"token":"LEAK1","api_secret":"LEAK2","password":"LEAK3","code_verifier":"LEAK4","user":"a"}""";

        private static string Recorded(string? configuration)
        {
            var filter = new Obfuscation();
            filter.ImportConfiguration(configuration!);
            var record = new MonitoringRecord { RecordedMessage = Secrets, TransportData = "Content-Type: application/json" };

            // The record is cleaned before it is handed to the next filter, and there is none here
            Record.Exception(() => { filter.WriteRecordAsync(record, null!, null!); });

            return record.RecordedMessage;
        }

        [Theory]
        [InlineData("token, api_secret")]
        [InlineData("Token;API_SECRET")]
        [InlineData("\n  token\n  api_secret\n")]
        [InlineData("<![CDATA[token\napi_secret]]>")]
        [InlineData("<Field>token</Field><Field>api_secret</Field>")]
        public void Configured_Names_Are_Obfuscated_Besides_The_Fixed_Ones(string configuration) =>
            Recorded(configuration).Should().NotContain("LEAK").And.Contain("\"user\":\"a\"");

        // A text that is not XML is still read as a list of names
        [Fact]
        public void A_Name_Beside_A_Character_That_Xml_Forbids_Still_Counts() =>
            Recorded("token, R&D, api_secret").Should().NotContain("LEAK");

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        public void Without_A_Configuration_Only_The_Fixed_Names_Are_Obfuscated(string? configuration) =>
            Recorded(configuration).Should().Contain("LEAK1").And.Contain("LEAK2")
                .And.NotContain("LEAK3").And.NotContain("LEAK4");
    }
}

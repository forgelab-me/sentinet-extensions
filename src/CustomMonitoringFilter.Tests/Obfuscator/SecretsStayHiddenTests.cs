using CustomMonitoringFilter.Obfuscator;

namespace CustomMonitoringFilter.Tests.Obfuscator
{
    /// <summary>
    /// Messages in which a secret once stayed readable. Every secret is the word LEAK.
    /// </summary>
    public class SecretsStayHiddenTests
    {
        private const string Json = "Content-Type: application/json";
        private const string Form = "Content-Type: application/x-www-form-urlencoded";

        private static string Body(string body, string? contentType) =>
            PayloadObfuscator.Obfuscate(body, contentType, Obfuscation.FieldsNameList, [], []);

        public static TheoryData<string, string?, string> Bodies => new()
        {
            { "a form", Form, "grant_type=client_credentials&client_secret=LEAK&password=LEAK" },
            { "a form with encoded names", Form, "client%5Fsecret=LEAK&Password=LEAK%26more" },
            { "JSON sent as a form", Form, """{"password":"LEAK"}""" },
            { "an array in an array", Json, """{"a":[[{"password":"LEAK"}]]}""" },
            { "an array that is not only objects", Json, """[{"password":"LEAK"},1]""" },
            { "too deep", Json, """{"password":"LEAK","d":""" + new string('[', 70) + new string(']', 70) + "}" },
            { "truncated", Json, """{"password":"LEAK",""" },
            { "truncated, no content type", null, """{"password":"LEAK",""" },
            { "a type that cannot be read", "Content-Type: multipart/form-data; boundary=x", "--x\r\nname=\"password\"\r\n\r\nLEAK\r\n--x--" },
            { "a token answer", Json, """{"access_token":"LEAK","refresh_token":"LEAK","id_token":"LEAK"}""" }
        };

        [Theory]
        [MemberData(nameof(Bodies))]
        public void No_Secret_Stays_In_A_Body(string name, string? contentType, string body) =>
            Body(body, contentType).Should().NotContain("LEAK", "of {0}", name);

        [Theory]
        [InlineData("Access-Control-Request-Headers: authorization\r\nAuthorization: Basic LEAK==")]
        [InlineData("Proxy-Authorization: Basic xx==\r\nAuthorization: Basic LEAK==")]
        [InlineData("Proxy-Authorization: Basic LEAK==")]
        [InlineData("Authorization: ApiKey LEAK")]
        [InlineData("Authorization: LEAK")]
        [InlineData("Authorization: Bearer eyJh.eyJz.sig LEAK")]
        [InlineData("Authorization:\r\nAuthorization: Basic LEAK==")]
        [InlineData("X-Api-Key: LEAK")]
        [InlineData("Cookie: session=LEAK")]
        [InlineData("Set-Cookie: session=LEAK; Path=/")]
        public void No_Secret_Stays_In_A_Header(string headers) =>
            HeaderObfuscator.Obfuscate("POST /x HTTP/1.1\r\n" + headers + "\r\nHost: a")
                .Should().NotContain("LEAK").And.EndWith("\r\nHost: a");

        [Fact]
        public void The_Content_Type_Is_Read_From_Its_Own_Header() =>
            HeaderObfuscator.GetHeader("Content-Type", "Access-Control-Request-Headers: content-type\r\n" + Json)
                .Should().Be(Json);

        [Fact]
        public void What_Is_Not_A_Secret_Stays_Readable()
        {
            Body("grant_type=client_credentials&client_secret=x", Form)
                .Should().Be("grant_type=client_credentials&client_secret=***OBFUSCATED***");
            Body("""[{"user":"a","password":"x"},[1,2],"b"]""", Json)
                .Should().Be("""[{"user":"a","password":"***OBFUSCATED***"},[1,2],"b"]""");
            Body("a plain message", "Content-Type: text/plain").Should().Be("a plain message");
        }

        // XML is not obfuscated: only the patterns apply to it
        [Theory]
        [InlineData("Content-Type: text/xml")]
        [InlineData("Content-Type: application/octet-stream")]
        [InlineData(null)]
        public void Xml_Stays_As_It_Is(string? contentType) =>
            Body("<login><password>x</password></login>", contentType)
                .Should().Be("<login><password>x</password></login>");
    }
}

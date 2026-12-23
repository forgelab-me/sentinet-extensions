using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using System.Net;
using System.Text.RegularExpressions;

namespace CustomMonitoringFilter.Obfuscator
{
    /// <summary>
    /// Provides functionality to obfuscate sensitive data in various payload formats.
    /// Obfuscates the fields of JSON and posted forms; XML and plain text only get the regex patterns.
    /// </summary>
    internal static class PayloadObfuscator
    {
        private const string ObfuscatedValue = "***OBFUSCATED***";

        /// <summary>
        /// Obfuscates sensitive fields in a payload based on its MIME type.
        /// </summary>
        /// <param name="clearText">The payload content to obfuscate</param>
        /// <param name="mimeType">The MIME type of the payload (can be null for auto-detection)</param>
        /// <param name="fieldNamesToObfuscate">Array of field names to obfuscate</param>
        /// <param name="fieldNameRegexsToObfuscate">Array of regex patterns to match field names</param>
        /// <param name="fieldNamesToRemove">Array of field names to completely remove</param>
        /// <returns>The obfuscated payload string</returns>
        public static string Obfuscate(
            string clearText,
            string? mimeType,
            string[] fieldNamesToObfuscate,
            Regex[] fieldNameRegexsToObfuscate,
            string[] fieldNamesToRemove)
        {
            if (string.IsNullOrEmpty(clearText))
                return clearText;

            // First pass: obfuscate using regex patterns for plain text
            clearText = ObfuscatePlaintext(clearText, fieldNameRegexsToObfuscate);

            var type = mimeType ?? MimeTypes.Determine(clearText);
            var start = clearText.TrimStart('\uFEFF', ' ', '\t', '\r', '\n');

            // XML is not obfuscated: only the patterns above apply to it
            if (MimeTypes.IsXml(type) || start.StartsWith('<'))
                return clearText;

            // What looks like JSON is read as JSON, whatever type it was sent as
            if (MimeTypes.IsJson(type) || start.StartsWith('{') || start.StartsWith('['))
                return ObfuscateJson(start, fieldNamesToObfuscate, fieldNameRegexsToObfuscate, fieldNamesToRemove);

            if (MimeTypes.IsForm(type))
                return ObfuscateForm(clearText, fieldNamesToObfuscate, fieldNameRegexsToObfuscate, fieldNamesToRemove);

            // Plain text has no field to look for
            if (mimeType is null || MimeTypes.IsTxt(type))
                return clearText;

            // A type that cannot be read may hold anything: nothing of it is kept
            return ObfuscatedValue;
        }

        /// <summary>
        /// Obfuscates sensitive data in plain text using regex pattern matching.
        /// </summary>
        /// <param name="messagePlaintext">The plain text message to obfuscate</param>
        /// <param name="regexsToObfuscate">Array of regex patterns to match and replace</param>
        /// <returns>The obfuscated plain text</returns>
        private static string ObfuscatePlaintext(string messagePlaintext, Regex[] regexsToObfuscate) =>
            new PlaintextObfuscator(ObfuscatedValue, regexsToObfuscate).Obfuscate(messagePlaintext);

        /// <summary>
        /// Obfuscates sensitive fields in a form (application/x-www-form-urlencoded).
        /// </summary>
        private static string ObfuscateForm(
            string form,
            string[] fieldNamesToObfuscate,
            Regex[] fieldNameRegexsToObfuscate,
            string[] fieldNamesToRemove)
        {
            string Name(string pair) => WebUtility.UrlDecode(pair.Split('=', 2)[0]).Trim();

            var pairs = form.Split('&')
                .Where(pair => !fieldNamesToRemove.Contains(Name(pair), StringComparer.OrdinalIgnoreCase))
                .Select(pair =>
                {
                    var name = Name(pair);
                    var secret = fieldNamesToObfuscate.Contains(name, StringComparer.OrdinalIgnoreCase)
                        || fieldNameRegexsToObfuscate.Any(regex => regex.IsMatch(name));
                    return secret && pair.Contains('=') ? pair[..(pair.IndexOf('=') + 1)] + ObfuscatedValue : pair;
                });

            return string.Join('&', pairs);
        }

        /// <summary>
        /// Obfuscates sensitive fields in JSON payloads.
        /// Handles both JSON objects and JSON arrays.
        /// </summary>
        /// <param name="messageJSON">The JSON string to obfuscate</param>
        /// <param name="fieldNamesToObfuscate">Array of field names to obfuscate</param>
        /// <param name="fieldNameRegexsToObfuscate">Array of regex patterns to match field names</param>
        /// <param name="fieldNamesToRemove">Array of field names to completely remove</param>
        /// <returns>The obfuscated JSON string, or only the obfuscated value if the JSON cannot be read</returns>
        private static string ObfuscateJson(
            string messageJSON,
            string[] fieldNamesToObfuscate,
            Regex[] fieldNameRegexsToObfuscate,
            string[] fieldNamesToRemove)
        {
            try
            {
                var obfuscator = new JsonObfuscator(ObfuscatedValue, fieldNamesToObfuscate, fieldNameRegexsToObfuscate, fieldNamesToRemove);
                // Held in a field without a name, so that an object and an array are walked the same way
                var document = new Dictionary<string, object> { [""] = JToken.Parse(messageJSON) };
                obfuscator.Obfuscate(document);
                return JsonConvert.SerializeObject(document[""]);
            }
            catch
            {
                // What cannot be read cannot be cleaned: nothing of it is kept
                return ObfuscatedValue;
            }
        }
    }
}

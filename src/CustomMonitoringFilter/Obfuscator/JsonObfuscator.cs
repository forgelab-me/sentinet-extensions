using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using System.Text.RegularExpressions;

namespace CustomMonitoringFilter.Obfuscator
{
    /// <summary>
    /// Handles obfuscation of sensitive fields within JSON documents.
    /// Supports field removal, value replacement, and recursive traversal of nested objects.
    /// </summary>
    internal sealed class JsonObfuscator
    {
        private readonly string obfuscatedValue;

        // Using HashSet for O(1) lookup performance instead of array scanning
        private readonly HashSet<string> fieldsToReplace;
        private readonly Regex[] regexesToReplace;
        private readonly HashSet<string> fieldNamesToRemove;

        /// <summary>
        /// Initializes a new instance of the JsonObfuscator class.
        /// </summary>
        /// <param name="obfuscatedValue">The replacement value for obfuscated fields (e.g., "***OBFUSCATED***")</param>
        /// <param name="fieldsToReplace">Array of exact field names to obfuscate (case-insensitive)</param>
        /// <param name="regexesToReplace">Array of regex patterns to match field names for obfuscation</param>
        /// <param name="fieldNamesToRemove">Array of field names to completely remove from the JSON</param>
        public JsonObfuscator(string obfuscatedValue, string[] fieldsToReplace, Regex[] regexesToReplace, string[] fieldNamesToRemove)
        {
            this.obfuscatedValue = obfuscatedValue;
            // Convert arrays to HashSet for O(1) lookup performance
            this.fieldsToReplace = new HashSet<string>(fieldsToReplace, StringComparer.InvariantCultureIgnoreCase);
            this.regexesToReplace = regexesToReplace;
            this.fieldNamesToRemove = new HashSet<string>(fieldNamesToRemove, StringComparer.InvariantCultureIgnoreCase);
        }

        /// <summary>
        /// Recursively obfuscates sensitive fields in a JSON document dictionary.
        /// Removes fields marked for deletion and replaces values of fields marked for obfuscation.
        /// </summary>
        /// <param name="jsonDoc">Dictionary representation of a JSON object to obfuscate</param>
        public void Obfuscate(Dictionary<string, object> jsonDoc)
        {
            if (jsonDoc == null)
                return;

            // A failure is left to the caller: a half obfuscated document must not be recorded
            foreach (var key in jsonDoc.Keys.ToList())
            {
                if (ShouldRemove(key))
                    jsonDoc.Remove(key);
                else if (ShouldObfuscate(key))
                    jsonDoc[key] = obfuscatedValue;
                else if (jsonDoc[key] is JObject or JArray)
                    jsonDoc[key] = ProcessNested((JToken)jsonDoc[key]);
            }
        }

        /// <summary>
        /// Processes nested JSON structures (objects and arrays), however they are nested.
        /// </summary>
        /// <param name="token">An object, an array or a value of an array</param>
        /// <returns>The same structure, obfuscated</returns>
        private object ProcessNested(JToken token)
        {
            if (token is JArray array)
                return array.Select(ProcessNested).ToList();

            if (token is not JObject)
                return token;

            var child = JsonConvert.DeserializeObject<Dictionary<string, object>>(token.ToString())!;
            Obfuscate(child);
            return child;
        }

        /// <summary>
        /// Determines if a field name should have its value obfuscated.
        /// Matches against exact field names (case-insensitive) and regex patterns.
        /// </summary>
        /// <param name="name">The field name to check</param>
        /// <returns>True if the field should be obfuscated, false otherwise</returns>
        private bool ShouldObfuscate(string name)
        {
            // HashSet.Contains is O(1) vs Array.Contains which is O(n)
            if (fieldsToReplace.Contains(name))
                return true;

            // Check regex patterns (unavoidably O(n) but typically small n)
            foreach (var regex in regexesToReplace)
            {
                if (regex.IsMatch(name))
                    return true;
            }

            return false;
        }

        /// <summary>
        /// Determines if a field should be completely removed from the JSON.
        /// Performs case-insensitive matching.
        /// </summary>
        /// <param name="name">The field name to check</param>
        /// <returns>True if the field should be removed, false otherwise</returns>
        private bool ShouldRemove(string name)
          => fieldNamesToRemove.Contains(name); // O(1) lookup with HashSet
    }
}

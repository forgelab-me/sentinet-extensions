using CustomMonitoringFilter.Obfuscator;
using Nevatech.Sentinet.Entities;
using Nevatech.Sentinet.Monitoring.Filters;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;

namespace CustomMonitoringFilter
{
    /// <summary>
    /// Custom monitoring filter for Sentinet that obfuscates sensitive data in monitored messages.
    /// Implements IMonitoringFilter to intercept and sanitize monitoring records before they are stored.
    /// </summary>
    public class Obfuscation : IMonitoringFilter
    {
        /// <summary>
        /// List of field names to obfuscate in JSON payloads (case-insensitive matching).
        /// </summary>
        internal static readonly string[] FieldsNameList =
        [
            "Client_secret",
            "Password",
            "Access_token",
            "Refresh_token",
            "Id_token",
            "Code_verifier",
            "Image",
            "File",
            "FileBody"
        ];

        // The fixed names, and those of the configuration of this filter
        private string[] _fields = FieldsNameList;

        /// <summary>
        /// List of regex patterns to match and obfuscate field values in payloads.
        /// </summary>
        private static readonly Regex[] FieldsNameRegexList =
        [
            new(@"(?s)(?<=BASE64"">).*?(?=<)", RegexOptions.Compiled)
        ];

        /// <summary>
        /// List of field names to completely remove from JSON payloads.
        /// Currently empty but can be configured to remove specific fields.
        /// </summary>
        private static readonly string[] FieldNameToRemoveList = [];

        /// <summary>
        /// Imports the configuration: names of fields to obfuscate besides the fixed ones,
        /// separated by commas, semicolons or new lines.
        /// </summary>
        /// <param name="configuration">What is inside the CUSTOM-FILTER element, null or empty for none</param>
        public void ImportConfiguration(string configuration)
        {
            var text = configuration ?? string.Empty;
            try
            {
                // It comes as XML: plain text, CDATA or one element for each name, only the texts count
                var texts = XElement.Parse($"<x>{text}</x>").DescendantNodes().OfType<XText>().Select(x => x.Value);
                text = string.Join('\n', texts);
            }
            catch (XmlException)
            {
                // Not XML: the text is the list
            }

            _fields = [.. FieldsNameList, .. text.Split([',', ';', '\n', '\r'],
                StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)];
        }

        /// <summary>
        /// Processes monitoring transaction properties.
        /// Currently passes through without modification.
        /// </summary>
        /// <param name="property">The monitoring property to process</param>
        /// <param name="context">The monitoring filter context</param>
        /// <param name="nextFilter">The next filter in the chain</param>
        /// <returns>A task representing the asynchronous operation</returns>
        public Task WritePropertyAsync(MonitoringTransactionProperty property, MonitoringFilterContext context, MonitoringFilterBase nextFilter)
         => nextFilter.WritePropertyAsync(property, context);

        /// <summary>
        /// Processes and obfuscates sensitive data in monitoring records.
        /// Obfuscates message content and transport headers before passing to the next filter.
        /// </summary>
        /// <param name="record">The monitoring record to process</param>
        /// <param name="context">The monitoring filter context</param>
        /// <param name="nextFilter">The next filter in the chain</param>
        /// <returns>A task representing the asynchronous operation</returns>
        public Task WriteRecordAsync(MonitoringRecord record, MonitoringFilterContext context, MonitoringFilterBase nextFilter)
        {
            try
            {
                ArgumentNullException.ThrowIfNull(record);

                // Obfuscate message payload if present
                string? mimeType = null;
                if (!string.IsNullOrEmpty(record.TransportData))
                {
                    mimeType = HeaderObfuscator.GetHeader("Content-Type", record.TransportData);
                }
                if (!string.IsNullOrEmpty(record.RecordedMessage))
                {
                    record.RecordedMessage = PayloadObfuscator.Obfuscate(
                        record.RecordedMessage,
                        mimeType,
                        _fields,
                        FieldsNameRegexList,
                        FieldNameToRemoveList
                    );
                }

                // Obfuscate transport headers (particularly Authorization header)
                if (!string.IsNullOrEmpty(record.TransportData))
                {
                    record.TransportData = HeaderObfuscator.Obfuscate(record.TransportData);
                }
            }
            catch
            {
                // A failure must not break monitoring, nor record what could not be cleaned:
                // the record is kept, without its content
                if (!string.IsNullOrEmpty(record?.RecordedMessage))
                    record.RecordedMessage = "***OBFUSCATED***";
                if (!string.IsNullOrEmpty(record?.TransportData))
                    record.TransportData = "***OBFUSCATED***";
            }

            return nextFilter.WriteRecordAsync(record, context);
        }

        /// <summary>
        /// Processes monitoring transactions.
        /// Currently passes through without modification.
        /// </summary>
        /// <param name="transaction">The monitoring transaction to process</param>
        /// <param name="context">The monitoring filter context</param>
        /// <param name="nextFilter">The next filter in the chain</param>
        /// <returns>A task representing the asynchronous operation</returns>
        public Task WriteTransactionAsync(MonitoringTransaction transaction, MonitoringFilterContext context, MonitoringFilterBase nextFilter)
            => nextFilter.WriteTransactionAsync(transaction, context);
    }
}

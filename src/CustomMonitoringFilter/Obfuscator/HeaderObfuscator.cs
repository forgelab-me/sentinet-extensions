using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace CustomMonitoringFilter.Obfuscator
{
    /// <summary>
    /// Handles obfuscation of sensitive data in HTTP headers, particularly authorization tokens.
    /// </summary>
    internal static class HeaderObfuscator
    {
        // A value that is a JWT and nothing else, after "Bearer" or alone
        private static readonly Regex JwtTokenRegex = new(
            @"^(Bearer[ \t]+)?eyJ[A-Za-z0-9\-_+/=]+\.ey[A-Za-z0-9\-_+/=]+\.[A-Za-z0-9\-_+/=]+$",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        // The headers whose value is a secret: their name and colon, then the value up to the end of the line
        private static readonly Regex SecretHeaderRegex = new(
            @"^([ \t]*(?:Authorization|Proxy-Authorization|X-Api-Key|Api-Key|Cookie|Set-Cookie)[ \t]*:[ \t]*)([^\r\n]+)",
            RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.Multiline);

        /// <summary>
        /// Obfuscates the headers that carry a secret: authorization, API keys and cookies.
        /// A JWT keeps its header and payload; a known scheme keeps its name.
        /// </summary>
        /// <param name="transportData">The HTTP transport data containing headers</param>
        /// <returns>The transport data with obfuscated secret headers</returns>
        public static string Obfuscate(string transportData)
        {
            if (string.IsNullOrEmpty(transportData))
                return transportData;

            return SecretHeaderRegex.Replace(transportData, match =>
            {
                var name = match.Groups[1].Value;
                var value = match.Groups[2].Value.Trim();
                if (value.Length == 0)
                    return match.Value;

                return name + (name.Contains("Authorization", StringComparison.OrdinalIgnoreCase)
                    ? ObfuscateAuthToken(value)
                    : "*******");
            });
        }

        /// <summary>
        /// Extracts a specific header value from HTTP transport data.
        /// </summary>
        /// <param name="headerName">The name of the header to find</param>
        /// <param name="transportData">The HTTP transport data to search</param>
        /// <returns>The header line if found, null otherwise</returns>
        public static string? GetHeader(string headerName, string transportData)
        {
            if (string.IsNullOrEmpty(transportData) || string.IsNullOrEmpty(headerName))
                return null;

            using var srTransportData = new StringReader(transportData);
            string? line;
            while ((line = srTransportData.ReadLine()) != null)
            {
                var colon = line.IndexOf(':');
                if (colon > 0 && line.AsSpan(0, colon).Trim().Equals(headerName, StringComparison.OrdinalIgnoreCase))
                {
                    return line;
                }
            }

            return null;
        }

        /// <summary>
        /// Obfuscates different types of authentication tokens.
        /// </summary>
        /// <param name="token">The authentication token to obfuscate</param>
        /// <returns>The obfuscated token</returns>
        private static string ObfuscateAuthToken(string token)
        {
            // Check if it's a JWT token and strip the signature
            if (JwtTokenRegex.IsMatch(token))
            {
                return StripSignatureFromJWTToken(token);
            }

            // A known scheme keeps its name
            foreach (var scheme in new[] { "Bearer", "Negotiate", "NTLM", "Basic" })
            {
                if (token.StartsWith(scheme + " ", StringComparison.OrdinalIgnoreCase))
                    return scheme + " *******";
            }

            // Anything else may be a key on its own: nothing of it is kept
            return "*******";
        }

        /// <summary>
        /// Strips the signature from a JWT token and replaces it with a SHA256 hash.
        /// Preserves the header and payload while obfuscating the signature.
        /// </summary>
        /// <param name="token">The JWT token to process</param>
        /// <returns>The JWT token with obfuscated signature</returns>
        private static string StripSignatureFromJWTToken(string token)
        {
            if (string.IsNullOrEmpty(token))
                return token;

            try
            {
                var parts = token.Split('.');
                if (parts.Length != 3)
                    return token;

                var signature = parts[2];
                var obfuscateSignature = $"<SHA256>{GetHashSha256(signature)}</SHA256>";

                // Replace only the signature part
                return $"{parts[0]}.{parts[1]}.{obfuscateSignature}";
            }
            catch
            {
                // Return original token if processing fails
                return token;
            }
        }

        /// <summary>
        /// Computes the SHA256 hash of a string.
        /// </summary>
        /// <param name="input">The string to hash</param>
        /// <returns>The hexadecimal representation of the SHA256 hash</returns>
        private static string GetHashSha256(string input)
        {
            var bytes = Encoding.UTF8.GetBytes(input);
            var hashBytes = SHA256.HashData(bytes);

            // Convert to hexadecimal string
            return Convert.ToHexString(hashBytes).ToLowerInvariant();
        }
    }
}

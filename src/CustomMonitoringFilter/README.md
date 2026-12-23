# CustomMonitoringFilter for Sentinet

A .NET monitoring filter extension for Nevatech Sentinet that provides configurable obfuscation of sensitive data in monitored HTTP traffic.

## Overview

This library implements `IMonitoringFilter` to intercept and sanitize sensitive information in API monitoring records before persistence. It handles authorization headers, API keys, cookies, JWT tokens, and configurable payload fields in JSON and posted forms. XML payloads are **not** obfuscated field by field: only the regex patterns apply to them.

## Features

- JWT token obfuscation preserving header and payload while hashing signatures with SHA256
- `Authorization` and `Proxy-Authorization` headers: Bearer, Basic, NTLM and Negotiate keep their name, any other value is hidden
- `X-Api-Key`, `Api-Key`, `Cookie` and `Set-Cookie` headers are hidden
- Posted forms (`application/x-www-form-urlencoded`) are obfuscated field by field
- Configurable field-level obfuscation via exact match or regex patterns
- Recursive processing of nested JSON structures and arrays
- MIME type detection and format-specific handling
- HashSet-based lookups (O(1)) and compiled regex for performance
- What cannot be read is recorded as `***OBFUSCATED***`, never as it was

## Table of Contents

- [Installation](#installation)
- [Usage](#usage)
- [Configuration](#configuration)
- [Examples](#examples)
- [Architecture](#architecture)
- [Performance](#performance)
- [Contributing](#contributing)

## Installation

### Requirements

- .NET 10.0 or later
- Nevatech Sentinet 7.0.1905 or compatible

### Dependencies

```xml
<PackageReference Include="Nevatech.Sentinet" Version="7.0.1905" />
<PackageReference Include="Newtonsoft.Json" Version="13.0.4" />
```

### Build

```bash
git clone https://github.com/forgelab-me/sentinet-extensions.git
cd sentinet-extensions
dotnet build --project src/CustomMonitoringFilter/CustomMonitoringFilter.csproj
```

## Usage

Deploy the compiled assembly to your Sentinet installation and configure the monitoring filter on the desired Virtual Service.

### Configuration via Design Mode

1. Navigate to the Virtual Service
2. Go to **Monitoring → Control → Filters**
3. Click **Add Custom Filter**
4. Enter the following details:
   - **Name**: `Obfuscation`
   - **Assembly**: `CustomMonitoringFilter`
   - **Type**: `CustomMonitoringFilter.Obfuscation`
5. Save the configuration

### Configuration via Source Mode

Add the following XML to the Virtual Service configuration:

```xml
<MONITORING-FILTERS>
    <CUSTOM-FILTER name="Obfuscation" type="CustomMonitoringFilter.Obfuscation, CustomMonitoringFilter" />
</MONITORING-FILTERS>
```

### Deployment

1. Locate your Sentinet Node installation directory
2. Create an `extensions` folder if it doesn't already exist
3. Copy `CustomMonitoringFilter.dll` into the `extensions` folder
4. Restart the Sentinet Node service to load the custom filter

## Configuration

### Your Own Fields

Give the names of the fields to obfuscate inside the `CUSTOM-FILTER` element, separated by commas, semicolons or new lines:

```xml
<MONITORING-FILTERS>
    <CUSTOM-FILTER name="Obfuscation" type="CustomMonitoringFilter.Obfuscation, CustomMonitoringFilter">token, api_key</CUSTOM-FILTER>
</MONITORING-FILTERS>
```

- They are **added** to the fixed list below, never replace it, and each virtual service can have its own
- A name matches a whole field name of a JSON payload or a posted form, whatever its case
- Header names and XML elements are not concerned

### Field-Level Obfuscation

The fields that are always obfuscated are in the `FieldsNameList` array in `Obfuscation.cs`:

```csharp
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
```

### Pattern-Based Obfuscation

Define regex patterns for dynamic field matching:

```csharp
private static readonly Regex[] FieldsNameRegexList =
[
	new(@"(?s)(?<=BASE64"">).*?(?=<)", RegexOptions.Compiled)
];
```

### Field Removal

Specify fields to remove entirely from payloads:

```csharp
private static readonly string[] FieldNameToRemoveList = 
[
	"TemporaryToken",
	"SessionId"
];
```

### What Happens to a Payload

| Payload | Result |
|---|---|
| JSON, whatever content type it was sent as | Fields are obfuscated or removed, at any depth of objects and arrays |
| Posted form | Fields are obfuscated or removed |
| XML, SOAP | Only the regex patterns apply: **a `<password>` element stays readable** |
| Plain text, HTML, no content type | Only the regex patterns apply |
| JSON that cannot be read (truncated, or nested more than 64 levels) | Recorded as `***OBFUSCATED***` |
| Any other content type (`multipart`, binary, CSV, ...) | Recorded as `***OBFUSCATED***` |

A payload that starts with `{` or `[` is read as JSON, so a plain text that starts that way is hidden too.

## Examples

### JWT Token Obfuscation

**Before:**
```
Authorization: Bearer eyJhbGciOiJIUzI1NiIsInR5cCI6IkpXVCJ9.eyJzdWIiOiIxMjM0NTY3ODkwIn0.dozjgNryP4J3jVmNHl0w5N_XgL0n3I9PlFUP0THsR8U
```

**After:**
```
Authorization: Bearer eyJhbGciOiJIUzI1NiIsInR5cCI6IkpXVCJ9.eyJzdWIiOiIxMjM0NTY3ODkwIn0.<SHA256>8f923d838b71f8a2778d598d1e5d30e4dfd7b05f27dc8f539459ffd43184fe44</SHA256>
```

### JSON Payload Obfuscation

**Before:**
```json
{
  "username": "john.doe",
  "password": "MySecretP@ss123",
  "client_secret": "abc123xyz"
}
```

**After:**
```json
{
  "username": "john.doe",
  "password": "***OBFUSCATED***",
  "client_secret": "***OBFUSCATED***"
}
```

### Basic Auth Obfuscation

**Before:**
```
Authorization: Basic dXNlcjpwYXNzd29yZA==
```

**After:**
```
Authorization: Basic *******
```

## Architecture

### Component Structure

```
CustomMonitoringFilter
├─ Obfuscation.cs              # Main filter implementation (IMonitoringFilter)
└─ Obfuscator/
   ├─ HeaderObfuscator.cs      # Authorization header processing
   ├─ PayloadObfuscator.cs     # Payload routing and orchestration
   ├─ JsonObfuscator.cs        # JSON-specific obfuscation logic
   ├─ PlaintextObfuscator.cs   # Regex-based plaintext obfuscation
   └─ MimeTypes.cs             # MIME type detection utilities
```

### Processing Flow

```
MonitoringRecord
	↓
Obfuscation.WriteRecordAsync()
	├─→ HeaderObfuscator.Obfuscate()  → Authorization headers
	└─→ PayloadObfuscator.Obfuscate()
			├─→ PlaintextObfuscator   → Regex patterns
			├─→ JsonObfuscator        → JSON fields
			├─→ ObfuscateForm         → Form fields
			└─→ (XML support future)
```

## Performance

- HashSet lookups provide O(1) field matching versus O(n) array scanning
- Compiled regex patterns for faster matching
- Single-pass processing minimizes iterations over large payloads
- Lazy evaluation performs MIME type detection only when needed
- A failure never stops monitoring: the record is kept, without its content

## Security

- JWT signatures are hashed with SHA256 to prevent replay while maintaining debuggability
- Case-insensitive matching prevents bypass through casing variations
- Recursive obfuscation handles deeply nested JSON structures
- A message that cannot be read, or a processing error, records `***OBFUSCATED***` instead of the original data
- Secrets are found by field and header name: check the list against your own APIs, and look at a few records after you deploy
- Query strings and XML fields are not obfuscated

## Testing

Run the test suite:

```bash
dotnet test
```

Test coverage includes:
- JWT token parsing and obfuscation
- JSON nested object obfuscation
- Authorization header schemes (Bearer, Basic, NTLM, Negotiate)
- MIME type detection
- Regex pattern matching
- Edge cases and error handling

## Contributing

Contributions are welcome. Please see the [main repository contributing guidelines](../../README.md#contributing).

### Code Standards

- Follow existing code style
- Add XML documentation comments
- Include unit tests for new features
- Ensure all tests pass before submitting

## License

This project is part of the Sentinet Extensions repository and is licensed under the MIT License.

See the [LICENSE](../../LICENSE) file in the repository root for full details.

## Support

For issues and questions:
- Open an [Issue](https://github.com/forgelab-me/sentinet-extensions/issues) in the main repository
- Check the [main documentation](../../README.md)

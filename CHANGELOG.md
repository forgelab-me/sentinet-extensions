# Changelog

All notable changes to this project are documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/), and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [Unreleased]

## [1.1.0] - 2026-12-23

### Added

- **DynamicMock.** A Sentinet pipeline component that answers requests from a JSON file, without calling a backend. Routes can serve a fixed body, one item of a collection or a filtered and paged list, and can depend on the request body. Dates in the data are moved to the present, so a fixed dataset never gets old. It keeps no state between calls. Needs a Sentinet Node newer than 7.0.2102, which never sends the body; run on 7.0.2323 for a `GET`, while requests with a body and answers without a body have not been run on a node yet. An example definition, a small placeholder API with users, posts, todos and a log, is in `src/DynamicMock/examples/`. `DynamicMock.dll` is attached to the releases.
- **CustomMonitoringFilter takes your own field names.** Write them inside its `CUSTOM-FILTER` element, for example `token, api_key`: they are obfuscated besides the fixed ones, in JSON payloads and posted forms. The PKCE `code_verifier` joins the fixed ones.

### Security

- **CustomMonitoringFilter hides secrets it used to leave readable.** It now also obfuscates the fields of posted forms, token fields of JSON answers, API key and cookie headers, any authorization value, and JSON in any shape. A payload it cannot read, or a processing error, is now recorded as `***OBFUSCATED***` instead of the original, so monitoring shows less for those. XML payloads are still not obfuscated. Records already stored are not changed.

## [1.0.0] - 2026-07-27

### Added

- **CustomMonitoringFilter.** A Sentinet monitoring filter that obfuscates sensitive data in HTTP traffic monitoring: JWT signature hashing, Authorization header obfuscation (Bearer, Basic, NTLM, Negotiate), configurable field-level obfuscation of JSON payloads, and regex-based pattern matching.

# Changelog

All notable changes to this project are documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/), and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [Unreleased]

### Added

- **DynamicMock.** A Sentinet pipeline component that answers requests from a JSON file, without calling a backend. Routes can serve a fixed body, one item of a collection or a filtered and paged list, and can depend on the request body. Dates in the data are moved to the present, so a fixed dataset never gets old. It keeps no state between calls, and has not been run inside a Sentinet Node yet.

## [1.0.0] - 2026-07-27

### Added

- **CustomMonitoringFilter.** A Sentinet monitoring filter that obfuscates sensitive data in HTTP traffic monitoring: JWT signature hashing, Authorization header obfuscation (Bearer, Basic, NTLM, Negotiate), configurable field-level obfuscation of JSON payloads, and regex-based pattern matching.

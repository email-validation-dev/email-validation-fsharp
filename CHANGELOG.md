# Changelog

All notable changes to the F# SDK (`EmailValidation.Sdk.FSharp`). The format follows [Keep a
Changelog](https://keepachangelog.com/en/1.1.0/) and the SDK uses [Semantic Versioning](https://semver.org/): a new
vocabulary value, option or operation is a minor release; a removed or renamed public symbol is a major one.

## [1.0.1] - 2026-12-31

### Security

- Security fixes. Please update to 1.0.1.

## [1.0.0] - 2026-12-31

The first version. For .NET 8 and .NET 10, on the C# SDK `EmailValidation.Sdk`.

### Added

- `Client`: `Validate`, `Credits`, `Usage` and `Status`, each an `Async` with optional arguments.
- `client.Bulk`: `Create` from a `BulkSource`, `Get`, `Start`, `Cancel`, `Wait`, `Results`, `ResultsStream` and
  `Download`, which resumes its partial file beside the path.
- Results as records with options, and `Status`, `Action` and `JobStatus` as unions with a case for newer words.
- `Attempt.run`: a call's failure as a `Result` in place of an exception.
- `Webhooks`: `Verify`, which gives the event as a union, and `Sign` (the Standard Webhooks scheme).
- `Vocabulary`: the API's words as lists.
- The error, transport and constant types of the C# SDK, under this SDK's own namespace.
- `Bulk.Create` sends an `Idempotency-Key`, the same on every attempt of one call, so a list sent again after a lost
  answer makes one job and is charged once. It is retried after a network failure or a timeout, and after a `409` with
  `Retry-After` (the first upload is still being stored). `idempotencyKey` sets your own key, for a program that may
  run twice.

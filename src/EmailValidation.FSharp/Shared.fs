namespace EmailValidation.FSharp

// The types this SDK shares with the C# SDK, under its own namespace: `open EmailValidation.FSharp` is all a program needs.

/// Every failure of a call: `Status` (0 when no answer arrived), `Code`, `RequestId` and `RetryAfter`.
type EmailValidationException = EmailValidation.EmailValidationException

type InvalidRequestException = EmailValidation.InvalidRequestException
type AuthenticationException = EmailValidation.AuthenticationException
type InsufficientCreditsException = EmailValidation.InsufficientCreditsException
type PermissionDeniedException = EmailValidation.PermissionDeniedException
type NotFoundException = EmailValidation.NotFoundException
type ConflictException = EmailValidation.ConflictException
type RateLimitException = EmailValidation.RateLimitException
type ServiceUnavailableException = EmailValidation.ServiceUnavailableException
type ServerException = EmailValidation.ServerException
type ConnectionException = EmailValidation.ConnectionException
type WebhookVerificationException = EmailValidation.WebhookVerificationException

/// The reasons of a result, as constants to match on.
type Reason = EmailValidation.Reason

/// The mail providers of a result, as constants to match on.
type SmtpProvider = EmailValidation.SmtpProvider

/// The codes of an error, as constants to match on.
type ErrorCode = EmailValidation.ErrorCode

/// Your own HTTP client, and the built-in one on `System.Net.Http.HttpClient`.
type IEmailValidationTransport = EmailValidation.IEmailValidationTransport

type HttpClientTransport = EmailValidation.HttpClientTransport
type TransportRequest = EmailValidation.TransportRequest
type TransportResponse = EmailValidation.TransportResponse

/// What a transport raises for a request without an answer.
type TransportException = EmailValidation.TransportException

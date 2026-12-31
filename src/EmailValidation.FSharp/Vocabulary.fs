namespace EmailValidation.FSharp

open System.Text.Json
open System.Text.Json.Serialization
open EmailValidation

/// Writes a case as the API's word for it, and reads it back.
[<AbstractClass>]
type internal WordConverter<'T>(ofWord: string -> 'T, word: 'T -> string) =
    inherit JsonConverter<'T>()

    override _.Read(reader, _, _) = ofWord (reader.GetString())
    override _.Write(writer: Utf8JsonWriter, value, _) = writer.WriteStringValue(word value)

/// The outcome of a check.
[<RequireQualifiedAccess; JsonConverter(typeof<StatusConverter>)>]
type Status =
    | Valid
    | Invalid
    | CatchAll
    | Unknown
    | Disposable
    /// A word newer than this SDK, as the API sent it.
    | Other of string

    /// The API's word.
    member this.Word =
        match this with
        | Valid -> "valid"
        | Invalid -> "invalid"
        | CatchAll -> "catch_all"
        | Unknown -> "unknown"
        | Disposable -> "disposable"
        | Other word -> word

    static member OfWord(word: string) =
        match word with
        | "valid" -> Valid
        | "invalid" -> Invalid
        | "catch_all" -> CatchAll
        | "unknown" -> Unknown
        | "disposable" -> Disposable
        | word -> Other word

    override this.ToString() = this.Word

and internal StatusConverter() =
    inherit WordConverter<Status>(Status.OfWord, _.Word)

/// What to do with the address.
[<RequireQualifiedAccess; JsonConverter(typeof<ActionConverter>)>]
type Action =
    | Send
    | SendWithCaution
    | Remove
    | RetryLater
    /// A word newer than this SDK, as the API sent it.
    | Other of string

    /// The API's word.
    member this.Word =
        match this with
        | Send -> "send"
        | SendWithCaution -> "send_with_caution"
        | Remove -> "remove"
        | RetryLater -> "retry_later"
        | Other word -> word

    static member OfWord(word: string) =
        match word with
        | "send" -> Send
        | "send_with_caution" -> SendWithCaution
        | "remove" -> Remove
        | "retry_later" -> RetryLater
        | word -> Other word

    override this.ToString() = this.Word

and internal ActionConverter() =
    inherit WordConverter<Action>(Action.OfWord, _.Word)

/// Where a bulk job is.
[<RequireQualifiedAccess; JsonConverter(typeof<JobStatusConverter>)>]
type JobStatus =
    | Analyzing
    | Ready
    | Queued
    | Running
    | Cancelling
    | Finalizing
    | Completed
    | Failed
    | Cancelled
    | Expired
    /// A word newer than this SDK, as the API sent it.
    | Other of string

    /// The API's word.
    member this.Word =
        match this with
        | Analyzing -> "analyzing"
        | Ready -> "ready"
        | Queued -> "queued"
        | Running -> "running"
        | Cancelling -> "cancelling"
        | Finalizing -> "finalizing"
        | Completed -> "completed"
        | Failed -> "failed"
        | Cancelled -> "cancelled"
        | Expired -> "expired"
        | Other word -> word

    static member OfWord(word: string) =
        match word with
        | "analyzing" -> Analyzing
        | "ready" -> Ready
        | "queued" -> Queued
        | "running" -> Running
        | "cancelling" -> Cancelling
        | "finalizing" -> Finalizing
        | "completed" -> Completed
        | "failed" -> Failed
        | "cancelled" -> Cancelled
        | "expired" -> Expired
        | word -> Other word

    override this.ToString() = this.Word

and internal JobStatusConverter() =
    inherit WordConverter<JobStatus>(JobStatus.OfWord, _.Word)

/// The API's words as lists, and its addresses. Reasons and providers are texts: match on the constants of
/// `Reason` and `SmtpProvider`.
[<RequireQualifiedAccess>]
module Vocabulary =
    [<Literal>]
    let DefaultBaseUrl = "https://api.email-validation.org"

    /// Keeps the data in the EU.
    [<Literal>]
    let EuBaseUrl = "https://api-eu.email-validation.org"

    /// Addresses here are free and answer with the reason in their local part.
    [<Literal>]
    let SandboxDomain = "sandbox.email-validation.org"

    let statuses = [ Status.Valid; Status.Invalid; Status.CatchAll; Status.Unknown; Status.Disposable ]

    let actions = [ Action.Send; Action.SendWithCaution; Action.Remove; Action.RetryLater ]

    let jobStatuses =
        [ JobStatus.Analyzing
          JobStatus.Ready
          JobStatus.Queued
          JobStatus.Running
          JobStatus.Cancelling
          JobStatus.Finalizing
          JobStatus.Completed
          JobStatus.Failed
          JobStatus.Cancelled
          JobStatus.Expired ]

    /// The states a bulk job ends in.
    let endedJobStatuses = [ JobStatus.Completed; JobStatus.Failed; JobStatus.Cancelled; JobStatus.Expired ]

    let reasons = List.ofSeq EmailValidationConstants.Reasons
    let smtpProviders = List.ofSeq EmailValidationConstants.SmtpProviders
    let errorCodes = List.ofSeq EmailValidationConstants.ErrorCodes
    let clientErrorCodes = List.ofSeq EmailValidationConstants.ClientErrorCodes
    let webhookEvents = List.ofSeq EmailValidationConstants.WebhookEvents

    /// The status and the action of a reason; None for a word newer than this SDK.
    let ofReason (reason: string) =
        match EmailValidationConstants.ReasonInfo.TryGetValue reason with
        | true, info -> Some(Status.OfWord info.Status, Action.OfWord info.Action)
        | _ -> None

    /// The test address that answers with this reason.
    let sandboxAddress (reason: string) = EmailValidationConstants.SandboxAddress reason

namespace EmailValidation.FSharp

open System
open System.Collections.Generic
open System.Text.Json
open EmailValidation

/// A bulk job's end, as its webhook tells it.
type BulkEvent =
    { JobId: string
      Status: JobStatus
      TotalRows: int64 option
      UniqueEmails: int64 option
      Processed: int64
      CreditsCharged: int64
      Counts: Map<string, int64>
      ErrorCode: string option }

/// What a delivery says.
[<RequireQualifiedAccess>]
type WebhookData =
    | BulkCompleted of BulkEvent
    | BulkFailed of BulkEvent
    | CreditsLow of balance: int64 * threshold: int64
    | CreditsExpiring of credits: int64 * expiresAt: string
    /// "Send test" in the dashboard.
    | Test of endpointId: string
    /// An event newer than this SDK, or one without the data its type has: see `Raw`.
    | Other

/// A genuine delivery.
type WebhookEvent =
    { Type: string
      Timestamp: string
      Data: WebhookData
      /// The `data` as it came.
      Raw: JsonElement }

/// Webhook deliveries (the Standard Webhooks scheme).
[<AbstractClass; Sealed>]
type Webhooks =

    static member private Event(event: EmailValidation.WebhookEvent) =
        let bulk () =
            let d = event.GetBulkData()

            { JobId = Model.word d.JobId
              Status = JobStatus.OfWord(Model.word d.Status)
              TotalRows = Option.ofNullable d.TotalRows
              UniqueEmails = Option.ofNullable d.UniqueEmails
              Processed = d.Processed
              CreditsCharged = d.CreditsCharged
              Counts = Model.counts d.Counts
              ErrorCode = Option.ofObj d.ErrorCode }

        let data =
            try
                match event.Type with
                | WebhookEventType.BulkCompleted -> WebhookData.BulkCompleted(bulk ())
                | WebhookEventType.BulkFailed -> WebhookData.BulkFailed(bulk ())
                | WebhookEventType.CreditsLow ->
                    let d = event.GetCreditsLowData()
                    WebhookData.CreditsLow(d.Balance, d.Threshold)
                | WebhookEventType.CreditsExpiring ->
                    let d = event.GetCreditsExpiringData()
                    WebhookData.CreditsExpiring(d.Credits, Model.word d.ExpiresAt)
                | WebhookEventType.WebhookTest -> WebhookData.Test(Model.word (event.GetWebhookTestData().EndpointId))
                | _ -> WebhookData.Other
            with
            | :? InvalidOperationException
            | :? JsonException -> WebhookData.Other

        { Type = Model.word event.Type
          Timestamp = Model.word event.Timestamp
          Data = data
          Raw = event.Data }

    /// Checks that a delivery is genuine and recent, and gives its event; raises a `WebhookVerificationException` when it
    /// is not to be trusted. A delivery that is sent again keeps its `webhook-id`: use it to handle each event once, and
    /// answer with a 2xx quickly. `payload`: the body exactly as it came. `headers`: names in any case; a name can come
    /// several times. `tolerance`: how far the timestamp may be from `now` (5 minutes).
    static member Verify
        (payload: byte[], headers: seq<string * string>, secret: string, ?tolerance: TimeSpan, ?now: DateTimeOffset)
        =
        let lists = headers |> Seq.map (fun (name, value) -> KeyValuePair(name, [| value |]))

        EmailValidation.Webhooks.Verify<string[]>(
            ReadOnlySpan payload,
            lists,
            secret,
            Option.toNullable tolerance,
            Option.toNullable now
        )
        |> Webhooks.Event

    /// The same for a body that is a text already.
    static member Verify
        (payload: string, headers: seq<string * string>, secret: string, ?tolerance: TimeSpan, ?now: DateTimeOffset)
        =
        Webhooks.Verify(Text.Encoding.UTF8.GetBytes payload, headers, secret, ?tolerance = tolerance, ?now = now)

    /// The `webhook-signature` of a delivery (v1,<base64>), to test your endpoint.
    static member Sign(messageId: string, timestamp: int64, payload: string, secret: string) =
        EmailValidation.Webhooks.Sign(messageId, timestamp, payload, secret)

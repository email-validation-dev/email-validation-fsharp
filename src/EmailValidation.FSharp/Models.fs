namespace EmailValidation.FSharp

open System.Collections.Generic
open System.Text.Json
open System.Text.Json.Serialization

// Records with the API's fields in its order. A fact the API did not find out, or did not send, is None. Written as JSON
// they have the API's own names. Times are its ISO 8601 texts.

/// The result of one check.
type ValidationResult =
    { [<JsonPropertyName("email")>]
      Email: string
      [<JsonPropertyName("status")>]
      Status: Status
      /// A constant of `Reason`, or a newer word.
      [<JsonPropertyName("reason")>]
      Reason: string
      [<JsonPropertyName("action")>]
      Action: Action
      [<JsonPropertyName("account")>]
      Account: string option
      [<JsonPropertyName("domain")>]
      Domain: string option
      [<JsonPropertyName("did_you_mean")>]
      DidYouMean: string option
      [<JsonPropertyName("free_email")>]
      FreeEmail: bool option
      [<JsonPropertyName("role_account")>]
      RoleAccount: bool option
      [<JsonPropertyName("disposable")>]
      Disposable: bool option
      [<JsonPropertyName("catch_all_domain")>]
      CatchAllDomain: bool option
      [<JsonPropertyName("mx_found")>]
      MxFound: bool option
      [<JsonPropertyName("mx_record")>]
      MxRecord: string option
      [<JsonPropertyName("smtp_provider")>]
      SmtpProvider: string option
      [<JsonPropertyName("domain_age_days")>]
      DomainAgeDays: int64 option
      [<JsonPropertyName("processed_at")>]
      ProcessedAt: string
      [<JsonPropertyName("credits_used")>]
      CreditsUsed: int64
      [<JsonPropertyName("request_id")>]
      RequestId: string }

type CreditLot =
    { [<JsonPropertyName("remaining")>]
      Remaining: int64
      [<JsonPropertyName("expires_at")>]
      ExpiresAt: string }

/// The account's credits.
type Credits =
    { [<JsonPropertyName("balance")>]
      Balance: int64
      [<JsonPropertyName("debt")>]
      Debt: int64
      [<JsonPropertyName("pending")>]
      Pending: int64
      [<JsonPropertyName("lots")>]
      Lots: CreditLot list }

/// Credits by the status of the checks.
type StatusCounts =
    { [<JsonPropertyName("valid")>]
      Valid: int64
      [<JsonPropertyName("invalid")>]
      Invalid: int64
      [<JsonPropertyName("catch_all")>]
      CatchAll: int64
      [<JsonPropertyName("unknown")>]
      Unknown: int64
      [<JsonPropertyName("disposable")>]
      Disposable: int64 }

type UsageTotals =
    { [<JsonPropertyName("credits_used")>]
      CreditsUsed: int64
      [<JsonPropertyName("by_status")>]
      ByStatus: StatusCounts }

type UsageDay =
    { [<JsonPropertyName("date")>]
      Date: string
      [<JsonPropertyName("credits_used")>]
      CreditsUsed: int64
      [<JsonPropertyName("by_status")>]
      ByStatus: StatusCounts }

type UsageKey =
    { [<JsonPropertyName("key_id")>]
      KeyId: string
      [<JsonPropertyName("name")>]
      Name: string option
      [<JsonPropertyName("last4")>]
      Last4: string option
      [<JsonPropertyName("credits_used")>]
      CreditsUsed: int64 }

/// The rows of a usage answer: one for each day, or one for each API key.
[<RequireQualifiedAccess; JsonConverter(typeof<UsageItemsConverter>)>]
type UsageItems =
    | Days of UsageDay list
    | Keys of UsageKey list

and internal UsageItemsConverter() =
    inherit JsonConverter<UsageItems>()

    override _.Read(reader, _, options) =
        use rows = JsonDocument.ParseValue(&reader)
        let isKey = rows.RootElement.EnumerateArray() |> Seq.exists (fun row -> row.TryGetProperty("key_id") |> fst)

        if isKey then
            UsageItems.Keys(rows.RootElement.Deserialize<UsageKey list> options)
        else
            UsageItems.Days(rows.RootElement.Deserialize<UsageDay list> options)

    override _.Write(writer, value, options) =
        match value with
        | UsageItems.Days days -> JsonSerializer.Serialize(writer, days, options)
        | UsageItems.Keys keys -> JsonSerializer.Serialize(writer, keys, options)

/// Credits used.
type Usage =
    { [<JsonPropertyName("from")>]
      From: string
      [<JsonPropertyName("to")>]
      To: string
      /// "day" or "key".
      [<JsonPropertyName("group_by")>]
      GroupBy: string
      [<JsonPropertyName("totals")>]
      Totals: UsageTotals
      [<JsonPropertyName("items")>]
      Items: UsageItems }

/// A bulk job.
type BulkJob =
    { [<JsonPropertyName("id")>]
      Id: string
      [<JsonPropertyName("status")>]
      Status: JobStatus
      [<JsonPropertyName("filename")>]
      Filename: string option
      [<JsonPropertyName("total_rows")>]
      TotalRows: int64 option
      [<JsonPropertyName("unique_emails")>]
      UniqueEmails: int64 option
      [<JsonPropertyName("duplicates")>]
      Duplicates: int64 option
      [<JsonPropertyName("syntax_invalid")>]
      SyntaxInvalid: int64 option
      [<JsonPropertyName("local_answered")>]
      LocalAnswered: int64 option
      [<JsonPropertyName("processed")>]
      Processed: int64
      [<JsonPropertyName("credits_reserved")>]
      CreditsReserved: int64
      [<JsonPropertyName("credits_charged")>]
      CreditsCharged: int64
      /// Checked addresses by the word of their status.
      [<JsonPropertyName("counts")>]
      Counts: Map<string, int64>
      [<JsonPropertyName("error_code")>]
      ErrorCode: string option
      [<JsonPropertyName("webhook_endpoint_id")>]
      WebhookEndpointId: string option
      [<JsonPropertyName("created_at")>]
      CreatedAt: string
      [<JsonPropertyName("started_at")>]
      StartedAt: string option
      [<JsonPropertyName("finished_at")>]
      FinishedAt: string option
      [<JsonPropertyName("expires_at")>]
      ExpiresAt: string }

    /// Whether the job has ended: completed, failed, cancelled or expired.
    [<JsonIgnore>]
    member this.Ended = List.contains this.Status Vocabulary.endedJobStatuses

/// The service and each of its parts: "operational", "degraded" or "outage".
type ServiceComponents =
    { [<JsonPropertyName("website")>]
      Website: string
      [<JsonPropertyName("api")>]
      Api: string
      [<JsonPropertyName("bulk")>]
      Bulk: string
      [<JsonPropertyName("sign_in")>]
      SignIn: string
      [<JsonPropertyName("payments")>]
      Payments: string
      [<JsonPropertyName("support")>]
      Support: string }

/// Whether the service is working.
type ServiceStatus =
    { [<JsonPropertyName("status")>]
      Status: string
      [<JsonPropertyName("components")>]
      Components: ServiceComponents
      [<JsonPropertyName("updated_at")>]
      UpdatedAt: string }

/// From the C# SDK's classes, where a field that the answer left out is null.
module internal Model =
    let word (text: string) = if isNull text then "" else text

    let private items (all: seq<'T>) = if isNull all then Seq.empty else all

    let private byStatus (given: EmailValidation.StatusCounts) =
        let c = if isNull given then EmailValidation.StatusCounts() else given

        { Valid = c.Valid
          Invalid = c.Invalid
          CatchAll = c.CatchAll
          Unknown = c.Unknown
          Disposable = c.Disposable }

    let counts (all: IReadOnlyDictionary<string, int64>) =
        items all |> Seq.map (|KeyValue|) |> Map.ofSeq

    let result (r: EmailValidation.ValidationResult) =
        { Email = word r.Email
          Status = Status.OfWord(word r.Status)
          Reason = word r.Reason
          Action = Action.OfWord(word r.Action)
          Account = Option.ofObj r.Account
          Domain = Option.ofObj r.Domain
          DidYouMean = Option.ofObj r.DidYouMean
          FreeEmail = Option.ofNullable r.FreeEmail
          RoleAccount = Option.ofNullable r.RoleAccount
          Disposable = Option.ofNullable r.Disposable
          CatchAllDomain = Option.ofNullable r.CatchAllDomain
          MxFound = Option.ofNullable r.MxFound
          MxRecord = Option.ofObj r.MxRecord
          SmtpProvider = Option.ofObj r.SmtpProvider
          DomainAgeDays = Option.ofNullable r.DomainAgeDays
          ProcessedAt = word r.ProcessedAt
          CreditsUsed = r.CreditsUsed
          RequestId = word r.RequestId }

    let credits (c: EmailValidation.Credits) =
        { Balance = c.Balance
          Debt = c.Debt
          Pending = c.Pending
          Lots = [ for lot in items c.Lots -> { Remaining = lot.Remaining; ExpiresAt = word lot.ExpiresAt } ] }

    let usage (u: EmailValidation.UsageResponse) =
        { From = word u.From
          To = word u.To
          GroupBy = word u.GroupBy
          Totals = { CreditsUsed = u.Totals.CreditsUsed; ByStatus = byStatus u.Totals.ByStatus }
          Items =
            if u.GroupBy = EmailValidation.UsageGroupBy.Key then
                UsageItems.Keys
                    [ for k in items u.Keys ->
                          { KeyId = word k.KeyId
                            Name = Option.ofObj k.Name
                            Last4 = Option.ofObj k.Last4
                            CreditsUsed = k.CreditsUsed } ]
            else
                UsageItems.Days
                    [ for d in items u.Days ->
                          { Date = word d.Date
                            CreditsUsed = d.CreditsUsed
                            ByStatus = byStatus d.ByStatus } ] }

    let job (j: EmailValidation.BulkJob) =
        { Id = word j.Id
          Status = JobStatus.OfWord(word j.Status)
          Filename = Option.ofObj j.Filename
          TotalRows = Option.ofNullable j.TotalRows
          UniqueEmails = Option.ofNullable j.UniqueEmails
          Duplicates = Option.ofNullable j.Duplicates
          SyntaxInvalid = Option.ofNullable j.SyntaxInvalid
          LocalAnswered = Option.ofNullable j.LocalAnswered
          Processed = j.Processed
          CreditsReserved = j.CreditsReserved
          CreditsCharged = j.CreditsCharged
          Counts = counts j.Counts
          ErrorCode = Option.ofObj j.ErrorCode
          WebhookEndpointId = Option.ofObj j.WebhookEndpointId
          CreatedAt = word j.CreatedAt
          StartedAt = Option.ofObj j.StartedAt
          FinishedAt = Option.ofObj j.FinishedAt
          ExpiresAt = word j.ExpiresAt }

    let status (s: EmailValidation.ServiceStatus) =
        let c = if isNull s.Components then EmailValidation.ServiceComponents() else s.Components

        { Status = word s.Status
          Components =
            { Website = word c.Website
              Api = word c.Api
              Bulk = word c.Bulk
              SignIn = word c.SignIn
              Payments = word c.Payments
              Support = word c.Support }
          UpdatedAt = word s.UpdatedAt }

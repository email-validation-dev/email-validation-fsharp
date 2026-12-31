namespace EmailValidation.FSharp

open System
open System.IO
open System.Runtime.ExceptionServices
open System.Runtime.InteropServices
open System.Threading
open System.Threading.Tasks
open EmailValidation
open EmailValidation.FSharp

/// The addresses of a bulk job.
[<RequireQualifiedAccess>]
type BulkSource =
    /// Up to 100,000 addresses.
    | Emails of seq<string>
    /// The content of a file.
    | Text of string
    | Bytes of byte[]
    | Stream of Stream
    /// The path of a file, up to 100 MB.
    | File of path: string

/// The rows of the results.
[<RequireQualifiedAccess>]
type ResultsFilter =
    | All
    /// One status or more.
    | Only of Status list

/// The columns of the results.
[<RequireQualifiedAccess>]
type ResultsColumns =
    | Original
    | EmailOnly

/// The rows of a usage answer.
[<RequireQualifiedAccess>]
type UsageGroup =
    | Day
    | Key

/// Sends every request as this SDK, through the transport.
type internal NamedTransport(inner: IEmailValidationTransport) =
    static let agent =
        $"email-validation-fsharp/1.0.1 (email-validation-dotnet/{EmailValidationClient.SdkVersion}; "
        + $"{RuntimeInformation.FrameworkDescription})"

    interface IEmailValidationTransport with
        member _.SendAsync(request, token) =
            let headers = Collections.Generic.Dictionary(request.Headers, StringComparer.OrdinalIgnoreCase)
            headers["user-agent"] <- agent

            let named =
                TransportRequest(
                    request.Method,
                    request.Url,
                    headers,
                    request.Body,
                    request.Timeout,
                    request.StreamResponse,
                    request.OnProgress
                )

            inner.SendAsync(named, token)

module internal Call =
    /// A task as an async that is cancelled with it and raises the task's own exception.
    let run (start: CancellationToken -> Task<'A>) (read: 'A -> 'B) : Async<'B> =
        async {
            let! token = Async.CancellationToken

            let! outcome =
                async {
                    try
                        let! answer = start token |> Async.AwaitTask
                        return Ok answer
                    with
                    | :? AggregateException as e when e.InnerExceptions.Count = 1 -> return Error e.InnerException
                    | e -> return Error e
                }

            match outcome with
            | Ok answer -> return read answer
            | Error(:? OperationCanceledException as e) when token.IsCancellationRequested ->
                return! Async.FromContinuations(fun (_, _, cancelled) -> cancelled e)
            | Error e ->
                ExceptionDispatchInfo.Capture(e).Throw()
                return read Unchecked.defaultof<'A>
        }

    let request (timeout: TimeSpan option) = RequestOptions(RequestTimeout = Option.toNullable timeout)

/// Bulk jobs: `client.Bulk`.
[<Sealed>]
type Bulk internal (jobs: BulkJobs) =

    let results filter columns escapeFormulas range requestTimeout =
        BulkResultsOptions(
            Filter =
                (match filter with
                 | None -> Nullable()
                 | Some ResultsFilter.All -> Nullable BulkResultsFilter.All
                 | Some(ResultsFilter.Only statuses) ->
                     Nullable(BulkResultsFilter.Of [| for status: Status in statuses -> status.Word |])),
            Columns =
                (match columns with
                 | None -> null
                 | Some ResultsColumns.Original -> BulkResultColumns.Original
                 | Some ResultsColumns.EmailOnly -> BulkResultColumns.EmailOnly),
            EscapeFormulas = Option.toNullable escapeFormulas,
            Range = Option.toObj range,
            RequestTimeout = Option.toNullable requestTimeout
        )

    /// Creates a job, which is analyzed first. Sent with an `Idempotency-Key`, the same on every attempt of one run of this
    /// call, so a retry after a lost answer makes no second job. A call that still ends in a `ConnectionException`, or is
    /// cancelled, may have created the job: call it again with the same `idempotencyKey` of your own, or look under Bulk lists
    /// in the dashboard first.
    ///
    /// `contentType` of a file: "text/csv" (the default), or "text/plain" with one address per line. `column`: the header or
    /// the number, from 1, of the column with the addresses. `start = false`: the job waits in `Ready` until you start it.
    /// `idempotencyKey`: your own key for this list (1 to 255 visible ASCII characters, no personal data), the same each time
    /// you send that list; a new random one for each run unless you set it.
    member _.Create
        (
            source: BulkSource,
            ?contentType: string,
            ?column: string,
            ?hasHeader: bool,
            ?start: bool,
            ?webhookEndpointId: string,
            ?idempotencyKey: string,
            ?requestTimeout: TimeSpan
        ) : Async<BulkJob> =
        let kind = defaultArg contentType BulkContentType.Csv

        let create (token: CancellationToken) =
            task {
                let options =
                    BulkCreateOptions(
                        Column = (column |> Option.map BulkColumn.FromName |> Option.toNullable),
                        HasHeader = Option.toNullable hasHeader,
                        Start = Option.toNullable start,
                        WebhookEndpointId = Option.toObj webhookEndpointId,
                        IdempotencyKey = Option.toObj idempotencyKey,
                        RequestTimeout = Option.toNullable requestTimeout
                    )

                match source with
                | BulkSource.Emails emails -> return! jobs.CreateAsync(emails, options, token)
                | BulkSource.Text text -> return! jobs.CreateAsync(BulkFile.FromText(text, kind), options, token)
                | BulkSource.Bytes bytes ->
                    return! jobs.CreateAsync(BulkFile.FromBytes(ReadOnlyMemory bytes, kind), options, token)
                | BulkSource.Stream stream ->
                    let! file = BulkFile.FromStreamAsync(stream, kind, token)
                    return! jobs.CreateAsync(file, options, token)
                | BulkSource.File path ->
                    let! file = BulkFile.FromPathAsync(path, kind, token)
                    return! jobs.CreateAsync(file, options, token)
            }

        Call.run create Model.job

    /// The job as it is now.
    member _.Get(jobId: string, ?requestTimeout: TimeSpan) : Async<BulkJob> =
        Call.run (fun token -> jobs.GetAsync(jobId, Call.request requestTimeout, token)) Model.job

    /// Starts a job that is `Ready`; its credits are held now.
    member _.Start(jobId: string, ?requestTimeout: TimeSpan) : Async<BulkJob> =
        Call.run (fun token -> jobs.StartAsync(jobId, Call.request requestTimeout, token)) Model.job

    /// Cancels a job; the credits it held and did not use are free again.
    member _.Cancel(jobId: string, ?requestTimeout: TimeSpan) : Async<BulkJob> =
        Call.run (fun token -> jobs.CancelAsync(jobId, Call.request requestTimeout, token)) Model.job

    /// Looks at the job every `interval` (5 s, at least 1 s) until it has ended, or waits in `Ready` with an `ErrorCode`: it
    /// could not start and will not go on by itself. A job created with `start = false` stays `Ready`: start it first.
    /// Raises a `ConnectionException` with the code "timeout" when it would wait past `timeout` (no limit unless you set it).
    member _.Wait
        (jobId: string, ?interval: TimeSpan, ?timeout: TimeSpan, ?onProgress: BulkJob -> unit, ?requestTimeout: TimeSpan)
        : Async<BulkJob> =
        let options =
            BulkWaitOptions(
                Interval = Option.toNullable interval,
                Timeout = Option.toNullable timeout,
                OnProgress =
                    (match onProgress with
                     | Some tell -> Action<EmailValidation.BulkJob>(Model.job >> tell)
                     | None -> null),
                RequestTimeout = Option.toNullable requestTimeout
            )

        Call.run (fun token -> jobs.WaitAsync(jobId, options, token)) Model.job

    /// The results as the bytes of a CSV file (UTF-8), all in memory. For a large list use `Download`.
    /// `escapeFormulas = false`: cells that a spreadsheet would run as a formula stay as they are. `range`: such as
    /// "bytes=0-1048575". Where the API answers a range with the whole file, an `InvalidRequestException` says:
    /// This download cannot be fetched in parts: use Filter "all" (or valid, invalid or unknown alone with
    /// EscapeFormulas false) and Columns "original" with a Range.
    member _.Results
        (
            jobId: string,
            ?filter: ResultsFilter,
            ?columns: ResultsColumns,
            ?escapeFormulas: bool,
            ?range: string,
            ?requestTimeout: TimeSpan
        ) : Async<byte[]> =
        Call.run
            (fun token ->
                jobs.ResultsAsync(jobId, results filter columns escapeFormulas range requestTimeout, token))
            id

    /// The results as a stream to read as it comes. Dispose of it.
    member _.ResultsStream
        (
            jobId: string,
            ?filter: ResultsFilter,
            ?columns: ResultsColumns,
            ?escapeFormulas: bool,
            ?range: string,
            ?requestTimeout: TimeSpan
        ) : Async<Stream> =
        Call.run
            (fun token ->
                jobs.ResultsStreamAsync(jobId, results filter columns escapeFormulas range requestTimeout, token))
            id

    /// Writes the results into a file without holding them in memory, and gives its size. A file at the path is replaced
    /// only once the new one is complete, and the next call goes on where this one stopped, where the API can serve parts
    /// (`resume = false` starts over). Run one download per path at a time.
    member _.Download
        (
            jobId: string,
            path: string,
            ?filter: ResultsFilter,
            ?columns: ResultsColumns,
            ?escapeFormulas: bool,
            ?resume: bool,
            ?requestTimeout: TimeSpan
        ) : Async<int64> =
        Call.run
            (fun token ->
                jobs.DownloadResultsAsync(
                    jobId,
                    path,
                    results filter columns escapeFormulas None requestTimeout,
                    defaultArg resume true,
                    token
                ))
            id

/// A client of the email-validation.org API. Make one and share it: it is safe to use from many threads.
///
/// `baseUrl`: `Vocabulary.EuBaseUrl` keeps the data in the EU. `timeout`: for each attempt (30 s). `maxRetries`: tries after
/// the first one (2). `maxRetryWait`: the longest wait before a retry it accepts (10 s). `transport`: your own HTTP client.
/// The key is a secret: keep it on the server.
[<Sealed>]
type Client
    (
        apiKey: string,
        ?baseUrl: string,
        ?timeout: TimeSpan,
        ?maxRetries: int,
        ?maxRetryWait: TimeSpan,
        ?transport: IEmailValidationTransport,
        ?timeProvider: TimeProvider
    ) =

    let owned, inner =
        match transport with
        | Some given -> None, given
        | None ->
            let made = new HttpClientTransport()
            Some made, made :> IEmailValidationTransport

    let api =
        new EmailValidationClient(
            apiKey,
            EmailValidationClientOptions(
                BaseUrl = defaultArg baseUrl Vocabulary.DefaultBaseUrl,
                Timeout = defaultArg timeout (TimeSpan.FromSeconds 30.),
                MaxRetries = defaultArg maxRetries 2,
                MaxRetryWait = defaultArg maxRetryWait (TimeSpan.FromSeconds 10.),
                Transport = NamedTransport inner,
                TimeProvider = Option.toObj timeProvider
            )
        )

    /// Bulk jobs.
    member val Bulk = Bulk api.Bulk

    /// Checks one address, sent in the body of a POST and never in a URL. `ipAddress`: the one the person gave you the
    /// address from. `timeoutSeconds`: whole seconds the API may spend, 5 to 15 (its own default is 10). `fresh = true`: check
    /// again instead of reusing a recent result. `requestTimeout`, which every call takes: in place of the client's timeout.
    member _.Validate
        (email: string, ?ipAddress: string, ?timeoutSeconds: int, ?fresh: bool, ?requestTimeout: TimeSpan)
        : Async<ValidationResult> =
        let options =
            ValidateOptions(
                IpAddress = Option.toObj ipAddress,
                TimeoutSeconds = Option.toNullable timeoutSeconds,
                Fresh = Option.toNullable fresh,
                RequestTimeout = Option.toNullable requestTimeout
            )

        Call.run (fun token -> api.ValidateAsync(email, options, token)) Model.result

    /// The account's credits.
    member _.Credits(?requestTimeout: TimeSpan) : Async<Credits> =
        Call.run (fun token -> api.CreditsAsync(Call.request requestTimeout, token)) Model.credits

    /// Credits used from the first day to the last, by day (the default) or by API key.
    member _.Usage
        (?fromDay: DateOnly, ?toDay: DateOnly, ?groupBy: UsageGroup, ?requestTimeout: TimeSpan)
        : Async<Usage> =
        let options =
            UsageOptions(
                From = Option.toNullable fromDay,
                To = Option.toNullable toDay,
                GroupBy =
                    (match groupBy with
                     | None -> null
                     | Some UsageGroup.Day -> UsageGroupBy.Day
                     | Some UsageGroup.Key -> UsageGroupBy.Key),
                RequestTimeout = Option.toNullable requestTimeout
            )

        Call.run (fun token -> api.UsageAsync(options, token)) Model.usage

    /// Whether the service is working; costs nothing.
    member _.Status(?requestTimeout: TimeSpan) : Async<ServiceStatus> =
        Call.run (fun token -> api.StatusAsync(Call.request requestTimeout, token)) Model.status

    override _.ToString() = "Client(" + api.BaseUrl + ")"

    interface IDisposable with
        member _.Dispose() =
            api.Dispose()
            owned |> Option.iter _.Dispose()

/// Calls that give their failure as a value.
[<RequireQualifiedAccess>]
module Attempt =
    /// The answer, or the API's or the connection's error; a wrong argument and a cancelled call are not caught.
    let run (call: Async<'T>) : Async<Result<'T, EmailValidationException>> =
        async {
            try
                let! answer = call
                return Ok answer
            with :? EmailValidationException as e ->
                return Error e
        }

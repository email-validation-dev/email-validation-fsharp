# email-validation.org F# SDK

Official F# client for the [email-validation.org](https://email-validation.org) API: validate single addresses, read
credits, usage and service status, run bulk jobs (upload, wait, results, download with resume) and verify webhook
signatures. Calls are `Async` values, results are records with options, and statuses, actions and webhook events are
unions you can match on. For .NET 8 and .NET 10 (tested on .NET 10).

It is a layer over our C# SDK, the NuGet package `EmailValidation.Sdk`, which does the requests, the retries and the
signatures. That package and `FSharp.Core` are all it needs.

Documentation: https://email-validation.org/docs/sdks/fsharp/

## Install

```text
dotnet add package EmailValidation.Sdk.FSharp
```

## Quick start

```fsharp
open System
open EmailValidation.FSharp

let client = new Client(Environment.GetEnvironmentVariable "EV_API_KEY")

async {
    let! result = client.Validate "accepted@sandbox.email-validation.org"
    printfn $"{result.Status} {result.Reason} {result.Action}" // valid accepted send
}
|> Async.RunSynchronously
```

Every result has one of five statuses: `Valid`, `Invalid`, `CatchAll`, `Unknown` or `Disposable`. Addresses at
`sandbox.email-validation.org` are free and answer with the reason in their local part (`Vocabulary.sandboxAddress`).

Keep the API key on your server: read it from the environment, never from source code others can read.

## Client options

```fsharp
let client =
    new Client(
        Environment.GetEnvironmentVariable "EV_API_KEY",
        baseUrl = Vocabulary.EuBaseUrl,           // default Vocabulary.DefaultBaseUrl
        timeout = TimeSpan.FromSeconds 30.,       // for each attempt
        maxRetries = 2,                           // retries after the first attempt
        maxRetryWait = TimeSpan.FromSeconds 10.   // the longest wait before a retry it accepts
    )
```

- `baseUrl`: `https://api.email-validation.org`, or `Vocabulary.EuBaseUrl` (`https://api-eu.email-validation.org`) for EU
  data residency: the same API, with addresses validated and stored in the EU. Only `https://` (plain `http://` to
  `localhost`, `127.0.0.1` or `[::1]` for local testing).
- `timeout` (default 30 s) bounds each attempt. A JSON call (validate, credits, a job's status, ...) must finish
  within it: connecting, sending and reading the whole answer. A file upload or a results download is a transfer: it
  fails only when no byte has moved for that long, so a slow but steady transfer is never cut.
- `maxRetries` (default 2) and `maxRetryWait` (default 10 s): see "Retries, timeouts and cancellation".
- `transport`: your own HTTP layer (see "Bring your own HTTP client"). `timeProvider`: another clock, for tests.

The client is safe to share between threads: build it once, and dispose of it when your program ends. A missing or
malformed key, a base URL that is not allowed or a timeout that is not positive is an `ArgumentException`.

## Validate an address

```fsharp
async {
    let! result =
        client.Validate(
            "accepted@sandbox.email-validation.org",
            ipAddress = "203.0.113.7", // the sign-up's IP
            timeoutSeconds = 10,       // what the API may spend (5 to 15)
            fresh = false              // true: check again instead of reusing a recent result
        )

    match result.Action, result.DidYouMean with
    | (Action.Send | Action.SendWithCaution), _ -> printfn "accept"
    | Action.Remove, Some other -> printfn $"refuse: {result.Reason}, did you mean {other}?"
    | Action.Remove, None -> printfn $"refuse: {result.Reason}"
    | (Action.RetryLater | Action.Other _), _ -> printfn "no answer for now: accept, and check again later"
}
|> Async.RunSynchronously
```

The address is always sent in a POST body, never in a URL. `timeoutSeconds` is the time the API may spend; keep the
client's own `timeout` a few seconds above it. A fact the check did not find out is `None`. A word newer than this SDK is
the case `Other`, with the word as the API sent it. Reasons and providers are texts: match them with the constants of
`Reason` and `SmtpProvider`. `JsonSerializer.Serialize` writes a result with the API's own field names.

## Credits, usage and status

```fsharp
async {
    let! credits = client.Credits()
    printfn $"{credits.Balance}"

    let! october = client.Usage(fromDay = DateOnly(2026, 10, 1), toDay = DateOnly(2026, 10, 31))
    let! byKey = client.Usage(groupBy = UsageGroup.Key)

    for usage in [ october; byKey ] do
        match usage.Items with
        | UsageItems.Days days -> days |> List.iter (fun day -> printfn $"{day.Date} {day.CreditsUsed}")
        | UsageItems.Keys keys -> keys |> List.iter (fun key -> printfn $"{key.KeyId} {key.CreditsUsed}")

    let! service = client.Status()
    printfn $"{service.Status}" // operational, degraded or outage
}
|> Async.RunSynchronously
```

## Bulk jobs

```fsharp
// create from a list (sent as JSON)
async {
    let addresses = [ "accepted@sandbox.email-validation.org"; "catch_all@sandbox.email-validation.org" ]
    let! job = client.Bulk.Create(BulkSource.Emails addresses)
    let! finished = client.Bulk.Wait(job.Id, onProgress = fun job -> printfn $"{job.Status} {job.Processed}")

    if finished.Status = JobStatus.Completed then
        // all rows, to a file, resumable: mail only the rows whose ev_action is "send"
        let! size = client.Bulk.Download(finished.Id, "results.csv")
        printfn $"{size} bytes"
    else
        // failed, cancelled or expired; or still Ready: it could not start, e.g. insufficient_credits
        // (buy credits, then client.Bulk.Start finished.Id)
        let code = defaultArg finished.ErrorCode "-"
        failwith $"job {finished.Id}: {finished.Status} ({code})"
}
|> Async.RunSynchronously
```

Each block creates one job: copy one of them, not several (every create is a new job, and a job that starts uses
credits). Or from a file (`BulkSource.File` with its path, or `Text`, `Bytes` or `Stream` with its content), reviewed
before it starts:

```fsharp
async {
    let! created = client.Bulk.Create(BulkSource.File "customers.csv", column = "email", start = false)

    // the job is analyzed first, and a start before it is ready answers 409: ask until it is ready
    let rec whenReady (job: BulkJob) (looks: int) =
        async {
            if job.Status = JobStatus.Analyzing && looks > 0 then
                do! Async.Sleep 5000
                let! now = client.Bulk.Get job.Id
                return! whenReady now (looks - 1)
            else
                return job
        }

    let! job = whenReady created 120

    if job.Status <> JobStatus.Ready then
        failwith $"not ready: {job.Status}" // still analyzing, or failed

    printfn $"{job.Id}: {job.UniqueEmails} addresses to check"
}
|> Async.RunSynchronously
```

Stop here and look at the number: nothing has started, and nothing is charged yet. Starting a list of your own spends
credits, at most one for each address counted. To start it, use the id printed above:

```fsharp
async {
    let jobId = "job_3Fv8QpL2xM7nC1rT9kW4yB" // the id printed above
    let! _ = client.Bulk.Start jobId

    let! finished =
        client.Bulk.Wait(jobId, timeout = TimeSpan.FromHours 1., onProgress = fun job -> printfn $"{job.Processed}")

    if finished.Status = JobStatus.Completed then
        // to a file, streamed, resumable: the best way for a large list
        let! size = client.Bulk.Download(finished.Id, "results.csv")
        printfn $"{size} bytes"
}
|> Async.RunSynchronously
```

`Results` gives the whole file as bytes and `ResultsStream` a stream to read as it comes, both with a filter, the columns
or a range:

```fsharp
async {
    let byStatus = ResultsFilter.Only [ Status.Valid; Status.CatchAll ]
    let! bytes = client.Bulk.Results(jobId, filter = byStatus, columns = ResultsColumns.EmailOnly)
    printfn $"{bytes.Length} bytes"

    use! rows = client.Bulk.ResultsStream jobId
    use reader = new IO.StreamReader(rows)
    printfn $"{reader.ReadLine()}"

    let! firstMegabyte = client.Bulk.Results(jobId, range = "bytes=0-1048575")
    printfn $"{firstMegabyte.Length} bytes"
}
|> Async.RunSynchronously
```

A job created with `start = false` is analyzed first and then waits in `Ready`: call `Start` once it is `Ready` (a start
while it is still `Analyzing` answers `409`), then `Wait`, and check the job's `Status` before downloading. `Wait` also
returns a job that waits in `Ready` with an `ErrorCode` (its start was refused).

`Download` writes into `<path>.<job id>.<shape>.part` beside your file (`<shape>` names the filter, the columns and
the formula escaping of the request) and moves it onto the path once complete, replacing what was there (a symbolic
link's target is replaced, and the file keeps its permission bits). A failed or cancelled download leaves the path as it
was, and the next call continues the partial file where the API can serve parts (the original columns with every row, or
`Valid`, `Invalid` or `Unknown` alone with `escapeFormulas = false`); `resume = false` starts it over, which is also the
way out if a call keeps failing because the partial download does not match the result file. Run one download per path at
a time; leftover `*.part` files beside the path can be deleted. A `range` that the API answers with the whole file
(`200`) is refused with an `InvalidRequestException`, its body unread.

The partial file is never opened through a link: a symbolic link, directory or other non-file at its name is an
`IOException` before any request and is left there. A new partial file is readable only by its owner, and so is a new
file at the path.

## Handle errors

Every failure of a call is an `EmailValidationException` with `Status` (0 when no answer arrived), `Code`, `RequestId`
and `RetryAfter` (whole seconds). Match on the type or the code, never on the message.

```fsharp
async {
    try
        let! result = client.Validate "accepted@sandbox.email-validation.org"
        printfn $"{result.Status}"
    with
    | :? InsufficientCreditsException -> printfn "Buy credits; nothing was charged."
    | :? RateLimitException as e when e.RetryAfter.HasValue -> printfn $"Retry in {e.RetryAfter.Value} seconds."
    | :? ConnectionException as e -> printfn $"No answer: {e.Code}" // connection_error or timeout
    | :? EmailValidationException as e -> printfn $"{e.Code} {e.RequestId}: {e.Message}"
}
|> Async.RunSynchronously
```

Or have the failure as a value: `Attempt.run` turns any call into an `Async<Result<_, EmailValidationException>>`.

```fsharp
async {
    match! client.Validate "accepted@sandbox.email-validation.org" |> Attempt.run with
    | Ok result -> printfn $"{result.Status}"
    | Error e when e.Code = ErrorCode.KeyDailyCap -> printfn "The key's daily cap is used."
    | Error e -> printfn $"{e.Code}"
}
|> Async.RunSynchronously
```

Types: `InvalidRequestException` (400, 411, 413 and other 4xx, a malformed job id before any request),
`AuthenticationException` (401), `InsufficientCreditsException` (402), `PermissionDeniedException` (403),
`NotFoundException` (404), `ConflictException` (409), `RateLimitException` (429), `ServiceUnavailableException` (503),
`ServerException` (500, other 5xx, a redirect), `ConnectionException` (no answer) and `EmailValidationException`
itself (an answer that is not what the API sends). A wrong argument, such as an empty results filter, is an
`ArgumentException` before any request, and `Attempt.run` does not catch it. A file that cannot be read or written is an
`IOException`.

## Retries, timeouts and cancellation

- The API's `429` and `503` answers are never charged, so they are retried for every call (except `key_daily_cap`, which
  resets the next day), after their `Retry-After` (seconds or an HTTP date) or else a backoff with jitter (0.25 to 0.5 s,
  then 0.5 to 1 s, doubling up to 4 to 8 s), at most `maxRetries` times and only when the wait is at most `maxRetryWait`.
- A `429` or `503` of something in between (a proxy, a gateway) does not say whether the API got the request: after it
  only a read, and a list with its `Idempotency-Key`, are sent again. A check sent twice could be charged twice.
- Results are taken only from an answer that says `text/csv`. A web page in its place (a company proxy, the sign-in page
  of a hotel network) is an error that names the status and the type, and an older results file stays as it was. A
  transport of your own has to pass the answer's `Content-Type` on: without it, results are refused.
- A call that got no answer (network failure or timeout) is retried only when it is a GET or `Bulk.Create`. A
  validate, a bulk start or cancel may already have been charged or applied, so it is never sent twice.
- Nothing else is retried (other 4xx, 500, 502, 504). A results stream or download is never retried once a byte has
  reached you or the file.
- `Bulk.Create` sends an `Idempotency-Key`, the same on every attempt of one call, so a list whose answer was lost is
  sent again and still makes one job, charged once. That key is random and ends with the call. **If your program may
  run twice** (a cron job, a queue, a restart), pass your own `idempotencyKey`, the same for the same list, such as
  the SHA-256 of the file: within 24 hours the API answers with the first job, also when that one failed or was
  canceled. The API does not compare the content: another list of the same size under the same key gets the first job.
  The same key with another size, type or option is a `ConflictException`. A conflict with a `Retry-After` means the
  first upload is still being stored: look for its job before you send the list without that key.
- A bulk upload that still ends in a timeout, connection error or cancellation may have created the job (and, unless
  `start` was `false`, charged it). Call it again with the same key of your own; without one, look first under **Bulk
  lists** in the dashboard (`/app/bulk/`, where an API job is an "Untitled list" with its upload time). A webhook
  cannot tell you: an API job sends
  `bulk.completed` or `bulk.failed` only to the endpoint passed as `webhookEndpointId`, and only when it ends.
- Every call takes `requestTimeout`, in place of the client's `timeout`.
- An `Async` sends nothing before it runs, and each run of it is a new request: do not run a `Validate` twice, nor
  a `Bulk.Create` without a key of your own.
- Cancellation is the `Async`'s own: cancel the token it runs with, and the request or the wait stops at once and nothing
  is retried after it.

```fsharp
use stop = new Threading.CancellationTokenSource(TimeSpan.FromSeconds 20.)
let credits = Async.RunSynchronously(client.Credits(requestTimeout = TimeSpan.FromSeconds 5.), cancellationToken = stop.Token)
printfn $"{credits.Balance}"
```

## Verify webhooks

```fsharp
open Microsoft.AspNetCore.Http

/// The raw body, at most 1 MB; None when it is longer.
let readBody (stream: IO.Stream) =
    task {
        use copy = new IO.MemoryStream()
        let buffer = Array.zeroCreate<byte> 65536
        let more = ref true

        while more.Value && copy.Length <= 1_048_576L do
            let! read = stream.ReadAsync(buffer, 0, buffer.Length)
            copy.Write(buffer, 0, read)
            more.Value <- read > 0

        return if copy.Length > 1_048_576L then None else Some(copy.ToArray())
    }

// for ASP.NET Core, and so for Giraffe and Falco: read the body before anything else does
let handle (context: HttpContext) =
    task {
        let headers =
            [ for header in context.Request.Headers do
                  for value in header.Value do
                      header.Key, value ]

        match! readBody context.Request.Body with
        | None -> context.Response.StatusCode <- 413
        | Some body ->
            try
                let event = Webhooks.Verify(body, headers, Environment.GetEnvironmentVariable "EV_WEBHOOK_SECRET")

                match event.Data with
                | WebhookData.BulkCompleted job
                | WebhookData.BulkFailed job -> printfn $"{job.JobId} is {job.Status}"
                | WebhookData.CreditsLow(balance, _) -> printfn $"{balance} credits left"
                | _ -> () // "Send test" in the dashboard, or a newer event

                context.Response.StatusCode <- 204
            with :? WebhookVerificationException ->
                context.Response.StatusCode <- 400 // not a genuine delivery
    }
```

A failed check raises a `WebhookVerificationException` with a fixed message. The timestamp may be at most `tolerance`
(an argument, 5 minutes) from now. Retries reuse the `webhook-id` header: deduplicate on it, and answer 2xx quickly.
`Webhooks.Sign` signs a body to test your endpoint locally.

## Constants

```fsharp
printfn $"{Vocabulary.statuses}"                      // [valid; invalid; catch_all; unknown; disposable]
printfn $"{Vocabulary.ofReason Reason.NoMailbox}"     // Some((invalid, remove))
printfn $"{Vocabulary.sandboxAddress Reason.CatchAll}" // catch_all@sandbox.email-validation.org
```

Also `actions`, `reasons`, `smtpProviders`, `jobStatuses`, `endedJobStatuses`, `errorCodes`, `clientErrorCodes` and
`webhookEvents`, and `DefaultBaseUrl`, `EuBaseUrl` and `SandboxDomain`.

## Bring your own HTTP client

A transport is an `IEmailValidationTransport`: one method, from a request to a response. Raise a `TransportException` for
a request without an answer.

```fsharp
open System.Net
open System.Net.Http
open System.Threading.Tasks

// your own HttpClient (proxy, TLS): it must not follow redirects
let http = new HttpClient(new SocketsHttpHandler(AllowAutoRedirect = false, Proxy = WebProxy "http://proxy.internal:3128"))
http.Timeout <- Threading.Timeout.InfiniteTimeSpan // the SDK has its own
let proxied = new Client(Environment.GetEnvironmentVariable "EV_API_KEY", transport = new HttpClientTransport(http))

// a transport for your tests, which sends nothing
let nothing =
    { new IEmailValidationTransport with
        member _.SendAsync(_, _) =
            Task.FromResult(new TransportResponse(200, [], Text.Encoding.UTF8.GetBytes """{"balance":5}""")) }

let test = new Client("test", transport = nothing)
printfn $"{(test.Credits() |> Async.RunSynchronously).Balance}" // 5
```

The SDK enforces its timeouts around any transport and does its own retries. A transport of your own must never follow
redirects (the key must not travel to another host), never retry by itself, send every non-GET request on a fresh
connection that is not reused, and close a connection whose answer it did not read to the end.

## Take it out again

Remove the calls, then the package (`dotnet remove package EmailValidation.Sdk.FSharp`), then the two environment
variables. Delete the API key in the dashboard, and the webhook endpoint if you made one. The SDK keeps nothing else:
leftover `*.part` files lie beside the paths you downloaded to.

## Privacy

The API key travels only in the `Authorization` header: never in a URL, a log line, an error message, or the text form
of the client. Checked addresses and file contents are never in an error of the SDK. The SDK writes nothing to stdout or
stderr and has no telemetry.

## Licence

MIT, see LICENSE.

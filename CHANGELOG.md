# Changelog

All notable changes to the Game Service are documented here.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/),
and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [Unreleased]

## [0.9.2] - 2026-12-23

### Changed

- CI: the pull request's checks and the release on a merge to `main` are the platform's own, one for every process —
  the organization's `.github`, called by its commit.
- CI: on the shared pipelines **2.0.0** — a pull request to `main` checks the version its merge would release; a
  release runs its gate with a token that only reads, stops on a version tagged on another commit, one not above the
  last or one whose release before never ran, and on a run again of its own commit finishes one cut short (only a
  missing page is made).

### Security

- **The workflows call every action by its commit**, not by a tag its author could move to other code, its version in
  a comment; Dependabot proposes the next one by a pull request (`.github/dependabot.yml`).
- **No long-lived token in the pipelines:** the platform's packages are read with the run's own token, not a personal
  access token kept as a secret.
- **The image carries the attestation of its build** (`actions/attest`, a provenance the release signs with the run's
  own identity, kept by GitHub): that the image is this workflow's build of this commit —
  `gh attestation verify oci://<the image>@<its digest> --owner turn-based-game-platform`.

### Dependencies

- **Platform.Shared 1.41.0** (breaking), past 1.39.2: the C# style comes with the shared checks — a namespace
  file-scoped and every statement's body in braces are errors, `var` and a primary constructor are suggested — where
  `.editorconfig` held it so far; a vulnerable package, transitive ones too, fails the restore — its settings are in
  `Directory.Packages.props`, as a restore reads none of a package's — and the shared checks hold them and
  `.editorconfig` to the platform's text. The code is the same.
- The build image `sdk:10.0.405-resolute` at the digest it was rebuilt under: the same SDK, the base system's updates.

## [0.9.1] - 2026-12-19

### Security

- **On the .NET security servicing release 10.0.16** (from 10.0.15; CVE-2026-128145, a denial of service): the
  platform's libraries 1.39.2, the .NET packages and the EF tool 10.0.16, the SDK 10.0.405, the runtime image
  `aspnet:10.0.16`, by digest.

### Changed

- **The image holds its own platform's files alone:** restored and published for the platform it is built for
  (`-a $TARGETARCH`), so a package's native files for any other platform stay out.
- The pull request's checks run with a token that reads the repository and nothing else.

## [0.9.0] - 2026-12-08

### Changed

- **A session's answer names its values' types:** its status, origin and end, a seat's standing, and a status
  transition's statuses and kind are the service's own enumerations in the API document, where they were strings — a
  client's generated type lists their values; every member of a session, a seat, a turn and a transition is required, as
  the service always writes it (a null where there is no value). The JSON is the same.
- **A battleship board is read once per shot:** the opponent's ship cells were gathered anew for every shot shown in a
  player's view, and twice for a shot; now once for each.

### Fixed

- **A game keeps its seats in turn order after a reload:** a session read from the database handed the game its players
  in the order of their seats' keys, not their turn order, and the two keys of a session, made within one millisecond,
  could sort either way — a reversi game reloaded so swapped its colours, Black's moves refused as White's. The seats
  are now read in turn order wherever the order counts: what the game is handed, the views, the events and the answers.

### Dependencies

- **Platform.Shared 1.39.1** (1.39.0 breaking), past 1.38.1: the service's spans and metrics go to the receiver its
  environment names (`Telemetry:Endpoint`) — a request a trace of its steps: its outgoing calls, its database commands,
  the messages it sends and consumes; a probe and a background poll none — and its metrics: the runtime's, the
  requests', the database's, the bus's. Its own reference to OpenTelemetry's hosting package goes: the libraries bring
  it. A client gone while the service answers it with an error is a closed request (499), no longer two Errors and a
  request line "responded 500".
- **TurnBasedGame.Contracts 1.4.0**, past 1.3.0: every event described; the events are the same.
- **Platform.Shared 1.38.1** (1.37.0 breaking), past 1.36.0: the API document says what every route is and does — each
  operation named (`GetMySessions`, `MakeTurn`, …) and described from the service's own comments, under the tag
  `Sessions`; each value of a route, a query and a body described, the lists' bounds stated; every record described,
  member by member, an enumeration with its values; each refusal naming its codes — the session's (`GameSession.NotFound`,
  `GameSession.NotYourTurn`, …), the games' rules (`TicTacToe.CellOccupied`, `Battleship.WrongFleet`, …) and the
  platform's concurrent change (`General.ConcurrencyConflict`); who may call each — in the platform's one form, which its
  test holds. Its page is Scalar at `/scalar/v1`, sending nothing outward, where it was Swagger UI at `/swagger`; a
  readiness check's status is the platform's type — what `/ready` writes is the same.
- **Platform.Shared 1.36.0**, past 1.35.0: the keys the service makes sort in the order it made them, within one
  millisecond too, so "my games" and the admin registry, read by key, keep the order the games were created in; a
  database failure no longer writes EF Core's own lines at Error — the host's line of the failure, with its stack, is
  the one; the HTTP client factory writes from Warning, so fetching the identity provider's signing keys no longer
  leaves its lines at Information.

## [0.8.0] - 2026-12-02

### Changed

- **A command that succeeds answers 204, not 200 with no body:** a setup, a turn, a force-finish and a rollback; a read
  answers 200 with its body, as before.
- **The API document names every answer:** each route's success by its type and each refusal as the platform's problem —
  the route's own (404, 409, 422) and the platform's (400, 401, 403, 413, 415, 429, 503); a rollback's `targetStepNumber`
  carries its lowest step. It is published, with the page that reads it, where the deployment sets
  `Diagnostics:ApiDocument` — it was in Development alone; an exception's stack reaches its error answer only where
  `Diagnostics:StackTraces` is set.
- **The environment file and the Seq sink are what the deployment says, in any environment:** the environment file is
  read when it exists (it was required in Production) — a deployment without it stops at the first key it misses,
  naming it; the logs go to Seq when the environment names the sink, its address then an absolute http or https one (it
  was required in Production).
- **A number sent in quotes is refused:** a body's number given as a string (a rollback's `"targetStepNumber": "1"`) is a
  400 `Request.InvalidJson` under its field; it was read as the number.
- **The admin registry is read by page down to 100 000 rows:** a deeper page (`page × pageSize`) is a 400
  `Validation.PageTooDeep` under `page`.

### Fixed

- **The session answers a stranger as the routes do:** a setup on someone else's session is the session's
  `GameSession.NotFound` in the domain too — it was a `GameSession.NotParticipant` (a 403) there, which the handlers'
  own check kept from ever reaching a caller; that error is gone.
- **An invite whose inviter is its invitee is refused, not retried:** its session seated one player twice, which the
  database refused at the save, so the message went down the retry ladder into the error queue. The domain refuses it
  (`Proposal.PlayerSeatedTwice`), logged and consumed as any refused proposal.

### Dependencies

- Bumped `TurnBasedGame.Contracts` to **1.3.0**: one event of the identity service added, which this service does not
  consume.
- Bumped `Platform.Shared.*` to **1.33.1**: the request log writes only the levels `Logging:LogLevel` lets through — at
  the default of Information a probe that answers is no longer written — and a start on an empty database logs no failed
  command of the migrations.
- Bumped `Platform.Shared.*` to **1.34.0** (breaking): an endpoint's answer typed (`ToResponse`), the API document naming
  every answer and published by setting, a number strictly a number, a registry read by page down to 100 000 rows, the
  cache's eviction always in the pipeline. A test reads the document whole (`ApiDocumentChecks`). The commit `/version`
  reports is read by the SDK's own Source Link: the repository's step that asked git for it is gone, and a test holds the
  stamp.

## [0.7.1] - 2026-11-29

### Fixed

- **The database holds a session's journals to their session** (foreign keys on the turns and the status
  transitions, kept apart from the session): an entry of no session was refused only by the code that wrote it. The
  schema's one migration is made anew.

### Dependencies

- Bumped `Platform.Shared.*` to **1.33.0** (a line per consumed message; an expired token refused after 30 seconds)
  and `TurnBasedGame.Contracts` to **1.2.0** (the identity service's new events, which this service does not consume),
  past 1.31.0, whose new package (a backend-for-frontend's) this service does not use. The tests assert an error answer — its status, its error code and its trace id — with the platform's helper
  (`ShouldBeProblemAsync`, `ShouldAllBeProblemsAsync`) in place of a copy of their own and hand-written reads of the
  body: a status alone passes on a route that does not exist, and a list of answers is named whole.

## [0.7.0] - 2026-11-27

### Security

- **A turn's journal keeps the game's reading of a move, never the client's payload:** before, the payload went into
  the journal as it came, so whatever a client put beside a move was stored for good. Now a move or a setup carrying a
  field beyond its game's contract, or leaving out a coordinate (which read as zero), is refused with 422 under the
  game's `InvalidMove` or `InvalidSetup`; the stub game, which has no moves, refuses one with 422
  `Stub.InvalidAction` instead of passing the turn; and a request's body is at most 64 KB (the platform's default,
  which was Kestrel's own, about 28.6 MB) — no route of this service takes more.

### Added

- **A release page on GitHub for every version:** the main pipeline publishes it after the tag — the version's section of this changelog, the image by digest and the changes since the version before. A version without a section here stops the run before anything is published.
- **The platform's shared checks hold every project** (`Platform.Shared.Build`, a global package reference): the .NET
  analyzers as errors, the banned APIs (the clock read directly among them), the reference checks between the layers,
  the audit of vulnerable packages. Every pull request is read by gitleaks too: secrets and the platform's text rules,
  over its commits.

### Changed

- **A caller whose token names no account is refused** (`Platform.Shared.*` **1.29.0**): a subject that is no id, or
  the empty one, is a 401 `General.Unauthorized` on every route that reads the caller.
- **"Not found" is one answer, and it reveals nothing:** a session that is missing and one that is not the caller's
  answer the same 404 `GameSession.NotFound` on reads and commands alike. A read answered the generic `General.NotFound`,
  and a turn or a setup on someone else's session a 403 `GameSession.NotParticipant`, which told a stranger that the game
  exists.
- **A game's refusal keeps its own kind:** what a game's rules refuse (a move, a setup, an option) stays a 422; what its
  state cannot take now is a 409 — `Battleship.NotReady`, a game's `NoSetup`, a session whose stored config cannot be
  played from (`TicTacToe.MissingConfig`, `Battleship.InvalidConfig` / `Reversi.InvalidConfig` at play). Every refusal
  was rewritten to a 422 before. The games' codes and end reasons are constants of each game's contract
  (`<Game>Errors`, `<Game>EndReasons`, `GameEndReasons`); no code is built from a prefix any more.
- **The time is the service's clock** (`TimeProvider`): a session's creation, every turn and transition journaled, and
  its end are taken from the registered clock, not read by each entity — a test fixes the time it checks.
- **The probes are logged at Debug** (`Platform.Shared.*` **1.29.0**): a container's health check asks twice a minute.
- The invite consumer lives in the infrastructure: the application layer refers to no broker and no event contract; the
  consumer saves its own context, and the session repository is no unit of work. Reversi's board limits are constants.
- **A Tic-Tac-Toe board is 3 to 10 cells a side** (`TicTacToeProcessor.MinBoardSize`, `MaxBoardSize`): any positive size
  was taken before — below three it is no game, and a board of a thousand a side would have been journaled whole on
  every turn. A proposal outside the limits is refused with `TicTacToe.InvalidConfig`.

### Fixed

- **A game proposal no game takes is refused, not swapped:** a proposal that was not a JSON object, or whose `gameType`
  was not a string, made a stub game; options that could not be read took the defaults; a size the game cannot be played
  on was stored and failed at the first setup or move; an unknown game made the consumer throw — retries, then the error
  queue. Now none of them creates a game: the refusal is logged (`ProposalRefused`, a Warning naming the invite and the
  code — `Proposal.Malformed`, `Proposal.UnknownGame`, the game's own `InvalidConfig` or `PlayerCount`) and the message
  is consumed. A board size is checked when the game is created.
- **An admin reading the history of a session that does not exist got an empty one;** it is a 404
  `GameSession.NotFound`.
- **A session's journals asked the database, row by row, whether an entry was new** (8 queries on three turns and a
  rollback); they are written from what the context tracks, with no query.
- **A player could be shown the board from before the last turn for up to five minutes** (`Platform.Shared.*`
  **1.30.0**): a read that asked the database just before a turn committed put the old session back into the cache
  after the turn had evicted it, and a move made on that board was refused as not the player's turn (409). The
  platform's read-through no longer caches what a write replaced while it read.

### Dependencies

- Bumped `Platform.Shared.*` to **1.30.0** (the cache's read-through fix), past 1.29.0 and 1.28.0 (the request body
  limit). From 1.29.0: the caller's id read by the platform
  (`RequireUserId`), a route closed unless it says otherwise (every route of this service already required a signed-in
  caller — `RouteAccessTests` holds the open ones to the probes and every admin route to the admin policy), the session
  read through the platform's cache (`GetOrSetAsync`; no shape version raised by hand — the key is `game:session:{id}`;
  its policy tested on the run's Redis), `xmin` and the audit columns mapped by the platform (the schema is the same — no
  migration). The tests take the fake clock of `Microsoft.Extensions.TimeProvider.Testing` **10.11.0**.
- **One .NET SDK, pinned by `global.json`** (10.0.404), locally, in CI and in the image: the runner image also carries
  a newer SDK, which `dotnet` took without the file — its analyzers differ from the ones a developer runs.

## [0.6.0] - 2026-11-21

### Added

- **Docker learns that the service is ready, not only started:** the image's health check runs the service itself with
  `--healthcheck`, which asks the running process's `/ready` on the loopback and exits 0 or 1 without starting
  (`Platform.Shared.*` **1.27.0**; the image has no shell, so the check is the service) — every 5 seconds in its first
  minute, every 30 seconds after. `docker compose up --wait` and `depends_on: service_healthy` wait for it.

### Dependencies

- Bumped `Platform.Shared.*` to **1.27.0** (the readiness probe), past 1.26.0 (the object storage, which this service
  does not use).
- CI: the main pipeline's Docker actions move to the versions that run on Node.js 24 (`docker/setup-buildx-action@v4`,
  `docker/login-action@v4`, `docker/build-push-action@v7`); the earlier ones ran on Node.js 20, which GitHub's runners
  deprecated.

## [0.5.0] - 2026-11-20

### Added

- The service image: a two-stage `Dockerfile` — built in the .NET SDK image, run on the chiseled ASP.NET Core 10.0.15
  runtime (no shell, a non-root user), both base images pinned by digest; the package-feed token is a BuildKit secret
  that never lands in a layer.
- The main pipeline: a merge to `main` runs the gate again, pushes the image to GHCR (tags: the version and
  `sha-<commit>`) and puts the annotated tag `vX.Y.Z`, naming the image digest, on the merge commit; a version already
  tagged stops the run, so every merge to `main` carries a new version.

### Changed

- **A deployment's environment comes from its environment file** (`Platform.Shared.*` **1.25.0**): the service reads `/run/secrets/environment.json` over `appsettings.json` as its last configuration layer, and in Production it does not start without it. `appsettings.json` keeps only the behaviour — the log levels, the retry ladder, the token audience, the console log: the database, Redis, the broker, the identity provider and Seq left it with their `localhost` defaults, so a deployment that forgets one stops at start, naming the key, instead of reaching for `localhost`. The local stack gives the same keys as environment variables.
- **A missing connection string is named at start:** the committed `ConnectionStrings:Default` was an empty string, which passed the service's own check, and without the database's address the service failed later in the driver, at its first migration, naming nothing. The database registration now reads the key itself and refuses a missing or empty one by its name.
- **The logs go to Seq when the environment names it:** in Production `Serilog:WriteTo:Seq:Args:serverUrl` is required, elsewhere optional — the tests no longer ship their logs to a local Seq.
- **The identity provider's address decides whether its metadata needs https:** `Auth:RequireHttpsMetadata` is gone — an `Auth:Authority` on https is reached over https only, plain http is accepted only for a local one.
- **Redis is read from `ConnectionStrings:redis` only** (the name the local stack gives it); `Redis:ConnectionString` is gone.

### Security

- **Each package is restored from one source only** (`packageSourceMapping` in `nuget.config`): `Platform.Shared.*`
  from the platform's feed, `TurnBasedGame.*` from the product's, everything else from nuget.org — the image's build
  too. NuGet took a package from whichever source answered first, so the same id and version published on nuget.org
  could have reached a build (the warning NU1507 said so).

### Dependencies

- Moved the .NET packages to the security servicing release **10.0.15** (from 10.0.13), the local `dotnet-ef` tool with them.
- Bumped `Platform.Shared.*` to **1.23.1** (its own .NET packages on 10.0.15; nothing changes here), then **1.25.0** (the environment file; the database and Redis read by their registrations; https from the identity provider's address; Seq required in Production).

## [0.4.0] - 2026-11-09

### Added

- **An admin ends a game with a verdict.** `POST /admin/sessions/{id}/force-finish` takes an optional body `{ endKind, winnerId }`: no body (or `Aborted`) ends the game without a result as before, `Draw` ends it equal (everyone `Drew`, reason `AdminDraw`), `Decided` awards the win to `winnerId` (the others `Lost`, reason `AdminAward`). An inconsistent verdict is a 400 on `winnerId` (a decided game without a winner, a winner on a draw or an abort), an unknown `endKind` a 400 on `endKind`.
- **An admin outcome must name each participant exactly once.** `GameSession.ForceFinish` with an explicit outcome rejects one that misses, repeats or adds a player — `GameSession.InvalidOutcome` (422), so awarding the win to someone not seated is refused instead of silently ignored.

### Changed

- **Explicit nulls on every channel** (`Platform.Shared.*` **1.10.0**): HTTP responses, bus messages, the session cache and the per-player views write a null property as `"field": null` instead of omitting it. Readers are unaffected.
- **One error contract for the frontend** (`Platform.Shared.*` **1.11.0**): a validation error is a list of `{ field, code, message, params }` under the request's own field names — **breaking for a client that parsed the old `errors` dictionary**. A request that cannot be bound is a 400 naming the field, and every error status answers with a problem body carrying `errorCode` + `traceId`, including 401, 403 and an unknown route.
- **The platform request pipeline:** request validation runs in the shared `ValidationBehavior` (the local copy is gone), and the error middleware runs first, so a failure in authentication answers with a problem body, not an empty 500.
- **The turn action is typed:** `action` in `POST /sessions/{id}/turns` is an enum (`EndTurn`, `Finish`, `Move`), so the contract and the OpenAPI schema name its values. An unknown name or a number is a 400 `Request.InvalidJson` on `action` (it was a hand-built 400 in the old error shape).
- **Consumer retries, configured** (`Messaging:Retry`: 1 s, 5 s, 15 s): the invite consumer retries a transient failure and consumes through the transactional inbox/outbox, so `GameSessionStarted` leaves only when the new session commits (it used to reach the broker before the commit).
- **Redis is only a cache** (`Platform.Shared.*` **1.14.0**): while Redis is down a session is read from the database, and `/ready` reports Redis `degraded` with the service still ready. `/ready` also reports the outbox (`degraded` once an event has waited longer than `Messaging:Outbox:MaxAge`, 1 minute).
- **The database schema is named in snake_case** — every table, column, key and index. `InitialCreate` was regenerated (reset the local database once).
- **The admin routes use the platform's admin policy** (`PlatformPolicies.Admin`), not a policy name typed by hand.
- **The client's address behind a proxy** is read from `X-Forwarded-For` only when the request comes from a proxy listed in `ForwardedHeaders:KnownProxies` / `ForwardedHeaders:KnownNetworks` (none by default — the header is ignored), so the logs see the player, not the proxy (`Platform.Shared.*` **1.14.0**).
- **The service does not start without its settings** (`Platform.Shared.*` **1.17.0**): the `Auth` section (the identity provider's absolute address, the audience) and `RabbitMQ:Host` are required — a missing or invalid value stops the start with the key's name, instead of a silent fallback to `localhost` that would reject every token in production.
- **The service starts only on the platform's database** (`Platform.Shared.*` **1.18.0**): UTF-8, collated by PostgreSQL's built-in `C.UTF-8` provider (PostgreSQL 17+) — otherwise it stops before its migrations, naming what differs. **Reset the local database's volume** (a cluster created with the image's default is collated by libc).
- **Log levels come only from `Logging:LogLevel`** (`Platform.Shared.*` **1.16.0**): Serilog writes, it no longer filters (`Serilog:MinimumLevel` is gone); a command's end is logged at Information, a query's at Debug, a request slower than `SlowRequests:Threshold` (500 ms) as a Warning.
- **A session's status is `Setup`, `InProgress` or `Finished`.** The `Aborted` status, which nothing ever assigned, is gone (a game that ends without a result is `Finished` with the end kind `Aborted`), so a list filtered by `status=Aborted` is a 400, not an empty page.
- **"My games" is a feed read by cursor** — `GET /sessions/mine` takes `limit` (1 to 100, 50 by default), `before` or `after` (a cursor), `sort` (`-id`, newest first — the default — or `id`) and the filters `status` (spelled as the responses spell it: `Setup`, `InProgress`, `Finished`) and `gameType`, and answers `{ items, nextCursor, hasMore, previousCursor }` instead of every game the player ever had — **breaking** for a client of it. Each game still comes in the caller's own view.
- **The admin sessions are a registry** — `GET /admin/sessions` lists every session, not only those in play, the newest first. It takes `page` (from 1), `pageSize` (1 to 100, 25 by default), `sort` (`-id` — the default — `id`, `finishedAt` or `-finishedAt`) and the filters `status` and `gameType`, and answers `{ items, page, pageSize, totalItems, … }` instead of a bare array — **breaking** for a client of it. A bad `page`, `pageSize`, `sort` or `status` is a 400.
- **A session's history is read in pages** — `GET /admin/sessions/{id}/history` still answers `{ turns, states }`, but `turns` is a feed read by cursor: `limit` (1 to 100, 50 by default), `before` or `after`, `sort` (`stepNumber`, from the first move — the default — or `-stepNumber`), as `{ items, nextCursor, hasMore, previousCursor }`, where it was every turn at once; a rolled-back turn stays listed, marked `isSuperseded`, beside the one that replaced it. `states`, the status transitions, come the newest first, at most 100. **Breaking** for a client of it.
- **A game's milestones are logged:** its start, its end with how it ended, an admin's force-finish with the verdict and a rollback with the step each write one Information line naming the session by id; who acted is the request's `UserId`, on every line. No line carries a board or a move. Every line is a source-generated method (`[LoggerMessage]`).
- **An enum in a request is read by its name only** (`Platform.Shared.*` **1.20.0**): a `status` in a query spelled otherwise, or a number, is a 400 `Request.InvalidValue` under `status`, after authorization (another spelling named no field, and a number passed); a number for `action` or `endKind` in a body is a 400 `Request.InvalidJson` under the field — **breaking** for a client that sent a number.
- **The indexes of the game lists:** a player's sessions by (`player_id`, `game_session_id`), which is unique — a player has one seat in a session; the sessions by (`status`, `id`), (`game_type`, `id`) and (`finished_at_utc`, `id`); a session's turns by (`game_session_id`, `step_number`, `id`). `InitialCreate` was regenerated (reset the local database once).

### Fixed

- **One accepted invite could create two games.** A redelivered or re-published `InviteAccepted` created a second session for the same invite. The consumer now skips an invite that already has a session, and a unique index on the session's origin (`OriginType`, `OriginId`) refuses the second insert when two deliveries race. `InitialCreate` was regenerated (pre-release), so a local dev database must be reset once (`reset-dev-db.ps1 -Database game_service`).
- **A crash at startup exited with code 0:** the startup failure was logged and swallowed, so an orchestrator saw a clean exit and would not restart the service. The failure is now rethrown and the process exits with an error.
- **`/ready` answered 500 and checked nothing** (the health check service was never registered). It now checks the service's own dependencies — the database, Redis and the bus (`Platform.Shared.*` **1.13.0**): a failing database or Redis makes the service unready (503), a broker outage is reported `degraded` while the service stays ready (events wait in the outbox). `/health` still checks nothing.
- **A database or Redis that was temporarily unreachable answered 500** (`General.Internal`); it now answers `503 General.ServiceUnavailable` with `Retry-After` (`Platform.Shared.*` **1.14.0**). A request the client aborted is no longer logged as an error, and a unique-index violation answers 409 `General.Conflict`, not 500.
- **A participant's row held its session's id twice.** The relationship was named by a string that matched no property, so EF added a second column (`game_session_id1`) with its own index: every insert paid for it, and nothing kept the two values equal. There is one column now. `InitialCreate` was regenerated (reset the local database once).

### Dependencies

- Bumped `Platform.Shared.*` to **1.10.0**, then **1.11.0**, then **1.13.0**, then **1.18.1** (with `Platform.Shared.Validation`), then **1.19.0**, then **1.20.0**, then **1.21.0** (a rejection is logged without a stack), then **1.22.0** (a test helper of the BFFs, nothing changes here), then **1.23.0** (the tests' containers, host, header sign-in and schema check now come from `Platform.Shared.Testing`, which also brings the container packages); the integration tests use the new `Platform.Shared.Testing` (quiet test host), the platform's images (PostgreSQL 18.3 created as the platform's, Redis 8.6) and an unreachable broker instead of the local one; they read the business log lines with `Microsoft.Extensions.Diagnostics.Testing` **10.11.0**.
- CI: the PR pipeline runs on `ubuntu-24.04` (pinned deliberately) with `actions/checkout@v7` and `actions/setup-dotnet@v6` (Node 24); the format gate also runs the analyzers.

## [0.3.0] - 2026-10-27

### Added

- **Realtime per-player push.** Every change a player can see raises an event carrying each participant's own view (the processor's `GetPlayerView`, hidden info stripped on the server): the **start** (`GameSessionStarted` + `GameType`/`Views`), every **turn** (`GameTurnMade` + `GameType`/`Views`) and an admin **rollback** (new `GameSessionRolledBack` with `StepNumber`, `CurrentTurnParticipantId`, `Views`). Notification routes each view to its `user:{playerId}`. The server never waits for clients (no ack barrier); consistency stays on the transaction + `xmin`.
- **Enriched `GameSessionFinished`** — the full outcome: `Reason` + per-player `Results` (`Standing`/`Rank`/`Score`) alongside `FinalStatus`/`ParticipantIds`.
- **`IGameProcessor.CreateConfig(proposal, participantIds)`** — the processor builds the creation config from the initiator's proposal and the seats (Tic-Tac-Toe: inviter = X), replacing the game-specific config building that lived in the invite consumer. `GameSession.CreateFromInvite(processor, …)` now takes the game type and the setup flag from the processor, so they cannot disagree with it.
- **Mapper unit tests** (`GameService.Infrastructure.Tests`, now in the solution): every game domain event maps to the correct integration shape.

### Changed

- **Structured JSON across the processor boundary, in and out.** Config, setup, move payload, board and per-player view are `JsonElement` end to end — domain, processors, commands, HTTP and the bus; no JSON-encoded strings. HTTP: `POST /sessions/{id}/turns` takes `payload` and `POST /sessions/{id}/setup` takes `setup` as **JSON objects**; `boardState`/`configJson` (and the history's `actionPayload`) are returned as JSON objects. Text exists only at the storage edge (an EF value converter onto the `jsonb` columns).
- **One JSON policy.** The service registers `AddPlatformJson()`; the processors take the policy's `JsonSerializerOptions` by injection (the private `GameJson` options are gone) and fail fast if it is missing.
- The session cache key is versioned (`game:session:v2:{id}`), so an entry in the old shape is never read.

### Fixed

- **Admin rollback did not work in a real request.** The aggregate's turn journal is mapped apart from it and was never loaded, so a rollback in a fresh request found nothing to restore and superseded nothing (tests passed only because they reused one DbContext). The repository now loads the journal for a rollback (`GetByIdWithJournalAsync`), and a rollback without it refuses instead of corrupting the game.
- **Rollback restored neither the board nor the right player.** Each turn now journals the board it produced and the next mover, and the session keeps the board play began from (`StartBoardState`); a rollback restores both — previously the board kept the later moves and the turn went to the player who had just moved (who then moved twice).
- **A rolled-back finished game kept its outcome.** Re-opening now clears `EndKind`/`EndReason` and every participant's `Standing`/`Rank`/`Score`.
- **`GET /sessions/mine` leaked the raw board** (e.g. the opponent's whole Battleship fleet). Every player-facing read now goes through one per-player projection; admin reads stay raw by design.
- **A Tic-Tac-Toe move outside the board crashed with a 500** (`IndexOutOfRangeException`); it is now a typed `TicTacToe.OutOfBounds` (422).

### Removed

- The unused `GameConfig` record and the private `GameJson` options.

### Migration

- `InitialCreate` regenerated (pre-release policy): new `jsonb` columns `game_sessions.StartBoardState`, `turn_history.BoardStateAfter` and `turn_history.NextTurnParticipantId`; the `BoardState`/`ConfigJson` column defaults are dropped (the aggregate always sets them). Recreate local dev databases.

### Dependencies

- Bumped `TurnBasedGame.Contracts` to **1.1.0** (per-player `Views` on the started / turn-made events, the new rolled-back event, `Reason`/`Results` on the finished event).
- Bumped `Platform.Shared.*` to **1.9.0** (unified platform JSON policy: the message bus and the Redis cache now serialize with the platform defaults — camelCase, enums as strings, nulls omitted; readers still accept the previous form).

## [0.2.0] - 2026-10-27

### Added

- **`GameOutcome` model** (`Decided`/`Draw`/`Aborted` + per-player `Standing`/`Rank`/`Score`), authored by the game processor and persisted on the session (`EndKind`/`EndReason`) and each participant (`Standing`/`Rank`/`Score`, `Score` as `numeric(18,3)`). Replaces the single nullable `WinnerId`; covers draws, several winners / points, and an undefined (aborted) result. `ForceFinish` now accepts an explicit outcome (admin award/draw), defaulting to `Aborted`. `TurnResult` carries the outcome; `InitialCreate` regenerated with the new columns.
- **Per-player views + setup phase on `IGameProcessor`:** `GetPlayerView(GameState, playerId)` projects the opaque board to what a player may see (hidden info stripped on the server); `GET /sessions/{id}` now returns the caller's per-player view. `RequiresSetup` + `ApplySetup(...)` add a generic, processor-validated setup phase; sessions for such games are created in `Setup` and start only when all players' setups are valid, submitted via `POST /sessions/{id}/setup` (`SubmitSetupCommand`).
- **Battleship game** (`battleship`): hidden-state game with a setup phase — fleet placement validated server-side (bounds, straight-contiguous, no overlap, no touching even diagonally, exact fleet counts); board size 10..20 with the fleet scaling to keep ~20% density; dynamic turn (hit keeps the turn, miss passes); the view never reveals the opponent's un-hit ships. Full domain-test coverage.
- **Reversi game** (`reversi`): perfect-information game (no setup) — bracket-and-flip legality, auto-pass when a player has no move, end on board-full / both-pass with disc-majority (`MoreDiscs`) or draw (`EqualDiscs`); even board size 4..16 (default 8). Full domain-test coverage.
- **Tic-Tac-Toe** brought to full domain-test coverage (move / occupied cell / win / draw / missing config).
- **Typed per-game wire contracts:** each processor owns colocated public DTO records (`Config` / `Setup` / `Move` / `View` in `<Game>Contracts.cs`) — the single source of truth for tests and the front-end — plus the shared `CellCoord` primitive (a cell of a 2D grid). Processors (de)serialize through these under one JSON policy (camelCase, case-insensitive on read); the internal board state stays opaque and is not a contract.

### Changed

- Product integration events now come from the new **`TurnBasedGame.Contracts`** package (moved out of `Platform.Shared.Contracts`); bumped `Platform.Shared.*` to **1.7.0**. Behaviour unchanged; the MassTransit message urn moved to the `TurnBasedGame.Contracts.*` namespace.
- **Typed error contract** (`Platform.Shared.*` **1.8.0**): failures now return RFC 7807 ProblemDetails carrying a machine-readable `errorCode`, structured `params` (e.g. `{row,col}` for an occupied cell), and a `traceId` (matching the logs), with the HTTP status derived from the domain error's `DomainErrorKind` in one place; `Result` failures go through the same envelope via `ToProblem`. Processor rule violations are `422`, not-your-turn / wrong-state are `409`, a non-participant is `403`.

### Fixed

- Reversi board (de)serialization used case-sensitive JSON with mismatched key casing (stored/round-tripped state would not bind back); unified on the shared camelCase, case-insensitive policy.

## [0.1.0] - 2026-10-25

Baseline — the functionally-complete, green service at the start of continuous changelog tracking.

### Added

- **GameSession orchestrator:** `Setup → InProgress → Finished/Aborted` (`Aborted` currently unreachable). Created from an accepted invite (`InviteAccepted` consumer; no public create API), two participants, immediate start. Explicit methods only (`CreateFromInvite`, `MakeTurn`, `ForceFinish`, `RollbackTo`).
- **Pluggable game engine:** `IGameProcessor` (`ApplyTurn(GameState, TurnAction, playerId) → TurnResult`) + `GameProcessorRegistry`; open string `GameType` key so games self-register. Processor decides the next turn, finish and winner; the orchestrator knows no rules.
- **Two shipped games:** `stub` (default — EndTurn/Finish, no rules) and a real **`tictactoe`** (configurable board size, move `{row,col}`, occupied-cell/turn validation, win & full-board-draw detection). The invite's `ProposedConfig.gameType` selects the game.
- **Turn API:** `POST /sessions/{id}/turns` with `TurnAction { Type, Payload? }` (`EndTurn`/`Finish`/`Move`); validates session is InProgress and it is the caller's turn; persists `BoardState`, appends `TurnHistory`.
- **History & rollback:** append-only `TurnHistory` (ActionType + ActionPayload) and `SessionStateHistory`; admin `force-finish`, `rollback` (re-opens a finished session to the target step, marks superseded entries), and history read.
- **Messaging (RabbitMQ / Outbox):** produces `GameSessionStarted`, `GameTurnMade`, `GameSessionFinished`.
- **Platform conventions:** EF Core 10 + Npgsql, `xmin` concurrency, UUIDv7 PKs, `IAuditable`, Redis cache with after-commit eviction (`ICacheEvictionCollector`), Serilog, `/health` + `/ready`, centralized `IExceptionHandler`.

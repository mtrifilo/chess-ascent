# Chess Ascent

A web app that teaches casual chess players to play better: practise against a human-like computer opponent, then work through challenges on tactics, openings and strategy, with advice on which moves are best and why.

## What Release 1 does

Release 1 is a full game against a computer opponent, run on your own machine. There is no hosted version yet. A player can:

- create an account with an email and a password, sign in and sign out;
- start a game against the computer, choosing a colour and the opponent's strength (600, 800, 1000, 1200 or 1400; 800 unless changed). Choosing Black, the computer moves first;
- play the game by dragging or tapping pieces, or by typing a move. Only legal moves are accepted, promotion asks which piece, the move list shows the game in standard notation, and the board can be flipped;
- ask for a hint on their turn: first the piece to move, then, on a second press, the move. A hint never plays the move, and a game in which one was given is marked;
- resign. A game also ends by checkmate or stalemate, and as a draw by threefold repetition, the fifty-move rule or a position in which neither side can mate;
- find their games under My games, unfinished and finished, resume an unfinished one where it stopped, and step through a finished one move by move.

The computer opponent is Maia-3, a neural network trained to play like people of a given rating. The hints come from Fairy-Stockfish, a classical chess engine, at full strength. The front end is Next.js, with Bun for installs and scripts; the back end is C# on .NET, with PostgreSQL.

The steps below were followed, in order, from a fresh clone on macOS 26 on an Apple Silicon Mac, up to a game played against the real engines. On Linux, continuous integration builds the code and runs the fast tests and the end-to-end test on every change, and the slow rules tests on each push to `main`; neither the engine set-up scripts nor the engine contract tests run in CI, and they were not run on Linux for this README.

Each block of commands below starts at the repository root.

## Before you start

| Tool | Version | Where the repository pins it |
|---|---|---|
| [.NET SDK](https://dotnet.microsoft.com/download/dotnet/11.0) | 11.0.100, or a later 11.0 release | `backend/global.json` |
| [Node.js](https://nodejs.org) | 24.11 (CI uses 24.11.1) | `frontend/.node-version` |
| [Bun](https://bun.com) | 1.3.3 | the `packageManager` field of `frontend/package.json` |
| [Docker](https://www.docker.com), with Docker Compose | Not pinned; Docker 29.1 and Compose 5.0 were used for this README | The database image, `postgres:18.7`, is pinned in `docker-compose.yml` |
| git | Any | |
| Python, for Maia-3 | 3.12, 3.13 or 3.14; on macOS an Apple Silicon build | `scripts/setup-maia.sh` |
| make and a C++ compiler, for Fairy-Stockfish | On macOS the Command Line Tools (`xcode-select --install`); on Linux `g++` | `scripts/setup-fairy-stockfish.sh` |

The computer opponent runs on Linux, or on macOS 14 or later on Apple Silicon: those are the only Macs that PyTorch 2.15, which Maia-3 needs, supports. Next.js runs on Node.js; Bun only installs the packages and runs the scripts.

## Get the code

```sh
git clone https://github.com/mtrifilo/chess-ascent.git
cd chess-ascent
export DOTNET_CLI_TELEMETRY_OPTOUT=1
```

The last line stops the `dotnet` command from sending usage data to Microsoft (see "What is sent to outside services"). It lasts as long as that terminal; to keep it, put it in your shell's profile.

## Start the database

The API stores its data in PostgreSQL 18, in a Docker container:

```sh
docker compose up -d --wait
```

It listens on `127.0.0.1:5540` and the command returns once it accepts connections. The user, password and database in `docker-compose.yml` only work against that local container. To use another host port, set `CHESS_ASCENT_DB_PORT` before `docker compose up`, and give the API a matching connection string in the environment variable `ConnectionStrings__ChessAscent`. The data stays in a Docker volume until you delete it ("Stop and clean up", below).

## Install the chess engines

Neither engine is in the repository. Two scripts install them into `engines/` at the repository root, which git ignores. To install them somewhere else, set `CHESS_ASCENT_ENGINES_DIR` to a full path (a relative one is refused), for the scripts and for the API alike. Neither script installs anything system-wide, and each can be run again.

```sh
scripts/setup-maia.sh
scripts/setup-fairy-stockfish.sh
```

### Maia-3, the computer opponent

`scripts/setup-maia.sh` needs git, network access and a Python 3.12, 3.13 or 3.14 (found as `python3.13`, `python3.12`, `python3.14` or `python3`), and stops with a message if there is none; it never installs Python. Into `engines/maia/` (or `$CHESS_ASCENT_ENGINES_DIR/maia`), it:

- makes a Python virtual environment (`venv/`);
- installs PyTorch 2.15.0 for the CPU only (on Linux from PyTorch's CPU-only index, because the default package brings more than a gigabyte of GPU libraries), then Maia-3 at a pinned commit, with every package at the exact version in `scripts/maia-constraints.txt`;
- downloads the weights of Maia-3's 5M model at a pinned revision into a Hugging Face cache of its own (`huggingface/`), and checks their SHA-256;
- checks that the engine answers a UCI handshake with the network taken away from it: on macOS with `sandbox-exec`, on Linux in a network namespace. Where Linux allows no namespace (inside most containers, for one), it warns, and points Hugging Face and every proxy setting at a closed local port instead, so that a download attempt would still fail the check.

On an Apple Silicon Mac with a fast connection it took about 30 seconds, downloaded about 190 MB, and left 830 MB (810 MB of it the environment, 20 MB the weights). Running it again keeps what is there and takes a few seconds. Delete `engines/maia/` to uninstall.

### Fairy-Stockfish, the hint engine

The project publishes no macOS program, so `scripts/setup-fairy-stockfish.sh` builds Fairy-Stockfish 14 from source, on macOS or Linux. It needs git, make and a C++ compiler, and stops with a message naming whichever is missing. Into `engines/fairy_stockfish/` (or `$CHESS_ASCENT_ENGINES_DIR/fairy_stockfish`), it:

- fetches the source at the commit of the release tag `fairy_sf_14` into `source/`, and checks that the checkout is at that commit;
- builds it for this machine with the project's own Makefile (Apple Silicon, x86-64 or 64-bit ARM). Newer versions of clang, Apple's among them, reject one flag that the Makefile adds for clang, `-fexperimental-new-pass-manager`; where the compiler rejects it, the script removes that one line of the Makefile. The engine's code is not changed;
- checks that the new program answers a UCI handshake, started as the API starts it, and only then puts it in place as `fairy-stockfish`; a program that fails the check is removed, and the one already there kept.

On an Apple Silicon Mac it took about 8 seconds and left 6 MB (the program is under 1 MB). Running it again keeps the source, builds again, and needs no network. Delete `engines/fairy_stockfish/` to uninstall.

### How the API runs them

The API runs each engine as a child process: the kinds named `maia` and `fairy_stockfish` in its engine pool (`backend/src/ChessAscent.Api/appsettings.json`). It looks for them in `engines/` at the repository root, unless `CHESS_ASCENT_ENGINES_DIR` says otherwise. That default holds only when the API runs from its project directory in a checkout, as `dotnet run` starts it. Run any other way, for example as a published application, it stops at start-up with a message until `CHESS_ASCENT_ENGINES_DIR` is set, or the kinds' paths are configured directly.

Maia reads its weights from the local cache only, with the Hugging Face library set offline, and makes no network calls once installed. For each hint, Fairy-Stockfish gets one search thread, full strength (`Skill Level` 20, `UCI_LimitStrength` off) and three candidate lines (`MultiPV` 3), has its hash table cleared, and searches to depth 12, never for a time, so the same game always gets the same hint. The engine is sent only games the API's own chess rules have checked, never a finished one, and a reply that is not a legal move is discarded, logged and the process replaced: given an illegal move it stops reading without a word and can answer for the wrong side, and some malformed positions crash it.

Without an engine installed the API still starts, and `/health/ready` answers 503 and names the missing kind in the log. Asking the computer for a move then fails with a reason, and asking for a hint answers 503. The API tries three times to start each engine, so after installing one, restart the API.

Each kind of engine is configured under `EnginePool:Kinds:<name>` (`backend/src/ChessAscent.Api/Infrastructure/Engine/EnginePoolOptions.cs` lists every setting). An engine starts with an environment of its own, not the API's: the API's environment holds secrets such as the database connection string, and an engine is a third-party program. That keeps them from reaching the engine by accident, through a library that logs or reports its environment. It is not a sandbox: an engine runs as the API's own user, can read what that user can read, and has the network while the API runs. A kind lists the names of the API's variables to copy (`CopyEnvironment`) and the variables to set to given values (`SetEnvironment`); the engine gets exactly those. With neither, its environment is empty. Maia gets three: `HF_HOME` (where its weights are), `HF_HUB_OFFLINE=1` and `OMP_NUM_THREADS=1` (one thread). Fairy-Stockfish gets none: it reads no environment variable. Give an engine program as a full path: a bare name is looked up with the API's own `PATH`, not the engine's.

## Run the API

```sh
cd backend
dotnet run --project src/ChessAscent.Api
```

The first run restores the packages from NuGet and builds the API and the chess rules. The API then applies any pending database migrations and serves on `http://localhost:5100`, in the Development environment. It needs the database at start-up: if it cannot reach it, it exits with the connection error instead of starting. Leave it running in this terminal.

From another terminal, `curl http://localhost:5100/health` answers `Healthy` whenever the API serves. `curl http://localhost:5100/health/ready` answers `Healthy` while the database is reachable and both engines have a working process, and `Unhealthy` with status 503 otherwise (the database counts as unreachable when it does not accept a connection within 3 seconds). `curl http://localhost:5100/version` returns the version and the git commit the API was built from.

To serve on another port, add `-- --urls http://localhost:<port>` to the `dotnet run` command, and point the web app at it (below).

## Run the web app

In a second terminal, at the repository root:

```sh
cd frontend
bun install
bun run dev
```

`bun install` installs the exact package versions in `frontend/bun.lock`. The app is then at http://127.0.0.1:3000, reachable from this machine only. The browser only talks to the web app: in development, the web app forwards every request for `/api/*` to the API, at `http://localhost:5100` unless `CHESS_ASCENT_API_URL` says otherwise. To change it, copy `frontend/.env.example` to `frontend/.env.local` and edit it there. To open the app from another device on your network, pass this machine's network address, for example `bun run dev --hostname 192.168.1.20`, and browse to that address; the development server accepts live-reload connections for the address it is bound to.

## Play a game

1. Open http://127.0.0.1:3000/play. Signed out, it takes you to **Sign in**; choose **Sign up** under "No account?". (The home page, http://127.0.0.1:3000, shows whether the API is ready, and its version.)
2. Give an email and a password, and choose **Sign up**. No email is sent, so the address is not checked. If the password breaks one of the API's rules, the page lists them.
3. Signed up, you reach **New game**. Choose a colour under **Play as** and a strength under **Opponent strength**, then **Start game**.
4. Move a piece by dragging it or by tapping it and then its destination, or type a move into **Type a move**, in standard notation (`Nf3`) or as two squares (`g1f3`). The computer, Maia, replies after a short pause.
5. On your turn, **Hint** names the piece to move, and **Show move** then names the move.
6. **Resign**, and confirm, to end the game. **My games**, in the navigation, lists your unfinished and finished games: **Resume** opens an unfinished one where it stopped, and **Review** steps through a finished one.

## Call the API directly

Every screen above is a call to the API, which a script can make too. Accounts are under `/auth`. `POST /auth/register` and `POST /auth/sign-in` take a JSON body with `email` and `password` and set the session cookie, `POST /auth/sign-out` clears it, and `GET /auth/me` returns the signed-in account's email, or 401 when nobody is signed in. A request that changes something (any method but GET, HEAD, OPTIONS, TRACE and QUERY) is refused with 403 when the browser reports that a page on another origin started it, a sibling subdomain included; curl sends no such report, so it can call the API directly.

Games are under `/games`, for the signed-in player only. `POST /games` with `{"playerSide":"white","opponent":{"kind":"computer","strength":800}}` starts a game against the computer from the standard position; the strength is 600, 800, 1000, 1200 or 1400, and 800 when left out. With `"playerSide":"black"` the computer has White, and the answer already holds its first move. `{"kind":"none"}`, with no strength, starts a game in which the player moves both sides. `GET /games/{id}` reads a game; `POST /games/{id}/moves` with `{"uci":"e2e4","halfMoveNumber":1}` plays a move (`e7e8q` for a promotion), where `halfMoveNumber` is the number the move is meant to have, one more than the moves the game has so far. Against the computer, the same request plays its reply. Each answers with the whole game: the position, the moves so far, the status, and the legal moves for the side to move. `GET /games?status=ongoing` (or `finished`) lists the player's games instead, most recent activity first, a page at a time, each with its opponent, side, status, result and number of moves: pass a page's `nextCursor` back as `cursor` for the next page, and `pageSize` (1 to 100, default 20) for its length. `POST /games/{id}/resign`, with no body, resigns the game for the player, whoever's turn it is. In a game against the computer, `POST /games/{id}/hints` with `{"halfMoveNumber":1}` (the same number the next move would carry) answers with the hint engine's best move for the player, as `{"from":"g1","to":"f3"}`, without playing it. The game's `hintCount`, in the game and in each row of the list, is the number of positions in which the player was given a hint: asking again in the same position gets the same hint and does not count again.

An illegal move is refused with 422, text that is not a move with 400, and a move in a finished game, or whose half-move number is not the game's next one, with 409; another player's game is 404, as is one that does not exist. When the computer gives no move, nothing is saved and the answer is 503: send the same request again. A hint in a game with no opponent is refused with 422, and in a finished game, or with a half-move number that is not the game's next one, with 409; when the hint engine gives no move, nothing is recorded and the answer is 503. Each endpoint's file in `backend/src/ChessAscent.Api/Web/Games/` (`GameEndpoints.<Operation>.cs`) lists every status it can answer with.

With the API still running, from another terminal:

```sh
jar="${TMPDIR:-/tmp}/chess-ascent-cookies.txt"   # outside the repo: it holds a live session
curl -c "$jar" -H 'Content-Type: application/json' \
  -d '{"email":"you@example.com","password":"Example-passw0rd"}' http://localhost:5100/auth/register
curl -b "$jar" http://localhost:5100/auth/me
curl -b "$jar" -H 'Content-Type: application/json' \
  -d '{"playerSide":"white","opponent":{"kind":"computer"}}' http://localhost:5100/games   # the answer's "id" is the game's
curl -b "$jar" -H 'Content-Type: application/json' -d '{"uci":"e2e4","halfMoveNumber":1}' http://localhost:5100/games/<id>/moves
```

In Development, `http://localhost:5100/scalar` is an API explorer (Scalar) for the API's endpoints, and `http://localhost:5100/openapi/v1.json` is the OpenAPI document it reads. Scalar's page and script are served by the API itself, and its telemetry, AI chat, MCP integration and developer toolbar (whose buttons would upload the document to Scalar) are turned off.

The session cookie is encrypted with ASP.NET Core Data Protection keys, which by default live in `~/.aspnet/DataProtection-Keys` on the machine running the API. Deleting them signs everyone out.

When you have finished, stop the web app and the API with Ctrl+C in their terminals. The database keeps running.

## Run the tests

With the web app and the API stopped, carry on in the first terminal, where `DOTNET_CLI_TELEMETRY_OPTOUT` is set, back at the repository root (`cd ..`). The end-to-end test and the API type generation run `dotnet` too.

The tests do not use the database you started above. The back-end tests that need one start their own PostgreSQL container, so Docker must be running; while they run, Docker publishes their containers' ports on every network interface, as Testcontainers does by default, and each test database gets a random password.

### Back end

```sh
cd backend
dotnet build
dotnet test
dotnet format --verify-no-changes
```

`dotnet build` fails on any compiler warning, analyzer finding or code-style violation. `dotnet test` runs the fast tier of every test project; the API tests start their own PostgreSQL container with Testcontainers. `dotnet format --verify-no-changes` fails on formatting drift, and `dotnet format` fixes it.

The rules tests have a slow tier, which `dotnet test` leaves out: perft to depth 5 on the six standard positions, and the check that every move not listed as legal is refused at every position of the random games (the normal run checks every tenth position). It took about three and a half minutes on a 10-core machine:

```sh
cd backend
dotnet test --project tests/ChessAscent.Chess.Tests --explicit only --filter-trait "Category=Slow" --parallel all
```

### The engine contract tests

`dotnet test` never starts Maia or Fairy-Stockfish: their tests use a fake engine. For each, a contract test that runs only when asked for uses the real engine, installed as above. Each needs Docker running:

```sh
cd backend
dotnet test --project tests/ChessAscent.Api.Tests --explicit only --filter-trait "Category=Maia"
dotnet test --project tests/ChessAscent.Api.Tests --explicit only --filter-trait "Category=FairyStockfish"
```

The first asks Maia for a reply at each strength (600, 800, 1000, 1200 and 1400) through 30 half-moves of a game (the opponent plays both sides), and checks that every reply is legal. It never checks which move it is: Maia chooses at random among the moves a player of that rating might make, with a new random seed each time it starts. The second asks Fairy-Stockfish for a hint in three tactical positions from test games, twice each with another game's hint in between, and checks that the hint is the known best move every time. Unlike Maia, Fairy-Stockfish at full strength and a fixed depth is deterministic.

### Front end

```sh
cd frontend
bun run typecheck
bun run lint
bun run test
bun run build
bun run format:check
bun audit
```

`bun run test` runs the component tests with Vitest (`bun test` is Bun's own test runner, which these tests do not use). `bun run lint` fails on any warning. `bun run format:check` checks the formatting, and `bun run format` fixes it. `bun audit` checks the installed packages against the npm registry's security advisories.

### End-to-end test

The end-to-end tests play through the browser, against all three parts at once: `frontend/e2e/smoke.spec.ts` signs up, plays a move against the computer, resigns and finds the game in My games; `keyboard.spec.ts` plays a whole game from the keyboard alone and checks each screen for accessibility problems; `error-states.spec.ts` reaches each screen's error and loading states. They need Docker and the .NET SDK, and start and stop everything themselves, on ports of their own (web app 3300, API 5300, database 5640), so they can run while your own API and database are up. Stop your own `bun run dev` first: Next.js runs one development server per directory.

```sh
cd frontend
bun run playwright install chromium
bun run e2e
```

The first line is needed once: it downloads Playwright's build of Chromium, about 300 MB, from Playwright's servers into a per-user cache. In the test the computer is a stand-in that plays the first legal move, so no engine is needed, and the hint's answer is given by the test. A failure leaves a trace and a screenshot in `frontend/test-results/`.

## Change the code

The front end's API types are generated from the API's own description of itself. After changing an API endpoint, regenerate them (needs the .NET SDK and `bun install`, but no database):

```sh
cd frontend
bun run api:types
```

It rewrites `backend/openapi/ChessAscent.Api.json` (the OpenAPI 3.1 document) and `frontend/types/api.d.ts`; commit both. On an unchanged checkout it changes nothing.

Database migrations use the `dotnet-ef` tool, pinned in `backend/dotnet-tools.json`. Install it once per clone, then add a migration after changing the model, format what it wrote, and check that none is missing:

```sh
cd backend
dotnet tool restore
dotnet ef migrations add <Name> --project src/ChessAscent.Api --output-dir Infrastructure/Database/Migrations
dotnet format
dotnet ef migrations has-pending-model-changes --project src/ChessAscent.Api
```

`dotnet format` brings the generated files into the repository's style (`.editorconfig`), which `dotnet format --verify-no-changes` checks.

`CLAUDE.md` holds the project's conventions and every command in more detail.

## Stop and clean up

```sh
docker compose down
```

This stops the database and keeps its data. `docker compose down --volumes` deletes the data too. Delete `engines/` to remove both engines.

## What is sent to outside services

Setting up downloads from these places, and from nothing else:

- `git clone`: the repository from GitHub.
- `bun install`: the npm registry.
- `dotnet run`, `dotnet build` and `dotnet tool restore`: NuGet, with NuGet's vulnerability data, which every restore checks the packages against.
- `docker compose up` and the API tests: the `postgres` and `testcontainers/ryuk` images from Docker Hub.
- `scripts/setup-maia.sh`: Maia-3 from GitHub, its Python packages from PyPI (on Linux, PyTorch from PyTorch's own index), and the weights from Hugging Face, with Hugging Face's telemetry turned off.
- `scripts/setup-fairy-stockfish.sh`: the source from GitHub.
- `bun run playwright install`: Chromium from Playwright's servers.

`bun audit` sends the name and version of every package in `frontend/bun.lock` to the npm registry, to check them against its security advisories.

Running, the project sends nothing about itself by default:

- The `dotnet` command sends usage data to Microsoft from `dotnet build`, `dotnet test`, `dotnet run` and its other commands ([what it sends](https://learn.microsoft.com/dotnet/core/tools/telemetry)) unless `DOTNET_CLI_TELEMETRY_OPTOUT=1` is set, as in "Get the code"; so do `bun run e2e` and `bun run api:types`, which run `dotnet`. Only an environment variable turns it off, and no file in the repository can set it for you. CI sets it for every job.
- The test executables send no telemetry to Microsoft: `backend/Directory.Build.targets` removes the registration of the test runner's telemetry extension, which xUnit brings in, so nothing in them calls it. Its assemblies are still copied next to the tests, unused. When an IDE's test explorer runs them, the test runner still passes usage events to the IDE over their local connection, whatever is set here, and the IDE's own telemetry settings decide what becomes of them.
- The API connects to its database and runs its two engines, all on this machine, and makes no other network requests of its own. Maia makes no network calls once installed.
- The front end's scripts turn off Next.js telemetry (`NEXT_TELEMETRY_DISABLED=1`). Running `next` directly, without the scripts, leaves it on. `frontend/bunfig.toml` turns off Bun's crash reports. `frontend/next.config.ts` turns off Next.js's security-advisory check (`experimental.agentUpgrade`), which would otherwise send the installed Next.js version to the npm registry, and keeps agent feedback off.
- One request cannot be turned off in Next.js 16.4: when a browser first connects to `bun run dev`, the development server fetches the public list of Next.js release tags from the npm registry, to show whether the installed version is out of date. It sends no project data.
- `bun run build` and `bun run dev` download the app's three fonts (Hanken Grotesk, Schibsted Grotesk and Golos Text) from Google Fonts. The app serves the font files itself, so browsers that open it never contact Google.

## Repository layout

| Path | Contents |
|---|---|
| `backend/` | The .NET solution (`ChessAscent.slnx`): the API, the chess rules, and their tests |
| `backend/src/ChessAscent.Api` | The web API, in the four folders below |
| `backend/src/ChessAscent.Chess` | The rules of chess, behind the project's own interface (`IChessRules`), with no web or database code |
| `backend/tests/` | The tests of both, and a fake engine that the API tests run in place of Maia and Fairy-Stockfish |
| `frontend/` | The Next.js web app: `app/` (the pages), `features/` (one folder per feature), `components/` (shared), `e2e/` (the end-to-end tests) |
| `scripts/` | The engine set-up scripts, the API type generation and the end-to-end test's runner |
| `engines/` | The chess engines and model weights, created by the set-up scripts and not committed |

The API is one project in four folders, each with one folder per feature (`Games`, `Accounts`, `Hints` and so on) where the feature has code in that layer:

- `Domain/` holds the application's concepts and their rules, such as a saved game and its opponent, with no web framework, database or process.
- `Application/` holds the use cases, one class for each thing a player can do (`CreateGame`, `PlayMove`, `GiveHint`, `ResignGame` and the rest), and the interfaces they need from outside the process: the saved games, an opponent and a source of hints.
- `Infrastructure/` holds everything that talks to something outside the process: PostgreSQL, through Entity Framework Core, and the chess engines. It implements the interfaces in `Application/`.
- `Web/` holds HTTP only: the endpoints, the request and response types, the API document, the session cookie and who may call what.

Dependencies point inwards: `Web/` and `Infrastructure/` use `Application/` and `Domain/`, and never each other. A test, `DependencyDirectionTests` in the API tests, fails when code breaks that rule. To start reading, open `backend/src/ChessAscent.Api/Program.cs`: the comment at its top explains the four folders, for a reader who knows Java, and the file wires them together.

## Licence

Chess Ascent is free software under the GNU Affero General Public License, version 3 or later. See `LICENSE`. The engines, libraries, tools and assets it uses are listed with their licences in `THIRD-PARTY-NOTICES.md`.

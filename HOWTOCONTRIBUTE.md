# How to contribute

This guide explains how the four of us work on AREA, and how a newcomer can add a service, an action or a reaction. Read it once, then keep the checklists close.

## 1. Setup

```bash
git clone <repo-url> && cd Area
git config core.hooksPath .githooks    # enables the commit-msg hook
chmod +x .githooks/*
```

Run the `git config` line once after cloning: without it, the commit norm is not checked locally.

Tools (install only what your layer needs):

| Layer | Tools |
| --- | --- |
| Server | .NET SDK 10, PostgreSQL (through Docker) |
| Web | Node.js 22, npm |
| Mobile | Flutter 3.44.0 (the version pinned in `src/mobile/Dockerfile`), Android SDK / emulator |
| Everything | Docker and Docker Compose, Git |

Quick check: `dotnet --version`, `node --version`, `flutter --version`, `docker compose version`.

Never commit secrets. Put them in a local `.env` (already in `.gitignore`) and document the variable names in an `.env.example`.

## 2. Commit norm

The `commit-msg` hook rejects any commit whose first line does not match:

```
[X.YY] [branch] Type: message
```

- `[X.YY]`: `X` = first letter of your first name, `YY` = first two letters of your last name, uppercase (Arthur PIron → `A.PI`, Eliott DUchene → `E.DU`).
- `[branch]`: **exactly** the name of the branch you are on (the hook compares it with `git rev-parse --abbrev-ref HEAD`).
- `Type`: what kind of change, **capitalised**: `Feat`, `Fix`, `Refactor`, `Docs`, `Style`, `Chore`, `Merge`.
- `message`: what was changed, short, imperative, no final period. One logical change per commit.

Good:

```
[A.PI] [github-connector] Feat: add GitHub new-issue action
[E.DU] [token-refresh] Fix: refresh OAuth2 token before expiry
[A.PI] [init-area] Docs: add HOWTOCONTRIBUTE
```

Bad:

```
added github connector                                  (no prefix)
[A.PI] Feat: add connector                     (no branch)
[A.PI] [main] Feat: add connector              (branch does not match the current one)
[A.PI] [github-connector] feat: add connector  (type must be capitalised)
[A.PI] [github-connector] Feature: add it      (unknown type)
```

Rules:

- Do **not** add `Co-Authored-By` trailers (or any other co-author line).
- Messages starting with `Merge `, `Revert `, `fixup!` or `squash!` are let through by the hook.
- Never bypass the hook with `--no-verify`.

## 3. Branches

- One branch per task or issue, created from an up-to-date `main`:

  ```bash
  git switch main && git pull
  git switch -c github-connector
  ```

- Naming: a short name for the task, lowercase, words separated by `-` (`github-connector`, `token-refresh`, `init-area`). No type prefix: the type is already in each commit message. Avoid spaces and brackets `]` in names.
- Keep branches short-lived (a few days, one iteration at most). Rebase on `main` regularly (`git pull --rebase origin main`) to avoid big conflicts.
- Never push directly to `main`. It is protected; everything goes through a pull request.
- Delete the branch after the merge.

## 4. Pull requests

1. Push your branch and open a PR early. Use a **draft PR** while the work is in progress, and mark it "Ready for review" when done.
2. Fill the PR template (`.github/pull_request_template.md`). Link the issue with `Closes #N`.
3. Title: same style as a commit without the prefix, for example `Feat: GitHub new-issue action`.
4. **CI must be green** (lint, tests, build) and **one approval is mandatory** before merging.
5. The author does not merge their own PR without an approval. Answer every review comment (fix it, or explain why not).

Who reviews:

| PR touches | Reviewer |
| --- | --- |
| Server code | Server or Flexible |
| Web | Web (or Flexible when the Web owner is the author) |
| Mobile | Mobile |
| API contract (`openapi`), shared models, `about.json` | Cross-review: the author's layer plus **one client** (Web or Mobile) |
| CI, Docker, infra | Flexible plus one other person |

**Merge policy: squash and merge.** One PR becomes one commit on `main`, so the history stays readable and `auto-version` release notes list one line per feature. The squash commit message must follow the commit norm (`[X.YY] [branch] Type: message`). Review fixes stay as small commits inside the PR and disappear at merge.

**Size guideline:** aim for under 400 changed lines and one concern per PR. If a PR grows, split it (for example connector first, UI after). Generated files (lockfiles, OpenAPI clients) do not count.

## 5. Workflow rules

**Board.** We use a Kanban GitHub Project: `Backlog` -> `To do` -> `In progress` -> `In review` -> `Done`. We work in one-week sprints (Monday to Friday) with a 30-minute meeting every Friday: review (what is done), retro (what to change), planning (next sprint). Each sprint has a checklist in the [Svelte documentation](documentation/AREA/src/routes/developer/sprints/+page.svelte): tick your tasks as you finish them.

- Take a card only from `To do`, assign yourself, move it to `In progress`.
- Opening the PR moves it to `In review`; merging closes the issue (`Closes #N`) and moves it to `Done`.
- Limit work in progress: finish a review before starting a new task.

**Labels.**

| Kind | Labels |
| --- | --- |
| Layer | `server`, `web`, `mobile`, `infra`, `docs` |
| Type | `feature`, `bug`, `chore`, `question` |
| Priority | `P0` (blocks the MVP), `P1` (this iteration), `P2` (nice to have) |

**Definition of Done.** A task is done when:

- The code builds and CI is green; new logic has tests.
- Documentation is updated (`documentation/AREA/src/routes/`, code comments for public APIs, this guide if the workflow changed).
- The OpenAPI file is updated if an endpoint changed.
- For any UI change: keyboard navigation, visible focus, contrast, labels for screen readers (TalkBack on mobile, axe on web) were checked, and screenshots are in the PR.
- No secret, no debug leftover, no commented-out code.
- Someone else reviewed and approved it.

**API contract changes.** OpenAPI comes first: change the contract in its own small PR (or its own commit), get the clients' approval, merge it, then implement server and clients against it. Announce breaking changes in the team chat.

## 6. Code style

| Layer | Format | Lint / check |
| --- | --- | --- |
| Server (C#) | `dotnet format` | `dotnet build -warnaserror`, `dotnet test` |
| Web (Svelte 5) | `npx prettier --write .` | `npm run lint` (eslint), `npm run check` (svelte-check), `npm test` |
| Mobile (Flutter) | `dart format .` | `flutter analyze`, `flutter test` |

Run them before pushing; CI runs the same checks. On top of those, CI builds the release APK and keeps it as the `area-mobile-apk` artifact of the run. CI does not run an accessibility audit on the web client yet (axe and Lighthouse are planned): the keyboard, focus and contrast checks of section 5 are done by hand until then. Docs and code comments are written in English. Names: PascalCase for C# types, camelCase for TS/Dart members, kebab-case for file and branch names in web and docs.

### Dependency findings

The web CI runs `npm audit --audit-level=high` against `src/web-client/package-lock.json`; high and critical advisories fail the job. To investigate locally, run `cd src/web-client && npm audit`. Update affected direct dependencies and commit both `package.json` and `package-lock.json`; avoid `npm audit fix --force` because it can introduce breaking upgrades. If no compatible fix is available, document the affected package, risk, and a remediation plan in the PR rather than silently ignoring the finding.

## 7. Adding a service, an action or a reaction

The server is code-first: a connector is a C# project. Each action is a `Trigger<TParams, TOutput>` class and each reaction a `Reaction<TParams, TOutput>` class (contracts in `src/server/src/Area.Abstractions`). A registry checks them at startup and generates `/about.json` from them, so there is no manual list and the engine never changes. Connectors reference only `Area.Abstractions`: they cannot touch the engine, the database or another connector. `src/server/src/Area.Connectors.Timer` is the smallest example, `src/server/src/Area.Connectors.Ntfy` the smallest reaction.

### Steps

1. **Create the project** in `src/server/src/` and declare it:

   ```bash
   cd src/server
   dotnet new classlib -n Area.Connectors.Xxx -o src/Area.Connectors.Xxx
   dotnet add src/Area.Connectors.Xxx reference src/Area.Abstractions
   dotnet add src/Area.Api reference src/Area.Connectors.Xxx
   dotnet sln Area.sln add src/Area.Connectors.Xxx
   ```

2. **Write one class per action or reaction.** Parameters and outputs are records; their DataAnnotations (`[Required]`, `[Range]`, `[StringLength]`, `[RegularExpression]`, `[Description]`) become the JSON Schema published in `/about.json`, and the validator rejects a workflow whose parameters break them. Node ids follow `service.name`.

   ```csharp
   public sealed record EveryXMinutesParams(
       [property: Required(ErrorMessage = ValidationMessages.Required),
           Range(1, 1440, ErrorMessage = ValidationMessages.Range), Description("Interval in minutes")] int Minutes);

   public sealed record EveryXMinutesOutput([property: Description("Time of the tick, ISO 8601")] string FiredAt);

   public sealed class EveryXMinutesTrigger(TimeProvider clock) : Trigger<EveryXMinutesParams, EveryXMinutesOutput>
   {
       public override string Type => "timer.every_x_minutes";
       public override string Description => "Fires every X minutes.";

       // Called by the scheduler. Each event has a stable key: the engine runs a key only once.
       protected override Task<PollResult> PollAsync(EveryXMinutesParams parameters, TriggerContext ctx, CancellationToken ct)
       { /* ... */ }
   }
   ```

   A reaction overrides `ExecuteAsync(TParams parameters, ReactionContext ctx, CancellationToken ct)` and returns its output. Throw `TransientNodeException` for a failure worth retrying (timeout, rate limit, 5xx) and `PermanentNodeException` for one that will never succeed (bad parameters, revoked access): the retry policy uses this difference.

3. **Register the service and its nodes** in an extension method:

   ```csharp
   public static IServiceCollection AddXxxConnector(this IServiceCollection services)
   {
       services.AddService(new ServiceInfo("xxx", "Xxx", AuthKind.None)); // or OAuth2, WebhookUrl
       services.AddNode<SomethingHappenedTrigger>();
       services.AddNode<DoSomethingReaction>();
       return services;
   }
   ```

   Then add one line to `src/server/src/Area.Api/Program.cs`: `builder.Services.AddXxxConnector();`

4. **Add the project to the server image** (`src/server/Dockerfile`): one `COPY src/Area.Connectors.Xxx/Area.Connectors.Xxx.csproj src/Area.Connectors.Xxx/` line next to the others (paths are relative to `src/server`, the build context). Without it the tests pass but `docker compose up --build` fails; the CI compares this list with `src/server/src`.

5. **Configuration**: if the connector needs a secret or a server address, read it from configuration, add the variable to `.env.example` (with a comment saying where to get it) and to the `server` environment in `docker-compose.yml`, and document it in the README. For OAuth2, declare a provider under `Area:OAuth:<provider>:*` (see `src/server/src/Area.Infrastructure/OAuth`).

6. **Test and check**: unit tests in `src/server/tests/` (connectors are tested against a fake `HttpMessageHandler`), then `dotnet format`, `dotnet build` and `dotnet test`. Start the stack and check that the service and its nodes appear in `GET /about.json`. The registry stops the server at startup if an id is duplicated or malformed, and `Area.Api.Tests` checks that every node has a description, a parameter schema and outputs.

7. **Document and open the PR**: list the node in the connector table of `src/server/README.md` and on the documentation site (`documentation/AREA/src/routes/`), update `src/server/openapi/area.json` if an endpoint changed, then open a PR with the `server` label.

More details (interfaces, parameters, OAuth2, polling): [src/server/README.md](src/server/README.md#add-a-connector) and the [architecture page](documentation/AREA/src/routes/developer/architecture/+page.svelte).

## 8. Getting help

- Questions about a task: comment on the issue, mention the owner of the layer.
- Blocked more than half a day: say it in the team chat, do not wait for the weekly review.
- Doubt about a decision: open an issue labelled `question`; important decisions end up as a short ADR in `documentation/AREA/src/routes/developer/`.
- Team discussions can be in French; everything written in the repository (code, issues, PRs, docs) is in English.

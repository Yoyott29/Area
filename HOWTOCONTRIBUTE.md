# How to contribute

This guide explains how the four of us work on AREA, and how a newcomer can add a service, an action or a reaction. Read it once, then keep the checklists close.

## 1. Setup

```bash
git clone <repo-url> && cd miroir
git config core.hooksPath .githooks    # enables the commit-msg hook
chmod +x .githooks/*
```

Run the `git config` line once after cloning: without it, the commit norm is not checked locally.

Tools (install only what your layer needs):

| Layer | Tools |
| --- | --- |
| Server | .NET SDK 10, PostgreSQL (through Docker) |
| Web | Node.js 22, npm |
| Mobile | Flutter SDK (stable), Android SDK / emulator |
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

Run them before pushing; CI runs the same checks. Docs and code comments are written in English. Names: PascalCase for C# types, camelCase for TS/Dart members, kebab-case for file and branch names in web and docs.

### Dependency findings

The web CI runs `npm audit --audit-level=high` against `src/web-client/package-lock.json`; high and critical advisories fail the job. To investigate locally, run `cd src/web-client && npm audit`. Update affected direct dependencies and commit both `package.json` and `package-lock.json`; avoid `npm audit fix --force` because it can introduce breaking upgrades. If no compatible fix is available, document the affected package, risk, and a remediation plan in the PR rather than silently ignoring the finding.

## 7. Adding a service, an action or a reaction

The server is code-first: a connector is a C# project that implements the `IService`, `IAction` and `IReaction` interfaces. The registry discovers them at startup and `about.json` (`/about.json`) is generated from the registry, so there is no manual list to edit.

In short:

1. Create or open the connector project of the service.
2. Implement `IService` (name, authentication), then `IAction` (trigger, parameters, output) or `IReaction` (parameters, execution).
3. Add unit tests, and check that the node appears in `/about.json`.
4. Document it in `documentation/AREA/src/routes/` and open a PR with the `server` label.

See the [architecture documentation](documentation/AREA/src/routes/developer/architecture/+page.svelte) for details (interfaces, registration, parameters, OAuth2, polling vs webhooks).

## 8. Getting help

- Questions about a task: comment on the issue, mention the owner of the layer.
- Blocked more than half a day: say it in the team chat, do not wait for the weekly review.
- Doubt about a decision: open an issue labelled `question`; important decisions end up as a short ADR in `documentation/AREA/src/routes/developer/`.
- Team discussions can be in French; everything written in the repository (code, issues, PRs, docs) is in English.

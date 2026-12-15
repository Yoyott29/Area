# SEC-DEPS evidence note

Evidence for the feature "dependencies are scanned for known vulnerabilities". One component of three has a
scan in the CI today, the web client. This note says what that scan does, what the server has by accident,
and what is missing. Observed on 2026-12-15.

## Claim

A pull request that brings a dependency with a known **high or critical** vulnerability into the **web
client** is failed by the CI.

That is the whole claim. It does not extend to the server or to the mobile app, whose dependencies have no
scan of their own, and it does not extend to vulnerabilities published after the last CI run
(see [Limits](#limits)).

## Attack scenario

A dependency, direct or transitive, carries a published vulnerability or a hostile release, and a pull request
merges it, either because someone added it or because a lock file was refreshed. The package then ships in
what the team runs and demonstrates: a build-time package executes on the machines that build, a runtime
package in the product.

## Reproduction procedure

Web client, from a copy of `src/web-client/package.json` and `package-lock.json` in an empty directory:

```sh
npm install --package-lock-only --ignore-scripts lodash@4.17.15
npm audit --audit-level=high; echo $?
```

Server, in a project that references a package with a published advisory, for example
`System.Text.Json` 8.0.4:

```sh
dotnet build -c Release -warnaserror
```

Mobile: there is no command to run. The `mobile` job of `.github/workflows/ci.yml` runs `flutter pub get`,
`dart format`, `flutter analyze` and `flutter test`, and none of them reads advisories.

## Observed evidence

| Component | What runs | Observed |
|---|---|---|
| Web client | `npm audit --audit-level=high` in the `web` job, after `npm ci` | committed lock file: `found 0 vulnerabilities`, exit 0. With `lodash@4.17.15` added: `1 high severity vulnerability`, five advisories for lodash, exit 1 |
| Server | no scan step; `dotnet build -warnaserror` in the `server` job | `dotnet list src/server/Area.sln package --vulnerable --include-transitive`: no vulnerable package in any of the 16 projects. With `System.Text.Json` 8.0.4 referenced: the build ends in error `NU1903` (high severity) |
| Mobile (Flutter) | `pub get`, format, analyze, test in the `mobile` job | no step looks at advisories; nothing to observe |

The server line needs a reading. `NU1903` comes from the .NET SDK's own package audit during restore, which
is on by default and which `-warnaserror` turns into an error. It is not a scan the team configured or chose
a threshold for, and nothing in the repository records it firing. The repository sets no `NuGetAudit`
property, and only the high-severity case was observed. It is a safety net that exists, not a control that is documented.

The pull-request gate itself, the red `web` job on GitHub, has not been observed on this repository: what was
observed is the exit code of the command that job runs.

### Finding register

| Id | Component | Package | Advisory | Severity | Decision | Date |
|---|---|---|---|---|---|---|

No finding is registered. Read that as "the scans that exist found nothing and nobody has recorded anything
else", not as "the dependencies are clean": the web scan reported 0 vulnerabilities on 2026-12-15, the
manual server listing reported none, and the mobile dependencies were not examined by anything.

## Protection mechanism

- `web` job of `.github/workflows/ci.yml`: `npm ci`, then `npm audit --audit-level=high`, on every pull
  request to `main` or `dev` and every push to them. `npm audit` reads the committed `package-lock.json`, dev
  dependencies included, and exits non-zero at or above `high`; `moderate` and `low` are printed and do not
  fail the job.
- The job's steps are skipped while `src/web-client/package.json` is absent, and say so in a notice.
- Server: the SDK's restore audit under `-warnaserror`, as described above. Nothing else.
- Mobile: nothing.

## Verification

The attack replayed against the protected component, the web client:

| Input | `npm audit --audit-level=high` | CI job |
|---|---|---|
| the lock file in the repository | exit 0 | green |
| the same lock file plus `lodash@4.17.15` (command injection, prototype pollution) | exit 1 | red, by what `npm audit` returns |

Replayed against the server, the high-severity package fails the build with `NU1903`, as shown above. Not
replayed against the mobile app: its job has no step that could fail on an advisory.

## Limits

- **No server scanner.** The only check is the SDK default described above: not configured, not documented
  until now, not exercised here for moderate or low severities.
- **No Flutter scanner.** `src/mobile/pubspec.lock` is committed, so a tool that reads it could scan it; none
  is in the CI and none was evaluated.
- **Only at pull request and push time.** There is no scheduled run. A vulnerability published after the last
  merge is seen by the next pull request or push to `main` or `dev`, and a green CI says nothing about it
  before then. The result also depends on the advisory database at that moment, so the same lock file can
  turn red without a change.
- **Update proposals are absent.** `.github` holds no dependency update configuration: nobody is told that a
  newer, fixed version exists.
- **Threshold.** The web scan fails at `high` only. A moderate vulnerability merges.
- **A known-vulnerable package is not necessarily exploitable here**, and a vulnerable one with no published
  advisory is invisible to this kind of scan. The scan does not see malicious packages without an advisory.
- **Other inputs are not scanned**: the packages of the documentation site (`documentation/AREA`, whose `docs`
  job installs and builds but does not audit), the container base images of `docker-compose.yml` and the
  Dockerfiles, and the versions of the GitHub Actions the workflows use.

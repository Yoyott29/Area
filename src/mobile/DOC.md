# Mobile progress

Owner: Arthur Vignes. Last updated: 14 December 2026.

Planning sources: the sprint and roadmap pages of the project documentation (`documentation/AREA/src/routes/developer/`). Sprints 3 and later are estimated from the roadmap.

## Overview

| Sprint | Dates | Mobile goal | State |
| --- | --- | --- | --- |
| 1 | 30/11 to 04/12 | Mid-term: tooling, measures, app skeleton | Done |
| 2 | 07/12 to 13/12 | Defense 2 (MVP) | Mobile tasks done, bonus M7 postponed |
| 3 | 14/12 to 18/12 (estimated) | Secure login with an external provider (M3) | Waits for the server |
| 4 | 21/12 to 25/12 (estimated) | Accessibility report, security, leftovers | To do |

## Done

### Sprint 1

- [x] M1: Flutter and Android SDK installed, release `.apk` run on a real phone, TalkBack on the server address screen
- [x] M2 (#25): app skeleton and server address screen
- [x] Build measures written in the mobile page of the documentation

### Sprint 2

- [x] M5 (#45): `.apk` built and served by Docker Compose
- [x] M10 (#85): register and log in with email and password
- [x] M4 (#44): list of automations, on/off switch, executions and their steps
- [x] M8 (#59): "Check now" and the last run of each automation
- [x] M6 (#46): demo script, [DEMO.md](DEMO.md)

### Improvements

- [x] Server validation errors written in the language of the app
- [x] Fixed signing key, so that a new `.apk` updates the installed one
- [x] `mobile` job in the CI: format, analyze, test
- [x] Same look as the web client, app name and icon
- [x] FR and EN buttons on every screen

## To do

### Before Defense 2

- [x] Run the whole project from a clean clone, following the README only
- [x] Rehearse the MVP demo from both the web and the mobile client
- [x] Prepare the explanation of my contribution (#49)
- [x] Update the issues, the GitHub Project and the sprint page
- [x] Check that the `mobile` CI job passes on GitHub

### Next sprints

- [ ] M3: log in with an external identity provider (OIDC with PKCE). The server has no OIDC route yet
- [ ] M7 (#58, bonus): screen to connect services with OAuth2. The server has no route listing connections and its engine does not use the stored tokens yet
- [ ] SEC-AUTH: replayed or unsolicited callback, invalid redirect, then the evidence note
- [ ] Mobile part of the accessibility audit report: method, tool, screens, fixed and not fixed
- [ ] Same services as on the web client
- [ ] Post-mortem and final defense

## Accessibility checks so far

| Check | Scope | Result |
| --- | --- | --- |
| Automated guidelines (contrast, tap target size, labels) | Server address, login, automations, executions | Pass |
| TalkBack on a real phone | All screens, before the new look and the language buttons | Read correctly |
| TalkBack on a real phone | Since then | Not recorded |
| Large font size, keyboard navigation | All screens | Not checked |

## Known limits

- Automations cannot be created or edited in the app: the subject keeps this on the web client.
- The GitHub comment and Gmail nodes have no readable name in the app: their technical type is shown.
- The theme is dark only.
- Error messages of a failed step come from the server as they are, in one language.

# Additional features

Rule: **at least 8 points** (2 × 4 members). A feature counts only if every acceptance criterion works live. The selection can be changed once, at the MVP.

## Selection: 11 points

| Feature | Pts | Owner | Goal | Why we chose it |
| --- | --- | --- | --- | --- |
| ENG-EXT | 2 | Server | Add a connector without touching the engine | We need many connectors; learn to design a stable abstraction |
| ENG-RETRY | 2 | Server | Retry failed steps without running a reaction twice, replay failed runs | Third-party APIs fail; learn idempotency |
| SEC-CRYPTO | 2 | Flexible | OAuth tokens encrypted in the database, key outside the repo | Tokens are our most sensitive data; learn key management |
| SYS-HEALTH | 1 | Flexible | `/health` says which dependency is down | Learn timeouts and service monitoring |
| SEC-AUTH | 2 | Mobile | Secure login (PKCE, rate limits, redirect allow list), shown on mobile too | Learn how OAuth2 login is attacked, on mobile |
| SEC-DEPS | 1 | Web | Vulnerable dependencies block the PR in CI | Three codebases with many packages; learn supply chain risk |
| ENG-ADR | 1 | Web | 3 architecture decision records, one on the workflow engine | Learn to write and defend trade-offs |

3 points of margin, three domains (engineering, security, systems), every member owns a part.

## At the MVP

At least 4 points must show progress. Target: **ENG-EXT, SEC-CRYPTO, SYS-HEALTH, SEC-DEPS (6 points)**. The rest is finished for the final product.

## Watch out

- Each SEC feature needs an evidence note: attack, reproduction, protection, result, limits.
- ENG-RETRY: plan how to avoid duplicate effects in the engine from week 2.
- SEC-AUTH: must be tested on the mobile login early.

# Back-end

Scope: application server (business logic, hooks, OAuth2/OIDC, OpenAPI).

## Criteria

| # | Criterion | Why |
| --- | --- | --- |
| C1 | OpenAPI contract | A test must catch contract drift in CI |
| C2 | Security | OIDC/OAuth2, rate limiting, token encryption |
| C3 | Background work | Hooks run with nobody connected |
| C4 | Team experience | Four weeks to the MVP |
| C5 | Testability | Tests on every contribution |

## Comparison

| Option | C1 OpenAPI | C2 Security | C3 Background | C4 Experience | C5 Tests |
| --- | --- | --- | --- | --- | --- |
| **C# / ASP.NET Core 10** | Built-in generation | OIDC, rate limiter, `AesGcm` built in | Hosted services, Hangfire/Quartz | Team knows C# | xUnit, `WebApplicationFactory` |
| TypeScript / Fastify | Good plugin | Separate packages to maintain | BullMQ, needs Redis | Same language as front | Vitest/Jest |
| Go | Contract-first, generated code | Strong crypto, OIDC via libraries | Goroutines easy, thin schedulers | None | Built-in, fast |

## Evidence

No server code yet. Planned spike: one endpoint in OpenAPI and a test that fails when the response shape changes.

## Decision

**ASP.NET Core 10 (minimal API):** security and background work are in the platform, and the team knows C#.

## Risks

- No server-rendered pages: minimal APIs only (full-stack frameworks are discouraged by the brief).
- If OpenAPI generation is too limited, fallback: TypeScript/Fastify.

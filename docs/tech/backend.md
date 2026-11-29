# Technology selection: back-end

Status: decided · Scope: the application server (business logic, hooks, OAuth2/OIDC, OpenAPI).

## Need

One server that owns all business rules, serves an OpenAPI description tested against the implementation in CI, runs hooks without any client open, and stores third-party tokens safely.

## Criteria

| # | Criterion | Why it matters here |
| --- | --- | --- |
| C1 | OpenAPI contract | A failing test must catch contract drift |
| C2 | Security building blocks | OIDC/OAuth2, rate limiting, encryption of tokens |
| C3 | Background work | Hooks must run with nobody connected |
| C4 | Team experience | Four weeks to an MVP |
| C5 | Testability | Tests in CI on every contribution |

## Comparison (3 languages)

| Option | C1 OpenAPI | C2 Security | C3 Background work | C4 Experience | C5 Testing |
| --- | --- | --- | --- | --- | --- |
| **C# / ASP.NET Core 10 (minimal API)** | Built-in OpenAPI generation; contract test possible in CI | OIDC/OAuth2 client, rate limiter and `AesGcm` encryption are part of the platform | Hosted services; Hangfire or Quartz.NET for scheduling | C# already used by the team | xUnit and `WebApplicationFactory` for in-memory API tests |
| TypeScript / Fastify | Good OpenAPI plugin (schema-first) | Good, but OIDC, rate limit and crypto come from separate packages to monitor | BullMQ or similar, needs Redis | One language for front and back | Vitest/Jest, fine |
| Go | Contract-first with generated code, very clean | Very good standard library crypto; OIDC via libraries | Goroutines are easy; scheduling libraries are thinner | None | Built-in `testing`, fast |

## Evidence

- Not available yet. There is no server code in the repository, so the verdict above comes from reading the documentation, not from a spike.
- Planned spike (1 day, before the MVP): one endpoint exposed through OpenAPI, plus one test that fails when the response shape changes.

## Decision

**ASP.NET Core 10 (minimal API).** Everything we need for security and background work is inside the platform, and the team already knows C#.

## Consequences and risks

- Tied to the .NET ecosystem and container images.
- Full-stack frameworks are discouraged by the brief: we use minimal APIs only, with no server-rendered pages.
- If the spike shows OpenAPI generation is too limited, fallback is schema-first with TypeScript/Fastify.

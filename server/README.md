# AREA server

ASP.NET Core (.NET 10) application server. Architecture: [docs/architecture/area.md](../docs/architecture/area.md).

## Run

```bash
cd server
dotnet run --project src/Area.Api      # http://localhost:8080
```

| URL | What |
| --- | --- |
| `GET /openapi.json` | OpenAPI document of the API |
| `GET /about.json` | Services, actions and reactions, generated from the node registry |

## Test and format

```bash
dotnet test
dotnet format
```

## Layout

| Project | Role |
| --- | --- |
| `src/Area.Abstractions` | Connector contracts: `INodeType`, `ITriggerNode`, `IReactionNode`, `Trigger<,>`, `Reaction<,>`, `AddService` / `AddNode<T>()` |
| `src/Area.Core` | `NodeRegistry` (startup checks), `AboutCatalog` (about.json and JSON Schemas) |
| `src/Area.Connectors.Timer` | Example connector: `timer.every_x_minutes` |
| `src/Area.Api` | Composition root (`Program.cs`), endpoints, OpenAPI |
| `tests/*` | xUnit tests, one project per layer |

Connectors reference only `Area.Abstractions`: they cannot touch the engine, the database or another connector.

## Add a connector

Full walkthrough: [area.md section 9](../docs/architecture/area.md#9-adding-a-new-service-step-by-step). In short:

1. `dotnet new classlib -n Area.Connectors.Xxx` in `src/`, reference `Area.Abstractions`, add it to `Area.sln`.
2. One class per action (`Trigger<TParams, TOutput>`) or reaction (`Reaction<TParams, TOutput>`). Parameters and outputs are records; DataAnnotations (`[Required]`, `[Range]`, `[RegularExpression]`, `[StringLength]`, `[Description]`) become the JSON Schema in `about.json`. See `Area.Connectors.Timer` for an example.
3. An `AddXxxConnector()` extension that calls `AddService(...)` and `AddNode<T>()` for each node.
4. One line in `src/Area.Api/Program.cs`: `builder.Services.AddXxxConnector();`

The registry checks at startup that ids are unique, well formed (`service.name`) and belong to a registered service: a broken connector stops the server at boot. `Area.Api.Tests` checks that every node has a description, a params schema and outputs.

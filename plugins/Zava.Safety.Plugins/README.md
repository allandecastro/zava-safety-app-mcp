# Zava.Safety.Plugins

The Dataverse plug-ins and Custom APIs of Zava Safety, built with [Vela](https://allandecastro.github.io/vela/) on
`Vela.Plugins` (nuget.org). They hold the rules that apply on every write, whether it comes from Microsoft 365 Copilot,
the app or the API.

## Projects

- `src/Zava.Safety.Plugins`: the plug-in package (a Dataverse plug-in package `.nupkg`, not a bare `.dll`).
  - `zava_observation/Plugins/AnonymousObservationPlugin.cs`: observation rules (anonymous reports owned by the site
    team, risk level from the matrix, required fields once triaged, no write on a closed observation).
  - `zava_correctiveaction/Plugins/CorrectiveActionRulesPlugin.cs`: corrective action rules (due date within the
    matrix limit, completion note, the observation closes with its last open action).
  - `GlobalCustomApis/`: `zava_ConfirmTriage` (the only write of a triage: area and equipment required, a good
    practice is refused, the corrective action is created and shared with the site team), `zava_GetMyCorrectiveActions`,
    `zava_GetMyCorrectiveActionDetails`, `zava_CompleteCorrectiveAction`.
- `src/Zava.Safety.Shared`: early-bound models and shared messages.
- `tests/Zava.Safety.Plugins.Tests`: unit tests with `Vela.Testing` (no Dataverse connection).
- `docs/rules/`: the rules per table, each with its test cases.

## Build and test

```bash
dotnet test -c Release        # unit tests
dotnet build -c Release       # builds the package into artifacts/ and copies it into the solution folder
```

The build copies the package to `solution/ZavaSafety/src/pluginpackages/zava_Zava.Safety.Plugins/package/`, where the
unpacked solution expects it, so `pac solution pack` can include it.

## Deploy without the solution

With the Vela CLI, into the solution ZavaSafety (publisher prefix `zava`):

```bash
vela plan  --packages-dir artifacts --solution ZavaSafety
vela apply --packages-dir artifacts --solution ZavaSafety
```

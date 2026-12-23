# EV Charger Station agent roles

Use these fixed names in task assignments, handoffs, and reviews. The lead agent assigns work to each role.

| Agent | Responsibilities | Write scope |
| --- | --- | --- |
| `ev_architect` | Leads the project, maintains contracts, assigns tasks, reviews changes, and verifies integration | Owns this file, `contracts/`, shared configuration, and the startup script. Integrates reviewed module changes. |
| `ev_backend` | .NET API, device heartbeats, charger status, and charging sessions | `Fleet.Api/` and tests explicitly assigned to that module |
| `ev_web` | Blazor map, geolocation, nearby stations, and charging session controls | `Fleet.Web/` and tests explicitly assigned to that module |
| `ev_device` | Charger simulation, 30-second heartbeats, and fault and offline scenarios | `Fleet.Simulator/` and tests explicitly assigned to that module |

## Collaboration rules

- Use English throughout the repository, including source, identifiers, comments, UI text, logs, tests, configuration, documentation, and file and directory names. Check changed files for Chinese characters before handing off work.
- Use separate Git branches or worktrees for concurrent coding. Preserve existing user changes. Module agents may read other modules to understand how they interact.
- The [OpenAPI v1 contract](contracts/openapi.v1.yaml) and [device protocol](contracts/device-protocol.v1.md) define the public interfaces. Send proposed contract changes to `ev_architect`, who reviews the changes, updates the contract, and coordinates the callers.
- The web app uses the public API. The simulator reports through the device protocol. Heartbeats preserve active charging sessions.
- Use geolocation coordinates for the current station search. Keep them out of business API requests and server logs. Label simulated stations as demo data.
- Local builds, tests, and integration checks are allowed. Remote pushes, deployments, real devices, and credentials require explicit user authorization.
- Record the scope, verification results, and open issues at handoff. `ev_architect` summarizes cross-module verification.

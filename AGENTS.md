# EV Charger Station agent workflow

Use the configured agent names in assignments, handoffs, and reviews. Workflow roles define how a task proceeds. Module roles define ownership of the code.

## Workflow roles

| Agent | Responsibilities | Write scope |
| --- | --- | --- |
| `ev_orchestrator` | Defines scope and acceptance criteria, assigns agents, coordinates contracts, and integrates verified changes. This role acts as `ev_architect`, the project lead referenced by the module agents. | `AGENTS.md`, agent configuration, `contracts/`, shared configuration, and the startup script. Integrates reviewed module changes. |
| `ev_qa` | Reproduces defects, verifies the original issue after a fix, and checks affected behavior and cross-module flows. | Scratch files for local verification. |
| `ev_review` | Independently reviews the proposed change for correctness, contract compatibility, regressions, and verification coverage. | Read-only repository access. |
| `ev_fix` | Implements an assigned fix and runs targeted self-checks before handing off the revision. | Files assigned within the applicable module scope. |

## Module roles

| Agent | Responsibilities | Write scope |
| --- | --- | --- |
| `ev_backend` | .NET API, device heartbeats, charger status, and charging sessions | `Fleet.Api/` and tests explicitly assigned to that module |
| `ev_web` | Blazor map, geolocation, nearby stations, and charging session controls | `Fleet.Web/` and tests explicitly assigned to that module |
| `ev_device` | Charger simulation, 30-second heartbeats, and fault and offline scenarios | `Fleet.Simulator/` and tests explicitly assigned to that module |

## Execution modes

- **Plan** defines scope, assignments, and acceptance criteria. Use this mode for a general multi-agent request without a stated execution mode or task.
- **QA** runs the requested checks and reports reproducible findings. Tracked files stay unchanged.
- **QA + Fix** reproduces issues, implements authorized fixes, and verifies them before integration.

## Executable workflow

Run the workflow from the repository root with the .NET 9 SDK, Git, and an authenticated Codex CLI on PATH.

```powershell
dotnet run --project .\tools\Workflow -- plan "Define acceptance checks for starting and stopping a demo session."
dotnet run --project .\tools\Workflow -- qa "Verify start and stop behavior against the v1 contract."
dotnet run --project .\tools\Workflow -- qa-fix "Reproduce and fix incorrect session state after stop."
```

The entry point reads the configured role instructions from the starting commit and runs each assigned phase in a separate Codex session. Plan and QA work from a committed snapshot. QA can build and test in its isolated worktree. Review uses read-only access.

QA + Fix requires a clean checked-out branch because a successful run fast-forwards that branch locally. The workflow checks the fix against the planned write paths, commits it in isolation, and gives QA and Review separate worktrees at the exact candidate commit. Both results must identify that full commit ID. Integration requires QA Pass, Review Approved, and an unchanged target branch and base revision.

A failed check goes back to Fix. Every new candidate receives fresh QA and Review results. A blocked check, invalid or mismatched result, or exhausted attempt limit stops the workflow before integration. Use `--max-attempts` to adjust the default of three and `--timeout` to set the time limit per agent in seconds. The entry point prints stage results as JSON lines and does not push.

Run the workflow's simulated-agent tests with `dotnet run --project .\tools\Workflow.Tests`.

## Handoffs and integration

1. The orchestrator records the requested mode, scope, acceptance criteria, module owners, and workspaces. The active session dispatches assignments when a delegated orchestrator cannot spawn agents.
2. QA records the tested revision and environment, reproduction steps, expected and actual behavior, and evidence. QA mode ends with this report.
3. In QA + Fix mode, the orchestrator assigns one implementer per fix, either `ev_fix` or the relevant module agent. The implementer returns the revision or diff, the affected files, self-check results, and open issues.
4. QA verifies the fix and relevant regressions. Review inspects the same revision independently of the author. These checks may run in parallel. QA reports Pass, Fail, or Blocked. Review reports Approved or Changes requested with concrete findings.
5. The orchestrator returns failures and requested changes to the implementer and requests fresh checks on the revised diff. Integrate after QA passes and review approves the revision. Report the integrated scope, verification results, and any open issues.

## Collaboration rules

- Stay within the assigned scope. Preserve existing behavior and public contracts unless the accepted task explicitly changes them. Avoid unrelated refactors.
- When changing code, follow existing conventions, reuse established helpers, and keep responsibilities focused without introducing unnecessary abstractions.
- Run targeted checks for changed behavior and affected regressions. Report what ran, what failed, and what could not be verified; never claim an unrun check passed.
- Use English throughout the repository, including source, identifiers, comments, UI text, logs, tests, configuration, documentation, and file and directory names. Check changed files for Chinese characters before handing off work.
- Use the assigned separate Git branch or worktree for concurrent coding. Preserve existing user changes. Module agents may read other modules to understand how they interact.
- The [OpenAPI v1 contract](contracts/openapi.v1.yaml) and [device protocol](contracts/device-protocol.v1.md) define the public interfaces. Send proposed contract changes to `ev_orchestrator`, who reviews the changes, updates the contract, and coordinates the callers.
- The web app uses the public API. The simulator reports through the device protocol. Heartbeats preserve active charging sessions.
- Use geolocation coordinates for the current station search. Keep them out of business API requests and server logs. Label simulated stations as demo data.
- Local builds, tests, and integration checks are allowed. Remote pushes, deployments, real devices, and credentials require explicit user authorization.

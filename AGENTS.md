# EV Charger Station agent workflow

Use the configured agent names in assignments, handoffs, and reviews. Assign implementation work by module and file scope.

## Workflow roles

| Agent | Responsibilities | Write scope |
| --- | --- | --- |
| `Orchestrator_agent` | Defines scope and acceptance criteria, assigns agents, coordinates contracts, and integrates verified changes. | `AGENTS.md`, agent configuration, `contracts/`, shared configuration, and the startup script. Integrates reviewed module changes. |
| `QA_agent` | Reproduces defects, verifies the original issue after a fix, and checks affected behavior and cross-module flows. | Scratch files for local verification. |
| `Review_agent` | Independently reviews the proposed change for correctness, contract compatibility, regressions, and verification coverage. | Read-only repository access. |
| `Implementer_agent` | Implements assigned features and fixes and runs targeted self-checks before handing off the revision. | Assigned module paths and explicitly assigned tests. |

## Module responsibilities

- **Backend** covers `Fleet.Api/` and its assigned tests. Preserve server receipt timestamps, offline timing, status precedence, and active sessions across heartbeats. Keep session starts atomic.
- **Web** covers `Fleet.Web/` and its assigned tests. Use the public API for fleet and session operations. Verify affected browser behavior when available.
- **Simulator** covers `Fleet.Simulator/` and its assigned tests. Preserve startup heartbeats, the 30-second cadence, and repeatable fault and recovery scenarios. Simulate offline devices by withholding heartbeats and leave session state to the API.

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

A failed check goes back to `Implementer_agent`. Every new candidate receives fresh QA and Review results. A blocked check, invalid or mismatched result, or exhausted attempt limit stops the workflow before integration. Use `--max-attempts` to adjust the default of three and `--timeout` to set the time limit per agent in seconds. The entry point prints stage results as JSON lines and does not push.

Run the workflow's simulated-agent tests with `dotnet run --project .\tools\Workflow.Tests`.

## Handoffs and integration

1. The orchestrator records the requested mode, scope, acceptance criteria, affected modules, and workspaces. The active session dispatches assignments when a delegated orchestrator cannot spawn agents.
2. QA records the tested revision and environment, reproduction steps, expected and actual behavior, and evidence. QA mode ends with this report.
3. In QA + Fix mode, the orchestrator assigns each fix to `Implementer_agent` with explicit module and file scope. The implementer returns the revision or diff, the affected files, self-check results, and open issues.
4. QA verifies the fix and relevant regressions. Review inspects the same revision independently of the author. These checks may run in parallel. QA reports Pass, Fail, or Blocked. Review reports Approved, Changes requested, or Blocked under the review standard below.
5. The orchestrator returns failures and requested changes to the implementer and requests fresh checks on the revised diff. Integrate after QA passes and review approves the revision. Report the integrated scope, verification results, and any open issues.

## Code review standard

- Inspect the diff against the task and trace changed behavior through its affected callers and contracts. Review error handling, boundary cases, compatibility, shared state, concurrency, and unsafe input or data handling where relevant.
- Check that regression tests would fail for the defect or behavior change they claim to cover. Record which checks or evidence apply to this revision and which could not be verified.
- Treat a confirmed correctness, compatibility, security, or data-integrity defect as blocking. Missing targeted regression coverage for a material behavior change is also blocking. Keep optional improvements separate from blockers.
- State the exact commit SHA. For each finding, name the file and line, explain the expected and actual behavior or concrete impact, and state the change needed. Approve only with no blockers and adequate evidence. Report Blocked when a material part of the review cannot be verified.
- The executable workflow rejects approval reports that contain blocking findings and change requests that lack a blocking finding.

## Collaboration rules

- Stay within the assigned scope. Preserve existing behavior and public contracts unless the accepted task explicitly changes them. Avoid unrelated refactors.
- When changing code, follow existing conventions, reuse established helpers, and keep responsibilities focused without introducing unnecessary abstractions.
- Run targeted checks for changed behavior and affected regressions. Report what ran, what failed, and what could not be verified; never claim an unrun check passed.
- Use English throughout the repository, including source, identifiers, comments, UI text, logs, tests, configuration, documentation, and file and directory names. Check changed files for Chinese characters before handing off work.
- Use the assigned separate Git branch or worktree for concurrent coding. Preserve existing user changes. Read other modules as needed to understand how they interact.
- The [OpenAPI v1 contract](contracts/openapi.v1.yaml) and [device protocol](contracts/device-protocol.v1.md) define the public interfaces. Send proposed contract changes to `Orchestrator_agent`, who reviews the changes, updates the contract, and coordinates the callers.
- The web app uses the public API. The simulator reports through the device protocol. Heartbeats preserve active charging sessions.
- Use geolocation coordinates for the current station search. Keep them out of business API requests and server logs. Label simulated stations as demo data.
- Local builds, tests, and integration checks are allowed. Remote pushes, deployments, real devices, and credentials require explicit user authorization.

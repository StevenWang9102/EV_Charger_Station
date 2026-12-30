# EV Charger Station

Install the .NET 9 SDK. On Windows, double-click `Start-Demo.cmd`. It builds the demo, starts the services, and opens the browser when the web app is ready.

To start from PowerShell, run this command from the repository root.

```powershell
powershell -ExecutionPolicy Bypass -File .\Start-Demo.ps1
```

The default Web address is [http://localhost:5080](http://localhost:5080/). If a default port is busy, the launcher picks a free port and prints the actual addresses. Press Ctrl+C in the launcher window to stop the three services.

To open the demo on a phone connected to the same network, append `-Lan` and use the address printed by the script. Windows Firewall must allow inbound TCP on the Web port printed by the launcher. The demo location works over LAN HTTP. Phone geolocation requires trusted HTTPS. On the computer, the browser can grant location access to localhost.

## Components

| Component | Responsibility |
| --- | --- |
| Fleet.Simulator | Sends device heartbeats on startup and every 30 seconds. |
| Fleet.Api | Accepts heartbeats, lists chargers and their availability, and manages charging sessions. |
| Fleet.Web | Shows a Blazor map and charger list. Its server calls the API through FleetClient. |

The API keeps device state and sessions in memory and protects both with the same lock. At most one concurrent request can start a session on a charger. `TimeProvider` is injected into the fleet service. Preserve the atomic session constraint when moving to a database. The demo runs a single API instance and restarts reset its state.

## Interfaces and ownership

Refer to the [OpenAPI contract](contracts/openapi.v1.yaml) for routes, payloads, and status codes, and the [device protocol](contracts/device-protocol.v1.md) for heartbeat timing and state transitions. [AGENTS.md](AGENTS.md) defines module ownership and repository conventions.

The page refreshes charger status every five seconds. The map starts in Auckland and can center on an authorized browser location. The list orders stations by straight-line distance. The session controls simulate charging and do not connect to hardware, metering, or payment services.

## Pull request checks

PR CI builds the application and test projects in Release with warnings treated as errors. It runs workflow regression tests and xUnit tests for fleet state and the HTTP API. The API test report is available as a TRX artifact on the workflow run.

Run the same checks from the repository root in PowerShell.

```powershell
dotnet build EV.Charger.sln --configuration Release -warnaserror
dotnet build tools/Workflow.Tests/Workflow.Tests.csproj --configuration Release -warnaserror
dotnet run --project tools/Workflow.Tests/Workflow.Tests.csproj --configuration Release --no-build
dotnet build tests/Fleet.Api.Tests/Fleet.Api.Tests.csproj --configuration Release -warnaserror
dotnet test tests/Fleet.Api.Tests/Fleet.Api.Tests.csproj --configuration Release --no-build
```

The API tests use an in-memory ASP.NET Core test host and a controllable clock for heartbeat expiry. They require no running demo services or real chargers.

## Render deployment

The repository includes a Render Blueprint for the API and web applications:

- [render.yaml](render.yaml) creates `ev-charger-api` and `ev-charger-web` on the free plan.
- Both services deploy from the `release` branch and expose `/health` checks.
- The web service receives the API's public HTTPS URL through `FleetApi`. Render free web services cannot receive private network traffic.
- Pushes to `release` run the GitHub Actions CI workflow before deployment.

To enable the deployment:

1. Create a Render account and connect this GitHub repository.
2. In Render, create a Blueprint from [render.yaml](render.yaml).
3. Confirm that the Blueprint branch is `release`.
4. Use Render's **After CI Checks Pass** auto-deploy setting if the repository owner wants deployment to wait for the `CI` workflow.
5. Push or merge to `release` to trigger the first deployment.

For services configured directly in the Render dashboard, set `FleetApi` on the web service to the public HTTPS URL shown on the API service. After deploying the API, check `/health` and `/api/v1/chargers` on that URL. A free API can take about a minute to wake up after inactivity. The web service retries charger requests while it starts.

The Blueprint deploys the API and web service. Run the simulator separately and set its `FleetApi` to the deployed API URL to report demo heartbeats. Until heartbeats arrive, the API lists chargers as Offline. The API stores all chargers and sessions in memory, and a restart resets that state.

## Roadmap

1. Demo the station search, heartbeat, status, and charging session flows with four seeded chargers.
2. Add persistence, device registration and deactivation, site administration, user identity, session ownership, and module tests.
3. Integrate real devices with per-device identity, TLS, replay protection, command acknowledgments, and observability. Add an adapter for the deployed protocol as needed.
4. Run multiple API replicas against shared persistent state, then add messaging, live updates, deployment, and monitoring.

The demo API is unauthenticated. Use it on the local machine or a trusted network.

## Configure demo chargers

Edit `config/chargers.json` and restart the demo to add, remove, or update stations. Each entry defines a unique ID, display name, latitude and longitude in decimal degrees, power in kW, and a simulation condition. Use `Ready` to report availability, `Faulted` to report a fault, or `Offline` to withhold heartbeats. The default catalog includes five simulated chargers in Auckland, five in Greater Wellington, and four in San Francisco.

For an existing build or deployment, set `FleetChargerCatalog` to the absolute path of a custom JSON file before starting the API and simulator, or before launching `Start-Demo.cmd`. Both services read the catalog at startup. The API's runtime status and sessions are still derived from heartbeats and session requests.

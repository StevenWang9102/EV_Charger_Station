# Device heartbeat and session semantics v1

This contract follows the current Fleet.Api, Fleet.Simulator, and Fleet.Web implementations. See [OpenAPI v1](openapi.v1.yaml) for HTTP routes and JSON schemas.

## Heartbeats

The simulator sends its first heartbeat immediately and sends subsequent heartbeats every 30 seconds. Send JSON over HTTP POST to the pre-registered charger ID in the path. Charger IDs and condition values are case-sensitive. The allowed conditions are `Ready` and `Faulted`.

```http
POST /device/v1/ev-01/heartbeat
Content-Type: application/json

{"condition":"Ready"}
```

The server checks the condition before looking up the device. It returns an empty 204 on success, 400 for an invalid condition, and 404 for a valid heartbeat sent to an unknown device. Each accepted heartbeat updates the condition and the server's UTC receipt time. Repeated heartbeats refresh that time.

## Charger status

When listing chargers, the server uses the first matching row.

| Status | Condition |
| --- | --- |
| `Offline` | The server has never accepted a heartbeat or at least 75 seconds have passed since the last accepted heartbeat. |
| `Faulted` | The charger is online and last reported `Faulted`. |
| `Charging` | The charger is online, last reported `Ready`, and has an active session. |
| `Available` | The charger is online, last reported `Ready`, and has no active session. |

The server evaluates status when listing chargers or starting a session. An active session survives offline and faulted states. A charger that reports `Ready` again returns to `Charging` if its session still exists. A matching session may be stopped in any charger state.

Only an `Available` charger can start a session. Checking status and creating the session are atomic within one API instance. At most one of two concurrent requests to start a session on the same charger succeeds. The success response is a UUID encoded as a JSON string. An unknown or unavailable charger returns 409.

## Demo scope

The simulator reports `Ready` for ev-01 and ev-02 and `Faulted` for ev-03. It sends no heartbeat for ev-04. The default charger catalog also includes Auckland and Greater Wellington. The API and simulator load the directory from the same configurable JSON catalog. Status and sessions are kept in memory. The unauthenticated API is intended for a local or trusted network demo. Real device integration requires authentication, TLS, command acknowledgments, and persistent storage.

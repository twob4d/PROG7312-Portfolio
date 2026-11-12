> Historical Part 2 report and evidence snapshot. Its setup and future-module statements describe that phase; use the repository's current README for Part 3 build and run instructions.

# Smart-X Part 2

Smart-X combines the Part 1 sensor ingestion workspace with a Part 2 real-time command stream. Operators can inspect incoming telemetry, find devices by name, MAC address, location, category or alert state, issue simulated actuator overrides, and review evidence-based suggestions. The mesh routing module remains a placeholder for the final project.

## Run the application

From the repository root:

```powershell
dotnet run --project SmartX/SmartX/SmartX.csproj
```

Open `http://localhost:5048`. Select **API Key** and use the local development key `smartx-local-key`, then choose **Command stream & history** from the operating-mode menu or **Command stream** in the workspace navigation. The development key is a local fallback in `ApiKeyVerifier`; configure `Authentication:ApiKey:Key` for a different environment. Guest mode has a separate read-only seeded feed, so use operator mode to record searches or commands.

The navigation keeps Part 1 sensor data ingestion and Part 2 command history in the same workspace. Switching views does not clear the command page's search and control state, and the page refreshes its telemetry snapshot every three seconds.

### Run with Docker

Start Docker Desktop with Linux containers enabled. From the repository root, build the image and run it in PowerShell:

```powershell
docker build -t smartx:part2 .
docker run -d --name smartx -p 127.0.0.1:5048:8080 -e ASPNETCORE_ENVIRONMENT=Development -v smartx-data:/app/data -v smartx-keys:/app/.data-protection smartx:part2
```

Open `http://localhost:5048`. Select **API Key** and enter `smartx-local-key`. The example uses Development mode for the local API key and HTTP login, and binds only to your computer's loopback address. Port `5048` is on your computer and port `8080` is inside the container. If port `5048` is already in use, change the middle number in `-p 127.0.0.1:5048:8080` and open that new localhost port.

The `smartx-data` volume keeps registered devices, command and search history, predictive incidents, and encrypted attachments. The `smartx-keys` volume keeps the gateway's authentication keys. Both survive stopping or replacing the container. The Docker container starts with its own data; existing files in your local `SmartX/SmartX/App_Data` folder are not copied into these volumes.

To stop and restart the same container:

```powershell
docker stop smartx
docker start smartx
```

After changing the code, replace the container while keeping both volumes:

```powershell
docker stop smartx
docker rm smartx
docker build -t smartx:part2 .
docker run -d --name smartx -p 127.0.0.1:5048:8080 -e ASPNETCORE_ENVIRONMENT=Development -v smartx-data:/app/data -v smartx-keys:/app/.data-protection smartx:part2
```

Use `docker logs smartx` to check startup messages. The health endpoint is `http://localhost:5048/api/health`.

## Part 2 features and data structures

The gateway receives real or simulated device packets through `POST /api/telemetry`. The **Simulate a sensor reading** control uses that same API route. `CommandStreamService` holds the named structures below:

| Structure | Purpose |
| --- | --- |
| `TelemetryQueue` (`Queue<DeviceTelemetry>`) | Processes ordinary packets in first-in, first-out order. |
| `CriticalAlertQueue` (`PriorityQueue<DeviceTelemetry, int>`) | Processes critical packets ahead of ordinary packets. |
| `CommandUndoStack` (`Stack<DeviceCommand>`) | Reverses the latest eligible manual override safely. |
| `DeviceRegistry` (`Dictionary<Guid, SensorDevice>`) | Finds registered devices directly by their unique IDs. |
| `SensorTimeline` (`SortedDictionary<DateTimeOffset, List<DeviceTelemetry>>`) | Keeps readings in time order, including readings with the same timestamp. |
| `DisconnectedNodes` and active-error `HashSet`s | Track unique warnings and suppress duplicate disconnect or critical alerts. |

Critical thresholds are moisture below 20%, power above 700 W, and temperature outside 0-40 °C. The command page shows priority alerts, a sorted telemetry timeline, current actuator state, an override ledger, recent searches, learned patterns, and suggested actions. The device registry can be searched by name, MAC address or location and filtered by category and active alert state.

### Manual overrides

Operators can activate or deactivate a simulated pump, relay or valve, add a reason, and optionally set a return timer. The API accepts durations from 1 to 3600 seconds; the UI offers common durations. A timed override restores the previous state when it expires, or the operator can end it early. **Undo last** reverses the latest eligible manual command without crashing when there is nothing to undo. Commands and automatic returns appear in the ledger, and later simulated actuator readings follow the commanded state. No physical hardware is controlled.

`GET /api/command-stream` returns the dashboard snapshot. Operators use `POST /api/command-stream/search`, `POST /api/command-stream/commands`, `POST /api/command-stream/undo`, and `POST /api/command-stream/overrides/{deviceId}/revert`. Command, search, incident and timer history is saved under the configured `Storage:Path` (default `App_Data`). This local data directory is ignored by Git.

## How the predictive engine learns

The engine records each critical sensor fault as an incident. A normal reading resolves that incident. A dictionary-backed pattern index associates focused device searches and the first state-changing operator command made within ten minutes of a fault. It groups incidents by sensor, metric, target device and action over a rolling 30-day window. Broad category or alert-only filters are still recorded but cannot train a device-specific pattern. A command later undone by the operator does not count as successful evidence; a timed override that returns as planned does.

A command pattern becomes **Ready** only after the same response appears in at least two separate resolved incidents and at least 60% of that sensor's resolved incidents support it. The target actuator must also be online and in the same facility before an action is suggested. Repeated focused searches can teach a device-lookup suggestion even without a command. The displayed pattern score is the smoothed ratio `(matching incidents + 1) / (resolved incidents + 2)`. It ranks historical support and is not a probability that an action is safe.

The engine also evaluates current moisture, power and temperature values. Critical and near-threshold readings can create insights **before** the next search. With at least three readings, it checks a consistent time-based trend and shows a forecast only when the trend projects a threshold crossing within five minutes. The dashboard explains which earlier incidents and searches support each learned recommendation. Suggestions are advisory: selecting **Review override** prepares the control form, and only an operator can issue the command.

### Recorded evidence

The following results were observed on the local development gateway on **14 October 2026**. All readings, searches and commands went through the application's API. No history file was edited to manufacture a pattern. Before the original evidence run, the gateway had three resolved incidents and no learned patterns. Twelve new resolved incidents, twelve focused searches and twelve matching state-changing commands produced the first two Ready patterns. At the start of this screenshot run, further operator-created evidence had brought the local copy to 18 resolved incidents, 30 recorded searches and three Ready patterns:

| Observed pattern | Matching command incidents | Focused search incidents | Score | Status |
| --- | ---: | ---: | ---: | --- |
| Main Inverter high power -> deactivate Smart Relay | 6 of 6 | 6 | 88% | Ready |
| Grow Bed B low moisture -> activate Pump A | 3 of 3 | 3 | 80% | Ready |
| Reservoir Alpha low moisture -> activate Pump A | 6 of 7 | 6 | 78% | Ready |

![Learned response patterns with incident and search counts](screenshots/predictive-patterns.jpg)

With Pump A inactive and Smart Relay active, a fresh **24% Reservoir Alpha moisture** reading and **660 W Main Inverter power** reading produced early-warning suggestions to consider activating the pump and deactivating the relay. These were returned without a new search. Each suggestion cited its matching response incidents and preceding search incidents; neither command was executed automatically.

![Suggested pump and relay actions backed by earlier incidents](screenshots/predictive-suggestions.jpg)

A later focused search for **Pump A** showed a live warning for Reservoir Alpha beside the matching device, cited six earlier command and search episodes, and offered a link to review the device control. The search was recorded in recent history. This demonstrates that searching contributes to and uses the predictive evidence.

![Search intelligence linking Pump A to Reservoir Alpha and earlier responses](screenshots/predictive-search.jpg)

These screenshots reflect one local data set. Because `App_Data` is ignored by Git, a fresh checkout must build its own history through the application. Live early-warning readings age out after ten minutes without a new reading, while recorded patterns persist across restarts.

### Reproduce the evidence yourself

1. Sign in as an operator and open **Command stream & history**. The **Learned response patterns** panel shows any already recorded patterns.
2. To create a new pattern, send a critical reading such as **12% moisture** for Reservoir Alpha. Search for a related actuator such as **Pump A**, issue a state-changing override, then send a normal reading such as **65% moisture** to resolve the incident.
3. Repeat that sequence in a separate incident. Return the actuator to its starting state between incidents so the next override changes its state. After two matching resolved incidents and sufficient support, the pattern can become Ready.
4. To see how searching contributes, look at **Search intelligence** after a focused search. Broad filters alone do not train a specific device match.
5. To see a recommendation before searching, keep Pump A inactive and Smart Relay active, then send **24% moisture** for Reservoir Alpha and **660 W power** for Main Inverter. Open **Suggested actions** and review the cited counts. The dashboard does not issue the suggested overrides for you.

The simulator offers normal, early-warning and critical values for moisture, power and temperature. It sends readings through the gateway just as a device would, making the workflow repeatable without hardware.

## Brief coverage and verification

- **Navigation:** Part 1 ingestion and Part 2 command history are available from the operating-mode menu and workspace navigation; the final-project mesh module is labelled as planned.
- **Responsive command page:** live readings, search and filters, simulated controls, undo, history, priority alerts and learned suggestions are integrated with the API.
- **Collections:** FIFO and priority queues, an undo stack, direct device lookup, a sorted timeline and unique alert sets are used for their stated purposes.
- **Predictive actions:** incidents connect real telemetry with focused searches and manual commands, while live warnings and trends can produce proactive insights.

Run the behavior tests with:

```powershell
dotnet test SmartX/SmartX.Tests/SmartX.Tests.csproj
```

The tests cover incident counting, search links, power deactivation, insufficient evidence, exclusion of broad filters, forecasts, undo, timed returns and priority packet ordering.

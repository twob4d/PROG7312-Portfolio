# Smart-X Part 3

Smart-X brings the Part 1 sensor workspace, the Part 2 command stream, and the Part 3 mesh routing workspace into one application. The gateway is an ASP.NET Core API and the browser client is Blazor WebAssembly. Part 3 adds a weighted network graph, gateway reachability, sensor-to-gateway routes, and timestamp-filtered telemetry history. The seeded devices make the workflow usable without ESP32 hardware. Wireless links and actuator actions are simulated.

## Run the application

### Local .NET setup

Install the **.NET 10 SDK** and use a modern browser. The first package restore needs an internet connection. From the repository root, run:

```powershell
dotnet restore SmartX/SmartX.Tests/SmartX.Tests.csproj
dotnet build SmartX/SmartX/SmartX.csproj
dotnet test SmartX/SmartX.Tests/SmartX.Tests.csproj
dotnet run --project SmartX/SmartX/SmartX.csproj --launch-profile http
```

Open `http://localhost:5048`. This local run serves the API and the Blazor client from the same ASP.NET Core host. `http://localhost:5048/api/health` checks the gateway, and `http://localhost:5048/swagger` shows the API in Development mode.

Choose **Guest** and **Enter as guest** to explore the seeded, read-only demonstration. To register devices, submit readings, or use command controls, choose **API Key** and enter the local Development key `smartx-local-key`. This key is a fallback in `ApiKeyVerifier` for Development only. Configure `Authentication:ApiKey:Key` for other environments. Firebase email/password and Google sign-in are available when their provider settings are configured. Do not put production keys in the repository.

### Run the separated frontend and backend with Docker

Start Docker Desktop with Linux containers enabled. Stop the local `dotnet run` process first, since both run modes use port `5048`. From the repository root, run:

```powershell
docker compose up --build -d
docker compose ps
```

Open `http://localhost:5048`. Compose builds two images. The **frontend** container uses Nginx to serve the published Blazor files and forwards `/api` and `/swagger` to the **backend** container. Only the frontend is bound to `127.0.0.1:5048` on your computer. The backend stays on the internal Compose network, so browser API requests and session cookies use the same origin.

The Compose file uses Development mode for the local demonstration. Guest mode and the Development key above work in Docker too. Docker starts with its own data, so files from a local `SmartX/SmartX/App_Data` directory are not copied into the containers. The `app_data` volume keeps registered devices, command evidence, and encrypted attachments. The `data_protection` volume keeps authentication and attachment-protection keys. Both volumes survive `docker compose down`. The Part 3 AVL history index is held in memory. After a backend restart, the earlier readings are gone and the index is rebuilt from seeded and new simulated readings.

Useful Docker commands:

```powershell
docker compose logs -f backend
docker compose down
docker compose up --build -d
```

The first command follows backend logs until you press Ctrl+C. The second stops the containers and keeps their named volumes. The third rebuilds and starts them after code changes. If port `5048` is busy, set another host port before starting Compose, for example `$env:SMARTX_PORT = 5050`, then open `http://localhost:5050`.

## Part 3 features and data structures

Open **Mesh routing & topology** from the operating-mode menu, or **Mesh routing** from the workspace navigation. The other two modes remain available in the same application. The mesh page shows the active sensors, modeled links, minimum spanning tree cost, and selected route cost. It also has a draggable network map, a route panel, a connectivity panel, and telemetry history for the selected sensor.

| Structure or algorithm | Role in Part 3 |
| --- | --- |
| Per-sensor AVL trees in `TelemetryHistoryIndex` | Index readings by UTC timestamp and arrival sequence so duplicate timestamps remain distinct and date ranges can be queried efficiently. Subtree sizes support fast match counts. |
| Weighted, undirected graph in `MeshGraph` | Represents the gateway and sensors as vertices and candidate wireless links as edges with estimated costs. |
| Breadth-first search | Finds sensors reachable from the gateway, their discovery order, and their hop counts. Sensors not visited are reported as unreachable. |
| Kruskal's algorithm with disjoint sets | Selects the lowest combined-cost links without cycles. Disconnected components produce a minimum spanning forest. |
| Dijkstra's algorithm with `PriorityQueue` | Finds the lowest-cost route from the selected sensor to the gateway across the full active graph. |

The AVL index keeps at most **16,384 readings across sensors** in memory. In a balanced tree, insertion and the boundary counts take **O(log n)**, while returning `k` range results takes **O(log n + k)**. The history API returns at most 500 of the newest matching readings in one request. This is a recent-history index, not a durable archive.

`MeshGraph.Build` creates candidate links from deployment location groups and signal strength. Weaker signals and longer modeled jumps increase link cost. These costs are estimates, not radio distance or measured electrical power. The graph removes an offline sensor's existing links before recalculating routes. It does not invent a new connection to make an outage look successful.

Breadth-first search takes **O(V + E)** for `V` vertices and `E` active links. Kruskal's link sort takes **O(E log E)**. Dijkstra finds the selected sensor's least-cost route using non-negative link weights. **The minimum spanning tree and the shortest individual route answer different questions:** the tree minimizes the total cost of links across the network, while Dijkstra can use a non-tree link to find a cheaper path for one sensor. The page displays both results rather than treating them as the same route.

### Use the mesh workspace

1. Select a sensor in **Trace sensor**. The list shows each name and unique MAC address. You can also click a node on the map. The dashed highlighted route, route steps, hop count, and cost update for that sensor.
2. Drag a node icon or name card to separate crossing links. The links follow its display position. **Reset layout** restores the default positions. Moving a drawing does not change the calculated graph.
3. Choose a sensor in **Test node outage** to remove that node's links for a read-only calculation. Compare the route and the **Connectivity & failover** lists, then choose **None · live status** to return to the current device status. This test does not change the registered device.
4. In **Sensor telemetry history**, set **From** and **To**, choose how many recent results to show, and select **Apply range**. **Clear** removes the time bounds. The table lists timestamp, metric, and value, along with the count of matching retained readings.

The map draws up to 48 nodes to stay readable. Route, reachability, and tree calculations use the full network returned by the API. For a larger registry, use the sensor selector and result panels to inspect sensors beyond the drawn set.

## Recorded Part 3 evidence

These screenshots were captured from the running application on 12 November 2026. They show **different moments** of the simulator, so the active-node count, tree cost, and history count do not all belong to one network snapshot. A fresh run will produce different readings and can show a different temporary device status.

The mesh summary shows **6 of 7 active sensors**, **11 modeled links**, a spanning-tree cost of **98**, and a selected route cost of **15**. The controls show the selected sensor by name and MAC address and provide a read-only outage selector.

![Mesh summary and sensor and outage controls](docs/screenshots/mesh-summary.png)

The map shows named sensor cards with MAC addresses, device icons, link types, and an offline Pump A. The highlighted path and link endpoints remain visible while nodes can be moved for a clearer view.

![Active network map with sensor labels and an offline device](docs/screenshots/mesh-network-map.png)

In another capture, the selected Reservoir Alpha route has **one hop** to the gateway at modeled cost **15**. The Kruskal panel reports **six tree links** at combined cost **102**. The separate values make the difference between a sensor route and a network-wide tree visible.

![Sensor-to-gateway route beside the minimum spanning tree summary](docs/screenshots/mesh-route.png)

The breadth-first search panel shows a snapshot with **7 reachable sensors**, **0 disconnected**, and **0 offline**. It lists gateway discovery order, hop counts, and MAC addresses.

![Gateway connectivity and breadth-first discovery order](docs/screenshots/mesh-connectivity.png)

The AVL history panel shows a date range returning **10 matching readings** for a sensor with **377 retained readings**. It displays the newest matching readings with their timestamps, metric, and values. The **Show** selector limits the number returned, while the matching count describes the retained readings in the chosen range.

![Timestamp range filter and matching sensor telemetry history](docs/screenshots/mesh-history.png)

### Reproduce the evidence yourself

1. Start the application locally or with Docker, sign in as **Guest** or an operator, and open **Mesh routing & topology**. Guest data is separate from operator data.
2. Use **Trace sensor** to select Reservoir Alpha or another sensor. Check the route panel and the highlighted map path. Drag a node and use **Reset layout** to restore it.
3. Choose a sensor in **Test node outage**. Check whether the route changes or the sensor appears under **Cannot reach gateway**. Return the selector to **None · live status** when finished.
4. Wait for simulated readings, then apply a short time range in **Sensor telemetry history**. Expand or clear the range to compare the result count. Readings are not guaranteed to match the screenshot values.

## API and project layout

`SmartX/SmartX` contains the API controllers, authentication, services, AVL index, and graph algorithms. `SmartX/SmartX.Client` contains the Blazor views. The client links the shared contracts in `SmartX/SmartX/Contracts`, so the browser and server use the same response types. `SmartX/SmartX.Tests` contains the behavior tests. The local .NET run uses one host, while Docker publishes the client as static files and runs the backend separately.

| Route | Purpose |
| --- | --- |
| `GET /api/mesh` | Returns the current graph, BFS traversal, minimum spanning tree or forest, and selected route. Optional `target` and `offline` query values accept a sensor GUID or MAC address. |
| `GET /api/mesh/history/{sensorId}` | Queries the selected sensor's retained readings. Optional `from`, `to`, and `limit` parameters control the range and returned count. `limit` must be between 1 and 500. |
| `GET /api/health` | Checks that the gateway is running. |

The mesh and history routes require a session. Guest requests use isolated demonstration data. The browser UI supplies the session and query values when you use the controls above.

## Brief coverage and verification

- **Integration:** Part 1 ingestion, Part 2 command history, and Part 3 topology are available from the same menus and workspace.
- **Historical data:** per-sensor AVL trees support timestamp ranges and match counts without scanning an unsorted history list.
- **Network calculations:** the weighted graph, breadth-first search, Kruskal tree or forest, and Dijkstra route are calculated on the active network.
- **Interaction:** MAC-labelled nodes can be traced or dragged, routes are highlighted, and an outage can be tested without changing stored status.

Run the automated tests from the repository root:

```powershell
dotnet test SmartX/SmartX.Tests/SmartX.Tests.csproj
```

On 12 November 2026, **31 tests passed**. The Part 3 cases cover duplicate timestamps, AVL rotations and eviction, range counts, disconnected sensors, alternative routing after an outage, tree and route consistency, and a 2,500-sensor modeled graph. The larger graph test checks algorithm behavior, not real radio throughput. The Docker images also built successfully, and the frontend page, proxied health route, Swagger, and guest login were checked through `http://localhost:5048`.

The application is a simulation. It does not discover ESP32 radio neighbours or control physical actuators. Registered devices and command evidence are saved locally or in Docker volumes, while the AVL reading history is lost on backend restart. The [project completion report](docs/PROJECT_COMPLETION_REPORT.md), [technology recommendations](docs/TECHNOLOGY_RECOMMENDATIONS.md), and [Part 2 evidence](docs/PART2_EVIDENCE.md) provide further context.

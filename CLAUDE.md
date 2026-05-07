# CLAUDE.md — aspnet-opentelemetry-grafana

## What this project is

A reference implementation of ASP.NET Core + OpenTelemetry + Grafana running entirely in Docker.
Designed to demonstrate the full observability trio (traces, metrics, logs) with a realistic-enough
API to produce interesting signal.

## Architecture

```
┌─────────────┐  OTLP gRPC   ┌──────────────────┐
│  demo-api   │ ────────────▶ │  otel-collector  │
│  :8080      │              │  :4317/:4318     │
└─────────────┘              └────────┬─────────┘
        │                             │
        │ /metrics (pull)             ├── OTLP ──▶ Tempo :4317
        ▼                             ├── Prometheus exporter :8889
  ┌──────────┐                        └── Loki HTTP :3100
  │ Prometheus│◀────── scrapes ──────────────────┘
  │ :9090    │
  └──────────┘
        │
        │ Grafana queries all three
  ┌──────────┐
  │ Grafana  │◀── Prometheus, Tempo, Loki
  │ :3000    │
  └──────────┘
```

## Project layout

```
src/DemoApi/
├── Controllers/
│   ├── WeatherController.cs      — simple forecast endpoint
│   ├── ProductsController.cs     — list/get products
│   ├── OrdersController.cs       — create/get orders (multi-span trace)
│   └── SimulationController.cs   — slow, error, flaky, memory-spike, fan-out
├── Services/
│   ├── WeatherService.cs
│   ├── ProductService.cs
│   └── OrderService.cs
├── Telemetry/
│   └── AppTelemetry.cs           — ActivitySource, Meter, custom instruments
├── Program.cs                    — OTel wiring: tracing + metrics + logs
└── Dockerfile

docker/
├── otel-collector/config.yaml    — receivers, processors (tail-sampling), exporters
├── prometheus/prometheus.yml     — scrape config
├── tempo/tempo.yaml              — trace storage + span-metric generation
├── loki/loki-config.yaml         — log storage
└── grafana/
    ├── provisioning/             — auto-configure datasources + dashboard folder
    └── dashboards/demo-api.json  — pre-built dashboard

loadtest/
├── k6-script.js                  — multi-scenario k6 test (baseline + spike + errors + slow)
└── loadtest.sh                   — curl-based alternative (no k6 needed)
```

## Development commands

### Start the full stack
```bash
docker compose up --build -d
```

### Tail logs for a service
```bash
docker compose logs -f demo-api
docker compose logs -f otel-collector
```

### Rebuild only the app (after code changes)
```bash
docker compose up --build -d demo-api
```

### Run the k6 load test
```bash
docker compose --profile loadtest up k6
```

### Run the bash load test (no k6)
```bash
bash loadtest/loadtest.sh http://localhost:8080 120 20
```

### Stop everything
```bash
docker compose down
```

### Wipe all volumes (reset Prometheus/Grafana data)
```bash
docker compose down -v
```

## Key URLs

| Service       | URL                              | Notes                        |
|---------------|----------------------------------|------------------------------|
| API / Swagger | http://localhost:8080            | Swagger UI at root           |
| Grafana       | http://localhost:3000            | No login (anonymous admin)   |
| Prometheus    | http://localhost:9090            | Query UI + targets page      |
| Tempo         | http://localhost:3200            | Trace HTTP API               |
| Loki          | http://localhost:3100            | Log push/query API           |
| OTel metrics  | http://localhost:8889/metrics    | Raw Prometheus text          |
| App /metrics  | http://localhost:8080/metrics    | App-level Prometheus text    |
| Health check  | http://localhost:8080/health     |                              |

## Simulation endpoints (generate interesting Grafana signal)

| Endpoint                              | What it does                                          |
|---------------------------------------|-------------------------------------------------------|
| GET /api/simulation/slow?ms=2000      | Fixed delay — spikes latency percentiles              |
| GET /api/simulation/error             | Always 500 — spikes error rate                        |
| GET /api/simulation/flaky?failPercent=70 | Mixed errors — shows error% as continuous signal   |
| GET /api/simulation/memory-spike?mb=100 | GC pressure — visible in runtime heap metrics      |
| GET /api/simulation/fan-out?count=10  | Fan-out trace with N child spans                      |
| POST /api/orders                      | Multi-span trace: payment + inventory child spans     |

## Telemetry decisions

- **Traces**: tail-sampled in the collector (100% errors + slow >1s + 20% rest)
- **Metrics**: dual path — app pushes via OTLP *and* exposes `/metrics` for direct Prometheus pull
- **Logs**: structured JSON via OTLP → collector → Loki; traceID injected automatically
- **Span metrics**: Tempo generates RED metrics from spans and remote-writes to Prometheus

## How to add a new endpoint with instrumentation

1. Add controller method
2. Open a child span: `using var activity = AppTelemetry.ActivitySource.StartActivity("Name");`
3. Tag it: `activity?.SetTag("key", value);`
4. Use existing meters in `AppTelemetry.cs` or add new ones there
5. Log normally — ILogger output flows via OTel to Loki automatically

## Grafana dashboard notes

The pre-provisioned dashboard (`docker/grafana/dashboards/demo-api.json`) shows:
- Request rate per route
- Error rate %
- Latency p50/p95/p99
- Active orders gauge, orders created counter, simulated errors counter
- .NET GC heap size + thread pool
- Loki log tail

Edit it in Grafana and export JSON to update the file — changes persist across restarts.

## Known limitations

- Tempo uses local filesystem storage (non-persistent across `docker compose down -v`)
- No alert rules configured (add in Grafana → Alerting)
- OTel Collector tail_sampling adds ~10s decision latency to traces

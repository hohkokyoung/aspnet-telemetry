# ASP.NET Core + OpenTelemetry + Grafana

A production-realistic observability demo: traces, metrics, and logs all flowing from a single ASP.NET 8 API into a fully wired Grafana stack — zero manual configuration needed.

## Stack

| Component | Role |
|---|---|
| **ASP.NET Core 8** | Demo API (weather, products, orders, simulation) |
| **OpenTelemetry .NET SDK** | Instrumentation — traces, metrics, logs |
| **OTel Collector** | Telemetry hub: receives OTLP, tail-samples, fans out |
| **Prometheus** | Metrics storage (scrapes collector + app `/metrics`) |
| **Grafana Tempo** | Distributed trace storage |
| **Grafana Loki** | Log aggregation |
| **Grafana** | Dashboards — queries all three backends |
| **k6** | Load testing (Docker profile) |

## Quick start

**Prerequisites:** Docker Desktop (or Docker + Docker Compose v2)

```bash
git clone <this-repo>
cd aspnet-opentelemetry-grafana

docker compose up --build -d
```

Wait ~30 seconds for all services to initialise, then open:

- **Grafana** → http://localhost:3000 (no login required)
  - Dashboards → Demo API → Demo API — Observability
- **Swagger UI** → http://localhost:8080
- **Prometheus** → http://localhost:9090

## Architecture overview

```
                       ┌──────────────────────────┐
Browser / k6 ─────────▶│       demo-api :8080      │
                       │  ASP.NET Core 8 + OTel   │
                       └────────────┬─────────────┘
                                    │ OTLP gRPC :4317
                                    ▼
                       ┌──────────────────────────┐
                       │      otel-collector       │
                       │  tail-sample · batch      │
                       └──┬──────────┬─────────┬──┘
                          │          │         │
                    OTLP  │  Prometheus  Loki  │
                          ▼  exporter :8889    ▼
                       Tempo             Loki :3100
                       :4317
                          │          │
                          └────┬─────┘
                               ▼
                          Prometheus :9090
                               │
                          ┌────▼─────┐
                          │ Grafana  │
                          │  :3000   │
                          └──────────┘
```

## APIs at a glance

### Realistic endpoints

| Method | Path | Description |
|--------|------|-------------|
| `GET` | `/api/weather?days=5` | Weather forecast (random latency) |
| `GET` | `/api/products` | List products (optional `?category=Electronics`) |
| `GET` | `/api/products/{id}` | Get product by ID |
| `POST` | `/api/orders` | Create order — fires 3-span trace (root + payment + inventory) |
| `GET` | `/api/orders/{id}` | Get order |
| `GET` | `/api/orders` | List all orders |
| `GET` | `/health` | Health check |

### Simulation endpoints (generate Grafana spikes)

| Method | Path | Description |
|--------|------|-------------|
| `GET` | `/api/simulation/slow?ms=2000` | Sleep N ms — spikes latency histograms |
| `GET` | `/api/simulation/error` | Always 500 — spikes error rate |
| `GET` | `/api/simulation/flaky?failPercent=70` | Random errors — continuous error% signal |
| `GET` | `/api/simulation/memory-spike?mb=100` | GC pressure — visible in heap metrics |
| `GET` | `/api/simulation/fan-out?count=10` | N parallel internal requests — fan-out traces |

## Observability signals

### Traces

Every HTTP request is automatically traced. Custom spans are nested inside for service-layer operations:

```
POST /api/orders
├── OrderService.Create
│   ├── OrderService.ProcessPayment  (30–100ms simulated)
│   └── OrderService.ReserveInventory (10–50ms simulated)
```

Traces are tail-sampled in the collector:
- **100%** of error traces kept
- **100%** of traces slower than 1s kept  
- **20%** of remaining traces kept

View traces: Grafana → Explore → Tempo → Search by service `demo-api`

### Metrics

Custom application metrics (in addition to automatic ASP.NET + .NET Runtime metrics):

| Metric | Type | Description |
|--------|------|-------------|
| `orders_created_total` | Counter | Total confirmed orders |
| `orders_active` | Gauge | In-flight orders right now |
| `product_query_duration_ms` | Histogram | Breakdown by operation + category |
| `simulated_errors_total` | Counter | Intentionally triggered errors |

Raw Prometheus text:
- App: http://localhost:8080/metrics
- Collector: http://localhost:8889/metrics

### Logs

All `ILogger` calls are automatically captured and forwarded via OTLP → collector → Loki.  
Every log entry includes the `traceId` and `spanId`, so you can jump from a log line directly to the associated trace in Grafana.

View logs: Grafana → Explore → Loki → `{service_name="demo-api"}`

## Load testing

### Option A — k6 (Docker, no install required)

```bash
docker compose --profile loadtest up k6
```

Runs a 2-minute scenario with:
- **10 VUs** baseline mixed traffic
- **80 VU spike** from 30s→60s (visible latency/rate spike in Grafana)
- **3 VUs** hammering the error endpoint
- **2 VUs** hitting the slow endpoint

Tune with environment variables:
```bash
K6_VUS=50 K6_DURATION=5m docker compose --profile loadtest up k6
```

### Option B — bash (curl, always available)

```bash
chmod +x loadtest/loadtest.sh
./loadtest/loadtest.sh http://localhost:8080 120 20
# args: BASE_URL  DURATION_SECONDS  CONCURRENCY
```

## Grafana dashboard

The pre-provisioned dashboard shows:

| Panel | What to watch |
|-------|---------------|
| Request Rate | Spike when load test runs |
| Error Rate % | Hits when `/simulation/error` or flaky endpoints are called |
| Latency p50/p95/p99 | Spikes when `/simulation/slow` is called |
| Active Orders | Live count of in-flight order processing |
| .NET GC Heap | Spikes after `/simulation/memory-spike` |
| Thread Pool | Queue depth under high concurrency |
| Logs panel | Live structured logs with trace links |

### Jumping from logs → traces

1. In the Logs panel, click any log line that contains a `traceID` field
2. Click **View Trace** — Grafana opens the trace in Tempo

### Service map

Grafana → Explore → Tempo → Service Graph tab shows a dependency map generated from span data.

## Common commands

```bash
# Start everything
docker compose up --build -d

# Watch logs from the app
docker compose logs -f demo-api

# Watch collector output (debug)
docker compose logs -f otel-collector

# Rebuild just the app after code changes
docker compose up --build -d demo-api

# Stop without losing Prometheus/Grafana data
docker compose down

# Full reset (wipes volumes)
docker compose down -v
```

## Configuration

| File | Purpose |
|------|---------|
| `src/DemoApi/appsettings.json` | OTLP endpoint (`Otlp:Endpoint`) |
| `docker/otel-collector/config.yaml` | Collector pipelines, sampling, exporters |
| `docker/prometheus/prometheus.yml` | Scrape targets + retention |
| `docker/tempo/tempo.yaml` | Trace storage, span-metric generation |
| `docker/loki/loki-config.yaml` | Log storage schema |
| `docker/grafana/provisioning/` | Auto-configured datasources + dashboard folder |

## Troubleshooting

**No data in Grafana?**
- Wait 30–60s after `docker compose up` — Prometheus needs time to scrape
- Check OTel Collector is healthy: http://localhost:13133
- Check Prometheus targets page: http://localhost:9090/targets (both should be UP)

**Traces not appearing in Tempo?**
- Tail-sampling holds decisions for 10s — wait before querying
- Only 20% of non-error, non-slow traces are kept (by design)
- Check collector logs: `docker compose logs otel-collector`

**Build fails?**
- Make sure Docker Desktop is running and has enough memory (≥4GB recommended)
- Try `docker compose down -v && docker compose up --build -d` for a clean start

**Port conflicts?**
Edit `docker-compose.yml` host port mappings (`"HOST:CONTAINER"` format).

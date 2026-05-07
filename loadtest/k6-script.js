/**
 * k6 load test for Demo API
 *
 * Scenarios:
 *   - baseline:  steady 20 VU background traffic across all endpoints
 *   - spike:     ramps to 100 VU at minute 1 to create visible spikes in Grafana
 *   - error:     always hits /api/simulation/error — spikes error rate
 *   - slow:      always hits /api/simulation/slow — spikes latency
 *
 * Run with Docker:
 *   docker compose --profile loadtest up k6
 *
 * Run locally (k6 installed):
 *   BASE_URL=http://localhost:8080 k6 run loadtest/k6-script.js
 */

import http from "k6/http";
import { check, sleep } from "k6";
import { Rate, Trend } from "k6/metrics";

const BASE_URL = __ENV.BASE_URL || "http://localhost:8080";

// Custom metrics
const errorRate = new Rate("custom_error_rate");
const orderLatency = new Trend("order_creation_latency", true);

export const options = {
  scenarios: {
    baseline: {
      executor: "constant-vus",
      vus: 10,
      duration: "2m",
      exec: "baseline",
    },
    spike: {
      executor: "ramping-vus",
      startVUs: 0,
      stages: [
        { duration: "30s", target: 0 },   // wait for baseline
        { duration: "30s", target: 80 },  // ramp up
        { duration: "30s", target: 80 },  // hold spike
        { duration: "30s", target: 0 },   // ramp down
      ],
      exec: "spike",
    },
    errors: {
      executor: "constant-vus",
      vus: 3,
      duration: "2m",
      startTime: "30s",
      exec: "triggerErrors",
    },
    slow_requests: {
      executor: "constant-vus",
      vus: 2,
      duration: "2m",
      startTime: "60s",
      exec: "slowRequests",
    },
  },
  thresholds: {
    http_req_duration: ["p(95)<2000"],
    custom_error_rate: ["rate<0.15"],
  },
};

// ── Scenario: baseline mixed traffic ─────────────────────────────────────────
export function baseline() {
  const routes = [
    () => http.get(`${BASE_URL}/api/weather`),
    () => http.get(`${BASE_URL}/api/weather?days=3`),
    () => http.get(`${BASE_URL}/api/products`),
    () => http.get(`${BASE_URL}/api/products?category=Electronics`),
    () => http.get(`${BASE_URL}/api/products/1`),
    () => http.get(`${BASE_URL}/api/products/99`),   // 404
    () => createOrder(),
    () => http.get(`${BASE_URL}/api/simulation/flaky?failPercent=30`),
    () => http.get(`${BASE_URL}/health`),
  ];

  const fn = routes[Math.floor(Math.random() * routes.length)];
  const res = fn();
  errorRate.add(res.status >= 500);
  check(res, { "status not 5xx": (r) => r.status < 500 });
  sleep(Math.random() * 1 + 0.2);
}

// ── Scenario: traffic spike ───────────────────────────────────────────────────
export function spike() {
  // Heavy endpoints to maximize load
  const res = Math.random() > 0.5
    ? http.get(`${BASE_URL}/api/products`)
    : http.get(`${BASE_URL}/api/weather`);

  errorRate.add(res.status >= 500);
  sleep(0.1);
}

// ── Scenario: force errors ────────────────────────────────────────────────────
export function triggerErrors() {
  // Mix of hard errors and flaky
  const res = Math.random() > 0.5
    ? http.get(`${BASE_URL}/api/simulation/error`)
    : http.get(`${BASE_URL}/api/simulation/flaky?failPercent=80`);

  errorRate.add(res.status >= 500);
  sleep(0.5);
}

// ── Scenario: slow requests ───────────────────────────────────────────────────
export function slowRequests() {
  const res = http.get(`${BASE_URL}/api/simulation/slow`);
  errorRate.add(res.status >= 500);
  check(res, { "slow endpoint responded": (r) => r.status === 200 });
  sleep(0.2);
}

// ── Helper: create order ──────────────────────────────────────────────────────
function createOrder() {
  const start = Date.now();
  const payload = JSON.stringify({
    productId: Math.floor(Math.random() * 8) + 1,
    quantity: Math.floor(Math.random() * 5) + 1,
    customerEmail: `test${Math.floor(Math.random() * 1000)}@example.com`,
  });

  const res = http.post(`${BASE_URL}/api/orders`, payload, {
    headers: { "Content-Type": "application/json" },
  });

  orderLatency.add(Date.now() - start);
  check(res, { "order created": (r) => r.status === 201 });
  return res;
}

#!/usr/bin/env bash
# Simple bash load test — no k6 required.
# Fires concurrent curl requests in a loop.
#
# Usage:
#   chmod +x loadtest/loadtest.sh
#   ./loadtest/loadtest.sh [BASE_URL] [DURATION_SECONDS] [CONCURRENCY]
#
# Examples:
#   ./loadtest/loadtest.sh
#   ./loadtest/loadtest.sh http://localhost:8080 120 20

BASE_URL="${1:-http://localhost:8080}"
DURATION="${2:-120}"
CONCURRENCY="${3:-15}"

ENDPOINTS=(
  "GET /api/weather"
  "GET /api/weather?days=7"
  "GET /api/products"
  "GET /api/products?category=Electronics"
  "GET /api/products/1"
  "GET /api/products/4"
  "GET /api/products/99"
  "GET /api/simulation/flaky?failPercent=30"
  "GET /api/simulation/slow?ms=200"
  "GET /api/simulation/slow?ms=800"
  "GET /api/simulation/error"
  "GET /health"
)

ORDER_PAYLOAD='{"productId":1,"quantity":2,"customerEmail":"loadtest@example.com"}'

end=$((SECONDS + DURATION))
requests=0
errors=0

echo "=== Bash load test ==="
echo "  Target:      $BASE_URL"
echo "  Duration:    ${DURATION}s"
echo "  Concurrency: $CONCURRENCY"
echo "  Started:     $(date)"
echo ""

fire_request() {
  local entry="${ENDPOINTS[$((RANDOM % ${#ENDPOINTS[@]}))]}"
  local method="${entry%% *}"
  local path="${entry#* }"

  if [[ $((RANDOM % 8)) -eq 0 ]]; then
    # One in 8 requests creates an order (POST)
    status=$(curl -s -o /dev/null -w "%{http_code}" \
      -X POST "${BASE_URL}/api/orders" \
      -H "Content-Type: application/json" \
      -d "$ORDER_PAYLOAD" \
      --max-time 10)
  else
    status=$(curl -s -o /dev/null -w "%{http_code}" \
      -X "$method" "${BASE_URL}${path}" \
      --max-time 10)
  fi

  echo "$status"
}

while [[ $SECONDS -lt $end ]]; do
  # Fire CONCURRENCY requests in parallel
  results=$(for _ in $(seq 1 $CONCURRENCY); do fire_request & done | wait; \
    for _ in $(seq 1 $CONCURRENCY); do fire_request; done)

  for status in $results; do
    ((requests++))
    if [[ $status -ge 500 ]]; then
      ((errors++))
    fi
  done

  elapsed=$((SECONDS))
  rps=$((requests / (elapsed + 1)))
  echo "  [${elapsed}s] requests=$requests errors=$errors rps=${rps}"
done

echo ""
echo "=== Done ==="
echo "  Total requests: $requests"
echo "  Errors (5xx):   $errors"
echo "  Error rate:     $(echo "scale=1; $errors * 100 / $requests" | bc)%"
echo "  Finished:       $(date)"

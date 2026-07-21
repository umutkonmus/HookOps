import http from 'k6/http';
import { check } from 'k6';

export const options = {
  scenarios: { ingestion: { executor: 'constant-arrival-rate', rate: 50, timeUnit: '1s', duration: '1m', preAllocatedVUs: 20, maxVUs: 100 } },
  thresholds: { http_req_failed: ['rate<0.01'], http_req_duration: ['p(95)<250'] },
};

export default function () {
  const response = http.post(`${__ENV.HOOKOPS_URL || 'http://localhost:8080'}/api/events`,
    JSON.stringify({ eventType: 'benchmark.event', payload: { iteration: __ITER } }),
    { headers: { 'Content-Type': 'application/json', 'X-Api-Key': __ENV.HOOKOPS_API_KEY || 'dev-hookops-key' } });
  check(response, { accepted: (r) => r.status === 202 });
}

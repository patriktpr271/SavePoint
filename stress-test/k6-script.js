// SavePoint stresszteszt - k6 forgatókönyv
//
// Olvasás-intenzív terhelés a backend (Host) és a lookup microservice-re.
// Fokozatos terhelésnövelés: 10 -> 50 -> 100 -> 200 párhuzamos virtuális
// felhasználó (VU), majd leállás. A k6 a futás végén kiírja az összesítőt
// (throughput, p90/p95/p99 latency, hibaarány) a stdout-ra -> a Job logjába.
//
// Cél-URL-ek env változóból felülírhatók (alapból a klaszteren belüli
// Service DNS nevek). Ha az ALB-n keresztül akarsz tesztelni:
//   BACKEND_URL=http://<ALB_DNS> LOOKUP_URL=http://<ALB_DNS> k6 run ...

import http from 'k6/http';
import { check, sleep } from 'k6';
import { Counter } from 'k6/metrics';

const BACKEND = __ENV.BACKEND_URL || 'http://savepoint-backend.savepoint:8080';
const LOOKUP = __ENV.LOOKUP_URL || 'http://savepoint-lookup.savepoint:8080';

export const options = {
  stages: [
    { duration: '1m', target: 10 },   // bemelegítés
    { duration: '1m', target: 50 },   // közepes terhelés
    { duration: '1m', target: 100 },  // magas terhelés
    { duration: '1m', target: 200 },  // csúcsterhelés
    { duration: '30s', target: 0 },   // levezetés
  ],
  thresholds: {
    // Dokumentáláshoz: ezek PASS/FAIL-ként jelennek meg az összesítőben.
    http_req_failed: ['rate<0.05'],        // < 5% hiba
    http_req_duration: ['p(95)<2000'],     // p95 < 2000 ms
  },
};

const appErrors = new Counter('app_errors');

export default function () {
  // 1) Népszerű játékok - DB-terhelés a backend-en
  const r1 = http.get(`${BACKEND}/api/game/popular/1?pageNumber=1&pageSize=10`, {
    tags: { name: 'GET /api/game/popular' },
  });
  if (!check(r1, { 'popular 200': (r) => r.status === 200 })) appErrors.add(1);

  // 2) Játéklista lapozva - szintén a backend + DB
  const r2 = http.get(`${BACKEND}/api/game?pageNumber=1&pageSize=20`, {
    tags: { name: 'GET /api/game' },
  });
  if (!check(r2, { 'game list 200': (r) => r.status === 200 })) appErrors.add(1);

  // 3) Lookup microservice - genres
  const r3 = http.get(`${LOOKUP}/api/lookup/genres`, {
    tags: { name: 'GET /api/lookup/genres' },
  });
  if (!check(r3, { 'genres 200': (r) => r.status === 200 })) appErrors.add(1);

  sleep(1);
}

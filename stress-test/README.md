# SavePoint stresszteszt

Olvasás-intenzív terhelésteszt a Kubernetes-en futó SavePoint stackre `k6`-tal,
miközben a `metrics-server` méri a pod/node erőforrás-használatot.

## Tartalom

| Fájl | Szerep |
|---|---|
| `k6-script.js` | A k6 forgatókönyv: 10 → 50 → 100 → 200 VU fokozatos terhelés |
| `k6-job.yaml` | Kubernetes Job, ami a k6-ot a klaszteren belül futtatja |
| `run-stress-test.sh` | Elindítja a tesztet és közben mintázza a `kubectl top`-ot |
| `results/` | Ide kerülnek a futások logjai (k6 összesítő + erőforrás-minták) |

## Előfeltételek

1. A klaszter fut, és a `kubectl` rá mutat:
   ```bash
   bash scripts/resume-aws.sh        # vagy deploy-aws.sh, ha még nincs fent
   aws eks update-kubeconfig --region us-east-1 --name savepoint-dev
   ```

## 1. metrics-server telepítése (egyszer)

```bash
kubectl apply -f https://github.com/kubernetes-sigs/metrics-server/releases/latest/download/components.yaml
```

Várj ~1-2 percet, majd ellenőrizd:

```bash
kubectl top node
kubectl top pod -n savepoint
```

> Ha `kubectl top` TLS-hibát ad, foltozd a deploymentet:
> ```bash
> kubectl -n kube-system patch deployment metrics-server --type=json \
>   -p='[{"op":"add","path":"/spec/template/spec/containers/0/args/-","value":"--kubelet-insecure-tls"}]'
> ```

## 2. A teszt lefuttatása

A repo gyökeréből:

```bash
bash stress-test/run-stress-test.sh
```

A script:
1. betölti a `k6-script.js`-t ConfigMap-ként,
2. elindítja a k6 Job-ot a `savepoint` namespace-ben,
3. 5 mp-enként mintát vesz a `kubectl top pod/node`-ból,
4. élőben követi a k6 logot, és menti `results/k6-<időbélyeg>.log`-ba,
5. az erőforrás-mintákat `results/top-<időbélyeg>.log`-ba menti.

A teljes futás ~4,5 perc. A k6 a végén kiírja az összesítőt: kérések száma,
throughput (req/s), latency p90/p95/p99, hibaarány, és a `thresholds` PASS/FAIL.

### Skálázás-teszt (opcionális)

Futtasd le egyszer alaphelyzetben (1 replica), majd:

```bash
kubectl -n savepoint scale deployment/savepoint-backend --replicas=3
kubectl -n savepoint rollout status deployment/savepoint-backend
bash stress-test/run-stress-test.sh
```

és hasonlítsd össze a két futást.

### ALB-n keresztüli teszt (opcionális)

Alapból a teszt a klaszteren belüli Service-eket hívja. Ha a teljes utat
(ALB + ingress routing) akarod mérni, vedd ki a kommentet a `k6-job.yaml`
`env:` blokkjából és írd be az ALB DNS-t.

---

## 3. Riport-sablon

Töltsd ki a `results/` alatti két logból. Ez kerül a beszámoló
„Tesztelés és teljesítménymérés" szekciójába.

**Mérés ideje:** 2026-05-14 — logok: `results/k6-20260514-162436.log`, `results/top-20260514-162436.log`

### 3.1. Tesztkörnyezet

- Klaszter: EKS `savepoint-dev`, **2 db `t3.medium`** worker node (2 vCPU / 4 GiB egyenként)
- Replica-szám teszt alatt: backend **1**, reviews **1**, lookup **1**, frontend **1**, db **1**
- Resource requests/limits: **nincs beállítva** (a podok limit nélkül futnak)
- HPA: **nincs**
- Terhelőeszköz: k6, klaszteren belüli Job; fokozatos terhelés 10 → 50 → 100 → 200 VU
- Mért végpontok: `GET /api/game/popular`, `GET /api/game`, `GET /api/lookup/genres` (iterációnként 3 kérés)

### 3.2. Eredmények terhelési szintenként

A k6 alapértelmezett összesítője a teljes futásra ad percentiliseket; az alábbi
szintenkénti throughput a futás közbeni iteráció-számlálóból származtatva
(percenkénti előrehaladás), a latency-oszlopok a teljes futás aggregált értékei.

| Szint (VU) | Időtartam | Throughput (req/s) | Megjegyzés |
|---|---|---|---|
| 10  | 1. perc | ~11,3 | terhelés alatti tartomány, gyors válaszok |
| 50  | 2. perc | ~21,2 | a throughput itt eléri a plafont |
| 100 | 3. perc | ~21,2 | több VU, de a throughput **nem nő** — telítődés |
| 200 | 4. perc | ~19,6 | a throughput **csökken**, a latency robban |

**Teljes futás (aggregált, k6 összesítő):**

| Metrika | Érték |
|---|---|
| Összes HTTP kérés | 5292 (1764 iteráció) |
| Átlagos throughput | 19,06 req/s |
| Latency — medián | 915 ms |
| Latency — átlag | 3,63 s |
| Latency — p90 | 11,33 s |
| Latency — p95 | 15,19 s |
| Latency — max | 19,44 s |
| Hibaarány | **0,00 %** (0 / 5292) |
| `http_req_failed` küszöb (<5 %) | ✓ PASS |
| `http_req_duration` p95 küszöb (<2000 ms) | ✗ FAIL (p95 = 15,19 s) |

### 3.3. Erőforrás-használat (csúcs, `kubectl top`)

| Pod / Node | Csúcs CPU | Csúcs memória | Megjegyzés |
|---|---|---|---|
| savepoint-db-0      | **1951 m** (~2 vCPU) | 1767 Mi | egyértelmű szűk keresztmetszet |
| savepoint-backend   | 1153 m | 701 Mi | magas, de plafonozott — DB-re vár |
| savepoint-lookup    | 194 m | 231 Mi | alacsony |
| savepoint-reviews   | 9 m | 107 Mi | gyakorlatilag tétlen (nem volt terhelve) |
| savepoint-frontend  | 1 m | 18 Mi | nincs terhelve |
| node `ip-10-0-12-100` | 1995 m / **103 %** | 2749 Mi / 82 % | ezen fut a db-0 — CPU-telített |
| node `ip-10-0-11-18`  | 1298 m / 67 % | 2037 Mi / 61 % | tartalék maradt |

### 3.4. Kiértékelés

- **Szűk keresztmetszet:** a **közös SQL Server pod (`savepoint-db-0`)**. CPU-ja
  csúcson ~1951 m-ig (≈2 teljes vCPU) ment, és teljesen telítette a saját node-ját
  (`ip-10-0-12-100` 103 % CPU). A backend pod ezzel párhuzamosan ~1153 m-en
  beragadt — nem ő a korlát, hanem a DB-válaszra való várakozás.
- **Hol romlott a latency:** a throughput már 50 VU-nál (2. perc) elérte a
  ~21 req/s plafont; 100 és 200 VU-nál **nem nőtt tovább**, sőt 200 VU-nál
  vissza is esett. A többlet-terhelés kizárólag a várakozási időt növelte:
  a medián 915 ms, de a p95 már 15,19 s, a maximum 19,44 s — klasszikus
  telítődési görbe (a „knee" 50 VU körül van).
- **Hibák:** nem volt hiba — **0,00 % hibaarány**, mind az 5292 kérés HTTP 200.
  A rendszer tehát nem esett el terhelés alatt, „csak" drasztikusan lelassult.
- **Skálázás:** ebben a futásban minden komponens 1 replicával futott, HPA nélkül.
  A backend replica-számának növelése önmagában várhatóan **nem segítene**, mert
  a korlát a megosztott adatbázis — a backend-példányok ugyanarra az egy
  SQL Server podra terhelnének.
- **Tanulság / javaslat:**
  1. `resources.requests/limits` beállítása minden podra (a limit nélküli
     futás miatt a db-0 felzabálta a node CPU-ját).
  2. A SQL Server dedikált, nagyobb node-ra vagy menedzselt adatbázisra (RDS)
     helyezése — ez a tényleges szűk keresztmetszet.
  3. HPA bevezetése a backend/lookup szolgáltatásokra — de csak akkor hoz
     eredményt, ha az adatbázis-oldali korlát is megszűnik.
  4. Olvasási gyorsítótár (pl. a `popular` végpontra) a DB-terhelés csökkentésére.

### 3.5. Csatolandó képek

- `kubectl top pod -n savepoint` képernyőkép terhelés csúcsán (a `top-*.log`-ból)
- a k6 záró összesítő képernyőképe (a `k6-*.log` aljáról: THRESHOLDS + TOTAL RESULTS)

#!/usr/bin/env bash
# scripts: stress-test/run-stress-test.sh
#
# Lefuttatja a k6 terheléstesztet a klaszterben, és közben 5 másodpercenként
# mintát vesz a pod/node erőforrás-használatból (kubectl top).
#
# Előfeltétel:
#   - kubectl a savepoint klaszterre mutat (aws eks update-kubeconfig ...)
#   - metrics-server telepítve (lásd README.md 1. pont), és a `kubectl top` működik
#
# Futtatás a repo gyökeréből:  bash stress-test/run-stress-test.sh

set -euo pipefail

NS="savepoint"
DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
RESULTS="${DIR}/results"
STAMP="$(date +%Y%m%d-%H%M%S)"
K6LOG="${RESULTS}/k6-${STAMP}.log"
TOPLOG="${RESULTS}/top-${STAMP}.log"

log() { printf "\n\033[1;34m==>\033[0m %s\n" "$*"; }

mkdir -p "${RESULTS}"

# ----- 0. Ellenőrzések ----------------------------------------------------
command -v kubectl >/dev/null || { echo "kubectl nem található"; exit 1; }
kubectl cluster-info >/dev/null || { echo "kubectl nem mutat élő klaszterre"; exit 1; }
if ! kubectl top node >/dev/null 2>&1; then
  echo "FIGYELEM: 'kubectl top' nem működik - telepítsd a metrics-server-t (README 1. pont)."
  exit 1
fi

# ----- 1. k6 script betöltése ConfigMap-ként ------------------------------
log "ConfigMap frissítése (k6-script)"
kubectl -n "${NS}" create configmap k6-script \
  --from-file=k6-script.js="${DIR}/k6-script.js" \
  --dry-run=client -o yaml | kubectl apply -f -

# ----- 2. Korábbi Job törlése --------------------------------------------
kubectl -n "${NS}" delete job k6-stress-test --ignore-not-found=true

# ----- 3. Job indítása ----------------------------------------------------
log "k6 Job indítása"
kubectl -n "${NS}" apply -f "${DIR}/k6-job.yaml"
kubectl -n "${NS}" wait --for=condition=ready pod -l app=k6-stress-test --timeout=2m

# ----- 4. Háttér-mintavételezés: kubectl top -----------------------------
log "Erőforrás-mintavételezés indul (5 mp-enként -> ${TOPLOG})"
(
  for _ in $(seq 1 300); do
    {
      echo "===== $(date -u +%H:%M:%S) UTC ====="
      kubectl top pod  -n "${NS}" 2>/dev/null || true
      echo "--- node ---"
      kubectl top node 2>/dev/null || true
    } >> "${TOPLOG}"
    sleep 5
  done
) &
SAMPLER=$!

# ----- 5. k6 log követése (a Job pod végéig blokkol) ----------------------
log "k6 fut - élő log:"
kubectl -n "${NS}" logs -f job/k6-stress-test | tee "${K6LOG}"

# ----- 6. Takarítás -------------------------------------------------------
kill "${SAMPLER}" 2>/dev/null || true
wait "${SAMPLER}" 2>/dev/null || true

log "Kész."
echo "  k6 összesítő:       ${K6LOG}"
echo "  erőforrás-minták:   ${TOPLOG}"
echo
echo "Következő lépés: töltsd ki a stress-test/README.md riport-sablonját ezekből."

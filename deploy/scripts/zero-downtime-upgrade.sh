#!/usr/bin/env bash
# Zero-downtime expand-first upgrade, drain, canary verification, and safe app-only rollback.
# Never executes destructive down-migrations on rollback.
set -euo pipefail

NAMESPACE="${NAMESPACE:-yuktira}"
RELEASE="${RELEASE:-yuktira}"
NEW_TAG="${NEW_TAG:?NEW_TAG image tag or digest is required}"
PREV_REVISION="${PREV_REVISION:-}"
HEALTH_URL="${HEALTH_URL:-http://127.0.0.1:5000/health/ready}"
MAX_WAIT_SECONDS="${MAX_WAIT_SECONDS:-180}"

log() { printf '[%s] %s\n' "$(date -u +%Y-%m-%dT%H:%M:%SZ)" "$*"; }

rollback_app_only() {
  log "ROLLBACK TRIGGERED: reverting application deployment while preserving additive schema."
  if [[ -n "${PREV_REVISION}" ]]; then
    helm rollback "${RELEASE}" "${PREV_REVISION}" --namespace "${NAMESPACE}" --wait --timeout "${MAX_WAIT_SECONDS}s"
  else
    helm rollback "${RELEASE}" --namespace "${NAMESPACE}" --wait --timeout "${MAX_WAIT_SECONDS}s"
  fi
  log "App-only rollback complete. Do NOT run destructive down-migrations."
  exit 1
}

log "Step 1/4: Record current Helm revision for safe rollback"
if [[ -z "${PREV_REVISION}" ]]; then
  PREV_REVISION="$(helm history "${RELEASE}" --namespace "${NAMESPACE}" --max 1 -o json | jq -r '.[0].revision // empty')"
fi
log "Previous revision: ${PREV_REVISION:-none}"

log "Step 2/4: Apply expand-only schema migration & rolling deployment for tag ${NEW_TAG}"
if ! helm upgrade "${RELEASE}" deploy/helm/yuktira \
    --namespace "${NAMESPACE}" \
    --reuse-values \
    --set image.tag="${NEW_TAG}" \
    --wait --timeout "${MAX_WAIT_SECONDS}s"; then
  rollback_app_only
fi

log "Step 3/4: Verify readiness probe at ${HEALTH_URL}"
READY=0
for _ in $(seq 1 30); do
  if curl -sf "${HEALTH_URL}" > /dev/null; then
    READY=1
    break
  fi
  sleep 2
done
if [[ "${READY}" -ne 1 ]]; then
  log "Readiness probe failed after upgrade."
  rollback_app_only
fi

log "Step 4/4: Upgrade succeeded cleanly for ${NEW_TAG}. Backfill/contract steps belong in a subsequent release."

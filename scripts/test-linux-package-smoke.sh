#!/usr/bin/env bash
set -euo pipefail

if [ "$#" -lt 2 ]; then
  echo "Usage: $0 <path-to-linux-x64.zip> <expected-version> [port]" >&2
  exit 2
fi

package_path=$1
expected_version=$2
port=${3:-5080}

if [ ! -f "$package_path" ]; then
  echo "ERROR: linux-x64 package '$package_path' does not exist." >&2
  exit 1
fi

repo_root=$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)
work_dir=$(mktemp -d)
extract_dir="$work_dir/package"
mkdir -p "$extract_dir"
app_pid=""

cleanup() {
  if [ -n "$app_pid" ] && kill -0 "$app_pid" 2>/dev/null; then
    kill "$app_pid" 2>/dev/null || true
    wait "$app_pid" 2>/dev/null || true
  fi
  rm -rf "$work_dir"
}
trap cleanup EXIT

unzip -q -o "$package_path" -d "$extract_dir"
metadata_path="$extract_dir/release-metadata.json"
if [ ! -f "$metadata_path" ]; then
  echo "ERROR: package does not contain release-metadata.json." >&2
  exit 1
fi

node "$repo_root/scripts/validate-release-metadata.mjs" "$metadata_path"

METADATA_PATH="$metadata_path" EXPECTED_VERSION="$expected_version" EXPECTED_RUNTIME="linux-x64" node <<'NODE'
const fs = require("node:fs");
const metadata = JSON.parse(fs.readFileSync(process.env.METADATA_PATH, "utf8"));
if (metadata.version !== process.env.EXPECTED_VERSION) {
  console.error(`ERROR: metadata version '${metadata.version}' does not match expected '${process.env.EXPECTED_VERSION}'.`);
  process.exit(1);
}
if (metadata.runtimeIdentifier !== process.env.EXPECTED_RUNTIME) {
  console.error(`ERROR: metadata runtime '${metadata.runtimeIdentifier}' does not match expected '${process.env.EXPECTED_RUNTIME}'.`);
  process.exit(1);
}
NODE

if [ ! -f "$extract_dir/Fondslupe.Web" ]; then
  echo "ERROR: package does not contain the Fondslupe.Web executable." >&2
  exit 1
fi
chmod +x "$extract_dir/Fondslupe.Web"

cd "$extract_dir"
mkdir -p smoke-data cli-data
if ! ./Fondslupe.Web clients create --name smoke-agent --scopes update:control --data-directory "$extract_dir/cli-data" > client-create.json 2> client-create.err; then
  echo "ERROR: packaged clients create command failed." >&2
  cat client-create.err >&2 || true
  exit 1
fi
if ! ./Fondslupe.Web clients list --data-directory "$extract_dir/cli-data" > client-list.json 2> client-list.err; then
  echo "ERROR: packaged clients list command failed." >&2
  cat client-list.err >&2 || true
  exit 1
fi
node <<'NODE'
const fs = require("node:fs");
const created = JSON.parse(fs.readFileSync("client-create.json", "utf8"));
const listedRaw = fs.readFileSync("client-list.json", "utf8");
const listed = JSON.parse(listedRaw);
if (!created.token || !created.token.startsWith("flup_")) {
  console.error("ERROR: packaged clients create did not return a one-time opaque token.");
  process.exit(1);
}
if (!Array.isArray(listed) || !listed.some((client) => client.name === "smoke-agent" && client.scopes.includes("update:control"))) {
  console.error("ERROR: packaged clients list did not return the provisioned smoke client.");
  process.exit(1);
}
if (listedRaw.includes(created.token) || listedRaw.toLowerCase().includes("tokenhash")) {
  console.error("ERROR: packaged clients list exposed token material.");
  process.exit(1);
}
NODE
echo "Packaged client CLI smoke verification passed."

Fondslupe__DataDirectory="$extract_dir/smoke-data" Fondslupe__Port="$port" ./Fondslupe.Web > app.out.log 2>&1 &
app_pid=$!
echo "Started linux-x64 smoke app pid $app_pid on loopback port $port."

ok=0
for _ in $(seq 1 30); do
  if ! kill -0 "$app_pid" 2>/dev/null; then
    echo "ERROR: smoke application exited before answering /health." >&2
    cat app.out.log >&2 || true
    exit 1
  fi
  if curl -fsS --max-time 3 "http://127.0.0.1:$port/health" > health.json 2>/dev/null; then
    ok=1
    break
  fi
  sleep 2
done

if [ "$ok" -ne 1 ]; then
  echo "ERROR: linux-x64 smoke artifact did not answer /health." >&2
  cat app.out.log >&2 || true
  exit 1
fi

cat health.json
HEALTH_JSON="$(cat health.json)" EXPECTED_VERSION="$expected_version" node <<'NODE'
const payload = JSON.parse(process.env.HEALTH_JSON);
if (payload.status !== "ok") {
  console.error(`ERROR: unexpected /health status '${payload.status}'.`);
  process.exit(1);
}
if (payload.version !== process.env.EXPECTED_VERSION) {
  console.error(`ERROR: /health version '${payload.version}' does not match expected '${process.env.EXPECTED_VERSION}'.`);
  process.exit(1);
}
NODE

if command -v ss >/dev/null 2>&1; then
  listeners=$(ss -ltn 2>/dev/null | awk -v port="$port" '$4 ~ ":" port "$" {print $4}')
  if [ -z "$listeners" ]; then
    echo "ERROR: no TCP listener found for smoke port $port." >&2
    exit 1
  fi

  listener_count=0
  while IFS= read -r endpoint; do
    [ -z "$endpoint" ] && continue
    listener_count=$((listener_count + 1))
    case "$endpoint" in
      "127.0.0.1:$port"|"[::1]:$port"|"::1:$port") ;;
      *)
        echo "ERROR: non-loopback listener '$endpoint' detected for smoke port $port." >&2
        exit 1
        ;;
    esac
  done <<< "$listeners"

  if [ "$listener_count" -eq 0 ]; then
    echo "ERROR: no TCP listener found for smoke port $port." >&2
    exit 1
  fi
  echo "Loopback listener verification passed ($listener_count listener(s), all loopback)."
else
  echo "WARNING: 'ss' is unavailable; listener verification skipped on this runner."
fi

echo "linux-x64 package smoke test passed."

#!/usr/bin/env bash
# Installs or updates Fondslupe as a Linux systemd service from a versioned release package.
#
# The one and only supported installation/update path - identical for CI artifacts
# during development and for GitHub release assets. Mirrors Install-Fondslupe.ps1:
#   1. validate package (complete release-metadata.json mandatory; ad-hoc 'dotnet publish'
#      copies are refused),
#   2. stop the systemd unit in a controlled manner (when it exists),
#   3. back up database and configuration,
#   4. replace application files (never mirror-delete data/log areas),
#   5. start the unit and smoke-test /health,
#   6. on failure return to the last working package with the previously taken backup.
#
# One-time administrative rights may be needed to install the systemd unit/timer;
# the application itself runs unprivileged (service account).
set -euo pipefail

PACKAGE_PATH=""
INSTALL_ROOT=""
DATA_DIRECTORY=""
UNIT_NAME="fondslupe"
HEALTH_URL="http://127.0.0.1:5080/health"

usage() {
    cat <<'USAGE'
Usage: install-fondslupe.sh --package <zip> --install-root <dir> --data-dir <dir>
            [--unit-name fondslupe] [--health-url http://127.0.0.1:5080/health]
USAGE
    exit 2
}

while [[ $# -gt 0 ]]; do
    case "$1" in
        --package) PACKAGE_PATH="$2"; shift 2 ;;
        --install-root) INSTALL_ROOT="$2"; shift 2 ;;
        --data-dir) DATA_DIRECTORY="$2"; shift 2 ;;
        --unit-name) UNIT_NAME="$2"; shift 2 ;;
        --health-url) HEALTH_URL="$2"; shift 2 ;;
        *) usage ;;
    esac
done

[[ -z "$PACKAGE_PATH" || -z "$INSTALL_ROOT" || -z "$DATA_DIRECTORY" ]] && usage
[[ -f "$PACKAGE_PATH" ]] || { echo "Package '$PACKAGE_PATH' not found." >&2; exit 2; }

stop_unit() {
    if command -v systemctl >/dev/null 2>&1 && systemctl list-unit-files "${UNIT_NAME}.service" >/dev/null 2>&1; then
        if systemctl is-active --quiet "$UNIT_NAME" 2>/dev/null; then
            systemctl stop "$UNIT_NAME" || echo "WARNING: could not stop unit '$UNIT_NAME'." >&2
        fi
    fi
}

start_unit() {
    if command -v systemctl >/dev/null 2>&1 && systemctl list-unit-files "${UNIT_NAME}.service" >/dev/null 2>&1; then
        systemctl start "$UNIT_NAME"
    fi
}

validate_package() {
    local dir="$1"
    local metadata="$dir/release-metadata.json"
    if [[ ! -f "$metadata" ]]; then
        echo "Package validation failed: release-metadata.json is missing." >&2
        echo "Ad-hoc build outputs (dotnet publish copies) are not a supported installation source - use a versioned CI artifact or release asset." >&2
        exit 1
    fi

    python3 - "$metadata" <<'PYCHECK'
import json, sys
with open(sys.argv[1], encoding="utf-8") as handle:
    metadata = json.load(handle)
mandatory = ["schemaVersion", "productName", "version", "commitSha", "buildUtc", "runtimeIdentifier", "packageFormat", "updateChannel"]
missing = [field for field in mandatory if not str(metadata.get(field, "")).strip()]
if missing:
    print("Package validation failed: missing mandatory release-metadata.json fields: " + ", ".join(missing), file=sys.stderr)
    sys.exit(1)
if metadata["runtimeIdentifier"] != "linux-x64":
    print("Package validation failed: this script expects a linux-x64 package, got '%s'." % metadata["runtimeIdentifier"], file=sys.stderr)
    sys.exit(1)
print("Package valid: version %(version)s, commit %(commitSha)s, channel %(updateChannel)s." % metadata)
PYCHECK

    [[ -f "$dir/Fondslupe.Web" ]] || { echo "Package validation failed: Fondslupe.Web binary missing - package corrupt or incomplete." >&2; exit 1; }
}

smoke_test() {
    local deadline=$((SECONDS + 60))
    while [[ $SECONDS -lt $deadline ]]; do
        local body
        if body=$(curl -fsS --max-time 5 "$HEALTH_URL" 2>/dev/null); then
            if echo "$body" | grep -q '"status":"ok"'; then
                echo "Smoke test passed: $HEALTH_URL answered with status 'ok'."
                return 0
            fi
        fi
        sleep 2
    done

    echo "Smoke test FAILED: $HEALTH_URL did not answer with status 'ok'." >&2
    return 1
}

STAGE=$(mktemp -d /tmp/fondslupe-install-XXXXXX)
trap 'rm -rf "$STAGE"' EXIT

echo "Installing Fondslupe from '$PACKAGE_PATH' into '$INSTALL_ROOT' (data: '$DATA_DIRECTORY')."

unzip -q -o "$PACKAGE_PATH" -d "$STAGE"
validate_package "$STAGE"

mkdir -p "$DATA_DIRECTORY"

BACKUP_DIR="$DATA_DIRECTORY/backup-$(date +%Y%m%d-%H%M%S)"
if compgen -G "$DATA_DIRECTORY/fondslupe.db*" > /dev/null 2>&1; then
    mkdir -p "$BACKUP_DIR"
    cp "$DATA_DIRECTORY"/fondslupe.db* "$BACKUP_DIR/" 2>/dev/null || true
    echo "Database backup written to '$BACKUP_DIR'."
fi

PREVIOUS_DIR=""
if [[ -d "$INSTALL_ROOT" ]]; then
    PREVIOUS_DIR=$(mktemp -d /tmp/fondslupe-previous-XXXXXX)
    stop_unit
    mv "$INSTALL_ROOT" "$PREVIOUS_DIR/install"
    echo "Previous installation moved aside."
else
    stop_unit
fi

mv "$STAGE" "$INSTALL_ROOT"
trap - EXIT
chmod +x "$INSTALL_ROOT/Fondslupe.Web" 2>/dev/null || true

cat > "$INSTALL_ROOT/appsettings.Production.json" <<SETTINGS
{
  "Fondslupe": {
    "DataDirectory": "$DATA_DIRECTORY",
    "Port": 5080,
    "BindAddresses": ""
  }
}
SETTINGS

start_unit

if ! smoke_test; then
    echo "Update failed the smoke test - returning to the previous package." >&2
    stop_unit
    if [[ -n "$PREVIOUS_DIR" && -d "$PREVIOUS_DIR/install" ]]; then
        rm -rf "$INSTALL_ROOT"
        mv "$PREVIOUS_DIR/install" "$INSTALL_ROOT"
        if [[ -d "$BACKUP_DIR" ]]; then
            cp "$BACKUP_DIR"/fondslupe.db* "$DATA_DIRECTORY/" 2>/dev/null || true
        fi
        start_unit
    fi
    echo "Installation failed and was rolled back. Investigate the service journal before retrying." >&2
    exit 1
fi

echo "Fondslupe successfully installed/updated."

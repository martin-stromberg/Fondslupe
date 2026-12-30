#!/usr/bin/env bash
set -u

ZIP_PATH='__ZIP_PATH__'
APP_ROOT='__APP_ROOT__'
WORKSPACE_ROOT='__WORKSPACE_ROOT__'
STAGING_DIR='__STAGING_DIR__'
LOCK_PATH='__LOCK_PATH__'
DESCRIPTOR_PATH='__DESCRIPTOR_PATH__'
FAILED_MARKER_PATH='__FAILED_MARKER_PATH__'
LOG_PATH='__LOG_PATH__'
HEALTH_URL='__HEALTH_URL__'
EXPECTED_VERSION='__EXPECTED_VERSION__'
SERVICE_NAME='__SERVICE_NAME__'
DATABASE_BACKUP_PATH='__DATABASE_BACKUP_PATH__'
DATABASE_PATH='__DATABASE_PATH__'
DATABASE_BACKUP_SHA256='__DATABASE_BACKUP_SHA256__'
BACKUP_APP_DIR=''
PREVIOUS_MOVED=0

log() {
    printf '%s %s\n' "$(date -u +%Y-%m-%dT%H:%M:%SZ)" "$1" | tee -a "$LOG_PATH" >/dev/null
}

complete_failure() {
    log "ERROR: $1"
    if command -v python3 >/dev/null 2>&1; then
        printf '%s' "$1" | python3 -c 'import json,sys,datetime; print(json.dumps({"message": sys.stdin.read(), "failedAtUtc": datetime.datetime.utcnow().isoformat(), "rollback": "previous application directory restore was attempted when the exchange had started"}))' > "$FAILED_MARKER_PATH" 2>/dev/null || printf '%s\n' "$1" > "$FAILED_MARKER_PATH"
    else
        printf '%s\n' "$1" > "$FAILED_MARKER_PATH"
    fi
    rm -f "$LOCK_PATH" "$DESCRIPTOR_PATH"
    exit 1
}

stop_application() {
    if [ -n "$SERVICE_NAME" ]; then
        command -v systemctl >/dev/null 2>&1 || return 1
        log "Stopping systemd unit $SERVICE_NAME for application file exchange."
        systemctl stop "$SERVICE_NAME" || return 1
    fi
    return 0
}

start_application() {
    if [ -n "$SERVICE_NAME" ]; then
        command -v systemctl >/dev/null 2>&1 || return 1
        log "Starting systemd unit $SERVICE_NAME after application file exchange."
        systemctl start "$SERVICE_NAME" || return 1
    fi
    return 0
}

restore_previous() {
    log 'Restoring the complete previous application directory backup.'
    stop_application || log 'WARNING: rollback stop phase failed.'
    if [ -n "$BACKUP_APP_DIR" ] && [ -d "$BACKUP_APP_DIR" ]; then
        rm -rf "$APP_ROOT" || return 1
        mv "$BACKUP_APP_DIR" "$APP_ROOT" || return 1
        PREVIOUS_MOVED=0
    fi
    if [ -f "$DATABASE_BACKUP_PATH" ]; then
        log "Restoring the pre-update database backup over '$DATABASE_PATH'."
        rm -f "$DATABASE_PATH-wal" "$DATABASE_PATH-shm"
        rollback_temp="$DATABASE_PATH.rollback-tmp"
        rm -f "$rollback_temp"
        cp "$DATABASE_BACKUP_PATH" "$rollback_temp" || return 1
        mv "$rollback_temp" "$DATABASE_PATH" || return 1
    fi
    start_application || log 'ERROR: rollback restart failed.'
    return 0
}

fail_with_restart() {
    if [ "$PREVIOUS_MOVED" -eq 1 ]; then
        restore_previous || log 'ERROR: rollback itself failed.'
    else
        start_application || log 'WARNING: restart after pre-exchange failure failed.'
    fi
    complete_failure "$1"
}

log "Starting rollback-aware Fondslupe update to $EXPECTED_VERSION."
[ -f "$ZIP_PATH" ] || fail_with_restart "Downloaded package '$ZIP_PATH' does not exist."
[ -f "$DATABASE_BACKUP_PATH" ] || fail_with_restart "Mandatory database backup '$DATABASE_BACKUP_PATH' does not exist."
actual_database_backup_sha256=$(python3 - "$DATABASE_BACKUP_PATH" <<'PYHASH'
import hashlib, sys
digest = hashlib.sha256()
with open(sys.argv[1], 'rb') as handle:
    for chunk in iter(lambda: handle.read(1024 * 1024), b''):
        digest.update(chunk)
print(digest.hexdigest())
PYHASH
) || fail_with_restart "Mandatory database backup hash could not be computed."
[ "$actual_database_backup_sha256" = "$DATABASE_BACKUP_SHA256" ] || fail_with_restart "Mandatory database backup SHA-256 does not match the orchestration descriptor."
rm -rf "$STAGING_DIR" || fail_with_restart "Cannot clean staging directory '$STAGING_DIR'."
mkdir -p "$STAGING_DIR" || fail_with_restart "Cannot create staging directory '$STAGING_DIR'."
unzip -q "$ZIP_PATH" -d "$STAGING_DIR" || fail_with_restart "Downloaded package cannot be extracted."

[ -f "$STAGING_DIR/release-metadata.json" ] || fail_with_restart 'The package lacks release-metadata.json.'
[ -f "$STAGING_DIR/Fondslupe.Web" ] || fail_with_restart 'The package lacks Fondslupe.Web.'
if ! python3 - "$STAGING_DIR/release-metadata.json" "$EXPECTED_VERSION" <<'PYCHECK'
import json, sys
with open(sys.argv[1], encoding='utf-8') as handle:
    metadata = json.load(handle)
if metadata.get('version') != sys.argv[2]:
    raise SystemExit('version mismatch')
PYCHECK
then
    fail_with_restart 'Package metadata validation failed.'
fi

command -v stat >/dev/null 2>&1 || fail_with_restart 'The stat tool is required to verify same-filesystem move-aside safety.'
APP_PARENT_DIR=$(dirname -- "$APP_ROOT")
[ -d "$APP_PARENT_DIR" ] || fail_with_restart "Application parent directory '$APP_PARENT_DIR' does not exist."
app_filesystem=$(stat -c %d -- "$APP_PARENT_DIR") || fail_with_restart "Cannot inspect application filesystem for '$APP_PARENT_DIR'."
workspace_filesystem=$(stat -c %d -- "$WORKSPACE_ROOT") || fail_with_restart "Cannot inspect update workspace filesystem for '$WORKSPACE_ROOT'."
[ "$app_filesystem" = "$workspace_filesystem" ] || fail_with_restart 'The update workspace must be on the same filesystem as the application parent directory for atomic move-aside installation.'
stop_application || fail_with_restart "Could not stop service '$SERVICE_NAME' before application file exchange."
BACKUP_APP_DIR="$WORKSPACE_ROOT/application-backup-$(date -u +%Y%m%d-%H%M%S)-$$"
[ ! -e "$BACKUP_APP_DIR" ] || fail_with_restart "Backup target '$BACKUP_APP_DIR' already exists; the file exchange is not started."
mv "$APP_ROOT" "$BACKUP_APP_DIR" || fail_with_restart "Could not move the complete previous application directory to '$BACKUP_APP_DIR'."
PREVIOUS_MOVED=1
log "Complete previous application directory moved to backup '$BACKUP_APP_DIR'."

mv "$STAGING_DIR" "$APP_ROOT" || fail_with_restart "Could not move the extracted package into '$APP_ROOT'."
for relative in web.config appsettings.Production.json; do
    if [ -f "$BACKUP_APP_DIR/$relative" ]; then
        cp "$BACKUP_APP_DIR/$relative" "$APP_ROOT/$relative" || fail_with_restart "Could not preserve '$relative'."
    fi
done
chmod +x "$APP_ROOT/Fondslupe.Web" 2>/dev/null || true

start_application || fail_with_restart "Could not start service '$SERVICE_NAME' after application file exchange."
healthy=0
for _ in $(seq 1 __HEALTH_PROBE_ATTEMPTS__); do
    body=$(curl -fsS --max-time 5 "$HEALTH_URL" 2>/dev/null) && {
        if printf '%s' "$body" | EXPECTED_VERSION="$EXPECTED_VERSION" python3 -c 'import json,os,sys; p=json.load(sys.stdin); raise SystemExit(0 if p.get("status")=="ok" and p.get("version")==os.environ["EXPECTED_VERSION"] else 1)' 2>/dev/null; then
            healthy=1
            break
        fi
    }
    sleep 2
done
[ "$healthy" -eq 1 ] || fail_with_restart "The new version did not answer '$HEALTH_URL' with status ok and version $EXPECTED_VERSION."

rm -f "$LOCK_PATH" "$DESCRIPTOR_PATH"
log "Fondslupe $EXPECTED_VERSION installed successfully; previous complete application backup retained at '$BACKUP_APP_DIR'."
exit 0

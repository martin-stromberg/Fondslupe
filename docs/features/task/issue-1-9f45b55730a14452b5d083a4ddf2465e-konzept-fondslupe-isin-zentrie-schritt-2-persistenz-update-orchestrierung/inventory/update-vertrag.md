# Detailinventar: Update-Vertrag

Verbindlich verifiziert gegen `msTools.Updater` 0.11.0-rc.8:

- Manifest-Asset: `update.json`
- Top-Level: `version`, `releaseNotes`, `publishedAt`, `assets`
- Je Asset: `platform`, `runtimeIdentifier`, `assetName`, `assetUrl`, `sha256`, `sizeBytes`
- Plattformen dieses Projekts: `windows`/`win-x64`, `linux`/`linux-x64`
- Das GitHub-Prerelease-Flag kommt aus dem GitHub-Release, nicht aus einem Manifestfeld.
- `msTools.Updater` 1.0.0-rc.1 ist net11-only und daher für dieses net10-Ziel ungeeignet.

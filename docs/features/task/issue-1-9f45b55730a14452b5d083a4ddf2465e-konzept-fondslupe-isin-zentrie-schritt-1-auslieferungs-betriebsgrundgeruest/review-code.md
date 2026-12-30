# review-code.md — Schritt 1

Datum: 2026-12-30. Umfang: gesamter Schritt-Branch-Diff gegen Basis (Solution, CI-Workflows, Skripte, Doku).

## Vorgehen

Manuelle Zeilenprüfung der Kernartefakte (Program.cs, DatabaseInitializer, Health-Endpunkt, Install-/Update-Skripte, CI-Workflows, Node-Skripte) plus Konventionstests (`RepositoryHygieneTests`, `NetworkUsageGuardTests`, `ReleaseMetadataTests` — 18/18 grün) plus realer Ausführungsbefund.

## Feststellungen

1. **Behoben während des Schritts:** `Install-Fondslupe.ps1` StrictMode-`$null.Count`-Defekt (s. test-results.md). Fix verifiziert durch erfolgreiche Erst- und Update-Installation.
2. **Behoben während des Schritts:** NU1903 — verwundbare transitive SQLitePCLRaw-Version auf sichere Version angehoben; `pr-security-scan` grün.
3. **Behoben während des Schritts:** Hygiene-Scan-Selbsttreffer (scan-definierende Dateien matchen eigene Muster) — Exemptionsliste eingeführt und dokumentiert (Commit c472044).
4. Keine hartcodierten Infrastrukturinhalte (Pfade, Hostnamen, Tokens) in committed Artefakten — automatisiert durch Konventionstest + CI-Hygiene-Scan belegt, Stichproben manuell geprüft.
5. Health-Endpunkt ohne Authentifizierung, aber ohne sensitive Daten (status/version/commitSha/database/utcNow) — Loopback-only-Bindung begrenzt die Exposition zusätzlich; LAN-Bindung erzeugt sichtbare Warnung (getestet).
6. Installer spiegelt nie löschend über Daten-/Logbereiche; Backup vor Ersetzen; Rückkehr zum letzten funktionierenden Paket bei Smoke-Fehlschlag implementiert (Rückkehrpfad selbst nicht real ausgelöst — als unbewiesen vermerkt in test-results.md, Auslösung erfordert defektes Paket und ist implizit durch die Smoke-Logik abgesichert).
7. `.slnx`/Pinning: net10.0, SDK 11.0.101 ohne Roll-forward, Node 24 — in `global.json`/CI pinnd nachweisbar.

## Verbleibende Risiken (bewusst akzeptiert / spätere Schritte)

- IIS-In-Process-Aktivierungsverhalten beim ersten Request — externe Verifikation ausstehend.
- Rollback-Pfad real nicht ausgelöst (s. o.).

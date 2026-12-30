# AGENTS.md — Strukturregeln des Fondslupe-Repositorys

Diese Regeln gelten für jedes neu angelegte oder geänderte Artefakt, auch für
Dokumentation, Skripte und Workflow-Artefakte.

## Verbindliche Ablage

| Artefakttyp | Ort |
|---|---|
| Produktcode (.NET) | `src/<Projektname>/` |
| Testcode (.NET) | `tests/<Projektname>.Tests/` |
| Werkzeug-/Release-Skripte (Node/PowerShell) | `scripts/` |
| Installations-/Update-Skripte | `scripts/install/` |
| CI-Workflows | `.github/workflows/` |
| Git-Hooks (versioniert, aktivierbar) | `githooks/` |
| Installations-/Betriebsdokumentation | `docs/installation/` |
| Anwenderdokumentation | `docs/help/` |
| Release Notes | `docs/RELEASE_NOTES.md` |
| Lifecycle-Artefakte | `docs/features/<branchname>/` (mit Schrägstrichen als Unterverzeichnisse) |
| Projekt-Orchestrierung | `docs/projects/…` |

## Verbindliche technische Festlegungen

- Ziel-Framework `net10.0` für Produktiv- und Testcode; `global.json` pinnt SDK
  `11.0.101` mit `rollForward: disable`. CI installiert exakt dieses SDK.
- Node `24.15.0` für die Release-Automation (`engines: 24.x`, `actions/setup-node` gepinnt).
- Conventional Commits: `feat` → minor, `fix`/`perf` → patch, `BREAKING CHANGE` → major;
  `docs`/`chore`/`plan`/`refactor`/`test`/`ci` erzeugen keinen Versionsbump.
- Die vier PR-Pflichtcheck-Kontexte heißen stabil `pr-static-quality`, `pr-build-test`,
  `pr-security-scan`, `pr-package-smoke`; die Branch-Kontexte stabil `branch-static-quality`,
  `branch-build-test`, `branch-security-scan`, `branch-package-release` sowie Gesamtlauf
  `staging-branch-ci`. Umbenennungen von Jobs/Workflows müssen diese Kontexte kompatibel halten.
- Paketvertrag: jedes Paket enthält `release-metadata.json` (Pflichtfelder siehe
  `scripts/validate-release-metadata.mjs`) und die Install-Skripte unter `install/`.
  Das Update-Manifest folgt `scripts/update-manifest.schema.json`.

## Öffentliches Repository — Hygiene

Keine lokalen Pfade, Hostnamen, IP-Adressen, Tokens, Zugänge oder Testinstanzdetails in
irgendeinem committed Artefakt. Die Testinstanz wird ausschließlich abstrakt bezeichnet
(„lokale Testinstanz", „Profil W"). Die Konventionstests unter
`tests/Fondslupe.Tests/Conventions/` und der CI-Hygiene-Scan prüfen dies automatisiert.

## Netzunabhängigkeit der Tests

Automatisierte Unit-/Integrationstests sind vollständig netzunabhängig. Externe Netzaufrufe
sind in Tests verboten (Kontrolltest `NetworkUsageGuardTests`); reale externe Zugriffe sind
ausschließlich bewusste, einzeln dokumentierte Verifikationsschritte auf der Testinstanz.

# Bestandsaufnahme — Schritt 3

## unbewiesen

Keine Bestandsbehauptung zu externer Testinstanz oder echten Releases; hier wird nur der Repo-Stand aufgenommen.

## kaputt

Keine neuen Bestandsmängel festgestellt.

## unbekannt

Die exakte API der offiziellen MCP-.NET-Bibliothek wird während der Implementierung anhand der Paketdokumentation und Compile-/Protokolltests verifiziert.

## Ausgangsbestand

| Bereich | Befund | Fundstelle |
|---|---|---|
| Host | `Program.cs` erzeugt den Webhost, registriert Update-Orchestrierung und mappt bisher nur `/health` fachlich relevant; keine Authentifizierungs- oder Client-Infrastruktur vorhanden. | `src/Fondslupe.Web/Program.cs` |
| Persistenz | SQLite wird durch `DatabaseInitializer` transaktional migriert; aktuell Migrationen 1 und 2. Kein Client-, Scope-, IP- oder Auditmodell. | `src/Fondslupe.Web/Infrastructure/DatabaseInitializer.cs` |
| Update-Grenze | `IUpdateOrchestration` bietet Status, Check, Download, Apply, automatischen Gesamtlauf, ResetLock und Verlauf. Diese Grenze ist für Schutzschicht vorgesehen und darf nicht umgebaut werden. | `src/Fondslupe.Web/Updating/IUpdateOrchestration.cs` |
| Orchestrierung | `UpdateOrchestrationService` serialisiert Operationen, nutzt zusätzlich einen prozessübergreifenden Operationsmutex, Backup-Pflicht und rollback-/markersichere Reconciliation. | `src/Fondslupe.Web/Updating/UpdateOrchestrationService.cs` |
| Teststand | Bestehende Host-, Persistenz-, Update-, Lock- und Konventionstests; 88/88 .NET und 22/22 Node im Ausgangsstand laut Schritt-2-Endbericht. | `tests/Fondslupe.Tests/`, `docs/features/...schritt-2.../test-results.md` |
| Strukturregeln | Produktcode `src/Fondslupe.Web/`, Tests `tests/Fondslupe.Tests/`, Installationsdoku `docs/installation/`, Hilfe `docs/help/`; keine Infrastrukturdetails. | `AGENTS.md` |
| Paketierung | Self-contained win/linux ZIPs enthalten die Serveranwendung; CLI-Unterbefehle derselben Anwendung sind daher ohne separates Paketartefakt auslieferbar. | `scripts/Build-ReleasePackages.ps1` |
| MCP | Keine MCP-Endpunkte oder Paketreferenzen im Repo. Lokal verfügbare offizielle Paketlinie `ModelContextProtocol.AspNetCore` 2.5.0 enthält Streamable-HTTP-Transport (`WithHttpTransport`, `MapMcp`) und muss als neue Abhängigkeit lizenzgeprüft werden. | Repo-Suche; NuGet-Paketdokumentation außerhalb des Repos |
| Querschnitt | Suche nach `Authorization`, `Bearer`, `MapMcp`, `Scope` in `src/` zeigt keine vorhandene Parallel-Tokenwelt. Neue Auth-Konvention betrifft daher alle künftig gemappten maschinellen Endpunkte zentral. | `inventory/querschnitt.md` |

## Wechselwirkungen und Risiken

1. Der MCP-Transport darf nicht als zweite Rechte- oder Tokenwelt entstehen; Authentifizierung muss vor der Tool-Ausführung und unabhängig von der Transportart denselben Prüfkern nutzen.
2. `update.apply` muss den fachlichen Auftrag „Update auslösen“ erfüllen, ohne die Schritt-2-Sperr-/Rollback-Architektur zu umgehen. Die Komposition von Download und Apply gehört in die bestehende Orchestrierungsgrenze und muss denselben Trigger-/Auditpfad nutzen.
3. Auditdaten müssen auch abgelehnte Zugriffe enthalten, aber weder Token noch hinreichende Tokenmaterialien speichern. Eine nicht reversible kurze Fingerabdruck-Kennung des Token-Hashs ist zulässig; Klartext oder vollständige Eingaben nicht.
4. Der CLI-Pfad muss dieselbe SQLite-Migration und denselben Verwaltungskern nutzen, aber vor der Webhost-Erstellung enden, damit kein Netzwerkzugang entsteht.
5. IP-Auswertung muss mit Forwarded-/Proxy-Thematik vorsichtig sein: ohne vertrauenswürdige Proxy-Konfiguration ist die unmittelbare Remote-IP maßgeblich; fehlende IP bei aktiven Regeln ist eine Ablehnung.

## Detaildokumente

- `inventory/querschnitt.md` — repoweite Querschnittsliste der neuen Sicherheitskonvention.

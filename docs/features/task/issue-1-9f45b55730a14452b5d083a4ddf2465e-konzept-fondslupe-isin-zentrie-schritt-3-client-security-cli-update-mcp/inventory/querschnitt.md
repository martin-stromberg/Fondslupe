# Querschnittsliste — einheitliche maschinelle Client-Sicherheit

Suchraum: `src/`, `tests/`, `docs/installation/`, `README.md`, `.github/workflows/`. Muster: `Authorization`, `Bearer`, `Scope`, `Client`, `MapMcp`, `/api/update`.

| Klasse der Verwendung | Bestand | Maßnahme in Schritt 3 |
|---|---|---|
| Bestehende Token-/Bearer-Authentifizierung | Keine produktive Verwendung gefunden; nur transitive ASP.NET-Assemblynamen in Build-Artefakten, nicht im Quellcode. | Keine Altlast zu migrieren. |
| Ungeschützte fachliche HTTP-Endpunkte | Nur `/health` ist bewusst ungeschützt; Update-Orchestrierung ist noch nicht exponiert. | Alle neuen `/api/update/*`-Endpunkte zentral über denselben Scope-Filter schützen; `/health` ausdrücklich unverändert. |
| MCP-Endpunkte | Keine. | Genau ein Streamable-HTTP-Endpunkt; Auth-/Scope-/Auditprüfung vor Tool-Ausführung über denselben Kern. |
| Verwaltungs-API für Clients | Keine. | Wird bewusst nicht eröffnet; Verwaltung nur per lokalem CLI-Prozess. |
| Auditpersistenz | Update-History vorhanden, aber keine clientbezogene Zugriffsauditierung. | Neue append-only Client-Audit-Tabelle in Migration 0003. |
| Zukünftige Daten-/Analysis-/Operations-Endpunkte | Nicht vorhanden. | Scope-Matrix und Endpoint-Scope-Registry einführen; keine impliziten Rechte. Datenanalyse/Operations bleiben nicht exponiert. |
| Forwarded-IP/Reverse-Proxy | Keine produktive Verarbeitung vorhanden. | Für diesen Schritt unmittelbare Remote-IP; fehlende IP bei Regeln ablehnen. Proxy-Vertrauen bleibt späterer Härtungs-/Installationsauftrag und wird dokumentiert. |
| Tests | Keine externen Netzaufrufe; Hosttests über `WebApplicationFactory`. | HTTP/MCP-In-Memory-Hosttests, SQLite-Tests in temporären Verzeichnissen, CLI-Prozess gegen lokale Build-Ausgabe ohne Netzquellen. |

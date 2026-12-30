# Integrationsziel

Zielintegrationsbranch: `staging`

Quelle: Projektanforderung in `issue.md`, dokumentierter Repository-Workflow in `README.md` sowie die entschiedene Milestone-Auslieferungsstrategie in `requirement.md`.

## Upstream-Abgleich

Initialer Abgleich am 2026-12-29 nach dem Planungscommit: `origin/staging` (`95cf356`) ist ein Ancestor des Projektstands; kein Upstream-Fortschritt zu integrieren.

Im Milestone-Modell erfolgt der nächste Abgleich nach jedem Owner-Merge eines Implementierungs-Milestones nach `staging`: Der Projekt-Basisbranch wird kontrolliert mit `origin/staging` synchronisiert; diese Synchronisation ist die wirksame Integration des abgenommenen Schrittes in die Projekt-Integrationsreferenz. Erst von diesem synchronisierten Stand beginnt der nächste Implementierungs-Milestone. Ein finaler Abgleich ist zusätzlich vor Projektabschluss Pflicht.

## Planungs-Pull-Request als dokumentarische Baseline

Draft-PR #2 gegen `staging` wurde am 2026-12-29 aus dem initialen Planungs-/Tracking-Stand erstellt: https://github.com/martin-stromberg/Fondslupe/pull/2 — zum Erstellungszeitpunkt waren noch keine Checks vorhanden, weil das CI-Grundgerüst erst in Entwicklungsschritt 1 entsteht. Dieser PR ist keine Implementierungslieferung und kein kontinuierlicher Gesamt-Implementierungs-PR mehr. Er kann als dokumentarische Baseline vorab gemergt werden, erzeugt aber mangels Release-Workflow noch kein Release. **Nachtrag 2026-12-30:** PR #2 wurde unmerged geschlossen, nachdem die Branch-Protection auf  einen Merge ohne die bei ihm nicht existenten Pflichtcheck-Kontexte unmöglich gemacht hatte (erwarteter Bootstrapping-Effekt). Sein gesamter Inhalt ist im Schritt-1-Branch enthalten und geht über den Milestone-PR #3 in  ein; dokumentiert im Schließkommentar von PR #2.

## Milestone-Pull-Requests

Jeder Implementierungs-Milestone erhält einen eigenen Schritt-/Milestone-Branch vom aktuellen synchronisierten Stand. Mit dem ersten Implementierungscommit wird dieser Branch gepusht und ein eigener Draft-Pull-Request gegen `staging` erstellt. Der PR wird während des Milestones kontinuierlich aktualisiert; Checks werden fail-fast beobachtet und Fehlschläge unmittelbar diagnostiziert. Nach unabhängiger Abnahme erfolgt der Owner-Merge nach `staging`; die Release-Automation erzeugt das zugehörige Pre-Release. Danach wird der Projekt-Basisbranch synchronisiert und der nächste Milestone beginnt mit einem neuen Branch und einem neuen Draft-Pull-Request. Es gibt keinen zusätzlichen konkurrierenden Implementierungs-Pull-Request.

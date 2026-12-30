# review-usability.md — Schritt 1

Datum: 2026-12-30.

## Umfang

Schritt 1 liefert bewusst **keine fachliche Bedienoberfläche** — einzig vorhandene Oberflächen: `/health` (Maschinenschnittstelle, JSON), Blazor-Server-Grundgerüst (technische Hülle ohne fachliche Seiten), Betreiber-Doku und Installationsweg.

## Bewertung der vorhandenen Oberflächen

- `/health`: maschinell lesbar, eindeutige Felder, keine Mehrdeutigkeit; Versionskennung erleichtert Betreiber-Kontrolle. OK.
- Anwenderhilfe (`docs/help/grundgeruest.md`): beschreibt ehrlich, dass noch keine Fachfunktion existiert, erklärt den Zweck des Grundgerüsts und den Gesundheitsendpunkt in nicht-technischer Sprache. OK für diesen Schritt.
- Betreiberdoku (installation.md): acht-spaltige Windows/Linux-Matrix, Befehle copy-paste-fähig, Fehlerfälle (fehlende Rechte, fehlende Metadaten) benannt. Der reale Installationslauf bestätigte die Ausführbarkeit der Kernschritte.
- Fehlermeldungen des Installers sind handlungsleitend (z. B. Verweis auf Rechteproblem, Verbot ad-hoc-publish-Kopien mit Begründung).

## Befund

Keine Abweichungen. Vollständige Usability-Prüfung ist erst ab dem ersten fachlichen Oberflächen-Schritt sinnvoll; dann reale Bedienung statt Stellvertreterprüfung.

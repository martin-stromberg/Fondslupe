# Usability-Review — Schritt 3

## unbewiesen

- Auch dieses Review wurde im selben Entwicklungslauf erstellt und ist keine unabhängige Modell-Instanz.
- Es gibt noch keine grafische Benutzerverwaltung. Geprüft wurde daher die tatsächlich neue Operator-Schnittstelle: lokale CLI, maschinell lesbare API-/MCP-Fehler und die öffentliche Betriebsdokumentation. Die reale Agenten-Registrierung bleibt externer Restnachweis AK 3.15.

## kaputt

Keine bekannten kaputten Bedienabläufe im Endstand.

## unbekannt

Keine offenen Usability-Fragen für diesen Schritt.

## Ergebnis

**Status:** Bestanden für den vorgesehenen lokalen Operator-/Maschinenkontext.

## Geprüfte Bedienungswege

| Weg | Erwartete Operator-Erfahrung | Ergebnis |
|-----|------------------------------|----------|
| Hilfe/Usage | `Fondslupe.Web clients` zeigt alle Subcommands und Optionen ohne Serverstart, Migration oder Datenbankartefakte. | Bestanden; unbekannte Top-Level-Kommandos führen zu Usage + Exit 2. |
| Client erzeugen | `clients create` gibt genau einmal JSON mit `token` aus. Dadurch kann ein Operator das Token unmittelbar in einen sicheren Secret-Speicher übernehmen. | Bestanden; Test beweist Einmaligkeit über CLI-Ausgabe und persistente Datenbank. |
| Clients prüfen | `clients list` ist maschinell lesbar und enthält Status, Scopes, IP-Regeln und Zeitstempel, aber niemals Tokens oder Hashes. | Bestanden; Package-Smoke prüft Tokenfreiheit zusätzlich im verpackten Artefakt. |
| Rechte ändern | `set-scopes --add/--remove` erlaubt einzelne Änderungen, ohne das Token zu rotieren. Unbekannte Scopes werden abgelehnt. | Bestanden. |
| IP-Regeln ändern | `set-ip-rules` wirkt ohne Tokenrotation; leere Regeln öffnen bewusst keine unbeabsichtigte Rechteausweitung, sondern nur die Netzbeschränkung dieses bereits authentifizierten Clients. | Bestanden; dokumentiert als optionale Zusatzbeschränkung. |
| Widerruf/Rotation/Löschung | Namen sind die stabile Operator-Referenz; geheime Token müssen für Verwaltung nicht erneut eingegeben werden. Wirkung ist bei der nächsten Anfrage sichtbar. | Bestanden. |
| Fehlerfälle | Fehler erscheinen auf stderr mit nicht-null Exit. Erfolgs-JSON bleibt stdout. Fehlende Werte und unbekannte Optionen wiederholen keine beliebigen potenziell geheimen Argumentwerte. | Bestanden. |
| HTTP/MCP-Maschinenfehler | Maschinenclients erhalten stabile Fehlercodes (`CLIENT_TOKEN_*`) und JSON-/Problem-Details-nahe Antworten; MCP nutzt denselben Vertrag vor dem Protokoll-Dispatch. | Bestanden. |
| Dokumentation | Operator findet Provisionierung, Rotation, Widerruf, MCP-Registrierung und Updateablauf an einem Ort; es sind keine hostspezifischen Infrastrukturdetails enthalten. | Bestanden in `docs/help/client-update-zugang.md` und Installationsdoku. |

## Im Lauf erkannte und korrigierte Usability-/Betriebsrisiken

1. **Zufälliges Arbeitsverzeichnis:** Die CLI verwendete zunächst implizit das aktuelle Arbeitsverzeichnis als Content-Root. Das hätte dazu führen können, dass derselbe Operator je nach Startverzeichnis unterschiedliche Clientdatenbanken provisioniert. Korrigiert: Produktivstandard ist das Anwendungsbasisverzeichnis; der dokumentierte Betriebsweg setzt weiterhin explizit `--data-directory`.
2. **Seiteneffekte bei ungültiger Eingabe:** Ursprünglich konnte bereits eine syntaktisch ungültige CLI-Invocation Datenverzeichnisse/Migrationen anlegen. Korrigiert: Argumentvalidierung erfolgt vor Konfiguration und SQLite.
3. **Rohwiederholung unbekannter Argumente:** Fehler gaben ursprünglich ein unbekanntes Argument textuell zurück. Bei versehentlich als Argument übergebenen Secrets wäre das eine unnötige Echo-Fläche gewesen. Korrigiert: Fehler melden die Argumentposition statt des Rohwerts.
4. **Operator-Irreführung durch Listenausgabe:** `list` zeigt bewusst keine Hashes. Hashes sind für Betreiber kein nutzbarer Verwaltungswert, würden aber Angriffs-/Vergleichsmaterial verbreiten. Diese Einschränkung ist gewollt und dokumentiert.

## Bewusst verbleibende Einschränkungen

- Die CLI ist absichtlich nicht interaktiv. Ein interaktiver Prompt würde das versehentliche Einfügen des Tokens erleichtern und Kopier-/Shell-History-Verhalten schwerer kontrollierbar machen. Die einmalige strukturierte JSON-Ausgabe ist für den lokalen Maschinen-/Operatorpfad klarer.
- Der Operator muss `--data-directory` kennen oder die Anwendung aus ihrer Produktionsablage starten. Die Dokumentation verwendet durchgehend den expliziten Datenpfad; das ist für eine Self-Update-Anwendung sicherer als implizite Magie.
- MCP-Clientregistrierung ist produktionsabhängig und kann daher erst auf der externen Testinstanz endgültig UX-geprüft werden. Die lokale Protokoll- und Tool-Shape ist jedoch bereits automatisiert bewiesen.

## Fazit

Die neue Operator-Schnittstelle ist klein, kopflos automatisierbar und fehlerleitend gestaltet. Es gibt keine bekannte Bedienhürde, die die lokale Abnahme blockiert. Verbleibende reale Agenten-Integration ist ausdrücklich externer Betriebsnachweis und kein Implementierungsdefizit.

# Externe Verifikation: Vierte reale Update-Kette und erste echte Lazy-Retrieval-Verifikation aus dem IIS-Workerprozess (AK 7.7)

**Datum:** 2027-01-01, alle Zeitpunkte UTC
**Ausführender:** Agentensitzung auf der Entwicklungsmaschine, unprivilegiert (nicht elevated)
**Ziel:** IIS-Testinstanz („Profil W", abstrakt bezeichnet; Loopback-Site gemäß stehender Umgebungsbeschreibung)
**Artefakthygiene:** Dieser Bericht enthält keine Tokens, keine Secrets, keine maschinenlokalen Pfade und keine IP-Adressen. Betreiberseitige Verzeichnisse sind als `<installationsverzeichnis>`, `<datenverzeichnis>` und `<site-url>` abstrahiert. Die beobachtete entfernte Egress-Adresse wird nicht abgelegt; entscheidend ist Anzahl und Eindeutigkeit der Verbindung, nicht ihre Adresse.

## 1. Ergebnis in Kürze

- Die vierte reale MCP-gesteuerte Update-Kette `1.0.0-rc-projekt.4` → `1.0.0-rc-projekt.5` ist vollständig bestanden: echte Release-Prüfung, integritätsgesichertes Pflichtbackup mit unabhängig gegengeprüftem SHA-256 (MATCH), kontrollierte IIS/ANCM-Offlinephase von etwa **6 Sekunden**, Health mit exakt der Zielversion, anschließende kontrollierte Lock-Reconciliation.
- Das Upgrade selbst war ein realer Test der Upgrade-Pfade: Die Migrationen `0005-initial-retrieval-jobs`, `0006-initial-retrieval-retry-policy` und `0007-attempt-correlation-watermark` liefen beim ersten Neustart der Zielversion auf der echten Betriebsdatenbank fehlerfrei (Migrationstabelle anschließend bei 7 Einträgen).
- **Der Schritt-7-Altbestand-Backfill griff exakt wie entworfen:** Beim ersten Start wurden für die beiden vorregistrierten ISIN genau zwei deduplizierte Jobzeilen erzeugt. Die nicht unterstützte iShares-ISIN `IE00B0M63177` endete in ~13 ms terminal `unsupported` **ohne Netzabruf**. Für die HSBC-ISIN `IE00B4X9L533` lief genau **ein** Erstabruf (attempts=1) — kein Loop, keine Mehrfach- oder Massenabfrage.
- **Erster echter End-to-end-Lauf aus dem IIS-Workerprozess:** Der Backfill-Erstabruf lief vollständig innerhalb des laufenden Webhost-Workerprozesses — Adapter-Auswahl, echter HTTPS-Egress, Parsing, Pflichtvalidierung und ehrliche `failed`-Projektion ohne jeden manuellen Eingriff. Die Methodengrenze aus `testinstanz-hsbc-live-1.md` (damals externer Harness) ist damit geschlossen.
- **Zentraler Live-Befund unverändert:** HSBC liefert weiterhin die Datei mit Stichtag **2026-12-09** (zum Verifikationszeitpunkt 23 Kalendertage alt). Die Pflichtvalidierung verwarf erneut kontrolliert mit `reference-date-too-old`: 1290 Positionen, Gewichtungssumme 99,99988 %, kein Import. Die API projiziert ehrlich `failed` mit `initial-retrieval-failed:reference-date-too-old`, `nextRetryAtUtc` und `positions: null`. Das ist die im Auftrag als realistisch erwartete ehrliche Zwischenfeststellung — keine Erfüllung des Übergangs `pending → available`, der weiterhin von der HSBC-Quellfrische abhängt.
- **Egress-Beobachtung erstmals für den IIS-Workerprozess gelungen:** Bei einem kontrolliert beschleunigten, designkonformen Retry (siehe §6) wurde der Workerprozess im ~15-ms-Raster beobachtet: genau **eine** nicht-loopback TCP-Verbindung zu genau einem entfernten HTTPS-Endpunkt, zeitlich exakt im Retrieval-Fenster, keine einzige weitere nicht-loopback Verbindung im gesamten Beobachtungszeitraum.
- **Backoff-Policy real bewiesen:** Der erste kontrollierte Fehlschlag plante den Retry auf +1 Stunde; der zweite auf +2 Stunden (Progression). Wiederholte API-Lesezugriffe lösten nachweislich keinen neuen Abruf aus. Ein echter ANCM-Recycle mit in der Zukunft liegendem Retry-Zeitpunkt löste ebenfalls keinen Abruf aus.

## 2. Ausgangslage und Pflichtprüfungen

- Ziel war die Loopback-Site der Testinstanz, nicht Port 80.
- Das Release `v1.0.0-rc-projekt.5` entstand um 20:49:28 durch den Pre-Release-Workflow nach dem Schritt-7-Merge; die Verifikation begann unmittelbar danach.
- Vor dem Update antwortete `GET <site-url>/health` um 20:49:56 mit HTTP 200, `version: 1.0.0-rc-projekt.4`, `database: ok`.
- Clients unverändert aktiv: `devin-agent` mit `update:control`, `devin-sonde` mit `data:read`. Tokenwerte ausschließlich aus der sitzungsinternen Geheimnissablage, nirgends abgelegt.
- Datenbank-Vorzustand (schreibgeschützt gelesen): 4 Migrationen (`0001`–`0004`), 2 Fonds (`IE00B0M63177` ohne Emittent, `IE00B4X9L533` mit Emittent `hsbc`), 1 persistentes Verwerfungsereignis aus der Schritt-6-Live-Verifikation (08:40:21, `rejected/reference-date-too-old`), **keine** Jobtabelle (existierte vor Schritt 7 nicht), 0 Snapshots, 0 Positionen.

## 3. Vierte reale MCP-Update-Kette `rc-projekt.4` → `rc-projekt.5`

MCP-Zugang wie in den früheren Ketten: Streamable HTTP unter `<site-url>/mcp` mit dem `update:control`-Token. `initialize` um 20:50:15 erfolgreich; die Werkzeugliste enthielt die vier stabilen Update-Werkzeuge.

| Zeitpunkt (UTC) | Schritt | Reales Ergebnis |
|---|---|---|
| 20:50:15 | MCP `update.status` | `state: Idle`, `installedVersion: 1.0.0-rc-projekt.4`, `isLocked: false` |
| 20:50:23–20:50:24 | MCP `update.check` | echte Release-Prüfung: `outcome: Success`, `state: UpdateAvailable`, `availableVersion: 1.0.0-rc-projekt.5` |
| 20:50:35.38 | MCP `update.apply` mit `confirmDowntime: true` gestartet | — |
| 20:50:43.69/70 | interner serieller Ablauf laut `update_history` | Download `Success/ReadyToInstall`; integritätsgesichertes Pflichtbackup `Success/BackupCreated` |
| 20:50:44.09 | Antwort auf `update.apply` nach 8,7 s | `outcome: Success`, `state: Installing`, `libraryResultCode: InstallationStarted` |
| 20:50:48.108 | letzte gesunde rc-projekt.4-Probe der externen Beobachtung (500-ms-Raster) | HTTP 200 |
| 20:50:48.642 | erste fehlerhafte Probe | HTTP 503; neuer IIS-Workerprozess der Zielversion entstand um 20:50:48 |
| 20:50:53.8 | Migrationen beim ersten Start der Zielversion | `0005`, `0006`, `0007` innerhalb von ~13 ms angewendet |
| 20:50:54.657 | erste erfolgreiche Probe mit Zielversion | HTTP 200, `version: 1.0.0-rc-projekt.5` |
| 20:50:54.668 | Update-Historie | `InstallationCompleted` / `InstallationOutcomeReconciled`, `rollbackAttempted: false`; vollständige Anwendungssicherung der Vorversion im Update-Arbeitsbereich |
| 20:53:25 | MCP `update.status` vor Reconciliation | bekanntes konservatives Verhalten: `state: Installing`, `isLocked: true`, bei bereits installierter Zielversion |
| 20:53:26.5 | MCP `update.check` zur Reconciliation | `outcome: NoUpdate`, `state: Idle`, `libraryResultCode: NoNewerUpdateAvailable` |
| 20:53:26.55 | MCP `update.status` nach Reconciliation | `state: Idle`, `installedVersion: 1.0.0-rc-projekt.5`, `isLocked: false` |

Finaler Health-/Versionsnachweis: `status: ok`, `version: 1.0.0-rc-projekt.5`, `database: ok`.

### Downtime und Gesamtdauer

- Nicht gesunde Phase: erste 503-Probe 20:50:48.642 bis erste Zielversionsantwort 20:50:54.657 ≈ **6,0 Sekunden**; obere Schranke seit der letzten gesunden Probe ≈ 6,5 Sekunden. Die kürzeste bisher beobachtete Offlinephase der vier Ketten.
- Gesamtkette vom `update.apply`-Start (20:50:35.38) bis zur beobachteten Zielversion (20:50:54.657) ≈ **19 Sekunden**.

### Backup-, Rollback- und Erhaltungsnachweise

- Pflichtbackup laut `update_history`: SHA-256 `6fc4bfe13c197239fa3a7d3f3270087a7b1b14b7f75ca8d4870b08e7facdd01c`, 176128 Bytes, `appliedMigrations: 4` (korrekt: das Backup entstand vor den neuen Migrationen).
- Unabhängige Gegenprüfung in dieser Sitzung: neu berechneter SHA-256 **identisch** (MATCH), Dateigröße **identisch**.
- `rollbackAttempted: false`; die vollständige vorige Installation liegt als Move-aside-Sicherung im Update-Arbeitsbereich.
- Clients, Scopes, Auditdaten und die bestehenden Fondsregistrierungen blieben vollständig erhalten; dasselbe `update:control`-Token funktionierte ohne Rotation weiter.

## 4. Migrationen und Altbestand-Backfill beim Upgrade-Neustart (Neuland, besonders beobachtet)

Reale Beobachtung der Betriebsdatenbank unmittelbar nach dem ersten Start der Zielversion:

| Zeitpunkt (UTC) | Tatsache |
|---|---|
| 20:50:53.838–.851 | Migrationen `0005-initial-retrieval-jobs`, `0006-initial-retrieval-retry-policy`, `0007-attempt-correlation-watermark` angewendet (die Jobinfrastruktur existierte auf dieser Instanz zuvor nicht; alle drei Migrationen waren hier erstmals fällig — die Auftragsannahme „0006+0007" traf zu, zusätzlich war 0005 erstmals fällig) |
| 20:50:54.241 | Backfill erzeugt **genau zwei** Jobzeilen — eine je vorregistrierter ISIN, keine Duplikate |
| 20:50:54.250–.263 | Job für `IE00B0M63177`: terminal `unsupported`, `no-adapter-for-issuer`, Laufzeit ~13 ms — **kein Netzabruf** (in dieser Zeit unmöglich; zudem existiert kein Validierungsereignis und kein Snapshot für diese ISIN) |
| 20:50:54.268–20:50:55.226 | Job für `IE00B4X9L533`: genau ein Erstabruf, `attempts: 1`, terminal `failed` mit `reference-date-too-old`, `adapter_name: hsbc-xls-holdings` |

**Bewertung des Backfills:** kein Loop, keine Mehrfach- oder Massenabfrage, keine Duplikatzeilen. In den fünf Minuten zwischen Upgrade und der unten dokumentierten Testintervention blieb `attempts` stabil bei 1; es entstand kein einziges weiteres Validierungsereignis. Der Backfill verhielt sich exakt wie entworfen — **kein Defekt festgestellt.**

Erwähnenswerte Korrelation: Die Jobzeile trägt `validation_event_high_watermark: 1` — den korrekten Verweis auf das vor Schritt 7 entstandene Alt-Verwerfungsereignis. Die in der Schritt-7-Abnahme geforderte Attempt-/Ereignis-Korrelation ist damit im echten Upgrade-Fall sichtbar wirksam: Das Alt-Ereignis wurde nicht fälschlich als Ergebnis des neuen Versuchs gewertet; der neue Versuch erzeugte sein eigenes Ereignis (id 2).

## 5. AK-7.7-Kernnachweis: Zustandsübergang und ehrliche Projektion

### 5.1 Der initiale Retrieval-Übergang (durable Zeitstempel)

Der Übergang lief innerhalb der ersten Sekunde nach dem Upgrade-Start — zu schnell für eine live abgefragte API-Zwischenbeobachtung, aber in den durable Job-Zeitstempeln vollständig dokumentiert:

```text
20:50:54.241  Job erzeugt (queued)          — Zustand pending
20:50:54.268  Ausführung begonnen (running) — Zustand in-progress
20:50:55.211  Validierungsverwerfung atomar persistiert (Ereignis id 2)
20:50:55.226  Job terminal failed           — Zustand failed
```

### 5.2 Die reale HSBC-Lieferung beim ersten Lazy-Abruf

Validierungsereignis id 2 (20:50:55.211), aus der realen Netzlieferung des Workerprozesses:

```json
{"coverageKind":"full","coverageProfile":"full","positionCount":1290,
 "weightSumPercent":99.99988,"referenceDateAgeDays":23,
 "baselineSnapshotId":null,"baselinePositionCount":null,"rowCountDeviationPercent":null}
```

- Emittenten-Stichtag weiterhin **2026-12-09**, zum Abrufzeitpunkt 23 Kalendertage alt — HSBC hat seit der Schritt-6-Verifikation am selben Tag **keine** frischere Datei ausgeliefert.
- Die Datei bleibt strukturell vollständig lesbar: 1290 Positionen, 99,99988 % Gewichtungssumme, Volldeckungsprofil. Kein Format-/Bot-Schutz-Befund.
- Ergebnis: kontrollierte Verwerfung `reference-date-too-old`, **kein Import** (`fund_snapshots` und `snapshot_positions` blieben bei 0). Das ist die im Auftrag als realistisch erwartete ehrliche Zwischenfeststellung, kein Produktdefekt.

### 5.3 Zustandsprojektion über die API (data:read-Client)

`GET /api/funds/IE00B4X9L533/status` um 20:53:38 (HTTP 200), Auszug:

```json
{
  "isin": "IE00B4X9L533",
  "state": "failed",
  "reasonCode": "initial-retrieval-failed:reference-date-too-old",
  "registered": true,
  "retrieval": {
    "issuerRequestTriggered": true,
    "backgroundJobQueued": false,
    "mode": "lazy-initial-retrieval",
    "nextRetryAtUtc": "2027-01-01T21:50:55.2261465+00:00",
    "attempts": 1,
    "lastErrorCode": "reference-date-too-old"
  },
  "holdingsAvailable": false,
  "latestSnapshot": null,
  "issuerKey": "hsbc",
  "issuerDisplayName": "HSBC Asset Management",
  "validationMetrics": null
}
```

`GET /api/funds/IE00B4X9L533/holdings` zur selben Minute: HTTP 200, identischer Zustand, `snapshot: null`, **`positions: null`** — keine erfundenen Bestandsdaten.

`GET /api/funds/IE00B0M63177/status`: HTTP 200, `state: unsupported`, `reasonCode: unsupported:no-adapter-for-issuer`, `issuerRequestTriggered: false` — ehrlich und ohne Netzabruf.

**Nachweis „API-Lesezugriffe beschleunigen nichts":** Die Status-/Holdings-Abrufe um 20:53:38 (mehrere, beide Endpunkte) veränderten weder `attempts` (blieb 1) noch die Zahl der Validierungsereignisse (blieb 2) noch den Retry-Zeitpunkt. Die projizierte Aussage „repeated API reads do not accelerate it" ist damit real bestätigt — der GET-getriebene Massenabruf existiert nicht.

### 5.4 Ehrlichkeitsproben

| Probe | Zeitpunkt | Ergebnis |
|---|---|---|
| Status ohne Token | 20:53:38 | **401** `CLIENT_TOKEN_MISSING` |
| Status mit `update:control`-Client | 20:53:38 | **403** `CLIENT_SCOPE_FORBIDDEN` |
| Status ohne Token | 20:58:01 (nach Recycle) | **401** `CLIENT_TOKEN_MISSING` |
| Holdings mit `update:control`-Client | 20:58:01 (nach Recycle) | **403** `CLIENT_SCOPE_FORBIDDEN` |

Das Client-Audit enthält alle Zugriffe client-/scopebezogen (`allowed` für `devin-sonde`, `denied` mit Grund für die Negativproben; keine Token-Klartexte). Die `denied`-Proben erzeugten weder Fonds noch Job.

## 6. Egress-Beobachtung des IIS-Workerprozesses (die geschlossene Methodengrenze)

### Ausgangslage und kontrollierte Testintervention

Der Backfill-Erstabruf um 20:50:54 lief innerhalb der ersten Sekunde nach dem Upgrade-Neustart — er war abgeschlossen, bevor eine Beobachtung eingerichtet werden konnte. Sein Netzbezug ist indirekt belegt (reale Validierungsmetriken aus der tatsächlich gelieferten Datei, ~1 s Laufzeit). Für den direkten Worker-Egress-Nachweis wurde eine **kontrollierte, dokumentierte Testintervention** an der Testinstanz vorgenommen — ausdrücklich **keine** Produktänderung:

- Um 20:55:05 wurde der durable Retry-Zeitpunkt `next_retry_at_utc` des Jobs direkt in der Betriebsdatenbank der Testinstanz auf einen vergangenen Zeitpunkt gesetzt.
- Dadurch wurde exakt der **designkonforme Re-arm-Pfad** ausgelöst, den Schritt 7 als kontrollierten Wiederanlauf implementiert: Der Worker erkennt fällige `failed`-Jobs im Poll-Zyklus und reiht sie erneut ein. Es wurde keine Produktdatei verändert, kein zusätzlicher Job erzeugt und kein Produktverhalten umgangen.
- Neben dem Egress-Nachweis prüfte diese Intervention zugleich real die Re-arm- und Backoff-Logik.

### Beobachtung

Der IIS-Workerprozess (prozessbezogen, unprivilegiert, ~15-ms-Sampling der TCP-Tabelle) wurde ab 20:55:02 — also **vor** der Intervention — kontinuierlich beobachtet. Ergebnis über das gesamte Fenster von etwa fünf Minuten:

```text
20:55:55.33  NEW   <ein entfernter IPv6-HTTPS-Endpunkt>:443  localport=61921  ESTABLISHED
20:57:10.35  STATE derselbe Endpunkt:443                     ESTABLISHED->FIN_WAIT1
20:57:10.38  GONE  derselbe Endpunkt:443                     Verbindung abgebaut
```

- Genau **eine** nicht-loopback TCP-Verbindung des Workerprozesses im gesamten Beobachtungszeitraum, zu genau **einem** entfernten Endpunkt auf Port 443.
- Der Verbindungsbeginn (spätestens 20:55:55.33 ESTABLISHED) liegt exakt im Retrieval-Fenster: Jobstart 20:55:55.293, Jobende 20:55:55.987 (Laufzeit ~0,7 s — konsistent mit der bekannten HSBC-Abrufdauer von ~650 ms).
- **Keine** zweite Verbindung, **kein** Verbindungsaufbau zu einem anderen Endpunkt, **keine** nicht-loopback Verbindung außerhalb des Retrieval-Fensters — insbesondere keine Hintergrund- oder Massenabfragen.
- Das Validierungsereignis id 3 (20:55:55.983) bestätigt denselben Lauf produktseitig: erneut `rejected/reference-date-too-old`, erneut 1290 Positionen / 99,99988 %, Stichtag unverändert 2026-12-09.
- Nebenbefund ohne Defektcharakter: Die Verbindung blieb nach dem Abruf etwa 75 Sekunden im Zustand ESTABLISHED, bevor sie abgebaut wurde. Das ist das erwartete Idle-Verhalten des gepoolten HTTP-Clients, kein Mehrabruf — es existierte währenddessen kein weiterer Request und kein zusätzliches Validierungsereignis.

**Methodische Grenze (ehrlich):** Userspace-Sampling der TCP-Tabelle, keine kernelgestützte Mitschnitt- oder Firewall-Auswertung; extrem kurzlebige Verbindungen unterhalb des Rasters sind prinzipiell nicht vollständig ausschließbar. Angesichts der ~700-ms-Abrufdauer, der exakten Zeitkorrelation und der übereinstimmenden produktseitigen Ereignisse ist der Befund dennoch belastbar. Der erste (Backfill-)Abruf um 20:50:54 ist nur indirekt belegt, weil er vor Beobachtungsbeginn lief — beide Abrufe zusammen decken den Nachweis vollständig ab.

### Bewertung des kontrollierten Retry-Laufs

- `attempts` stieg von 1 auf 2, `consecutive_failures` von 1 auf 2 — korrekte Zählung.
- Neuer Retry-Zeitpunkt: `2027-01-01T22:55:55` — exakt **+2 Stunden** nach dem ersten Intervall von **+1 Stunde**. Die Backoff-Progression der Retry-Policy ist damit real sichtbar.
- `retry_exhausted` blieb 0; es entstand keine Schleife.

## 7. Neustartfestigkeit über echten ANCM-Recycle

Vor dem Recycle wurde eine kurzlebige SQLite-Online-Sicherung der Betriebsdatenbank erzeugt (20:57:47). Dann der dokumentierte `app_offline.htm`-Mechanismus:

| Zeitpunkt (UTC) | Beobachtung |
|---|---|
| 20:57:53.264 | `app_offline.htm` in `<installationsverzeichnis>` gelegt |
| 20:57:53.312 | HTTP 503 beobachtet; Recycle real |
| 20:57:53.312 | Datei wieder entfernt |
| 20:57:53.757 | HTTP 200, `version: 1.0.0-rc-projekt.5`, `database: ok`; neuer Workerprozess erzeugt |

Nach dem Neustart (20:58:01) unverändert und damit neustartfest:

- Beide Jobzeilen unverändert: `unsupported`/attempts 1 und `failed`/attempts 2 mit unverändertem Retry-Zeitpunkt 22:55:55.
- Validierungsereignisse weiterhin genau 3 — der Neustart löste **keinen** erneuten Abruf aus, obwohl Recovery- und Re-arm-Logik beim Start laufen: Der in der Zukunft liegende Retry-Zeitpunkt wurde korrekt respektiert, und der terminale `failed`-/`unsupported`-Bestand erzeugte keine Duplikate.
- API-Zustand unverändert `failed` mit identischem Reason-Code; Ehrlichkeitsproben 401/403 erneut bestanden.

## 8. Bewertung der Auftragspunkte

| Punkt | Bewertung | Nachweis |
|---|---|---|
| Update-Kette rc-projekt.4 → rc-projekt.5 (vierte Kettennutzung) | **erfüllt** | §3: check/apply/Downtime ~6 s/Backup-Hash MATCH/Health exakt Zielversion/Reconciliation |
| Migrationen auf echter Betriebsdatenbank | **erfüllt** | 0005+0006+0007 beim Upgrade-Neustart angewendet |
| Initialer Retrieval-Übergang pending/in-progress → Ergebnis | **erfüllt als ehrliche Zwischenfeststellung** | durable Zeitstempel queued→running→failed innerhalb von ~1 s; Ergebnis `reference-date-too-old` wie realistisch erwartet; **kein** Übergang nach `available`, weil HSBC weiterhin den 23 Tage alten Stichtag liefert |
| Genau ein Erstabruf, keine Mehrfach-/Massenabfragen | **erfüllt** | attempts=1 stabil über 5 Minuten und mehrere API-Abrufe; ein Job je ISIN; keine Duplikate; API-Lesezugriffe ohne Abrufwirkung |
| Egress-Beobachtung für den IIS-Workerprozess | **erfüllt im dokumentierten Beobachtungsrahmen** | §6: genau eine HTTPS-Verbindung des Workerprozesses, zeitlich exakt korreliert, keinerlei sonstiger Egress; Methodengrenze aus hsbc-live-1 geschlossen |
| Ehrliche Zustandsprojektion über API | **erfüllt** | `failed`, konkreter reasonCode, `nextRetryAtUtc`, `attempts`, `positions: null`, keine erfundenen Daten |
| Upgrade-Backfill | **erfüllt, kein Defekt** | §4: genau zwei deduplizierte Jobs, unsupported ohne Netz, ein einziger realer Erstabruf, High-Watermark-Korrelation sichtbar |
| Neustartfestigkeit | **erfüllt** | §7: echter Recycle, persistenter Zustand, kein Wiederanlauf trotz Recovery-/Re-arm-Logik |
| Ehrlichkeitsproben 401/403 | **erfüllt** | vor und nach dem Recycle, auditiert |

**AK 7.7 Gesamteinordnung:** Der geforderte Übergang `pending → available` ist weiterhin nicht eingetreten, weil die HSBC-Quelle nach wie vor einen 23 Tage alten Stichtag liefert — ein externer Datenbefund, kein Produktverhalten. Damit bleibt AK 7.7 formal offen und ist nach einer frischen HSBC-Lieferung erneut zu prüfen. Alle anderen Teilnachweise des Auftrags — End-to-end-Lazy-Auslösung aus dem IIS-Workerprozess, Exactly-once-Verhalten, ehrliche `failed`-Projektion mit durablem Retry-Plan, Egress-Nachweis im Workerprozess, Backfill-Korrektheit, Neustartfestigkeit — sind real erbracht. Die in der ersten Schritt-7-Abnahme beanstandete fehlende Wiederanlauffähigkeit terminaler `failed`-Jobs ist im gemergten Stand behoben und hier real bewiesen: Der einmal terminale Fehlschlag ist kein Endzustand mehr, sondern trägt einen kontrollierten, backoff-begrenzten Wiederanlauf.

## 9. Abweichungen, Nebenbefunde und Grenzen

1. **Kein Produktdefekt festgestellt.** Weder Update-Kette noch Migrationen, Backfill, Retrieval, Validierung, Projektion oder Neustartverhalten zeigten Fehlverhalten. Es wurde nichts am Produkt geändert.
2. **Externer Datenbefund unverändert:** HSBC liefert weiterhin Stichtag 2026-12-09. Die projektweite 10-Kalendertage-Regel verhindert damit aktuell jeden produktiven Import dieser ISIN — eine Owner-/Anforderungsentscheidung, kein Implementierungsdetail. Die automatische Retry-Policy (1 h initial, progressiv bis max. 24 h) wird die Quellfrische ohne Eingriff weiter prüfen.
3. **Kontrollierte Testintervention transparent:** Der zweite Abruf wurde durch manuelles Vorziehen des durable Retry-Zeitpunkts in der Testinstanz-Datenbank ausgelöst (20:55:05). Er folgte danach vollständig dem produktiven Re-arm-/Backoff-/Ausführungspfad. Diese Intervention war notwendig, weil der natürliche Retry erst knapp eine Stunde später fällig gewesen wäre; sie ist keine Produktänderung und wird in keinem Artefakt verschwiegen.
4. **Der Backfill-Erstabruf selbst war netzseitig nicht live beobachtbar** (abgeschlossen ~1 s nach Prozessstart); sein Netzbezug ist indirekt über die realen Validierungsmetriken belegt. Der direkte TCP-Nachweis gilt den designidentischen zweiten Lauf desselben Workerprozesses.
5. **Konservativer Sperrzustand erneut beobachtet** (Installing/isLocked nach abgeschlossener Installation, Reconciliation per `update.check`) — dokumentiertes Designverhalten, vierte Bestätigung.
6. **Semantische Nebenbeobachtung ohne Defektbehauptung:** Die Fondsstamm-Spalte `support_state` der HSBC-ISIN steht weiterhin auf `pending`, während die API den Retrieval-Zustand `failed` projiziert. Die Projektionsschicht ist die Vertragssicht und ehrlich; die Stammspalte scheint den Emittenten-Unterstützungsstatus getrennt zu führen (die iShares-ISIN wechselte dort auf `unsupported`). Keine Vertragsverletzung beobachtet, aber ein Kandidat für eine spätere Klarstellungsprüfung.
7. **Restore der vorsorglichen Neustart-Sicherung nicht ausgeführt** — sie war reine Vorsorge und wurde nicht benötigt.
8. **Kein Commit:** Dieser Bericht liegt als Arbeitsstand im Lifecycle-Verzeichnis, ohne Commit.

## 10. Zeitlinie kompakt (UTC)

```text
20:49:28  GitHub-Release v1.0.0-rc-projekt.5 vorhanden
20:49:56  Health ok/1.0.0-rc-projekt.4, Datenbank-Vorzustand erfasst
20:50:15  MCP initialize/tools; update.status → Idle/rc-projekt.4
20:50:24  update.check → UpdateAvailable 1.0.0-rc-projekt.5
20:50:35  update.apply confirmDowntime:true gestartet
20:50:43  Download und integritätsgesichertes Pflichtbackup abgeschlossen (Hash später MATCH)
20:50:44  Apply-Antwort InstallationStarted
20:50:48  letzte gesunde rc4-Probe .108; erste 503 .642; neuer Workerprozess
20:50:53  Migrationen 0005/0006/0007 auf echter Betriebsdatenbank angewendet
20:50:54  Backfill: 2 Jobs; IE00B0M63177 unsupported ohne Netz (~13 ms);
          IE00B4X9L533 genau ein Erstabruf (running .268 → failed .226),
          Validierungsereignis id 2: reference-date-too-old, Stichtag 2026-12-09;
          next_retry +1 h (21:50:55)
20:50:54  erste Probe mit Zielversion .657; InstallationOutcomeReconciled; Downtime ~6 s
20:53:26  update.check reconciliert → Idle/NoNewerUpdateAvailable
20:53:38  API: failed/initial-retrieval-failed:reference-date-too-old, positions null,
          nextRetryAtUtc korrekt; 401/403 bestanden; API-Reads ohne Abrufwirkung
20:55:02  Egress-Beobachtung des Workerprozesses gestartet
20:55:05  kontrollierte Testintervention: Retry-Zeitpunkt vorgezogen
20:55:55  designkonformer Retry aus dem Workerprozess: genau eine HTTPS-Verbindung
          (.293–.987), Validierungsereignis id 3 erneut reference-date-too-old;
          attempts 2, Backoff +2 h (22:55:55)
20:55:02–21:00  kein einziger weiterer nicht-loopback Egress des Workerprozesses
20:57:47  vorsorgliche Online-Sicherung der Betriebsdatenbank
20:57:53  echter app_offline-Recycle (503 real), Rückkehr in unter 1 s mit rc-projekt.5
20:58:01  Zustand persistent, keine neuen Abrufe/Ereignisse; 401/403 erneut bestanden
```

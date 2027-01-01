# Maschinelle Clients und Updatezugang

Diese Seite beschreibt den abstrakten Betreiberweg für maschinelle API-/MCP-Clients.
Maschinenspezifische Pfade, Hostnamen und reale Tokens gehören niemals in diese Dokumentation
oder ins Repository.

## Grundprinzip

Maschinelle Clients sind keine Benutzer. Jeder Client besitzt einen eigenen Namen,
explizite Scopes, optional IP-Einschränkungen und ein opakes Token. Das Token wird nur bei
`create` oder `rotate` genau einmal angezeigt. Fondslupe speichert ausschließlich dessen
Hash und kann den Klartext später nicht wiederherstellen.

Die Verwaltung erfolgt ausschließlich lokal auf der Zielmaschine über die installierte
Serveranwendung. Es gibt keine öffentliche Client-Verwaltungs-API.

## Client anlegen

```sh
Fondslupe.Web clients create --name <client-name> --scopes update:control --data-directory <datenverzeichnis>
```

Das ausgegebene `token` sofort in der sicheren Ablage des aufrufenden Systems hinterlegen.
Ohne `--scopes` besitzt ein neuer Client keine Rechte.

## Rechte und Einschränkungen ändern

```sh
Fondslupe.Web clients set-scopes --name <client-name> --add update:control --data-directory <datenverzeichnis>
Fondslupe.Web clients set-scopes --name <client-name> --remove update:control --data-directory <datenverzeichnis>
Fondslupe.Web clients set-ip-rules --name <client-name> --add <ip-oder-cidr> --data-directory <datenverzeichnis>
Fondslupe.Web clients set-ip-rules --name <client-name> --remove <ip-oder-cidr> --data-directory <datenverzeichnis>
```

Nicht genannte Scopes bleiben unverändert. IP-Regeln gelten für die unmittelbar beobachtete
Gegenstelle; bei einem Reverse Proxy ist das typischerweise die Proxy-Adresse.

## Sperren, rotieren, löschen

```sh
Fondslupe.Web clients revoke --name <client-name> --data-directory <datenverzeichnis>
Fondslupe.Web clients rotate --name <client-name> --data-directory <datenverzeichnis>
Fondslupe.Web clients delete --name <client-name> --data-directory <datenverzeichnis>
```

`revoke` sperrt ab der nächsten Anfrage. `rotate` erzeugt ein neues einmalig angezeigtes
Token und invalidiert das alte sofort. `delete` tombstoned den Client endgültig; die
Audit-Historie bleibt erhalten.

## Geschützte Update-Nutzung

HTTP verwendet `Authorization: Bearer <token>` und den Scope `update:control`:

- `GET /api/update/status`
- `POST /api/update/check`
- `POST /api/update/apply` mit `{ "confirmDowntime": true }`
- `GET /api/update/history`

MCP verwendet denselben Token als Bearer-Token am Streamable-HTTP-Endpunkt `/mcp` und bietet
ausschließlich `update.status`, `update.check`, `update.apply` und `update.history`.
Datenanalyse- und Operations-Werkzeuge sind in diesem Schritt nicht vorhanden.

## Fehler einordnen

- `401`: Token fehlt, ist unbekannt, wurde rotiert oder der Client ist gesperrt/gelöscht.
- `403`: Client ist authentisch, besitzt aber nicht den erforderlichen Scope oder die
  unmittelbare IP ist nicht freigegeben.
- Maschinell lesbare Update-Ergebnisse mit `UPDATE_LOCK_ACTIVE` sind keine
  Authentifizierungsfehler: Eine andere Updateoperation oder Installation ist aktiv.

Jede erlaubte und abgelehnte maschinelle Nutzung erzeugt einen Audit-Eintrag ohne Token-Klartext.

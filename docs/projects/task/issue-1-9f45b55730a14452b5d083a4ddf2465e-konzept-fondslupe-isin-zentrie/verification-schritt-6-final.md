# Unabhängige Verifikation — vierte/owner-autorisiert letzte Korrekturrunde Schritt 6

## Gesamturteil

**Korrektur nicht bestätigt.**

Die BIFF-/OLE-Korrekturen sind in der geprüften Tiefe real und deutlich tragfähiger als die Vorgänger: Die exakte 4-Byte-Random-Access-Probe wird jetzt kontrolliert als Formelbefund verworfen, die High-DWORD-Streamgrößenprobe wird vor jeder 32-bit-Truncation verworfen, die DIFAT-Amplifikation scheitert früh, und meine eigenen Coverage-/Offset-Angriffe haben keinen FORMULA-Import erzeugt. Auch die konkrete Reflection-/Expression-Tree-Probe aus der Vorprüfung wird jetzt zuverlässig erkannt.

AK 6.7 ist dennoch weiterhin nicht bewiesen. Ich habe einen **direkt im Adapter-Namespace kompilierten HTTP-Egress über `System.Xml.XmlUrlResolver`** injiziert. Der Typ benötigt weder `System.Net`-Metadaten noch Reflection, dynamic, Native Interop oder eine Drittbibliothek; die HTTP-Fähigkeit liegt im .NET-Framework selbst. Die beiden produktiven Metadaten-Scans samt allen 16 Adapter-Metadatentests passierten die nachweislich injizierte Assembly unverändert mit **16/16 bestanden**. `XmlUrlResolver` ist von Microsoft für `file://` und `http://` dokumentiert und die .NET-Implementierung lädt nicht-file URIs intern per `HttpClient`. Ein Adapter kann damit ohne Gateway beliebige HTTP-GETs — einschließlich Datenexfiltration in URL/Query — auslösen. Diese Klasse ist in den ehrlichen Restgrenzen nicht abgedeckt: Dort werden nur transitive Drittbibliotheken und zukünftige unsafe Projektänderungen ausgenommen, nicht standard-frameworkvermittelte Egress-APIs, die der Adapter direkt referenziert.

Damit lautet das Gesamturteil trotz bestätigter Teilverbesserungen eindeutig: **Korrektur nicht bestätigt**.

## Geprüfter Stand und Arbeitsweise

- PR `#11`, Head `8e31681ba754ceeac2f43a28adacaac6b5d5de05` (`8e31681`), Draft.
- Eigener PR-Worktree; keine Produktivkorrektur, kein Commit.
- Vorgängerberichte `acceptance-schritt-6.3.md` und `final-verification-schritt-6.md` vollständig gelesen.
- Vorhandenes unabhängiges Probe-Harness wiederverwendet und auf den aktuellen PR-Worktree umgestellt.
- Temporär injizierte Scan-Proben wurden jeweils wieder entfernt. Nach sauberem Rebuild waren weder `XmlEgressScanProbe` noch `ReflectionExpressionScanProbe` in der kopierten Produktiv-Assembly enthalten; `git status --short` war vor diesem Bericht leer.

## 1. BIFF-Offset-Framing und Coverage — in der geprüften Tiefe bestätigt

### Exakte Vorprüferprobe wiederholt

Die eigenständig vorhandene 4-Byte-Probe hatte weiterhin den exakten Hash:

`b0cc37089f510ecc2e54e12353cb7f3afc942e165f0bc4aceade07358f74c756`

Produktiver Lauf:

```text
ERR code=invalid-format
message=The HSBC workbook contains formula cells or formula-cell machinery; ...
calls=1
```

Das ist kontrolliertes Verwerfen und nicht nur Coverage-Zufall: Der committed Regressionstest prüft denselben Hash, die eingefügten Bytes und die FORMULA-Rohbytes (`tests/Fondslupe.Tests/Adapters/HsbcHoldingsAdapterTests.cs:500-517`).

### Eigene neue Coverage-/Framing-Proben

Ich habe eigene OLE/BIFF-Dateien gebaut und gegen den Produktivadapter laufen lassen:

| eigene Probe / Hash | Konstruktion | Ergebnis |
|---|---|---|
| hidden-first duplicate `Report`, `7d0147c8ffe17ce6d23df17fa6c20d16cc24cbf7baa3a81a37ba214b69e03c86` | Ein zusätzlicher BOUNDSHEET-Eintrag wurde vor dem originalen eingefügt; das erste, hidden Sheet trug die echte cache-tragende FORMULA, das zweite sichtbare `Report`-Sheet war wertgleich strukturiert, aber ohne auswertbare Apple-ISIN. xlrd las zwei Sheets `Report`, Sichtbarkeiten `hidden/visible`, 1297 Zeilen; erste Apple-Zelle `US0378331005`, zweite leer. | Guard: `invalid-format` ausdrücklich wegen formula machinery, ein Gateway-Abruf, kein Import. Hidden/Order/Visibility schützten die Formel nicht. |
| mid-record BOUNDSHEET, `8db91580be24dad8509cb433907f696e4b2b6609a6b0320d825a6e9e5f411df6` | Sheet-Offset zeigte zwei Bytes mitten in den BOF statt auf eine Recordgrenze. | kontrolliertes `invalid-format`: kein fixed-length-BIFF8-BOF am Substream-Start. |
| early EOF, `a49861918253f0023824a663a69f34448ca961c01959b152c12d6d1701f2a861` | EOF wurde physisch vor der FORMULA in den Sheet-Anfang gesetzt; die FORMULA lag danach in nicht erreichtem Nicht-Null-Bereich. | kontrolliertes `invalid-format` wegen nicht-null Bytes außerhalb gescannter Substreams. |
| nonzero trailing padding control, `0df7397c47ecf48c83493a714f11f7a5ed4a396220ea4224f80575e3b6ecfa1e` | FORMULA und STRING im Originalsheet wurden neutralisiert; ein einzelnes trailing Padding-Byte nach Sheet-EOF war `1`. | kontrolliertes `invalid-format` mit Coverage-Diagnose. Dadurch ist die Coverage-Prüfung nicht vakuum. |
| undeclared FORMULA island, `45490e3a32854af0d06eb120154173a50aa4834998d6c458eb959ca12719adca` | Hinter Nullpadding lag eine nicht deklarierte partielle Sheet-Insel mit FORMULA-Opcode. | kontrolliertes `invalid-format` mit Coverage-Diagnose; unerreichbarer Nicht-Null-Inhalt wird verworfen. |

### Warum die zentrale Restangriffsidee hier nicht aufging

Der entscheidende Punkt ist die Kombination aus Substream-Walk und Coverage:

1. Guard und ExcelDataReader beginnen bei akzeptierten Dateien an denselben absoluten BOUNDSHEET-Offsets.
2. Beide verwenden innerhalb des akzeptierten Substreams dasselbe uint16-Längenframing. Der Reader kann eine FORMULA nur dann auswerten, wenn er sie in seiner eigenen physical framing-Kette als FORMULA-Record erreicht.
3. `ReadWorksheetGlobals`/der anschließende Row-Block-Reader von ExcelDataReader 3.9 startet an Recordgrenzen, die zuvor im selben Sheet-Framing registriert wurden. Ein späterer Row-Block-Seek erzeugt also keine neue, abweichende Framesynchronisation.
4. Nested BOF, FILEPASS, Truncation, nicht-leere EOFs und dt-Inkonsistenzen werden bereits vorher fail-closed verworfen (`src/Fondslupe.Web/Adapters/BiffWorkbookStructureGuard.cs:133-217`).
5. Würde der Reader fehlerhaft über ein frühes EOF hinaus oder in einen zweiten Sheet-Bereich hineinlesen, lägen FORMULA-Opcode, STRING oder SHRFMLA/ARRAY/TABLE dort als Nicht-Null-Bytes. Entweder ist der Bereich deklariert — dann scannt ihn der Guard ebenfalls — oder er ist undeklariert — dann verwirft ihn die Coverage (`BiffWorkbookStructureGuard.cs:220-245`). Ein reines Nullpadding kann diese Opcodes nicht codieren.
6. Overlaps werden sortiert über Start/Ende verworfen; Sheet-Offsets mitten in Records starten nicht mit BOF und werden verworfen.

Ich habe daher in dieser Runde **keine Datei gefunden**, bei der ExcelDataReader eine FORMULA als Zelle auswertet, der Guard aber nicht denselben physischen Record als FORMULA-Machinery framet. Die behauptete Offset-Korrektur ist für den relevanten ExcelDataReader-3.9-Multipass-Pfad plausibel und durch meine Proben gestützt.

### Reader-Divergenz und false positives

Es gibt bewusste Überstrenge: ExcelDataReader toleriert beispielsweise ältere BIFF-Formen, raw-single-sheet-BOFs, bestimmte MacroSheet-BOFs und BOFs ohne fixed-length-16-Form. Der Guard lehnt sie ab. Das ist ein false positive gegenüber allgemeiner Excel-Toleranz, aber kein AK-6.3-Verstoß im hier dokumentierten strict-subset-Modell: Die verifizierte HSBC-Golden-Fixture ist BIFF8/Workbook-Globals und bleibt importierbar. Für einen Formatwechsel der realen Quelle wäre kontrollierte Ablehnung fachlich vertretbar; sie darf nur nicht still als allgemeine XLS-Kompatibilität behauptet werden. Die Doku macht diese Teilmengenentscheidung inzwischen explizit.

## 2. OLE/CFB-Korrekturen — bestätigt

Meine alten Proben wurden exakt wiederholt:

- High-DWORD-Workbook-Streamgröße: `invalid-format`, „high 32-bit word in a version-3 compound document“, ein Gateway-Abruf, kein Import. Die Implementierung liest jetzt UInt64 und lehnt v3-High-Bits ab (`BiffWorkbookStructureGuard.cs:754-767`); die committed Hashprobe ist bei `HsbcHoldingsAdapterTests.cs:526-545` verankert.
- Case-Variante des OLE-Duplikats: Duplikatdiagnose, kein Import.
- 4608-Byte-DIFAT-Self-loop/überdeklarierte FAT: sofortiges kontrolliertes `invalid-format`, kein OOM und keine erkennbare Laufzeitamplifikation.

Die physische Sektorbindung, DIFAT-Eindeutigkeit/exakte Länge und die harte FAT-Obergrenze sind in `BuildFat` erkennbar wirksam. Ich habe in dieser Runde keine neue kleine Eingabe mit unverhältnismäßiger Allocation gefunden.

## 3. Reflection-Verbot — die alte Probe ist geschlossen, aber der Egress-Beweis bleibt widerlegt

### Exakte Reflection-/Expression-Probe wiederholt

Ich injizierte temporär erneut eine kompilierbare Probe mit:

- `Type.GetField` + `BindingFlags`,
- `FieldInfo.GetValue` auf dem privaten Gateway-Client,
- `Type.GetMethod`,
- `Expression.Call`, `Expression.Lambda<...>` und `.Compile()`.

Ergebnis nach Kopieren der nachweislich injizierten Produktiv-Assembly neben die Tests:

- Adapter-Metadatentests: **1 Fehler / 15 bestanden**;
- der assemblyweite Produktivscan schlug fehl und benannte u. a. `Type.GetField`, `BindingFlags`, `FieldInfo.GetValue`, `Type.GetMethod`, `Expression.Call` und `Expression.Compile`.

Die behauptete Reflection-Erweiterung ist für die exakte Vorprüferkette damit nicht nur quellseitig, sondern ausgeführt bestätigt. Quellinspektion zeigt außerdem Verbote für MethodBase/FieldInfo/PropertyInfo/ConstructorInfo/Expressions, dynamic CallSites, Unsafe/Marshal/GCHandle und NativeLibrary (`tests/Fondslupe.Tests/Adapters/AdapterMetadataScan.cs:540-697`). Die Produktivsuite läuft sauber; ein aktueller false positive der legitimen Produktivnutzung ist nicht sichtbar.

### Neue entscheidende Umgehung ohne Reflection: `XmlUrlResolver`

Ich injizierte danach temporär **direkt unter `Fondslupe.Web.Adapters`**:

```csharp
using System.Xml;

internal static class XmlEgressScanProbe
{
    public static object? Fetch(Uri uri)
        => new XmlUrlResolver().GetEntity(uri, null, typeof(Stream));
}
```

Nachweis:

- Der Typ war nachweislich in der gescannten `Fondslupe.Web.dll` enthalten (`XmlEgressScanProbe` im Binärimage; SHA-256 der injizierten Assembly `e91e601b005eb44cab518f044ddcde59fb4764af591bd2f9b2a0feb323e144b7`).
- Die produktiven Adapter-/Assembly-Scans und alle übrigen Adapter-Metadatentests endeten mit `--no-build` gegen genau diese Assembly: **16/16 bestanden**.
- Die Probe enthält keine `System.Net`-Referenz, keine Reflection, kein dynamic, kein P/Invoke, keine NativeLibrary und keine Drittbibliothek. Der Scan kann deshalb strukturell nichts finden: Seine Netzregel ist im Kern nur der Namespacevergleich `System.Net`/`System.Net.*` (`AdapterMetadataScan.cs:433-435`, `:594-599`).

Die Netzwerkausführung wurde aus Netzunabhängigkeit nicht durchgeführt; das ist nicht nötig. Microsoft dokumentiert `XmlUrlResolver` ausdrücklich als Resolver für `file://` und `http://` (`https://learn.microsoft.com/en-us/dotnet/api/system.xml.xmlurlresolver`); die .NET-Implementierung des XML-Download-Managers verwendet für Nicht-Datei-URIs intern `HttpClient` (`https://source.dot.net/system.private.xml/system/xml/XmlDownloadManager.cs.html`). Die Klasse ist damit eine vollwertige HTTP-Abruffähigkeit. Ein Adapter kann eine Angreifer-URL einschließlich sensibler Daten in Query/Pfad abrufen, ohne das Gateway, ohne `System.Net` im eigenen Metadatenfootprint und ohne eine der verbotenen Reflection-Techniken.

Dieselbe Risikoklasse betrifft mindestens XML-/XSLT-/Schema-Resolution mit externen Ressourcen; `XmlDocument`/DTD-/XSD-/XSLT-Verarbeitung können Resolver-induzierte externe Abrufe auslösen. Auch ohne diese Erweiterungen genügt der direkte `XmlUrlResolver` als kompilierter Gegenbeweis.

### Bewertung der ehrlichen Restgrenzen in `review.md:639-646`

Die Restgrenzen sind teilweise redlich, aber **nicht vollständig**:

- zutreffend: kein transitiver Maschinen-/Reflection-Scan aller Drittbibliotheken; neue Serialisierungs-/Proxy-/Native-Interop-Abhängigkeiten bleiben Review-Gegenstand; statische Scans sind kein vollständiger Böswilliger-Autor-Beweis;
- zutreffend: die konkrete Reflection-/Expression-Kette der Vorprüfung ist jetzt erkennbar;
- **unvollständig/irreführend:** Die Ausnahme spricht nur von transitiven Drittbibliotheken. `XmlUrlResolver` ist keine neu hinzugefügte Drittbibliothek, sondern eine direkt referenzierbare .NET-Standardbibliotheks-API in der eigenen Assembly. Der Scan muss solche egressfähigen Framework-Fassaden entweder positiv inventarisieren/verbieten oder die AK-6.7-Beweisbehauptung deutlich schwächer formulieren.

Damit ist AK 6.7 weiterhin **nicht erfüllt**, obwohl der Reflection-Teilbefund selbst korrigiert ist.

## 4. Regressionen, Golden Fixture und PR-Status

| Nachweis | unabhängiges Ergebnis |
|---|---|
| `dotnet test Fondslupe.slnx --nologo` vor Injektionen | **319/319 bestanden** |
| `dotnet test Fondslupe.slnx --nologo` nach Entfernung/Neubuild | erneut **319/319 bestanden** |
| `npm run test:release` | **33/33 bestanden** |
| Golden-Fixture SHA-256 | `036d526b1f73925b72628a97182151f247bda688e33307feabb7805ac6b9a012` — exakt |
| xlrd-Gegenprobe Golden-Fixture | 1297 x 8 Zellen, 1290 Positionszeilen, Gewichtssumme `99.99988`, 105 leere ISIN-/100 leere Länderzellen |
| Produktiver Golden-Import im eigenen Harness | `OK positions=1290`, Stichtag `2026-12-09`, Summe `99.99988`, `calls=1`, Apple `US0378331005|Apple Inc|5.95402` |
| PR-Checks | **7/7 grün**: `pr-static-quality`, `pr-build-test`, `pr-security-scan`, `pr-package-build`, `pr-package-smoke`, `pr-package-smoke-linux`, `pr-package-smoke-windows` |
| PR-Zustand | Draft, Head exakt `8e31681ba754ceeac2f43a28adacaac6b5d5de05`, `mergeStateStatus=CLEAN` |
| Cleanup | temporäre Probenquellen entfernt; nach Rebuild keine Probetypen in der Produktiv-Assembly; keine Commits |

## AK-Bewertung

| AK | Bewertung dieser Verifikation | Kerngrund |
|---|---|---|
| 6.1/6.2/6.4/6.5/6.6/6.8 | unverändert lokal plausibel/erfüllt im bereits geprüften scope | keine neue Abweichung; reale externe HSBC-Ausführung bleibt dokumentiert offen |
| 6.3 | **in dieser Runde erfüllt** | kein erfolgreicher FORMULA-Bypass mehr gefunden; eigene Random-Access-, Hidden-Sheet-, Coverage- und OLE-Proben werden fail-closed verworfen; Golden-Fixture bleibt importierbar |
| 6.7 | **nicht erfüllt** | direkter Adapter-HTTP-Egress über `System.Xml.XmlUrlResolver` passiert den scanbasierten Nachweis kompilierbar und nachweisbar unentdeckt |

## Residuen / kleinste plausible Richtung ohne Implementierungsauftrag

1. Der Architekturscan darf Egress nicht mit `System.Net.*` gleichsetzen. Netzwerkfähige Standardframework-Fassaden — mindestens die XML-URL-Resolution/Download-Verarbeitung, ggf. weitere Resolver-, Serialisierungs-, UNC-/Gerätepfad- oder protokollvermittelte APIs — müssen entweder positiv inventarisiert und für Adapter verboten werden oder der Beweisumfang muss ehrlich reduziert werden.
2. Eine reine Denylist einzelner Klassen wird vermutlich erneut hinterherhinken. Plausibler wäre eine adapterseitige positive API-Inventur: Der Adapter darf außer Parsing-/Werttypen und dem Gateway nur eine explizit aufgezählte kleine Menge von Framework-Oberflächen referenzieren; alles andere ist außerhalb des bewiesenen Modells.
3. Die BIFF-/OLE-Seite benötigt aus meiner Sicht keine weitere Korrektur für die hier untersuchten Angriffe. Die strict-subset-Ablehnung älterer BIFF-Formen sollte aber weiterhin eindeutig als bewusste Produktentscheidung und nicht als allgemeine XLS-Kompatibilität kommuniziert werden.

## Schluss

Die vierte Korrekturrunde löst die drei unmittelbar benannten Vorbefunde weitgehend sauber: BIFF-Random-Access/Coverage und CFB-64-bit sind in meiner unabhängigen Prüfung bestätigt; die Reflection-/Expression-Kette wird erkannt. Der Scanbeweis scheitert jedoch an einer einfacheren, direkteren Klasse: standardframeworkvermitteltem HTTP-Egress ganz ohne `System.Net`-Metadaten. Weil genau dieser scanbasierte Nachweis AK 6.7 tragen soll, kann die Korrektur insgesamt nicht bestätigt werden.

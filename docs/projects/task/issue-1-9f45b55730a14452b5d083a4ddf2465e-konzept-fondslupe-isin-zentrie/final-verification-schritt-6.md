# Unabhängige Finalverifikation — owner-autorisierte Korrektur Schritt 6

## Gesamturteil

**Korrektur nicht bestätigt.**

Die drei aus `acceptance-schritt-6.3.md` adressierten Korrekturbereiche sind erkennbar verbessert: Die OLE-Duplikatprobe wird jetzt kontrolliert verworfen, die 4608-Byte-DIFAT-Amplifikation scheitert früh und kontrolliert, und der Metadatenscan erkennt direkte assemblyweite `System.Net`-Referenzen einschließlich async-State-Machinery, generischer Argumente und Attributargumente. Die entscheidende neue Architekturbehauptung ist dennoch widerlegt:

1. **Die Raw-BIFF-Übergabe schließt die FORMULA-Umgehung nicht.** Der Guard scannt den Workbook-Stream rein sequenziell (`src/Fondslupe.Web/Adapters/BiffWorkbookStructureGuard.cs:61-74`), während ExcelDataReader Worksheet-Subströme über BOUNDSHEET-/Zeilen-Offsets random-access liest. Ich habe eine konkrete Datei gebaut, bei der der sequenzielle Guard genau über den einzigen FORMULA-Record springt, ExcelDataReader denselben Record aber als Apple-ISIN-Zelle auswertet. Der Produktivadapter importierte diese Datei mit **1290 Positionen erfolgreich**. Eine Kontrolldatei ohne FORMULA-Opcode importierte dieselbe Zeile mit leerer ISIN; die Apple-ISIN im Angriff stammt also tatsächlich aus der ausgewerteten Formel. Damit ist AK 6.3 weiterhin nicht erfüllt.
2. **Die behauptete exakte OLE-Streamlängenprüfung ist unvollständig.** Verzeichnis- und Root-Streamgrößen werden nur als untere 32 Bit gelesen (`BiffWorkbookStructureGuard.cs:149`, `:171`). Eine Golden-Fixture mit gesetztem High-DWORD der Workbook-Streamgröße ist strukturell malformed, wird aber weiterhin vollständig importiert.
3. **Der Metadatenscan ist deutlich stärker, aber weiterhin nicht vollständig.** Ein kompilierter Hilfstyp, der das private `HttpClient`-Feld des Gateway per `FieldInfo.GetValue` ausliest und `HttpClient.GetAsync` über kompilierte Expression Trees statt `MethodInfo.Invoke` aufruft, enthält keine direkte `System.Net`-Metadatenreferenz und passierte den assemblyweiten Produktivscan nachweisbar unentdeckt. Damit ist die AK-6.7-Beweisbehauptung gegen dynamische Indirektion weiterhin nicht tragend.

Die behaupteten Standardzahlen stimmen zwar — 304/304 .NET-Tests, 33/33 Node-Tests, sieben grüne PR-Checks, `mergeStateStatus=CLEAN` —, aber die Tests enthalten keine Probe für die hier gebaute BIFF-Random-Access-Diskrepanz. Die grünen Suites widerlegen den Befund nicht.

## Geprüfter Stand und Arbeitsweise

- PR `#11`, Head `f2c25bba4342ea9e7340d5063f3cdd09cda7e5fa` (`f2c25bb`), Draft.
- Eigener detached Worktree dieses Heads; kein Implementierungs- oder Korrekturcommit.
- Unabhängiges Harness außerhalb des Repositorys; temporär injizierte Metadaten-Proben wurden wieder entfernt. Vor dem Schreiben dieses Berichts war der Worktree bis auf diesen bewusst uncommitted Bericht sauber.
- Keine Produktivdatei wurde dauerhaft geändert, nichts wurde committed.

## 1. OLE-Duplikatkorrektur — im engen scope bestätigt, aber nicht mehr ausreichend

### Exakte Abnahmeprobe

Die committed Strukturprobe `hsbc-ole-duplicate-workbook-formula-probe.xls` hat den dokumentierten SHA-256 `7a7db8c8d72d206c556772a699fce0710672f132f308c04f983c20edf67c3d57`. Gegen das eigene Produktivharness ergab sie:

- `invalid-format`;
- Diagnose „duplicate workbook stream entries“;
- genau ein Gateway-Aufruf;
- kein Import.

Die Guard-Logik zählt akzeptierte Namen jetzt verzeichnisweit und verwirft den zweiten Treffer (`BiffWorkbookStructureGuard.cs:164-204`). Das ist die geforderte Fail-close-Richtung.

### Eigene Weiterdenk-Varianten

| Probe | Ergebnis |
|---|---|
| zweiter Eintrag von `Workbook` auf `WORKBOOK` geändert | kontrolliertes `invalid-format` mit Duplikatdiagnose; `OrdinalIgnoreCase` zählt die Kollision |
| zweiter Eintrag mit gleich langer, visuell ähnlicher Unicode-Variante statt exaktem `Workbook` | kein Duplikat, aber kontrolliertes `invalid-format` wegen FORMULA im echten ersten Stream; kein Bypass |
| verwaistes Duplikat / nicht baumgebundene Position | bereits durch die exakte Probe abgedeckt; die Auswahl rät keine Baumsemantik, sondern verwirft jede Kollision |
| Storage-Objekt / fehlende Root / unterminierter Name | durch committed Regressionen abgedeckt und im Lauf der 304 Tests bestanden |

Die Duplikatkorrektur selbst ist damit plausibel. Sie verliert aber ihre Schutzwirkung nicht wegen der OLE-Auswahl, sondern weil der anschließende BIFF-Scan nicht dieselben Bytes/Records prüft, die der Wertleser tatsächlich auswertet.

## 2. Entscheidender neuer Befund: Raw-BIFF-Random-Access-Diskrepanz

### Warum die zentrale Annahme falsch ist

Der Kommentar im Guard behauptet, der längenpräfixierte Walk folge „derselben Recordkette“ wie ExcelDataReader (`BiffWorkbookStructureGuard.cs:56-60`). Das stimmt nur für eine ideal sequenzielle Datei. Ein BIFF-Workbook ist kein einziger linearer Recordstrom: Nach den Workbook-Globals werden Worksheet-Subströme über im BOUNDSHEET-Record deklarierte Offsets erreicht; ExcelDataReader positioniert den BIFF-Stream beim Lesen von Zeilen/Zellen erneut auf diese Offsets. Bytes zwischen dem EOF der Globals und dem Sheet-BOF muss ExcelDataReader daher nicht linear konsumieren. Der Guard tut es aber — und genau dort liegt die Diskrepanz.

### Konkret gebaute Probe

Ausgangspunkt war der Workbook-Stream der committed cache-tragenden Formel-Fixture:

- erstes Workbook-Globals-EOF bei Stream-Offset `56751` (Ende `56755`);
- Original-BOUNDSHEET-Ziel `56755`;
- FORMULA-Record bei `57337`, Länge 25, Zeile 7/Spalte 0 — die Apple-ISIN-Zelle.

Ich habe bei `56755` physikalisch nur vier zusätzliche Bytes eingefügt:

```text
00 00 e8 03    Record-ID 0x0000, deklarierte Länge 1000
```

und das BOUNDSHEET-Ziel von `56755` auf `56759` erhöht. Die logische Streamlänge wurde um vier Bytes erhöht; der restliche Originalstream blieb unverändert. Wirkung:

- Der Guard erreicht nach dem Globals-EOF Offset `56755`, interpretiert die vier eingefügten Bytes als Record mit Länge 1000 und springt sequenziell zu `57759`.
- Der reale FORMULA-Record liegt nach der physikalischen Vier-Byte-Verschiebung bei `57341` — also **vor** dem Guard-Sprungziel. Mein unabhängiger Scanner nach exakt der Guard-Logik fand in diesem Stream **0 FORMULA-Records**.
- ExcelDataReader/xlrd müssen die eingefügten vier Bytes nicht linear lesen. Sie folgen dem korrigierten BOUNDSHEET-Offset `56759` und lesen das gültige Sheet. xlrd las unabhängig `1297 x 8`; Zeile 7 blieb `US0378331005 / Apple Inc / 5.95402`.
- Der FORMULA-Record bleibt physisch vorhanden: Opcode `06 00`, Länge `19 00`, Zeile/Spalte `(7,0)`.

Probenhash: `b0cc37089f510ecc2e54e12353cb7f3afc942e165f0bc4aceade07358f74c756`.

### Produktives Ergebnis

Der Produktivadapter gegen diese Datei lieferte:

```text
OK positions=1290 date=2026-12-09 sum=99.99988 calls=1
apple=US0378331005|Apple Inc|5.95402
```

Zur Nicht-Vakuum-Kontrolle wurde in einer zweiten Datei nur der FORMULA-Opcode an derselben Stelle auf einen unbekannten Nicht-Zellrecord geändert (`1ea0adc20089dbac59bdc95ecce2b2458bbf4b724f7d8120a6c0fe877dc61f11`). Ergebnis:

```text
OK positions=1290 ...
apple=||
```

Die Kontrolle beweist: Wenn derselbe Record nicht als FORMULA gelesen wird, bleibt die Apple-ISIN leer. Im eigentlichen Angriff stammt die erfolgreiche Apple-ISIN also aus der vom Wertleser ausgewerteten cache-tragenden Formel. Das ist exakt die Impersonation, die AK 6.3 und die Korrektur verhindern sollten.

### Bewertung der OLE-Signatur-Prüfung und älterer BIFF-Formen

Die Prüfung auf OLE-Magic an Byte 0 des extrahierten Streams (`BiffWorkbookStructureGuard.cs:35-44`) schließt den direkten Wiedereintritt in `CreateBinaryReader` als Nested Compound Document plausibel. `CreateBinaryReader` erkennt rohe BIFF2/3/4/5/8-BOF-Signaturen und verhält sich bei ihnen ebenfalls offsetbasiert; ein BIFF5- oder Nested-OLE-Trick ist für den Befund nicht erforderlich. Der Angriff liegt eine Ebene später: selbst ein als raw BIFF akzeptierter Stream wird vom Guard linear und vom Reader teilweise random-access interpretiert.

Die Raw-BIFF-Architektur reduziert also tatsächlich die OLE-Parser-Diskrepanzklasse, erzeugt aber keine Recordscan-Äquivalenz. Die zentrale Begründung in `review.md` und im Codekommentar ist damit empirisch falsch.

## 3. DIFAT/FAT und weitere Amplifikationsproben

### Exakte 4608-Byte-Probe wiederholt

Die unabhängig nachgebaute Datei (4608 Bytes, Sektorgröße 4096, `fatSectorCount=uint.MaxValue`, DIFAT-Self-loop-/Wiederholungsform) wurde vom Produktivadapter verworfen:

```text
invalid-format: The OLE file allocation table declares more sectors than the file physically contains.
```

Der Lauf endete ohne OOM und praktisch sofort; die gemessene Gesamtdauer umfasste überwiegend den Prozessstart. Die committed Suite enthält zusätzlich Zeit- und Allocationsgrenzen. Die physische Sektorprüfung, Eindeutigkeit und exakte DIFAT-Länge in `BuildFat` sind an dieser Stelle wirksam (`BiffWorkbookStructureGuard.cs:244-365`).

### Eigene Amplifikations-/Tiefenprüfung

- Mini-Stream/Mini-FAT: Mini-Ketten besitzen Visited-Mengen und exakte Längenabbrüche (`BiffWorkbookStructureGuard.cs:461-517`). Eine kleine Datei kann allenfalls proportional zur physischen Eingabe wachsen; bei einer Mini-Stream-Kette jenseits des Root-Mini-Streams bricht `truncated` kontrolliert ab. Keine neue exponentielle Amplifikation nachgewiesen.
- Sehr viele Verzeichniseinträge: Die Verarbeitung ist linear in der physischen Directory-Chain. Es gibt keine Rekursion; Directory-, Stream- und Mini-Ketten sind iterative Schleifen mit Visited-Mengen. Die CPU-Kosten bleiben eingabeproportional.
- FAT-Obergrenze: Ein sehr kleines File kann wegen der physischen Bindung keine Million FAT-Einträge mehr deklarieren. Bei größeren Dateien ist die 4-MiB-FAT-Allocation eine harte, wenn auch nicht kleine Konstante; innerhalb der 32-MiB-Gatewaygrenze ist das vertretbar begrenzt.

Die DIFAT-Korrektur ist daher im getesteten scope bestätigt.

### Restbefund: 64-Bit-Streamgrößen werden faktisch auf 32 Bit reduziert

OLE-Verzeichnisgrößen sind ein 64-Bit-Feld. Der Guard liest aber nur `ReadUInt32(..., offset + 120)` (`BiffWorkbookStructureGuard.cs:171`; Root analog `:149`) und prüft das High-DWORD bei Offset 124 nicht. Ich habe in der sonst unveränderten Golden-Fixture das High-DWORD der Workbook-Streamgröße auf `1` gesetzt. Die tatsächlich deklarierte Streamgröße ist damit astronomisch und kann nicht zur physischen Kette passen. Ergebnis dennoch:

```text
OK positions=1290 ... apple=US0378331005|Apple Inc|5.95402
```

Probenhash: `d00a29b083ac1a271880e7418b11198188fb6e9d8dd7dfdb20c812e3be7e44b7`.

Das ist kein zusätzlicher FORMULA-Bypass, widerspricht aber direkt der behaupteten fail-closed-Prüfung „Ketten müssen exakt zur deklarierten Streamlänge passen“. Die Exaktheit gilt derzeit nur für die unteren 32 Bit.

## 4. Metadatenscan — echte Verbesserung, aber kein vollständiger dynamischer Nachweis

### Bestätigte Verbesserungen

Ich habe eine direkte temporäre Produktivprobe in `Fondslupe.Web.Infrastructure` injiziert: eine async-Methode mit direktem `System.Net.Http.HttpClient`. Der Produktivscan schlug wie erwartet fehl und benannte den compilerzeugten State-Machine-Typ `<ProbeAsync>d__0` sowie mehrere `System.Net.Http.HttpClient`-Referenzen in Feld und IL. Damit ist die assemblyweite Erkennung von async/await-Compiler-Machinery nicht vakuum.

Die committed Scanfläche ist tatsächlich erweitert: alle Typen der Produktiv-Assembly (`tests/Fondslupe.Tests/Adapters/AdapterMetadataScan.cs:107-149`), generische Argumente/Constraints rekursiv, Attribute samt `typeof()`-Argumenten, lokale Variablen, Exception-Handler und IL-Operanden (`AdapterMetadataScan.cs:173-365`). Die kompilierten Regressionen für HTTP außerhalb des Adapter-Namespace, `NativeLibrary`, `Ping`, generischem `HttpClient` und Attributargumenten laufen in der Suite grün.

Zur Positivliste:

- Direkte Quellinventur findet produktiv neben dem Gateway nur passive `IPAddress`/`AddressFamily`-Wertnutzung in NetworkBinding/Client-IP-Regeln/Client-Security; das entspricht der dokumentierten Inventur.
- `@using System.Net.Http` in den Razor-Imports erzeugt derzeit keine kompilierte Nutzung und daher keine Scanverletzung; es ist kein aktiver false negative.
- Es gibt keinen produktiven `JsonSerializerContext`/keine source-generated Serializer-Kontexte. Generierte Typen wären bei Vorhandensein Teil derselben Assembly und damit prinzipiell Scanfläche.
- Die msTools-Grenze ist typbezogen inventarisiert; transitive Prüfung der externen Bibliothek wird in der Doku zutreffend nicht behauptet.

### Neue, konkret kompilierte Umgehung: Reflection plus Expression Trees

Ich habe einen temporären Produktivtyp in `Fondslupe.Web.Infrastructure` injiziert, der keinerlei direkte `System.Net`-Referenz enthielt und im Kern folgende Schritte ausführte:

1. `gateway.GetType().GetField("_client", BindingFlags.Instance | BindingFlags.NonPublic)`;
2. `FieldInfo.GetValue(gateway)` — damit Zugriff auf das private, bereits vorhandene `HttpClient`-Objekt des Gateway;
3. `client.GetType().GetMethod("GetAsync", new[] { typeof(Uri) })`;
4. `Expression.Call(...)` und `Expression.Lambda<Func<object, object>>(...).Compile()`;
5. Rückgabe des kompilierten Delegaten. Für das Await genügt die nicht generische `Task`-Basis; der Status kann ebenfalls typgelöscht gelesen werden.

Der Scan verbietet `Type.GetType`, `Activator.CreateInstance`, `Assembly.Load/CreateInstance` und `MethodInfo.Invoke` (`AdapterMetadataScan.cs:540-576`). Diese Probe benutzt keinen dieser konkret verbotenen Aufrufe. `FieldInfo.GetValue`, `Type.GetMethod`, `PropertyInfo.GetValue`, `Expression.*` und `LambdaExpression.Compile()` sind nicht Teil der Verbotsfläche, obwohl sie hier denselben Verbergeeffekt haben.

Verifikation der Nichtentdeckung:

- Der Typ wurde nach dem Build nachweislich in die neben der Testassembly liegende `Fondslupe.Web.dll` kopiert.
- Die beiden Produktivscantests `ProductionAdapterTypes_ContainNoNetworkProcessReflectionOrNativeReferences` und `ProductionAssembly_ContainsNoPInvokeAndExactlyOneGatewayImplementation` liefen mit `--no-build` gegen genau diese Assembly und endeten **2/2 bestanden**.
- Danach wurde die Injektion entfernt und der Baum erneut sauber gebaut; die Probe ist nicht mehr im finalen Build.

Die Probe wurde aus Netzunabhängigkeit nicht ausgeführt; das ist für den Scanbefund nicht erforderlich. Sie ist kompilierbar, unmittelbar aufrufbar und würde bei Aufruf den internen Netzclient außerhalb der Gateway-Policy verwenden. Damit kann der vorhandene Scan direkte `System.Net`-Metadaten assemblyweit ausschließen, aber nicht die behauptete realistische dynamische Indirektion. AK 6.7 ist deshalb weiterhin nicht als scanbasiert bewiesen akzeptabel.

## 5. Golden-Fixture, Tests, PR-Status

| Nachweis | Unabhängiges Ergebnis |
|---|---|
| Golden-Fixture SHA-256 | `036d526b1f73925b72628a97182151f247bda688e33307feabb7805ac6b9a012`, exakt der provenance.json |
| Golden-Fixture xlrd | `1297 x 8`, Headerzeile 6, **1290** nichtleere Positionszeilen |
| Gewichtssumme | `99.99988` |
| Apple-Zeile | `US0378331005`, `037833100`, `Apple Inc`, `3161084`, `1113555061`, `United States`, `USD`, `5.95402` |
| Leere ISIN-/Länderzellen | 105 / 100 |
| Adapter-Goldenimport | 1290 Positionen, Stichtag 2026-12-09, Summe 99.99988, ein Gateway-Aufruf |
| Provenienz/Hash-Kette | Originalhash im Skript gepinnt, drei längentreue Patchbereiche dokumentiert, bereinigter Hash gepinnt; committed Datei entspricht dem bereinigten Hash |
| `dotnet test Fondslupe.slnx --nologo` | **304/304 bestanden**, einmal vor den temporären Injektionen und erneut nach sauberem Rebuild |
| `npm run test:release` nach `npm ci` | **33/33 bestanden** |
| `npm audit --omit=dev` | 0 produktive npm-Schwachstellen; die Installationsausgabe meldete nur Entwicklungsabhängigkeits-Fundstellen |
| PR-Checks | 7/7 grün: `pr-static-quality`, `pr-build-test`, `pr-security-scan`, `pr-package-build`, `pr-package-smoke`, `pr-package-smoke-linux`, `pr-package-smoke-windows` |
| PR-Zustand | Draft, Head `f2c25bba...`, `mergeStateStatus=CLEAN` |
| Worktree-Hygiene | temporäre Produktivproben entfernt; sauberer Rebuild ohne Probe-Typen; keine Commits |

## 6. Würdigung der Architekturprüfungs-Doku

Die Dokumentation in `review.md:318-493` ist in Teilen stichhaltig:

- Der Umkehrschluss auf Werteebene ist tatsächlich unmöglich: Eine cache-tragende Formel kann zellweise null Differenzen zur getippten Zelle haben. Diese Begründung ist korrekt.
- Die Formatwechsel-Recherche ist plausibel und wurde von mir öffentlich nachgeprüft: `holdings.csv` und `holdings.xlsx` antworteten mit 404; `?format=csv` lieferte weiterhin HTTP 200 mit `application/xls` und derselben Bytegrößenklasse.
- Die NPOI-Bedenken sind nicht erfunden: Die aktuelle 2.8-Binärline steht öffentlich unter einer Open-Source-Maintenance-Fee-EULA, während die Quelle Apache-2.0 bleibt. Die dokumentierte Vorsicht ist daher nachvollziehbar.

Die Architekturbegründung ist aber in der entscheidenden Aussage unzureichend:

- „derselbe Recordchain-Walk wie ExcelDataReader“ ist falsch, weil BIFF-Worksheets offsetbasiert gelesen werden. Meine ausgeführte Probe widerlegt diese Annahme direkt.
- Die Behauptung, ExcelDataReader prüfe den Objekttyp des Workbook-Eintrags nicht, ist zumindest für v3.9 ungenau: `FindEntry` prüft ihn zwar nicht, `TryGetWorkbook` wirft aber bei Nicht-Streamobjekten. Die strenge Guard-Ablehnung bleibt sinnvoll, die belegte Reader-Semantik ist in der Doku jedoch übertrieben dargestellt.
- Die kleine Parserlösung ist nicht prinzipiell widerlegt; die jetzige Implementierung ist es. Ein Guard müsste die tatsächlich interpretierten Workbook-Globals und jedes deklarierte Sheet/substreambezogene Offsetmodell nachbilden oder eine andere Beweisarchitektur wählen. Die bisherige lineare Längenkette genügt nicht.

## AK-Bewertung der Korrektur

| AK | Korrekturstatus | Begründung |
|---|---|---|
| 6.1/6.2/6.4/6.5/6.6/6.8 | unverändert plausibel/erfüllt im lokalen scope | Keine neue Abweichung dieser Prüfung; reale HSBC-Ausführung bleibt wie dokumentiert extern offen. |
| 6.3 | **nicht erfüllt** | Ausgeführter FORMULA-Import über BIFF-Random-Access-Diskrepanz; zusätzlich akzeptierte High-DWORD-Streamgrößenkorruption. |
| 6.7 | **nicht erfüllt** | Direkte Metadatenreferenzen werden zwar assemblyweit erkannt, aber die kompilierte Reflection-/Expression-Tree-Indirektion passiert den Scan unentdeckt. |

## Residuen und kleinste plausible Korrekturrichtung (ohne Implementierung)

1. Der FORMULA-Scan darf nicht linear über den gesamten Workbook-Stream laufen. Er müsste mindestens die Workbook-Globals bis EOF, die BOUNDSHEET-Offsettabelle und anschließend jeden tatsächlich vom Reader erreichbaren Sheet-Substream an dessen deklariertem Offset strukturgetreu prüfen; Lücken, Overlaps und nicht erreichbare Zellrecords müssen dabei fail-closed behandelt werden. Alternativ müsste ein Parser verwendet werden, der Formelzellen semantisch als solche aus denselben Bytes offenlegt, die auch der Wertimport liest.
2. Streamgrößen müssen als 64-Bit-Werte gelesen und für Version-3-Container auf erlaubte High-Bits geprüft werden; Root- und Streamgrößen gleichermaßen.
3. Der Metadatenscan müsste Reflection-/Expression-Indirektion entweder vollständig verbieten oder eine deutlich strengere produktive API-Disziplin erzwingen. Mindestens `FieldInfo/PropertyInfo.GetValue` an nicht eigenen Objekten, `Type/GetMethod` in Verbindung mit spätem Aufruf, `Delegate.CreateDelegate`, `DynamicInvoke` und `System.Linq.Expressions`-Compilation gehören in die Betrachtung. Ob ein solcher statischer Nachweis gegen einen böswilligen Adapterautor überhaupt vollständig sein kann, sollte ehrlich neu bewertet werden.

## Schluss

Die owner-autorisierte Korrektur ist in Duplikatverwerfung, FAT/DIFAT-Begrenzung und direkter Metadatenscanbreite real vorangekommen. Sie erreicht aber nicht das behauptete Sicherheitsniveau: Die zentrale Raw-BIFF-Umstellung verhindert den FORMULA-Bypass nicht, sondern besitzt eine jetzt konkret ausgeführte Random-Access-Diskrepanz mit vollständigem 1290-Positionen-Import. Zusätzlich bleiben die OLE-Streamgrößenprüfung unvollständig und der Metadatenbeweis gegen dynamische Indirektion widerlegbar. Daher lautet das unabhängige Urteil eindeutig: **Korrektur nicht bestätigt**.

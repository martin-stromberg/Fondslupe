# Unabhängige Verifikation — Scan-Härtung AK 6.7 (Durchlauf 6)

## Gesamturteil

**Die Scan-Härtung ist nicht bestätigt. AK 6.7 bleibt unbewiesen.**

Die Wurzelkorrektur für generische Basisklassen ist real: Meine ursprüngliche Probe ist jetzt in der Produktiv-Assembly nachweislich rot, und auch deutlich tiefere eigenassemblyinterne generische Ableitungsketten werden erkannt. Die Signaturkontrolle erkennt die drei benannten Einzelproben (`SHA256.HashData(Stream)`, `Task<T>.ContinueWith`, `Encoding.RegisterProvider`) ebenfalls. Sämtliche Standardregressionen und PR-Checks sind grün.

Zwei neue, unabhängig end-to-end nachgewiesene Scanumgehungen brechen die Härtungsbehauptung dennoch:

1. **Die Nested-Sanktion ist durch manuell gesetztes `[CompilerGenerated]` trivial fälschbar.** Ein handgeschriebener Nested Type mit eigenem `HttpClient` innerhalb des exakt sanktionierten Produktiv-Gateways passierte nach temporärer Injektion **alle 33 AdapterMetadataScanTests unentdeckt**. Das ist keine theoretische IL-Manipulation: C# kompiliert das Attribut ohne Warnung.
2. **Das `IDisposable`-Cast-Verbot ist über generische Typlöschung/`unbox.any T` umgehbar.** Ein kompilierter Produktivadapter konnte die empfangene Gateway-Schnittstelle ohne irgendein `castclass`/`isinst` auf `System.IDisposable` in `IDisposable` umtypisieren und `Dispose()` aufrufen; nach temporärer Injektion passierte er ebenfalls **alle 33 AdapterMetadataScanTests unentdeckt**. Eine harmlose Runtime-Kontrolle mit `MemoryStream` bewies, dass dieselbe generische Form tatsächlich castet und disposed.

Damit sind zwei der vier behaupteten Durchlauf-6-Kernkorrekturen in ihrer jetzigen Form nicht wirksam. Das Gesamturteil lautet daher trotz bestätigter Teilverbesserungen: **Korrektur nicht bestätigt**.

## Geprüfter Stand und Arbeitsweise

- PR `#11`, Head `d99731dc99ab8509d56c7f97c54329b508628ff0` (`d99731d`), Draft, `mergeStateStatus=CLEAN`.
- Keine Korrektur, kein Commit. Temporäre Produktivproben wurden nach jedem Lauf entfernt und die Assembly anschließend neu gebaut.
- Nach dem letzten Cleanup waren `Fondslupe.Web.dll` und `Fondslupe.Web.adapterscan` byteidentisch (`9449b0a0d4faf3ec06bcb6d57d17c94f7d89dfd63d97e674d071adb6bec14a6b`); keine der temporären Proben war noch im Scanartefakt enthalten.
- Der Worktree hatte außer den bereits vorhandenen bzw. diesem Bericht keine tracked Änderung.
- Proben wurden nicht mit echten Netzaufrufen ausgeführt. Maßgeblich ist kompilierter IL-/Metadatenbestand; die generische Dispose-Semantik wurde zusätzlich netzunabhängig an `MemoryStream` geprüft.

## 1. Wurzelerkennung: ursprünglicher Befund ist für eigene Assemblyformen wirksam korrigiert

### Exakte Wiederholung der ursprünglichen Produktivprobe

Ich habe die Durchlauf-5-Form erneut direkt in die Produktiv-Assembly injiziert:

```csharp
internal abstract class IndependentGenericAdapterBaseProbe<T> : IIssuerHoldingsAdapter { ... }
internal sealed class IndependentGenericBaseRootEvasionProbe
    : IndependentGenericAdapterBaseProbe<object>
{
    ... new System.Xml.XmlUrlResolver().GetEntity(...) ...
}
```

Ergebnis: `ProductionAdapterTypes_ContainNoNetworkProcessReflectionOrNativeReferences` wurde wie erforderlich rot und meldete konkret:

- `IndependentGenericBaseRootEvasionProbe ... System.Xml.XmlUrlResolver`
- `IndependentGenericBaseRootEvasionProbe ... System.Xml.XmlResolver`

Das ist der geforderte positive Korrekturnachweis. Die Korrektur in `ResolveOwnType` (`tests/Fondslupe.Tests/Adapters/AdapterMetadataScan.cs:528-557`) löst den Elementtyp generischer Instanzen auf; die Wurzelauswahl lässt nur nicht-abstrakte, nicht-offene Klassen zu (`AdapterMetadataScan.cs:394-403`).

### Eigene erweiterte Ableitungsformen

Ich habe zusätzlich eine unabhängige Probenassembly mit denselben SPI-Namen gebaut und `FindAdapterRoots`/`FindAdapterViolations` per Reflection gegen das unveränderte Scanbinary laufen lassen. Erkannt wurden alle acht eigenassemblyinternen Formen:

| Probe | Ergebnis |
|---|---|
| exakte generische Basisklasseninstanziierung `Root : Base<object>` | Wurzel |
| `ChainA : ChainB<int>`, `ChainB<T> : ChainC<T>`, `ChainC<T> : SPI` | Wurzel |
| vier generische Zwischenebenen (`Root : D1<int>`, `D1<T>:D2<T>:D3<T>:D4<T>:SPI`) | Wurzel |
| generische Interface-Kette `I1<T> : I2<T> : I3<T> : SPI` | Wurzel |
| Mischform generische Basisklasse + generisch abgeleitete Schnittstelle | Wurzel |
| generische Basis geschachtelt in generischem äußeren Typ | Wurzel |
| nicht-generische Schnittstelle über generisch instanziierter Schnittstellenkette | Wurzel |
| nicht-generische Zwischenklasse über generischer Kette | Wurzel |

Abstrakte und offen generische Typdefinitionen erschienen nicht als Wurzeln. Die behauptete Korrektur der eigenassemblyinternen Wurzelerkennung ist damit in der geprüften Tiefe bestätigt.

### Verbleibende externe-Wurzel-Grenze

Eine generische SPI-Basis in einer separaten Assembly wurde dagegen nicht aufgelöst: `ExternalBaseRootProbe` fehlte in der Wurzelliste. Sein einzigartiger XmlUrlResolver-Hilfstyp erschien im Adapterscan **nullmal**, während `ScanSingleType` denselben Typ und die Nutzlast sofort fand. Die Aussage im Review, externe Zwischenbasen würden „in der Hülle ohnehin auffallen“, gilt daher nur, wenn der abgeleitete Adapter aus einem anderen Grund bereits als Wurzel erkannt wird. Trägt die externe Kette die einzige sichtbare SPI-Implementierungskante, entsteht keine Hülle.

Im aktuellen normalen, azyklischen Produktivbuild ist eine externe Assembly, die die in derselben Produktivassembly definierte SPI implementiert und gleichzeitig von dieser verwendet wird, schwer sauber herzustellen; ich bewerte das deshalb nicht als eigenständiges end-to-end-Urteils fundament. Als Scanner- und Dokumentationsgrenze ist die Behauptung aber weiterhin zu breit formuliert.

## 2. Rot-Nachweis: reproduzierbar, aber nicht für alle Teilabschwächungen vollständig

Ich habe `ResolveOwnType` temporär exakt um das Vorkorrekturverhalten abgeschwächt (`TypeSpecification` wird abgelehnt) und die beiden Schlüsseltests ausgeführt. Ergebnis:

```text
Fehler: 2, erfolgreich: 0, gesamt: 2
```

Beide Tests schlugen fehl:

- `AdapterScan_RecognizesEveryConcreteRootShapeButNeverAbstractOrOpenGenericTypes` — `GenericBaseXmlEgressShapeProbe` fehlte in der Wurzelliste;
- `AdapterScan_DetectsXmlEgressBehindGenericBaseClassInstantiation` — die XML-Nutzlast wurde nicht gemeldet.

Der behauptete empirische Rot-Nachweis ist also reproduzierbar. Danach wurde die Datei bytegleich wiederhergestellt; `git diff` für den Scan war leer.

Differenzierung:

- Die neue Root-Testfläche `FindAdapterRoots` ist ein echter Fortschritt gegenüber der reinen Inventar-Zirkularität, weil Wurzelerkennung direkt und ohne Inventarvergleich behauptet wird.
- Dennoch prüft sie naturgemäß denselben produktiven Scanalgorithmus; sie ist keine zweite, unabhängig implementierte Referenz. Gegen grobes Zurücksetzen fällt sie zuverlässig rot, gegen böswillige Spezialbehandlung der Fixtures nicht — das bleibt die bereits dokumentierte Governance-Grenze „Insider mit Scan-Schreibzugriff“.
- Die committed Fixtures decken nur einstufige generische Basis-/Interfaceformen ab. Teilabschwächungen, die etwa generische Argumente mit Typparametern in tieferen Ketten wieder verlieren, aber die einstufige `object`-Fixture weiter auflösen, würden von den committed Tests nicht zuverlässig getroffen. Meine tieferen Kettenproben oben sind nicht Teil der committed Suite.

## 3. Nested-Sanktion: die Korrektur ist durch Attributfälschung gebrochen

### Mechanismus

`IsSanctioned` erbt die Sanktion an Nested Types, wenn `IsCompilerGeneratedType` wahr ist (`AdapterMetadataScan.cs:801-829`). `IsCompilerGeneratedType` akzeptiert entweder einen in C# nicht direkt schreibbaren `<`-Namen oder das Vorhandensein von `CompilerGeneratedAttribute` (`AdapterMetadataScan.cs:835-838`).

Das Attribut ist aber keine Authentizitätsmarke. Handgeschriebener C#-Code kann es einfach selbst setzen:

```csharp
[System.Runtime.CompilerServices.CompilerGenerated]
private sealed class ForgedNestedVerificationProbe
{
    private readonly HttpClient _independentUnscannedClient = new();
}
```

### End-to-end-Produktivprobe

Ich habe genau diese Klasse temporär als Nested Type in die echte Produktivklasse `HttpIssuerEgressGateway` eingefügt. Anschließend liefen **alle 33 AdapterMetadataScanTests grün** (`Bestanden: 33/33`). Der eigenständige `HttpClient` wurde weder vom assemblyweiten Netzbackstop noch vom Strict-Scan noch vom Positivinventar gemeldet.

Mein unabhängiger Harness zeigt denselben Kontrast:

- handgeschriebener Nested Type **ohne** Attribut: drei `System.Net.Http.HttpClient`-Verletzungen im assemblyweiten Scan;
- handgeschriebene Nested Types **mit** manuellem `[CompilerGenerated]` unter dem exakten Gateway-Namen: keine Verletzung; `ScanSingleType` mit Sanktion endete mit `0 violation(s)`.

Damit ist die behauptete Unterscheidung „compilererzeugt vs. handgeschrieben“ implementierungsseitig nicht gegeben. Sie verlässt sich auf ein frei setzbares Metadatenattribut. Das ist ein echter Rückschritt gegenüber der behaupteten Korrektur, weil genau die zentrale Sicherheitsannahme der Sanktionsvererbung fälschbar ist.

Handgeschriebene Hilfstypen außerhalb des Adapter-Namespace sind dagegen nicht automatisch sanktioniert; sie müssten schon lexikalisch unter dem exakt sanktionierten Gateway-Typ liegen. Das mildert die Reichweite, ändert aber nichts am vollständigen Bypass innerhalb dieser relevanten Position.

## 4. Signaturbasierte Memberkontrolle: Einzelproben rot, aber IDisposable-Härtung umgehbar

### Die drei behaupteten Memberverbote anschlagen

Unabhängig kompilierte Proben ergaben:

| Probe | Scanergebnis |
|---|---|
| `SHA256.HashData(Stream)` | Verletzung: `non-positive-list member 'System.Security.Cryptography.SHA256.HashData(System.IO.Stream)'` |
| `Task<T>.ContinueWith(...)` | Verletzung: `non-positive-list member ... ContinueWith(...)`; zusätzlich wurde `get_Result()` in der Lambda erkannt |
| `Encoding.RegisterProvider(...)` | Verletzung: `RegisterProvider(System.Text.EncodingProvider)` sowie nichtpositive `EncodingProvider`/`CodePagesEncodingProvider`-Typen |

Die Signaturbildung ist für diese Einzelproben also wirksam signaturgenau (`AdapterMetadataScan.cs:1216-1243`).

### Direkte Casts werden erkannt — generische Laundering-Casts nicht

Die Kontrollproben `is`-Pattern, `as`-Operator und direkter Cast wurden jeweils erkannt:

```text
method 'Pattern' ... cast to System.IDisposable
method 'AsOperator' ... cast to System.IDisposable
method 'DirectCast' ... cast to System.IDisposable
```

`as` ist tatsächlich `isinst`; der direkte Cast ist `castclass`. `dynamic` ist durch die CallSite-/RuntimeBinder-Verbote grundsätzlich blockiert.

Die entscheidende Umgehung ist jedoch generische Typlöschung:

```csharp
private static T LaunderedGenericCast<T>(object value)
    where T : class, IDisposable
    => (T)value;

private static void DestroyGatewayWithoutDisposableCastToken(IIssuerEgressGateway gateway)
    => LaunderedGenericCast<IDisposable>(gateway).Dispose();
```

Der kompilierte IL enthält kein `castclass`/`isinst` auf `System.IDisposable`:

```text
LaunderedGenericCast:
0001: unbox.any T

DestroyGatewayWithoutDisposableCastToken:
0001: call T LaunderedGenericCast<System.IDisposable>(System.Object)
0006: callvirt System.Void System.IDisposable::Dispose()
```

Der Verbotsfilter prüft ausschließlich `Castclass`/`Isinst` mit Ziel `System.IDisposable` (`AdapterMetadataScan.cs:1070-1075`). `unbox.any T` wird nicht betrachtet; das konkrete generische Argument `System.IDisposable` ist selbst positiv. Die isolierte Probe ergab daher:

```text
DisposableGenericLaunderingOnlyProbe: 0 violation(s)
```

Ich habe zusätzlich eine vollständig positive-kompatible Adapterimplementation ohne `NotSupportedException` oder andere nichtpositive Typen in die Produktiv-Assembly injiziert. Ergebnis: **alle 33 AdapterMetadataScanTests grün**, obwohl der kompilierte Adapter das Gateway über genau diese Form disposed. Eine separate netzunabhängige Runtime-Kontrolle mit `MemoryStream` ergab `disposed: True`; die generische Form ist also nicht nur statisch vorhanden, sondern semantisch wirksam.

Die aktuelle Schnittstelle `IIssuerEgressGateway` erbt nicht `IDisposable` (`src/Fondslupe.Web/Adapters/IssuerEgressContracts.cs:27-34`); die konkrete Gateway-Klasse implementiert beide Schnittstellen (`src/Fondslupe.Web/Adapters/HttpIssuerEgressGateway.cs:12`). Die Argumentation des Reviews ist deshalb zunächst richtig — sie schließt aber die generische Cast-Absenkung nicht. Zusätzlich existiert kein Scan-/Architekturinvariantentest, der künftig verhindern würde, dass die Gateway-Schnittstelle selbst `IDisposable` erbt; dann wäre gar kein Cast mehr nötig.

### Weitere Feingranularitätsgrenze

`ControlledMemberKey` besteht nur aus Name und Parameterliste (`AdapterMetadataScan.cs:1216-1223`). Generische Arität und Rückgabetyp sind nicht Teil des Schlüssels. Das ist für die vier aktuellen Einzelfunde unkritisch, aber keine vollständige CLR-Membersignatur; bei künftigen überladenen generischen APIs kann das erneut zu stiller Verbreiterung führen.

## 5. Produktivänderung Encoding: fachlich weiter funktionsfähig, Timing plausibel

- Die Registrierung steht in `src/Fondslupe.Web/Program.cs:20` vor `WebApplication.CreateBuilder` und damit vor DI-Aufbau, Adapterauflösung und jedem HSBC-Import im Webpfad.
- Der frühere `clients`-CLI-Pfad (`Program.cs:12-15`) kehrt vorher zurück, verarbeitet aber keine Workbooks; dort ist die fehlende Registrierung ohne Belang.
- Der Testharness nutzt einen `ModuleInitializer` (`tests/Fondslupe.Tests/EncodingProviderRegistration.cs:12-16`). Er läuft prozessweit vor den Tests; eine Race-Bedingung zwischen parallelen Tests ist nicht erkennbar, weil die Registrierung bereits vor Teststart abgeschlossen ist. Zugleich bedeutet das: Host-Tests können eine fehlende Produktivregistrierung grundsätzlich maskieren; die Produktivreihenfolge ist statisch, nicht durch einen unabhängigen Prozesstest bewiesen.
- Der Golden-Import funktioniert weiterhin: Der gezielte Golden-/OLE-/BIFF-Lauf endete **3/3 grün**, darunter `GoldenFixture_NormalizesCompletelyIntoUnifiedPositionModel` mit 1290 Positionen. Auch `ProductionCompositionRoot_ResolvesAndExecutesHeadlessRetrieval` ist Teil der vollständigen grünen Suite und prüft 1290 persistierte Positionen.

## 6. Regressionen und externe Nachweise

| Nachweis | Eigenes Ergebnis |
|---|---|
| `dotnet test Fondslupe.slnx --nologo` Debug | **336/336 bestanden** |
| `dotnet test Fondslupe.slnx --configuration Release --nologo` | **336/336 bestanden** |
| Release mit `--collect:"XPlat Code Coverage"` | **336/336 bestanden**, Coverage-Artefakt erzeugt |
| gezielte Golden-/OLE-/BIFF-Tests | **3/3 bestanden** |
| `npm run test:release` | **33/33 bestanden** |
| Golden-Fixture SHA-256 | `036d526b1f73925b72628a97182151f247bda688e33307feabb7805ac6b9a012`, exakt Provenance |
| `gh pr checks 11` | **7/7 pass** (`pr-static-quality`, `pr-build-test`, `pr-security-scan`, `pr-package-build`, `pr-package-smoke-linux`, `pr-package-smoke-windows`, `pr-package-smoke`) |
| PR-Zustand | Head `d99731d`, Draft, `mergeStateStatus=CLEAN` |

Die grünen Regressionen widersprechen den kritischen Befunden nicht: Die injizierten Umgehungsproben wurden gerade von den Scan-Tests nicht erkannt.

## 7. Inventar-Delta 86 → 84

Das Delta ist nachvollziehbar und nicht als stille Aufweichung erkennbar:

- Entfernt: `System.Text.CodePagesEncodingProvider`
- Entfernt: `System.Text.EncodingProvider`
- Grund: beide Typen waren nur durch die frühere adapterinterne `Encoding.RegisterProvider`-Nutzung adaptererreichbar. Nach Verlagerung in die Composition Root gehören sie nicht mehr zur Adapterhülle.
- `System.Threading.Tasks.Task\`1` blieb im Inventar, wurde aber neu member-kontrolliert.
- Aktuell gezählt: **84 Typoberflächen**, **14 member-kontrollierte Typen**.

Ich habe keine zusätzliche Freigabe oder Ausweitung gefunden. Im Gegenteil ist das Inventar an dieser Stelle enger geworden.

## 8. Residuen

1. **Kritisch:** `[CompilerGenerated]` ist frei fälschbar und erbt dadurch die Gateway-Sanktion; handgeschriebener Netzcode im Nested Type bleibt vollständig unsichtbar.
2. **Kritisch:** `unbox.any T` über generisch instanziierte Cast-Helfer umgeht das `IDisposable`-Castverbot; Gateway-Disposal ist weiterhin kompilierbar unentdeckt.
3. Externe Zwischenbasen/-schnittstellen werden nicht aufgelöst. Die Review-Begründung, sie fielen ohnehin in der Hülle auf, gilt nicht, wenn dieselbe Kette die einzige SPI-Erkennungskante trägt.
4. Der entzirkularisierte Root-Test ist ein Fortschritt, aber keine unabhängige zweite Implementierung; tiefe Teilabschwächungen jenseits der vier committed Fixtureformen sind nicht committed abgesichert.
5. `ControlledMemberKey` ist keine vollständige CLR-Signatur (keine generische Arität, kein Rückgabetyp).
6. Es gibt keine architektonische Invariante gegen eine künftige Änderung `IIssuerEgressGateway : IDisposable`; dann entfiele die Cast-Härtung vollständig.
7. `System.IO.Stream` bleibt eine dokumentierte bedingte IO-Fassade; die Signaturschärfung schließt nur bekannte Konsumenten, nicht die Abstraktion selbst.
8. Externe Implementierungen (BCL/ExcelDataReader) und böswillige Insider mit Scan-Schreibzugriff bleiben die dokumentierten Governance-/Vertrauensgrenzen.

## Schluss

Durchlauf 6 behebt den ursprünglichen generischen Wurzelbefund nachweislich und verbessert die Memberkontrolle an den benannten Stellen. Die Korrektur ist aber nicht vollständig: Zwei Sicherheitsannahmen der neuen Implementierung sind direkt widerlegt. Ein handgeschriebener Nested Type kann sich durch ein triviales Attribut als compilererzeugt ausgeben und die Gateway-Sanktion erben; ein Adapter kann das Gateway über generische Cast-Laundering-IL ohne verbotenes `castclass`/`isinst` disposed. Beide Produktivproben passierten sämtliche 33 Scan-Tests. Deshalb kann die Scan-Härtung nicht als Nachweis für AK 6.7 akzeptiert werden.

**Urteil: Korrektur nicht bestätigt; AK 6.7 weiterhin nicht bestätigt.**

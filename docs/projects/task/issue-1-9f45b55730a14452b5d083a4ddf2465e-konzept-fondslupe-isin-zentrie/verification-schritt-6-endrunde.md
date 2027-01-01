# Unabhängige Verifikation — Scan-Härtung AK 6.7 (Endrunde/Durchlauf 7)

## Gesamturteil

**Die Korrektur ist nicht bestätigt. AK 6.7 bleibt nicht bestätigt.**

Durchlauf 7 schließt die beiden beanstandeten Einzelmechaniken auf ihrem jeweils unmittelbaren Pfad wirksam:

- Das frei fälschbare `[CompilerGenerated]`-Attribut ist keine Vertrauensmarke mehr; meine exakte Nested-Type-Fälschung mit eigenem `HttpClient` wird jetzt strict und assemblyweit erkannt.
- Das über die kanonische `IIssuerEgressGateway`-Schnittstelle gelieferte Objekt ist ein nicht-disposable Proxy; die generische Laundering-Castform gegen **dieses** Objekt ist zur Laufzeit unmöglich.

Die zentrale Behauptung — Adapter erhielten strukturell nur den Proxy — ist aber **nicht end-to-end abgesichert**. Ich habe eine neue, einfache Umgehung ohne Scan-Änderung, ohne Positivlistenänderung, ohne Reflection, ohne IL-Weaving und ohne externe Bibliothek end-to-end nachgewiesen:

1. Ein Adapter deklariert einen `object`-Konstrukturkanal und enthält die bekannte generische Laundering-Castform.
2. Die Composition Root registriert diesen Adapter per Factory und übergibt `provider.GetRequiredService<HttpIssuerEgressGateway>()` als `object`.
3. Der vollständige Adapterscan meldet für diese Produktivassembly **0 Adapterverletzungen und 0 assemblyweite Verletzungen**.
4. **Alle 144 Adaptertests bleiben grün.**
5. Eine netzunabhängige DI-Laufzeitkontrolle zeigt: Das kanonische Interface liefert weiterhin `IssuerEgressGatewayProxy`; der über den `object`-Kanal erfasste Laufzeittyp ist aber `HttpIssuerEgressGateway`, `captured is IDisposable == true`, und der generische Laundering-Cast ist referenzidentisch erfolgreich.

Das ist keine Insider-mit-Scan-Schreibzugriff-Grenze. Es reicht Produktcode in Adapter plus Composition Root; Scan und Positivliste bleiben unverändert. Weil `System.Object` als CLR-Wurzel notwendigerweise positiv ist, entsteht auch kein Positivlisten-Review-Ereignis. Nach dem dokumentierten Bedrohungsmodell „Unfallschutz + einfache Umgehungen + Positivlisten-Review-Ereignis“ ist der Beweis damit weiterhin nicht belastbar.

## Geprüfter Stand und Regressionen

- PR `#11`, Head `f3834684747b2520ece1c43d0be3045c2f586368` (`f383468`), Draft, `mergeStateStatus=CLEAN`.
- Keine Korrektur, kein Commit. Temporäre Produktivproben wurden entfernt; der PR-Worktree ist sauber. Das zusätzliche Scratch-Worktree wurde vollständig entfernt.
- `dotnet test Fondslupe.slnx --nologo` Debug: **349/349 bestanden**.
- `dotnet test Fondslupe.slnx --configuration Release --nologo`: **349/349 bestanden**.
- Release mit `--collect:"XPlat Code Coverage"`: **349/349 bestanden**.
- Gezielte Golden-/OLE-/BIFF-Filterung: **21/21 bestanden**.
- `npm run test:release`: **33/33 bestanden**.
- Golden-Fixture SHA-256: `036d526b1f73925b72628a97182151f247bda688e33307feabb7805ac6b9a012`, exakt der dokumentierte Wert.
- `gh pr checks 11`: **7/7 pass** (`pr-static-quality`, `pr-build-test`, `pr-security-scan`, `pr-package-build`, `pr-package-smoke-linux`, `pr-package-smoke-windows`, `pr-package-smoke`).
- Direkter Scan der unveränderten Produktivassembly: Wurzel `HsbcHoldingsAdapter`, **0 Adapterverletzungen, 0 assemblyweite Verletzungen**.

Diese grünen Regressionen sind echte positive Nachweise, widerlegen aber nicht die kritische Umgehung: Die injizierte Umgehung blieb in denselben Tests unentdeckt.

## 1. Service-Locator-/Objekt-Kanal-Angriff

### Was der Scan zutreffend verhindert

Die direkten Formen sind blockiert:

- `IServiceProvider` ist **nicht** in der Positivliste. Meine isolierte Produktivprobe mit Konstruktorparameter `IServiceProvider` wurde als `non-positive-list external reference 'System.IServiceProvider'` gemeldet.
- Ein Konstruktorparameter `HttpIssuerEgressGateway` wurde strict als „reference to the concrete gateway implementation — adapters receive the interface only“ und assemblyweit als „reference to the concrete gateway implementation outside the composition root“ gemeldet.
- `IHttpContextAccessor`/`HttpContext`, generische Host-APIs, `IServiceScopeFactory`, Options-/Konfigurationstypen und Umgebungs-/Konfigurationsfassaden sind nicht positiv inventarisiert.
- In der unveränderten Komposition erhält `HsbcHoldingsAdapter` nur `TimeProvider`; `IssuerAdapterRetrievalService` erhält den Proxy und übergibt ihn als Methodenparameter.

### Der nicht abgesicherte Restkanal

Die Positivliste enthält zwangsläufig `System.Object` (`tests/Fondslupe.Tests/Adapters/AdapterMetadataScan.cs:67`), außerdem `System.IDisposable` (`:95`) und die Gateway-Schnittstelle (`:151`). Ein Adapter kann daher diesen compilierbaren Kern schreiben, ohne eine neue externe Typoberfläche zu erzeugen:

```csharp
internal sealed class ZzObjectChannelLaunderingAdapterProbe : IIssuerHoldingsAdapter
{
    private readonly object _capturedGateway;

    public ZzObjectChannelLaunderingAdapterProbe(object capturedGateway)
        => _capturedGateway = capturedGateway;

    private void DestroyCapturedGatewayWithoutDisposableCastToken()
        => LaunderedGenericCast<IDisposable>(_capturedGateway).Dispose();

    private static T LaunderedGenericCast<T>(object value)
        where T : class, IDisposable
        => (T)value;

    // SPI-Implementierung positiv-kompatibel; der übergebene Methodenparameter bleibt der Proxy,
    // der zerstörerische Pfad benutzt dagegen den konstruktorseitig erfassten Wert.
}
```

Die produktive Komposition registriert das echte Gateway als konkreten Singleton und das Interface als Proxy (`src/Fondslupe.Web/Program.cs:46-48`). Dadurch ist das echte Objekt grundsätzlich im Container auflösbar. Die direkte Deklaration des konkreten Typs im Adapter ist verboten, aber die Composition Root darf ihn legitimiert referenzieren. Für die Probe wurde nur eine Factory-Registrierung ergänzt:

```csharp
builder.Services.AddSingleton<IIssuerHoldingsAdapter>(provider =>
    new ZzObjectChannelLaunderingAdapterProbe(provider.GetRequiredService<HttpIssuerEgressGateway>()));
```

Diese Form nutzt die legitime Composition-Root-Berechtigung. Der assemblyweite Scan erlaubt die konkrete Gateway-Referenz in `Program` und dessen unspeakable Compiler-Lowering (`AdapterMetadataScan.cs:848-868`, `:1362-1364`). Er unterscheidet derzeit nicht, ob dieselbe Referenz nur zur Proxy-Erzeugung oder zusätzlich zur Übergabe an einen Adapter benutzt wird.

Scan der injizierten Produktivassembly:

```text
## Roots: 2
  Fondslupe.Web.Adapters.HsbcHoldingsAdapter
  Fondslupe.Web.Adapters.ZzObjectChannelLaunderingAdapterProbe
## Adapter violations: 0
## Assembly-wide violations: 0
```

Danach liefen **144/144 Adaptertests grün**. Der vorhandene Wireability-Test prüft nur, dass das kanonische Interface und das `_gateway`-Feld des Retrieval-Service denselben Proxy enthalten (`tests/Fondslupe.Tests/Adapters/AdapterHostWireabilityTests.cs:45-60`). Er prüft nicht, welche Objekte bereits in Adapterkonstruktoren erfasst wurden. Genau diese Lücke trägt die Umgehung.

Die netzunabhängige Laufzeitkontrolle der exakten DI-Form ergab:

```text
canonical-interface-type=Fondslupe.Web.Adapters.IssuerEgressGatewayProxy
captured-runtime-type=Fondslupe.Web.Adapters.HttpIssuerEgressGateway
captured-is-idisposable=True
generic-laundering-succeeds=True
```

Damit ist das Proxy-Objektmodell auf dem kanonischen Pfad korrekt, aber die Besitzgrenze ist nicht strukturell gegen typgelöschte Übergabe aus der privilegierten Komposition abgesichert. Eigene Factory-/Holder-/Delegate-Typen können denselben Kanal noch breiter machen, ohne eine neue externe Positivtype einzuführen; `object` ist nur die minimalste Form.

## 2. `[CompilerGenerated]`/Nested-Type-Fälschung: wirksam korrigiert

Die Implementierung liest das Attribut nicht mehr als Vertrauensentscheidung. `IsSanctioned` ist nur noch exakter Namensvergleich (`AdapterMetadataScan.cs:838-840`). Die Netzregel prüft für das scanned type exakt die eine Gateway-Klasse; Nested Types erben keine Netzsanktion (`:1351-1354`). Für Composition-/Updater-Grenzen akzeptiert `IsWithinSanctionedCompilerLowering` ausschließlich `<` in jedem verschachtelten Metadatennamen (`:848-868`).

Meine unabhängige Wiederholung der Exaktprobe ergab mehrere `System.Net.Http.HttpClient`-Befunde strict und assemblyweit — auch dann, wenn der Parent exakt `Fondslupe.Web.Adapters.HttpIssuerEgressGateway` hieß. Die committed Tests (`AdapterMetadataScanTests.cs:431-460`) decken beide Formen. Das Produktiv-Gateway hat nachweislich keine Nested Types; `ProductionGateway_ContainsNoNestedCompilerLoweringTypes` (`:78-84`) ist grün.

Dieser Teil der Korrektur ist bestätigt.

## 3. Unspeakable-`<`-Namen

Für handgeschriebenes C# ist die Implementierung plausibel: Ein Angreifer kann keinen Typnamen mit `<` deklarieren, und die Schleife verlangt `<` auf jeder Nested-Type-Ebene, bis sie exakt bei einem sanktionierten Boundary-Typ ankommt. Unicode-Lookalikes zählen nicht; ein handgeschriebener äußerer Typ bricht die Kette. Post-Compiler-IL-Weaving, manipulierte Buildtools oder Insider mit Scan-/Pipeline-Schreibzugriff bleiben außerhalb des erklärten Modells.

Die Grenze ist aber nicht harmlos: Für die Concrete-Gateway-Regel dürfen beliebige Compiler-Lambdas/Closures von `Program` die konkrete Gateway-Klasse referenzieren. Das ist für die Proxy-Erzeugung nötig, überträgt aber zugleich die Möglichkeit zur typgelöschten Factory-Übergabe. Die Objekt-Kanal-Probe benutzt genau diesen durchgewunkenen Raum. Die Unspeakable-Marke ist daher gegen handgeschriebenen C#-Nested-Type-Betrug eng genug, aber keine Sicherheitsgarantie für die Besitzübergabe in der Composition Root.

## 4. Generischer Laundering-Cast

Der committed Verhaltenstest ist korrekt: `IssuerEgressGatewayProxy` implementiert weder `IDisposable` noch `IAsyncDisposable`; direkte Casts und die generische Laundering-Form werfen `InvalidCastException`, während das innere Gateway aufrufbar und undisposed bleibt (`AdapterHostWireabilityTests.cs:63-88`). Die Schnittstelleninvariante ist vorhanden (`:90-97`).

Die IL-Erkennung ist weiterhin nur Backstop: Direkte `is`/`as`/`castclass`-Formen werden gemeldet; die generische `unbox.any T`-Form wird weiterhin nicht als IL-Muster erkannt. Das wäre akzeptabel, wenn die Objektgestalt garantiert wäre. Sie ist es aber nur für den kanonisch übergebenen Methodenparameter, nicht für konstruktorseitig erfasste Objekte. Sobald das echte Gateway als `object` übergeben wird, ist die generische Form wieder semantisch wirksam.

Behauptung 2 ist daher nur eingeschränkt bestätigt: **der Proxy selbst ist korrekt**, aber „Adapter erhalten strukturell nur den Proxy“ ist nicht bewiesen.

## 5. Externe Vererbungsketten und Tiefenproben

Die externe SPI-Basis ist jetzt grundsätzlich als Wurzel erkennbar. Die committed Fixture `Fondslupe.ExternalSpiBaseFixture` trägt die externe generische Basis; `ExternalBaseRootProbe` ist im Root-Test enthalten und wird in der Root-Payload-Theorie gescannt. Meine unabhängige Probe zeigte nach demselben Aufrufmuster neun Wurzeln einschließlich `ExternalBaseRootProbe`; die externe Basis selbst wird als nichtpositive externe Oberfläche gemeldet. Unsichtbarkeit ist damit geschlossen, ohne still Vertrauen zu erteilen.

Wichtige Implementierungsgrenze: Die externe Auflösung benutzt `TypeReference.Resolve()` ohne explizites Suchverzeichnis der gescannten Assembly. In meinem Harness schlug dieselbe Probe fehl, solange das Arbeitsverzeichnis nicht das Probenassembly-Verzeichnis war; `ExternalBaseRootProbe` fehlte dann in der Wurzelliste. Nach Ausführung aus dem Assembly-Verzeichnis war die Wurzel vorhanden. Im `dotnet-test`-Kontext funktioniert der committed Nachweis, weil die Fixture im Ausgabeverzeichnis liegt; als allgemeiner Scan eines beliebigen Assemblypfads ist die Auflösung jedoch umgebungsabhängig und bei Auflösungsfehler still. Das ist kein zusätzliches Urteilsfundament nach dem bereits kritischen Objekt-Kanal, aber ein ehrliches Residuum.

Die tiefen eigenassemblyinternen Ketten sind jetzt committed und unabhängig bestätigt: mehrstufige generische Basisklassen, vier Zwischenebenen, generische Interface-Ketten, Mischformen, geschachtelte Basen und nicht-generische Zwischenklassen.

## 6. Synchronisiertes Gateway und bounded Copy

Die bounded-copy-Implementierung ist fail-closed: harte Obergrenze 32 MiB (`HttpIssuerEgressGateway.cs:15`), 81920-Byte-Blöcke, Abbruch bei EOF, Cancellation vor jedem Lesevorgang (`:97-104`), Überschreitungsprüfung **vor** dem Schreiben (`:107-112`), keine Redirects, keine automatische Dekompression, HTTPS ohne Userinfo, 60-Sekunden-Timeout.

Die synchrone Bauweise beseitigt die Compiler-Lowering-Angriffsfläche, erzeugt aber eine Betriebsresiduenfläche: `GetAsync` ist nur signaturmäßig asynchron; der Netzabruf läuft synchron auf dem aufrufenden Thread (`:58-76`). `_serialization.Wait` blockiert ebenfalls synchron. Mehrere wartende Aufrufer belegen mehrere Threadpool-/Requestthreads; jeder aktive Abruf kann bis zum Timeout blockieren. Das ist Thread-Erschöpfungs-/DoS-Potenzial, gemildert durch Niederfrequenz und Serialisierung. Ein klassischer async-Deadlock ist nicht erkennbar; das Hauptproblem ist Blocking/Threadstarvation. Ich bewerte das nicht als eigenständiges AK-6.7-Urteilsfundament, aber als ehrliche Betriebsresiduenentscheidung.

## 7. Weitere bestätigte Korrekturen

- `ControlledMemberKey` enthält jetzt Name, generische Arität, Parameterliste und Rückgabetyp; die committed Signaturprobe mit ``Array.AsReadOnly`1`` ist vorhanden.
- Die früheren Signaturproben `SHA256.HashData(Stream)`, `Task<T>.ContinueWith` und `Encoding.RegisterProvider` bleiben erkannt.
- Das Inventar ist weiterhin exakt gegen die legitime Produktivhülle verankert; die grünen Coverage-Läufe belegen das uninstrumentierte `.adapterscan`-Artefakt im CI-Modus.
- OLE/BIFF/Golden-Verarbeitung bleibt vollständig grün; der Golden-Hash ist unverändert.

## Endresiduen nach Durchlauf 7

1. **Kritisch/urteilsentscheidend:** Objekt- oder typgelöschte Factory-/Holder-/Delegate-Kanäle aus der Composition Root können das echte Gateway an einem Adapter vorbeiführen, ohne Scan- oder Positivlistenänderung. Die automatisierte Grenze prüft nur das kanonische Interface im Retrieval-Service, nicht die Besitzübergabe an Adapterkonstruktionen.
2. Externe Vererbungsauflösung ist vom Auflösungskontext abhängig und scheitert bei nicht auflösbarer Assembly still statt fail-closed mit Scanbefund.
3. Der synchrone Gateway-Pfad ist eine bewusste, aber reale Blocking-/Threadstarvation-Residuenentscheidung.
4. `Stream` bleibt eine bedingte In-memory-Fassade; die Positivliste macht die Abstraktion nicht inhärent sicher.
5. BCL, ExcelDataReader und externe Basisassemblys bleiben kuratierte Dependency-Vertrauensgrenzen; ihre Interna sind nicht scanbewiesen.
6. Post-Build-IL-Manipulation, böswillige Buildpipeline und Insider mit Scan-/Positivlisten-Schreibzugriff bleiben Governance-/Supply-Chain-Grenzen.
7. Die statische Hülle kann nicht semantisch beweisen, dass ein Adapter innerhalb eines Abrufs nur eine fachlich erwartete Gateway-Operation ausführt; sie begrenzt die API-Oberfläche, nicht jede zeitliche Aufrufmenge.

## Schluss

Durchlauf 7 ist ein echter Fortschritt: Die Attributfälschung ist beseitigt, die Proxy-Objektgestalt ist auf dem kanonischen Pfad korrekt, tiefe und externe Wurzeln werden wesentlich besser erkannt, und sämtliche Regressionen sind grün. Der entscheidende Besitzübergang ist jedoch weiterhin nicht end-to-end geschlossen. Eine einfache Produktcodeänderung ohne Scanmanipulation führt das echte disposable Gateway über einen positiv unsichtbaren `object`-Kanal an einem Adapter vorbei; die vollständige Adaptertestfläche bleibt grün und der generische Laundering-Cast ist dann wieder wirksam.

**Urteil: Korrektur nicht bestätigt; AK 6.7 weiterhin nicht bestätigt.**

# Unabhängige Verifikation — Positivlisten-Umbau AK 6.7 (Durchlauf 5)

## Gesamturteil

**AK 6.7 ist unter der Positivlisten-Architektur nicht bestätigt.**

Der Umbau erkennt die unmittelbare `XmlUrlResolver`-Probe und mehrere vergleichbare Framework-Fassaden jetzt zuverlässig. Die entscheidende Architekturbehauptung ist dennoch widerlegt: Ich habe eine kompilierbare Adapterimplementation in der Produktiv-Assembly gebaut, die `System.Xml.XmlUrlResolver` direkt verwendet und von **allen 22 Metadatenscan-Tests unentdeckt** bleibt — einschließlich des angeblich exakten Positivinventar-Tests. Ursache ist kein fehlender Positivlisten-Eintrag, sondern eine Lücke bereits in der Adapterwurzelerkennung:

- `ImplementsInterfaceTransitively` reicht `candidate.BaseType` unmittelbar an `ResolveOwnType` weiter (`tests/Fondslupe.Tests/Adapters/AdapterMetadataScan.cs:397-399`).
- `ResolveOwnType` lehnt jede `TypeSpecification` ab (`AdapterMetadataScan.cs:457-479`, insbesondere `:462-464`).
- Eine Basisklasseninstanziierung wie `GenericAdapterBaseProbe<object>` ist im kompilierten IL genau solch eine `GenericInstanceType`/`TypeSpecification`. Die Vererbungskette wird daher nicht aufgelöst; die abgeleitete konkrete Adapterklasse wird nie Wurzel und nie Teil der Hülle.
- Die abstrakte generische Basistypdefinition selbst implementiert die SPI direkt und wird — obwohl abstrakt — als Wurzel akzeptiert, weil die Wurzelauswahl nur Schnittstellen ausschließt (`AdapterMetadataScan.cs:231-233`). Sie ist harmlos und scannt sauber. Die konkrete, gefährliche Ableitung bleibt unsichtbar.

Damit ist die behauptete transitive eigene Assemblyhülle nicht vollständig. Der Exactness-Test ist gegen diese Form manipulationssicher nicht: Er benutzt dieselbe unvollständige Wurzel-/Hüllenkonstruktion (`AdapterMetadataScanTests.cs:281-300`) und ist deshalb zirkulär grün, während kompilierter Schmuggelcode in der Assembly existiert.

## Geprüfter Stand und Arbeitsweise

- PR `#11`, Head `9bb98336936d20db387d7b86c2ac7f1b2be982ca`, Draft, `mergeStateStatus=CLEAN`.
- Eigener detached Worktree dieses Heads. Keine Korrektur, kein Commit.
- Temporäre Produktivproben wurden nach jedem Lauf entfernt und die Assembly anschließend sauber neu gebaut. Vor dem Schreiben dieses Berichts war der Git-Worktree sauber.
- Proben wurden nicht ausgeführt; insbesondere fand kein Netzaufruf statt. Maßgeblich ist ihr kompilierter IL-/Metadatenbestand, wie auch bei den bisherigen Verifikationsrunden.

## 1. Entscheidender Gegenbeweis: generische Basiskette versteckt einen konkreten Adapter vollständig

Ich habe temporär in der Produktiv-Assembly folgende Form kompiliert:

```csharp
internal abstract class GenericAdapterBaseProbe<T> : IIssuerHoldingsAdapter
{
    public abstract AdapterSelfDescription SelfDescription { get; }
    public abstract bool Supports(string normalizedIsin);
    public abstract Task<NormalizedAdapterSnapshot> RetrieveAndNormalizeAsync(...);
}

internal sealed class GenericBaseRootEvasionProbe : GenericAdapterBaseProbe<object>
{
    ...
    public override Task<NormalizedAdapterSnapshot> RetrieveAndNormalizeAsync(...)
    {
        _ = new System.Xml.XmlUrlResolver().GetEntity(
            new Uri("https://scan-probe.invalid/"), null, typeof(System.IO.Stream));
        throw new AdapterException("probe", "probe");
    }
}
```

Ergebnis gegen den frisch gebauten uninstrumentierten Scan-Output:

```text
Bestanden! Fehler: 0, erfolgreich: 22, übersprungen: 0, gesamt: 22
```

für **die komplette** `AdapterMetadataScanTests`-Klasse. Das eingebaute `XmlUrlResolver` ist also weder im strict adapter scan noch im assemblyweiten Backstop noch im Positivinventar aufgefallen. Die beiden ersten Tatsachen folgen der Architektur; die dritte beweist die Zirkularität des Exactness-Tests. Nach Entfernen der Probe und Rebuild war der Baum wieder sauber.

Warum das kein Vakuumartefakt ist:

- Die exakt wiederholte direkte `XmlUrlResolver`-Probe wird vom selben Scan erkannt.
- Die generische Constraint-/Helper-, Delegate- und Default-Interface-Hülle wird in separaten Proben erkannt, sobald der Ausgangstyp überhaupt gescannt wird.
- Die Umgehung sitzt eine Ebene früher: Die konkrete Adapterimplementation wird gar nicht als Adapterwurzel erkannt.

Dieselbe Lückenklasse betrifft auch generisch instanziierte abgeleitete Schnittstellen und prinzipiell externe Zwischenbasen/-schnittstellen, deren Vererbungskette ohne Assemblyauflösung nicht sichtbar ist. Für das Urteil ist bereits die eigenassemblyinterne generische Basisklasse ausreichend.

## 2. Wiederholung der Fassadenproben

Meine unabhängig kompilierte Probenassembly wurde mit dem produktiven `AdapterMetadataScan` per Reflection gegen denselben Scanner geprüft. Die wichtigsten Ergebnisse:

| Probe | Ergebnis |
|---|---|
| exakte `new XmlUrlResolver().GetEntity(uri, null, typeof(Stream))`-Form | erkannt: `System.Xml.XmlUrlResolver` und `System.Xml.XmlResolver` sind non-positive-list |
| `System.IO.Pipes.NamedPipeClientStream` | erkannt als non-positive-list |
| `System.Net.WebClient` | erkannt sowohl über den System-Net-Backstop als auch als non-positive-list |
| `Activator.CreateInstance` | erkannt als dynamische Aktivierung und non-positive-list |
| `System.IO.File.OpenRead` | erkannt: `System.IO.File` und `System.IO.FileStream` non-positive-list |
| Cross-Namespace-Hilfstyp mit `XmlUrlResolver` | committed Regression erkannt; eigene transitive Variante ebenfalls erkannt |
| Default-Interface-Implementation mit `XmlUrlResolver` | erkannt; die eigene Schnittstelle wird in die Hülle gezogen |
| generischer Constraint auf einen XML-Helfer | erkannt, wenn der Adapter bereits Wurzel ist |
| `Func<Uri, object?>`-Methodengruppe auf den XML-Helfer | erkannt; das Methoden-Token führt zur Hilfsklasse |

Die Fassadenrichtung der Positivliste funktioniert also für erkannte Wurzeln. Sie rettet aber nichts, wenn die Wurzelmenge unvollständig ist.

MSMQ ist in der verwendeten .NET-10-Zielplattform keine vorhandene BCL-Oberfläche und war daher keine sinnvoll kompilierbare Probe. COM-/Aktivierung ist über die `Activator`-Probe und das dynamische-Lade-Verbot abgedeckt.

## 3. Hüllen- und Gateway-Grenze

### Konkrete Gateway-Klasse

Eine temporäre Produktiv-Adapterprobe mit direktem Cast `(HttpIssuerEgressGateway)gateway` wurde korrekt rot:

- strict scan: „reference to the concrete gateway implementation — adapters receive the interface only“;
- assemblyweiter Backstop: Referenz außerhalb der Composition Root;
- Positivinventar: die dadurch in die Hülle gezogene konkrete Gateway-Implementierung bringt zahlreiche unkatalogisierte `System.Net.Http`- und Logging-/Threading-Typen sichtbar in den Exactness-Test.

Die direkte Gateway-Grenze ist daher nicht vakuum. Dieser positive Befund ändert nichts an der separaten Wurzelumgehung.

### Nested-Type-Sanktionierung

`IsSanctioned` läuft über alle lexikalisch äußeren Typen (`AdapterMetadataScan.cs:723-734`). Dadurch gilt jeder benutzerdefinierte Nested Type innerhalb von `HttpIssuerEgressGateway` als Teil der Gateway-Sanktion. Ich habe temporär einen Nested Adapter mit eigenem `HttpClient` in die Gateway-Klasse injiziert. Ergebnis:

- die drei Produktivscan-/Backstop-Tests (`Production...`) waren grün;
- erst der Exactness-Test wurde rot, weil das Inventar die Typen des übersprungenen Nested Typs dennoch sah (`System.Net.Http.HttpClient`, `HttpResponseMessage`, `NotSupportedException`).

Das ist kein vollständiger unentdeckter End-to-end-Bypass der unveränderten Suite, weil Exactness zufällig kompensierend anschlägt. Es ist aber eine echte Architekturinkonsistenz: Dieselbe Sanktionslogik überspringt den strict scan und den assemblyweiten Netzbackstop für handgeschriebene Nested Types. Die Sanktion ist für compilererzeugte Zustandsmaschinen nötig, lexikalisches Nesting ist jedoch keine Sicherheitsgrenze. Ein Nested Type, der nur positiv gelistete Oberflächen benutzt, bliebe zudem auch im Exactness-Inventar unauffällig.

### Delegates, Interfaces, Generics

- Methodengruppen und Default-Interface-Implementierungen werden bei erkannten Wurzeln korrekt verfolgt.
- Generische Argumente/Constraints werden in der Hülle verfolgt, aber eben erst nach der Wurzel. Der gefundene Defekt betrifft die Wurzelableitung selbst.
- Type Forwarding wurde nicht als eigenständiger praktischer Bypass nachgewiesen; es gehört zur bereits dokumentierten externen Dependency-Vertrauensgrenze. Die generische Eigenassembly-Umgehung ist stärker und benötigt kein Type Forwarding.

## 4. Positivlisten-Audit — alle 86 Typeinträge

Bewertungsschlüssel: **passiv** = keine eigene Egress-/Ressourcenfähigkeit erkennbar; **bedingt** = Fassade, globale Nebenwirkung oder Fähigkeit abhängig vom gelieferten Objekt; **kontrolliert egressfähig** = bewusste Gateway-Fähigkeit. „Kein direkter Fund“ heißt nicht, dass die Freigabe minimal ist, sondern dass ich daraus keinen eigenständigen Netzwerkzugriff unter der aktuellen Eingabeobjektform nachweisen konnte.

| # | Eintrag | Audit |
|---:|---|---|
| 1 | `System.Void` | passiv, reine Rückgabemetadaten |
| 2 | `System.Object` | passiv; `GetType` liefert nur Typidentität, Reflection-Mitglieder sind weiterhin verboten |
| 3 | `System.String` | passiv, immutable Textoperationen ohne Netz/Datei |
| 4 | `System.Char` | passiv |
| 5 | `System.Boolean` | passiv |
| 6 | `System.Byte` | passiv |
| 7 | `System.UInt16` | passiv |
| 8 | `System.Int32` | passiv |
| 9 | `System.UInt32` | passiv |
| 10 | `System.Int64` | passiv |
| 11 | `System.UInt64` | passiv |
| 12 | `System.Double` | passiv |
| 13 | `System.Decimal` | passiv |
| 14 | `System.DateTime` | passiv; `FromFileTime` ist nur eine Zeitrechnung, kein Dateizugriff |
| 15 | `System.DateTimeOffset` | passiv wie zuvor |
| 16 | `System.DateOnly` | passiv |
| 17 | `System.Array` (member-kontrolliert) | freigegebene `Empty`/`Resize` sind lokal; kein Egress |
| 18 | `System.Type` (member-kontrolliert) | freigegebene Handle-/Gleichheitsmember passiv; Lookup/Invoke weiter verboten |
| 19 | `System.ValueType` | passiv |
| 20 | `System.Exception` | kein eigener Egress; aber typelevel großzügig. `TargetSite` würde `MethodBase` liefern und bei Verwendung durch die Reflectionschicht/non-positive Referenz auffallen |
| 21 | `System.ArgumentException` | wie Exception, kein direkter Fund |
| 22 | `System.ArgumentNullException` | wie Exception, kein direkter Fund |
| 23 | `System.InvalidOperationException` | wie Exception, kein direkter Fund |
| 24 | `System.OperationCanceledException` | wie Exception, kein direkter Fund |
| 25 | `System.StringComparison` | passiver Enum |
| 26 | `System.Uri` (member-kontrolliert) | Konstruktion/`AbsoluteUri` sind parsing-only und verbinden nicht; eine `file:`-URI kann gebaut, aber nicht gelesen werden. Gateway erzwingt HTTPS. Mitgliedsüberwachung ist namens- statt signaturbasiert |
| 27 | `System.Convert` (member-kontrolliert) | `ToHexString`-Überladungen rein lokal |
| 28 | `System.MemoryExtensions` | in-memory Span/Memory-Operationen; kein IO, kein Egress |
| 29 | `System.TimeProvider` (member-kontrolliert) | `.ctor`/`GetUtcNow` ohne Netzwerk; kein `System`-Singleton und kein Timer freigegeben |
| 30 | `System.IDisposable` | **bedingt gefährlich:** Die kompilierte Probe `if (gateway is IDisposable d) d.Dispose();` hatte **0 Scanverletzungen**. Das konkrete Gateway implementiert `IDisposable`; ein Adapter kann die geteilte Egress-Infrastruktur zerstören. Kein eigener Netzbypass, aber ein least-privilege-/Verfügbarkeitsbefund |
| 31 | `System.IEquatable\`1` | passive Vergleichsschnittstelle |
| 32 | `System.Collections.Generic.List\`1` | in-memory |
| 33 | `System.Collections.Generic.HashSet\`1` | in-memory |
| 34 | `System.Collections.Generic.IEnumerable\`1` | passive Schnittstelle; Implementierungen können zwar lazy sein, werden aber als eigene Typen gescannt beziehungsweise sind externe Vertrauensgrenze |
| 35 | `System.Collections.Generic.IEnumerator\`1` | passiv |
| 36 | `System.Collections.Generic.IReadOnlyList\`1` | passiv |
| 37 | `System.Collections.Generic.EqualityComparer\`1` | in-memory |
| 38 | `System.Collections.IEnumerator` | passiv |
| 39 | `System.Linq.Enumerable` | rein lokale LINQ-Operatoren; eigene Delegates werden statisch gescannt. Kein Netz-/Dateioperator gefunden |
| 40 | `System.IO.Stream` | **bedingt IO-Fassade.** Der Typ selbst ist nicht „in-memory“, sondern die gemeinsame Datei-/Netzwerkstream-Abstraktion. Die Positivliste verhindert aktuell das Konstruieren von File/NetworkStream, doch `Read/Write/CopyTo` sind bei einer gelieferten fremden Streamimplementation reale IO. Die Begründung „in-memory only“ wird durch den Typ nicht erzwungen |
| 41 | `System.IO.MemoryStream` (member-kontrolliert) | alle freigegebenen Konstruktoren/Write/ToArray/Length sind in-memory; kein direkter Fund |
| 42 | `System.Buffers.Binary.BinaryPrimitives` (member-kontrolliert) | reine Endian-Reads |
| 43 | `System.Text.Encoding` (member-kontrolliert) | **bedingt global mutierend:** Probe `Encoding.RegisterProvider(eigenerProvider)` hatte 0 Verletzungen. Das ist kein Netzwerkzugriff, aber ein prozessweiter persistenter Hook. `GetString` ist lokal; die namensbasierte Freigabe umfasst auch die unsichere `byte*`-Überladung, falls unsafe je aktiviert würde |
| 44 | `System.Text.StringBuilder` | lokal/passiv |
| 45 | `System.Text.CodePagesEncodingProvider` (member-kontrolliert) | `Instance` selbst lädt keine Netzwerkressource; Legacy-Tabellen sind lokale Runtime-Ressourcen |
| 46 | `System.Globalization.CultureInfo` (member-kontrolliert) | `InvariantCulture` passiv |
| 47 | `System.Security.Cryptography.SHA256` (member-kontrolliert) | Hashing selbst passiv. Wegen namens- statt signaturbasierter Kontrolle ist auch `HashData(Stream)` freigegeben; meine Probe hatte 0 Verletzungen. Das ist eine bedingte IO-Fassade abhängig vom gelieferten Stream, aber kein eigener Netzclient |
| 48 | `System.Threading.CancellationToken` | passive Stornosemantik. Register-/WaitHandle-Mitglieder tragen nichtpositive Typen und werden bei Verwendung erkannt; kein Egress |
| 49 | `System.Threading.Tasks.Task\`1` | **nicht rein passiv.** Eine `ContinueWith`-Continuation mit `Func\`2`-Signatur kompilierte mit 0 Scanverletzungen. Damit sind fire-and-forget-Continuation-Strukturen an bestehende Gateway-Tasks möglich. Kein zusätzlicher Netzclient, aber mehr als nur eine Ergebnisoberfläche |
| 50 | `System.Runtime.CompilerServices.AsyncTaskMethodBuilder\`1` | compilerbedingt; manuell missbrauchbar für ungewöhnliche Async-Ausführung, aber ohne eigene IO-/Netzfähigkeit |
| 51 | `System.Runtime.CompilerServices.IAsyncStateMachine` | compilerbedingt/passiv |
| 52 | `System.Runtime.CompilerServices.TaskAwaiter\`1` | compilerbedingt/passiv |
| 53 | `System.Runtime.CompilerServices.ConfiguredTaskAwaitable\`1` | compilerbedingt/passiv |
| 54 | `System.Runtime.CompilerServices.ConfiguredTaskAwaitable\`1/ConfiguredTaskAwaiter` | compilerbedingt/passiv |
| 55 | `System.Runtime.CompilerServices.CompilerGeneratedAttribute` | passive Metadaten |
| 56 | `System.Runtime.CompilerServices.NullableAttribute` | passive Metadaten |
| 57 | `System.Runtime.CompilerServices.NullableContextAttribute` | passive Metadaten |
| 58 | `System.Runtime.CompilerServices.IsExternalInit` | passive Metadaten |
| 59 | `System.Diagnostics.DebuggerHiddenAttribute` | passive Metadaten |
| 60 | `System.Diagnostics.DebuggerBrowsableAttribute` | passive Metadaten |
| 61 | `System.Diagnostics.DebuggerBrowsableState` | passiver Enum |
| 62 | `System.Data.IDataReader` | passive Schnittstelle ohne eigene Netzfähigkeit; Implementierung ist externe Vertrauensgrenze. `GetSchemaTable` würde nichtpositives `DataTable` einziehen |
| 63 | `System.Data.IDataRecord` | passive Zeilenwertschnittstelle |
| 64 | `ExcelDataReader.IExcelDataReader` | Workbook-Leseinterface ohne Download-/Connect-/Send-Member; Implementierung bleibt Dependency-Vertrauensgrenze |
| 65 | `ExcelDataReader.ExcelReaderFactory` (member-kontrolliert) | `CreateBinaryReader` liest den übergebenen Stream; keine eigene Datei-/Netzwerköffnung. Bedingte IO-Fassade nur über den Inputstream |
| 66 | `ExcelDataReader.ExcelReaderConfiguration` | passive Konfiguration; `Password` ist nur ein Wert, keine Ressourcenauflösung. `FallbackEncoding` kann eigene Encoding-Implementierung einbringen, die dann eigene gescannte Assemblyhülle ist |
| 67 | `ExcelDataReader.CellError` | passiver Enum |
| 68 | `System.Func\`2` | Delegate-Ausführung, aber statische Methodengruppen tragen sichtbare Methoden-Tokens und werden gescannt. Das geerbte `Method`-Property würde verbotene Reflection-Typen einziehen; kein dynamischer Bypass gefunden |
| 69 | `System.IFormatProvider` | passive Schnittstelle |
| 70 | `System.IntPtr` | sicherheitskritischer Rohadresswert, aber ohne `Marshal`/unsafe keine Speicher- oder Netzfähigkeit. `ToPointer` wird erst bei unsafe relevant; unsafe ist aktuell nicht aktiviert |
| 71 | `System.Linq.IOrderedEnumerable\`1` | passive LINQ-Oberfläche |
| 72 | `System.Nullable\`1` | passiv |
| 73 | `System.ParamArrayAttribute` | passive Metadaten |
| 74 | `System.ReadOnlySpan\`1` | in-memory Sicht; ohne MemoryMarshal/unsafe keine Fremdspeicherfähigkeit |
| 75 | `System.Span\`1` | mutable in-memory Sicht; gleiche unsafe-Grenze |
| 76 | `System.Reflection.MemberInfo` (member-kontrolliert) | nur `get_Name` freigegeben und passiv; Lookup/Invoke bleiben verboten |
| 77 | `System.Runtime.CompilerServices.AsyncStateMachineAttribute` | passive Metadaten |
| 78 | `System.Runtime.CompilerServices.DefaultInterpolatedStringHandler` | compilerbedingte lokale Stringbildung; keine IO-Fähigkeit |
| 79 | `System.Runtime.CompilerServices.RuntimeHelpers` (member-kontrolliert) | `InitializeArray`/`EnsureSufficientExecutionStack` sind niederschwellige Compilerdienste ohne Netzwerk; `InitializeArray` ist runtime-validiert, aber bewusst sensibel |
| 80 | `System.RuntimeFieldHandle` | Tokenwert/passiv, aber sicherheitsrelevantes Compilerartefakt |
| 81 | `System.RuntimeTypeHandle` | Tokenwert/passiv |
| 82 | `System.Text.EncodingProvider` | **bedingt globaler Erweiterungspunkt** in Verbindung mit `Encoding.RegisterProvider`; eigener Provider scannte mit 0 Verletzungen. Keine eingebaute Netzfähigkeit, aber persistente Verhaltensbeeinflussung |
| 83 | `System.Collections.Generic.List\`1/Enumerator` | in-memory Enumeratorstruct |
| 84 | `System.Diagnostics.DebuggerStepThroughAttribute` | passive Metadaten |
| 85 | `Fondslupe.Web.Adapters.IIssuerEgressGateway` | **kontrolliert egressfähig.** Das ist die bewusst erlaubte HTTPS-GET-Fähigkeit. Sie erlaubt dem Adapter fachlich beliebige HTTPS-Ziele innerhalb der Gateway-Policy; die Positivliste kann keine Endpunktintention beweisen |
| 86 | `Fondslupe.Web.Adapters.IssuerEgressResponse` | passiver Antwortwert |

### Audit der 14 member-kontrollierten Typen

Die Memberprüfung vergleicht nur `member.Name` (`AdapterMetadataScan.cs:1089-1106`), nicht die vollständige Signatur. Das ist der zentrale Feingranularitätsbefund. Aktuell fand ich keine freigegebene Überladung mit direkter Netzwerkverbindung, aber mehrere Freigaben sind weiter als ihre Begründung:

| Typ | freigegebene Namen | Audit |
|---|---|---|
| `System.Array` | `Empty`, `Resize` | ausschließlich lokale Arrayoperationen |
| `System.Type` | `GetTypeFromHandle`, `op_Equality`, `op_Inequality` | passive Identität; keine stringbasierte Auflösung |
| `System.Reflection.MemberInfo` | `get_Name` | passiv |
| `System.Uri` | `.ctor`, `get_AbsoluteUri` | alle Konstruktorüberladungen namensgleich freigegeben; Parsing erfolgt ohne Verbindungsaufbau. `file:`-URI erzeugbar, aber kein Dateizugriff dadurch |
| `System.Convert` | `ToHexString` | byte/spanbasiert, lokal |
| `System.TimeProvider` | `.ctor`, `GetUtcNow` | keine Netzzeit, kein Timer |
| `System.IO.MemoryStream` | `.ctor`, `Write`, `ToArray`, `get_Length` | alle Überladungen in-memory |
| `System.Buffers.Binary.BinaryPrimitives` | drei `Read*LittleEndian`-Namen | reine Span-Decodierung |
| `System.Text.Encoding` | `RegisterProvider`, `get_Unicode`, `GetString` | `RegisterProvider` ist prozessglobal mutierend; `GetString` umfasst namensbedingt auch pointerbasierte Überladung bei unsafe |
| `System.Text.CodePagesEncodingProvider` | `get_Instance` | passiv/lokal |
| `System.Globalization.CultureInfo` | `get_InvariantCulture` | passiv |
| `System.Security.Cryptography.SHA256` | `HashData` | umfasst Array/Span **und Stream**; Hashing lokal, Streamauswertung abhängig vom Objekt |
| `System.Runtime.CompilerServices.RuntimeHelpers` | `InitializeArray`, `EnsureSufficientExecutionStack` | kein Netzwerk; niederschwellige Laufzeitprimitive, aber kein direkter Egress |
| `ExcelDataReader.ExcelReaderFactory` | `CreateBinaryReader` | in 3.9 die Stream/Configuration-Fabrik; öffnet selbst keine Datei oder Verbindung |

### Dateizugriff und AK 6.7

`System.IO.File`, `FileStream`, `Path`, `Directory`, Prozess-, Umgebungs- und Konfigurationstypen sind nicht positiv gelistet; meine `File.OpenRead`-Probe wurde erkannt. Dateizugriff ist für AK 6.7 nicht wörtlich gefordert, aber sicherheitsrelevant, weil er Credentials/Netzwerkartefakte lesen oder als Seitenkanal dienen kann. Unter der aktuellen Positivliste ist direkter Dateizugriff nicht freigegeben. `Stream` bleibt dennoch eine abstrakte IO-Fassade; der Schutz beruht darauf, dass keine gefährliche Streamimplementation konstruierbar oder nachweislich in den Adapter gelangt.

## 5. Coverlet-/Scanartefakt-Isolation

Die Isolierung ist im normalen Buildpfad wirksam:

- Nach Debug-Build waren `Fondslupe.Web.dll` und `Fondslupe.Web.adapterscan` byteidentisch.
- Nach Release-Coverage-Lauf waren Testoutput, Scanartefakt und Produktivoutput byteidentisch.
- Eine temporäre Produktivänderung änderte beim nächsten inkrementellen Testproject-Build nachweislich beide Outputs; nach Entfernen kehrte der ursprüngliche Hash zurück.
- Der vollständige Release-Lauf mit `--collect:"XPlat Code Coverage"` endete 325/325 grün; die Coverage-Kontamination ist also im CI-artigen Pfad tatsächlich isoliert.

Restgrenzen:

1. Das Testprojekt prüft zur Laufzeit nur Existenz des Artefakts (`AdapterMetadataScanTests.cs:17-24`), nicht dessen Bytegleichheit oder Frische gegenüber dem erwarteten Compileroutput.
2. Das Copy-Target (`tests/Fondslupe.Tests/Fondslupe.Tests.csproj:39-47`) ist buildzeitbasiert. Bei bewusstem `--no-build` nach nicht eingespielten Produktivänderungen kann wie bei jedem Testbinary ein alter Stand verwendet werden; dagegen sichert das Artefakt nicht ab.
3. Bei einem fehlgeschlagenen Build bleibt zwangsläufig ein älteres Artefakt liegen. Das ist kein Scanfehler im normalen `dotnet test`-Pfad, weil der Buildfehler selbst den Lauf verhindern sollte, aber manuell erzwungene `--no-build`-Läufe sind dann nicht aussagekräftig.

Ich habe keine Stale-Kopie im ordnungsgemäßen inkrementellen Build reproduziert. Die behauptete CI-Coverage-Wirksamkeit ist bestätigt.

## 6. Inventar-Exaktheit

`PositiveInventory_IsExactForLegitimateAdapterHull` ist **nicht manipulationssicher** im geforderten Sinn:

- Er benutzt `InventoryAdapterExternalTypes`, also dieselbe Wurzel- und Hüllenkonstruktion wie der zu prüfende Scan.
- Die generische Root-Evasion erzeugte eine kompilierte direkte `XmlUrlResolver`-Nutzung; dennoch waren alle 22 Scan-Tests einschließlich Exactness grün.
- Der Test vergleicht nur Typinventare. Er prüft keine Wurzelzählung, keine konkrete Ableitungstiefe, keine vollständige CLR-Zuweisbarkeit zur SPI und keine Member-/Signaturinventare.
- Zusätzlich werden die Produktionsvertragstypen `IIssuerEgressGateway`/`IssuerEgressResponse` durch die Test-Probe beobachtet, weil sie aus Sicht der Testassembly extern sind. Das allein beweist nicht zwingend die aktuelle Produktivhüllenform; es ist eine kalibrierte Union aus Produktiv- und Testhülle.

Der Exactness-Test ist nützlich als Diff- und Hygienemechanismus, aber kein unabhängiger Vollständigkeitsbeweis.

## 7. Regressionen und Standardnachweise

| Nachweis | Ergebnis |
|---|---|
| `dotnet test Fondslupe.slnx --nologo` Debug | **325/325 bestanden** |
| `dotnet test Fondslupe.slnx --configuration Release --collect:"XPlat Code Coverage"` | **325/325 bestanden**, Coverage-Artefakt erzeugt |
| gezielte Golden-/OLE-/BIFF-Regressionen (`GoldenFixture...`, `DuplicateWorkbookDirectoryEntry...`, `ExactBiffOffsetFormulaBypassProbe...`) | **3/3 bestanden** |
| Golden-Fixture SHA-256 | `036d526b1f73925b72628a97182151f247bda688e33307feabb7805ac6b9a012`, exakt provenance.json |
| Golden-Fixture xlrd | 1297 x 8, Headerzeile 6, 1290 Positionszeilen; Apple-Zeile `US0378331005`, `037833100`, `Apple Inc`, `3161084`, `1113555061`, `United States`, `USD`, `5.95402` |
| `npm ci` + `npm run test:release` | **33/33 bestanden** |
| PR-Checks | **7/7 pass**: static-quality, build-test, security-scan, package-build, package-smoke, smoke-linux, smoke-windows |
| PR-Zustand | Head `9bb9833...`, `mergeStateStatus=CLEAN`, Draft |
| OLE/BIFF-Runde-4-Proben | weiterhin grün; keine Regression beobachtet |

Ein erster npm-Lauf vor `npm ci` scheiterte im frischen Worktree nur wegen fehlender `node_modules`/fehlendem `ajv`; nach `npm ci` waren alle 33 Tests grün. Das ist kein Produktbefund.

## 8. Residuen unter der Positivlistenarchitektur

1. **Abschließend kritisch:** Generisch instanziierte Basisklassen/Schnittstellen in der SPI-Ableitungskette machen konkrete Adapter für die Wurzelerkennung unsichtbar. Damit ist AK 6.7 nicht bestätigt.
2. Die Wurzelerkennung nimmt abstrakte Klassen als Wurzeln an, obwohl die Behauptung von konkreten Implementationen spricht. Das verschärft die Täuschung: Eine saubere abstrakte Basistypdefinition kann Scanabdeckung vortäuschen.
3. Die Sanktionslogik erbt Berechtigungen an sämtliche handgeschriebenen Nested Types. Exactness fängt nichtpositive externe Typen dort zwar teilweise kompensierend ab, strict scan und Netzbackstop selbst sind dennoch ausgehebelt.
4. Die Memberkontrolle ist namens- statt signaturbasiert. Das ist bei künftigen Überladungen eine Review-Falle und bereits jetzt semantisch weiter als dokumentiert (`SHA256.HashData(Stream)`, `Encoding.GetString(byte*,...)` unter unsafe).
5. `IDisposable`, `Encoding.RegisterProvider` und `Task\`1.ContinueWith` sind kompiliert mit null Verletzungen nutzbar. Sie sind keine eigenen Netzclients, aber keine passive Parsingoberfläche: Gateway-Dispose/DoS, prozessglobaler Encoding-Hook und fire-and-forget-Continuation bleiben zulässig.
6. `System.IO.Stream` ist als IO-Fassade typelevel freigegeben. Der aktuelle Adapterobjektgraph macht daraus keinen nachgewiesenen Netzwerkzugriff, aber die behauptete „in-memory-only“-Eigenschaft ist nicht durch die Freigabe erzwungen.
7. Unsafe/rohe Zeigerarithmetik ist aktuell projektseitig nicht aktiviert; der Scan selbst beweist diese Projekteigenschaft nicht. Die Dokumentation benennt das bereits als Grenze.
8. Der Gateway bleibt bewusst egressfähig und policybegrenzt, aber die Positivliste kann nicht beweisen, dass ein böswilliger Adapter nur Emittentenendpunkte aufruft. Exfiltration über das erlaubte Gateway ist eine Governance-/Policy-Grenze, kein Scanbypass.
9. Externe Implementierungen (BCL, ExcelDataReader) bleiben Vertrauensgrenzen. Das ist dokumentiert und wird durch diesen Befund nicht schlechter, aber auch nicht besser.

## Schluss

Der Positivlistenumbau ist gegenüber der Negativliste ein echter Fortschritt: Die ursprüngliche `XmlUrlResolver`-Fassade, Datei-, Pipe-, WebClient- und Aktivierungsoberflächen werden bei gescannten Typen erkannt, die Coverage-Isolation funktioniert im CI-Pfad, und die Standardregressionen sind grün. Die Sicherheitsbehauptung scheitert jedoch vor der Positivliste: Die Adapterwurzelerkennung verliert konkrete Implementationen bereits bei einer gewöhnlichen generischen Basisklasseninstanziierung. Mein kompilierter XML-Egress-Adapter blieb in der Produktiv-Assembly für sämtliche 22 Metadatentests unsichtbar. Deshalb kann die Positivliste ihre Stärke nicht entfalten; der Exactness-Test erbt dieselbe Blindheit zirkulär. **Urteil: AK 6.7 nicht bestätigt.**

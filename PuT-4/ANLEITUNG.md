# PuT-4 · Virtuelle Steckwerkbank

Die Werkbank simuliert NI myDAQ, miniAdap‑1 und PT First Step V2. Du steckst die Leitungen und setzt die Brücken. Dein LabVIEW-VI sendet die seriellen Befehle, wertet die empfangenen Bytes aus und entscheidet, wann es einen Ausgang setzt.

## Start unter Windows

Die gebaute Anwendung liegt in `PuT-4\Start\PuT4.exe`. Um sie aus einem Klon zu bauen, führe mit dem .NET 10 SDK im Repository-Ordner aus.

```powershell
dotnet publish .\PuT-4\Workbench\Workbench.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=none -o .\PuT-4\Start
.\PuT-4\Start\PuT4.exe
```

Mit **myDAQ / Adapter**, **First Step**, **COM** und **DAQ** springst du zur jeweiligen Ansicht. Beim Wechsel bleibt der erste Anschluss einer begonnenen Leitung gewählt. Für das Nullmodemkabel klickst du im Modus **Verdrahten** auf **PC / RS‑232** und auf den Stecker **X8** am First Step. Die einzelnen RX-, TX- und Massepins stehen für Versuche mit Einzeladern zur Verfügung. T1–T4 sind gedrückt, solange du die Maustaste oder die Leertaste hältst. Mit **Taster arretieren** kannst du für die Einzelarbeit einen Taster per Klick halten.

**Werkbank zurücksetzen** stellt den elektrischen Startzustand wieder her. Die Leitungen und Brücken werden entfernt, die Potis stehen wieder in Mittelstellung, die DAQ-Ausgänge werden gestoppt und First Step wird ausgeschaltet. COM wird getrennt. Profil und Portauswahl bleiben gespeichert.

Unter **DAQ** findest du die Kanalnamen und einen direkten Link zum [Ordner mit den PuT-4-VIs](LabVIEW/). Die generischen Bausteine für AI, AO und DIO verwenden einen lokalen TCP-Endpunkt für die virtuelle DAQ-Hardware. Der PuT‑3-Messassistent verwendet seinen eigenen Endpunkt. Die seriellen LabVIEW-Knoten kommen aus NI-VISA. Ein offener Analogeingang wird in der Werkbank an der betroffenen Klemme markiert. Unter **Letzte serielle Anfrage** steht die Diagnose des zuletzt empfangenen Befehls.

## LabVIEW-Palette installieren

Führe das [Installationsskript](Install-LabVIEW.ps1) aus dem Repository-Ordner aus. Zum Aktualisieren der VIs genügt derselbe Befehl.

~~~powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\PuT-4\Install-LabVIEW.ps1
~~~

Das Skript erkennt eine Standardinstallation von LabVIEW 2026. Für einen anderen LabVIEW-Ordner gib `-LabVIEWRoot` an. Falls Windows den Schreibzugriff verweigert, wiederhole den Aufruf in einer als Administrator gestarteten PowerShell.

Nach dem Neustart von LabVIEW findest du den blauen Knoten **PuT4 Virtual DAQ** im Blockdiagramm unter **Eigene Bibliotheken → Eigene Bibliotheken (Express) → PuT4 → paletteMenu**. Wenn **Eigene Bibliotheken** ausgeblendet ist, klappe die Funktionspalette über den Doppelpfeil auf. Per Doppelklick stellst du Messart, Kanal und die zugehörigen Parameter ein. Wähle **AI Signal erfassen** für die Messung oder **AO Signal erzeugen** für den Funktionsgenerator. Für beide Aufgaben platzierst du den Knoten zweimal und stellst jeden einzeln ein. [NI zum Express VI Creator](https://www.ni.com/docs/en-US/bundle/labview/page/creating-express-vis.html)

Die klassischen PuT‑4‑SubVIs liegen unter **Eigene Bibliotheken → PuT4**.

## COM-Paar und NI-VISA

1. Installiere unter Windows [NI-VISA](https://www.ni.com/en/support/downloads/drivers/download.ni-visa.html) passend zu deinem LabVIEW und einen Treiber für ein lokales COM-Paar. Für private Übungszwecke lässt sich der signierte [HHD-Treiber](https://freevirtualserialports.com/) separat installieren. Windows fordert beim Installieren und bei **Paar erstellen** ggf. Administratorrechte an.
2. Richte zwei freie Ports ein, etwa `COM81` als **LabVIEW** und `COM82` als **Werkbank**. In der HHD-Free-Edition öffnest du über **HHD öffnen** die Portverwaltung, wählst beim Erststart **Weiter mit begrenzten Funktionen** und legst dort eine **lokale Brücke** mit den vorgeschlagenen Portnamen an. Ein eigenes Nummernpaar lässt HHD in der erweiterten Version zu. Anschließend **Ports aktualisieren**, die Portnamen in der Werkbank auswählen und **Verbinden**. **Paar erstellen** verwendet die HHD-Kommandozeile, die eine Lizenz oder aktive Testphase verlangt. Ein mit einem anderen Treiber angelegtes Windows-Paar kannst du ebenfalls auswählen.
3. LabVIEW öffnet ausschließlich den ersten Port, im Beispiel `ASRL81::INSTR`. Die Werkbank belegt den zweiten. In **VISA Configure Serial Port** stellst du die Parameter des aktiven Profils ein. **VISA Flush**, **VISA Write**, **VISA Read** und **VISA Close** verwenden dieselbe VISA-Ressource. Stimmen gewünschte Antwortlänge oder Abschlusszeichen mit dem Profil überein, liest VISA genau den vorgesehenen Rahmen.
4. Zum Entfernen erst LabVIEW und Werkbank vom Paar trennen und die lokale Brücke in HHD löschen. Die Free-Edition unterstützt ein nicht permanentes Paar für nicht kommerzielle Nutzung. Den separat installierten Treiber kannst du über **Einstellungen → Apps → Installierte Apps** deinstallieren. [HHD-Editionen](https://freevirtualserialports.com/features) · [HHD-Brücken](https://hhdsoftwaredocs.online/vspt/configuration-utility/creating-local-bridges.html)

Falls Windows beide Ports meldet und NI-VISA sie nicht findet, prüfe den Geräte-Manager und die Erkennung in NI MAX. Die Kompatibilität hängt vom Treiber ab. Einige virtuelle Paare leiten Bytes auch bei unterschiedlichen UART-Einstellungen weiter. Profilfehler wie Antwortausfall und beschädigte Bytes sind reproduzierbar einstellbar. Elektrische RS-232-Pegel und treiberabhängige Framing- oder Paritätsfehler gehören zu den Grenzen der Simulation. [NI-Hinweise zu virtuellen COM-Ports](https://knowledge.ni.com/KnowledgeArticleDetails?id=kA00Z0000019Le9SAE)

## Profile ändern

Öffne **Profil bearbeiten**. Lade eine Vorlage oder importiere eine JSON-Kopie. **Übernehmen** validiert und speichert sie im lokalen Benutzerprofil, trennt den Geräteport und verwirft die ausstehende Antwort sowie den bisherigen Protokollpuffer. **Verbinden** startet anschließend mit dem aktiven Profil.

| JSON-Feld | Einstellmöglichkeiten |
| --- | --- |
| `serial` | Baudrate, Datenbits, Parität, Stoppbits und Handshake |
| `framing` | Eindeutige Bytefolgen (`token`), feste Anfragelänge (`fixedLength`) oder Abschlussbytes (`terminator`). Optionaler Abstand zwischen Anfragebytes in Millisekunden |
| `rules` | Pro Befehl ASCII oder Hex (`match`, `hex`). `reply: null` lässt den Befehl unbeantwortet |
| `reply` | Dynamische Quellen `adcVolts`, `adcCode`, `button`, `port` oder feste Felder `text`, `hex`. `channel` wählt den ADC- oder Portkanal. Präfix, Trenner, Suffix und Ende in Hex. `digits`, `width`, `pad` und `decimal` steuern die Darstellung numerischer Felder |
| `unknown`, `faults` | Standardantwort oder Stille für unbekannte Anfragen. Reproduzierbarer Antwortausfall, Kürzung, Byteänderung und zusätzliche Verzögerung. Antwortverzögerung und Stückgröße auch pro Regel |

Der Prüfmodus sperrt Editor, Rohbyteansicht und Schaltplan. Leitungen, Jumper und Bedienelemente bleiben bedienbar.

### Stand der Quellen

- [Firmware-2006.json](Profile/Firmware-2006.json) bildet aus der C-Datei ablesbare Befehle und Antwortbytes für `P`, `M`, `D` und `T` ab. `P` gibt erst AN6, dann AN7 zurück. Bei `T` gewinnt die höchste gedrückte und elektrisch durchgeschaltete Tasternummer. Unbekannte Zeichen bleiben stumm. Die mitgelieferte C-Datei enthält den UART-Header `studi.h` nicht. 9600 8N1 ist die Einstellung des Übungsaufbaus. Die C-Literale verwenden LF, während ein Vorlesungsbeispiel für die Gegenstelle CRLF vorsieht.
- [Uebung-WS2526.json](Profile/Uebung-WS2526.json) ist eine vorläufige Übungsvorlage mit `c` und `F`. Antworttext, Trennung und Abschlussbytes sind Annahmen. Die endgültige Anleitung oder ein Mitschnitt kann später als neues Profil abgebildet werden.
- [Uebung-WS2526-hS.json](Profile/Uebung-WS2526-hS.json) lässt sich für die Variante `h` und `S` importieren. Die Schnittstelle arbeitet mit 9600 Baud und 8N1. Sende den jeweiligen Befehl als einzelnes ASCII-Zeichen. `h` liefert `PT First Step V2` mit CRLF (18 Byte). `S` liefert die gemessene Spannung an AN0 und den Tasterwert, etwa `1.250;0` mit CRLF (9 Byte). Das Antwortformat übernimmt die Annahmen des bisherigen Übungsprofils.
- Der Schaltplan **PT First Step V2**, Seite 3, ordnet X2 über J10 dem AN0 zu. J1 verbindet AGND und GND. J12–J15 verbinden P1.2–P1.5 mit den Tasterleitungen oder den externen Pins X5.4, X5.5, X3.2 und X3.3. Die Verbindungstabelle in der alten Versuchsvorlage verwendet abweichende Angaben für J12 und J15. Das Modell folgt den Netzen des Schaltplans. J2 betrifft die Beleuchtung eines optionalen LCD. J11 gehört zum First-Step-Summer und ist vom miniAdap-Summer getrennt.
- Der Schaltplan **miniAdap‑1 V1.0**, Seite 3, verbindet R6 über J4 mit AI0+, AI0− über J2 mit AGND und X3 mit AO1. Am miniAdap folgt der Summer dem Hardwarepfad DIO5 → Q1 mit gesetztem J6. Die Versuchsschwelle ist Aufgabe deines VIs.
- Das First-Step-Modell verwendet nominal 2,5 V Referenz und 10 Bit. Nicht verbundene oder unzulässige Analogsignale liefern eine Diagnose. Die Werkbank simuliert die relevanten Signalwege. Optionales LCD und der separate First-Step-Summer sind in der Schaltplanansicht beschrieben. Der LCD-Beleuchtungszustand ist sichtbar.

**Schaltplan** zeigt die Baugruppen und Netzbezüge. Die Originalseiten lassen sich mit **Schaltplanbild laden** lokal einblenden. Für dauerhafte Anzeige speichere die beiden gerenderten PNG-Seiten unter `%LOCALAPPDATA%\PuT-Simulationen\PuT-4\first-step.png` und `miniadap.png`.

## Tests

Der [Abnahmebericht](TESTBERICHT.md) hält die ausgeführten Prüfungen und den Stand des COM-Tests fest.

```powershell
Start-Process .\PuT-4\Start\PuT4.exe -ArgumentList '--self-test','PuT4-Selbsttest.txt' -Wait
python .\PuT-4\tools\test_visa.py
python .\PuT-4\tools\test_visa.py --pair COM81 COM82
python .\PuT-4\tools\test_visa.py --pair COM81 COM82 --labview
```

Schließe für die Paartests alle Sitzungen auf dem Paar. Der Test startet eine isolierte Gerätegegenstelle und prüft die echte NI-VISA-Bibliothek mit einem binären Telegramm, absichtlichem Timeout, Flush und erneutem Öffnen. `--labview` startet anschließend zweimal ein generisches Prüf-VI mit den originalen NI-VISA-Knoten gegen dieselbe Gegenstelle. Für diesen Zusatztest müssen LabVIEW und LabVIEW MCP zur Verfügung stehen. Die Werkbank selbst benötigt den MCP nicht.

Für den DAQ-Test startest du eine frische Werkbank und LabVIEW mit aktiviertem lokalen VI-Server. `python .\PuT-4\tools\build_vis.py --cli` erzeugt das generische Prüf-VI. `python .\PuT-4\tools\test_labview.py --vi-server-port 48372` führt mit NI LabVIEWCLI den digitalen Schreib-/Lesetest und einen Analogausgabeauftrag aus.

Für einen Neubau des Express-Knotens starte LabVIEW 2026 mit lokalem VI-Server und führe `python .\PuT-4\tools\build_vis.py --express --vi-server-port 48372` aus. Installiere anschließend die erzeugten Bibliotheken mit dem PowerShell-Skript.

Die grafische Vorlage kommt aus [PT First Step V2.blend](Modelle/PT%20First%20Step%20V2.blend). Um das Gerätebild und die anklickbaren Koordinaten gemeinsam neu zu erzeugen, starte Blender mit `-b --python PuT-4/tools/render_first_step.py` aus dem Repository-Ordner.

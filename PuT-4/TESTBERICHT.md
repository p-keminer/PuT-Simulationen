# PuT-4 · Abnahme der Entwicklungsfassung

Windows x64 mit LabVIEW 2026 Q3 (32 Bit) und NI-VISA. Die aktuelle Versuchsanleitung steht noch aus. Die Prüfungen beziehen sich auf die dokumentierte Hardware, die C-Firmware und das vorläufige Übungsprofil.

| ID | Prüfung | Ergebnis |
| --- | --- | --- |
| R1 | PuT-3 Release-Build und Regressionstest | Automatisiert bestanden. 84 Prüfungen. |
| R2 | Neutraler Start, Anordnung der Werkbank bei 900 und 1440 px | Automatisiert bestanden. First-Step-Ansicht, Anschlusswahl, Versorgung, Taster-LED und Rücksetzen live geprüft. Die laufende Werkbank hat COM82 geöffnet. Im neutralen Zustand kam auf COM81 erwartungsgemäß keine Antwort. |
| H1 | R6 über J4, Rückbezug über J2 und AI0 | Automatisiert bestanden, einschließlich offener Brücke. |
| H2 | AO1 → X2 → AN0, Masse, BNC-Schirm und Signalzuordnung | Automatisiert bestanden. |
| H3 | ADC-Grenzfälle von 0 bis 2,5 V, Zwischenwerte und Überbereich | Automatisiert bestanden. |
| H4 | Einzeltaster, offene Brücken, Active LOW und Priorität | Automatisiert bestanden. |
| H5 | DIO5, J6 und miniAdap-Summer | Automatisiert bestanden. Ein Analogwert allein schaltet den Summer nicht ein. |
| S1 | Windows-COM-Paar und serieller Austausch über VISA | Live bestanden. HHD-Testversion, COM81 ↔ COM82. NI-VISA findet beide Ressourcen. Originale LabVIEW-VISA-Knoten haben `*IDN?` zweimal gesendet und `PUT4-VISA-PROBE` mit CRLF empfangen. |
| S2 | `P`, `M`, `D`, `T` und unbekannte Befehle | Automatisiert bestanden am Protokollmodell. |
| S3 | `F` durch `Q` ersetzen, Profil laden | Automatisiert bestanden. |
| S4 | Fragmentierte Hex-Anfragen, Terminator und zwei Anfragen im selben Empfang | Automatisiert bestanden am Protokollmodell. |
| S5 | LF, CRLF, kein Abschluss, rohe Bytes und Formateinstellung | Automatisiert bytegenau bestanden. NI-VISA hat auch live eine binäre Antwort mit NUL und `FF` bytegenau gelesen. |
| S6 | Verzögerung, fragmentierte Antwort und Antwortausfall | Automatisiert bestanden. NI-VISA hat live den Puffer geleert, die Antwort über mehrere Teilübertragungen vollständig erhalten und für eine unbekannte Anfrage einen echten Timeout geliefert. |
| S7 | JSON-Validierung, Roundtrip und COM-Zuordnung | Automatisiert bestanden. Live dieselbe Windows-Brücke in beiden Portzuordnungen geprüft. Serielle Live-Tests verwenden 9600 8N1. |
| U1 | Profilübernahme und Neustart der seriellen Sitzung | Profil live gewechselt und Speicherung geprüft. Der serielle Prüfclient konnte zweimal nacheinander öffnen und schließen. |
| U2 | Prüfmodus und getrennte Rohbyteansicht | Live geprüft. Prüfmodus sperrt Editor, Rohbyteansicht und Schaltplan. |
| D1 | Schaltungsabgleich First Step und miniAdap | Gegen die Originalschaltpläne abgeglichen. Abweichungen und Modellgrenzen stehen in der Anleitung. |
| D2 | Start, Treiber, Bedienung und Deinstallation | Build und Starts geprüft. Einrichtung und Testbefehle sind dokumentiert. |

**Live mit LabVIEW 2026.** Alle sechs DAQ-VIs sind ausführbar. Über NI LabVIEWCLI wurden DIO5 geschrieben und zurückgelesen sowie ein AO1-Auftrag über 1,25 V an die laufende PuT-4-Werkbank gesendet. Der PuT-4-Selbsttest enthält insgesamt 50 Prüfungen, darunter das Stecken des Nullmodemkabels mit zwei Klicks, der Kabelbruch und der Reset des R6-Reglers.

**Nachprüfung nach der Bedienüberarbeitung.** Das Nullmodemkabel wurde am PC und am X8-Stecker in der laufenden Anwendung gesteckt. LabVIEW empfing auf `c` das vorläufige Übungstelegramm. Bei offenem Messeingang und folgender `F`-Anfrage blieb die Antwort aus und die Werkbank zeigte die Diagnose der letzten seriellen Anfrage getrennt vom Verbindungsstatus an. Ein AI0-Auftrag mit offenem Anschluss lieferte weiterhin Status −3, die Werkbank nannte die betroffenen Klemmen. T1 war nach einem Mausklick wieder losgelassen und blieb bei aktivierter Arretierung gedrückt.

**HHD-Einrichtung.** Vor Aktivierung der Testversion verweigerte die HHD-Kommandozeile die Portanlage mit `0x80080066` und wies auf die benötigte Lizenz oder Testphase hin. Nach der Anlage in der HHD-Oberfläche blieben beide Ports auch während der Warnung des eingebetteten Browsers verfügbar. Alle seriellen Prüfungen liefen über diese Ports.

## Änderungen im Repository

- `PuT-4/Workbench` enthält Gerätemodell, Protokoll, COM-Anbindung, Bedienoberfläche und Selbsttest.
- `PuT-4/Profile` enthält die beiden Ausgangsprofile. `PuT-4/LabVIEW` enthält die sechs generischen DAQ-VIs.
- `PuT-4/Modelle` und `tools/render_first_step.py` enthalten die Blender-Szene und den Generator für Gerätebild und Bedienkoordinaten.
- `PuT-4/tools` enthält den VI-Builder und die Windows-Prüfungen für LabVIEW und NI-VISA.
- Beide Werkbänke beziehen ihre gemeinsamen C#-Dateien aus `Gemeinsam/Workbench`. Die Build-Konstante `PUT4` bindet das First Step V2 in die PuT-4-Werkbank ein.

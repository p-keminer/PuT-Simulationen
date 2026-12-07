# PuT-Simulationen

<div align="center">

[![Deutsch](https://img.shields.io/badge/%F0%9F%87%A9%F0%9F%87%AA_Deutsch-24292f?style=for-the-badge)](#deutsch)
[![English](https://img.shields.io/badge/%F0%9F%87%AC%F0%9F%87%A7_English-24292f?style=for-the-badge)](#english)

</div>

## Deutsch

Virtuelle Steckwerkbänke und LabVIEW-VIs für die Praktikumsversuche PuT-3 und PuT-4. Du steckst Leitungen und setzt Jumper am Gerätebild. Messart, Kanal, Abtastrate und Ausgabe stellst du in LabVIEW ein.

- **PuT-3** simuliert NI myDAQ und miniAdap-1 für Signalaufnahme, Signalausgabe und weitere Messaufgaben. [PuT-3-Anleitung](PuT-3/ANLEITUNG.md#deutsch)
- **PuT-4** ergänzt PT First Step V2, serielle Kommunikation über NI-VISA und ein virtuelles COM-Paar sowie editierbare Protokollprofile. [PuT-4-Anleitung](PuT-4/ANLEITUNG.md)

<div align="center">

[![Start](https://img.shields.io/badge/Start-24292f?style=for-the-badge)](#start)
[![Voraussetzungen](https://img.shields.io/badge/Voraussetzungen-24292f?style=for-the-badge)](#voraussetzungen)
[![Struktur](https://img.shields.io/badge/Struktur-24292f?style=for-the-badge)](#struktur)
[![Tests PuT-3](https://img.shields.io/badge/Tests_PuT--3-24292f?style=for-the-badge)](PuT-3/ANLEITUNG.md#tests)
[![Tests PuT-4](https://img.shields.io/badge/Tests_PuT--4-24292f?style=for-the-badge)](PuT-4/ANLEITUNG.md#tests)
[![Lizenz MIT](https://img.shields.io/badge/Lizenz%20MIT-24292f?style=for-the-badge)](#lizenz)

</div>

![Virtuelle Steckwerkbank mit myDAQ, Adapterplatine und Verdrahtungsansicht](PuT-3/Workbench/Assets/vorschau.png)

### Voraussetzungen

| Zweck | Benötigt |
| --- | --- |
| Steckwerkbänke aus dem Klon bauen und testen | Windows x64, PowerShell und [.NET 10 SDK](https://dotnet.microsoft.com/en-us/download/dotnet/10.0). Die jeweils beim Build erzeugte EXE enthält die .NET-Laufzeit. |
| Versuch in LabVIEW durchführen | LabVIEW 2026 mit aktiver Lizenz und die mitgelieferten VIs. Steckwerkbank und LabVIEW laufen auf demselben Rechner. Für die Simulation brauchst du weder ein physisches myDAQ noch NI-DAQmx, ELVISmx oder LabVIEW MCP. |
| Serielle Kommunikation in PuT-4 | NI-VISA und ein virtuelles Windows-COM-Paar. [COM-Paar und NI-VISA einrichten](PuT-4/ANLEITUNG.md#com-paar-und-ni-visa) |
| Native LabVIEW-Tests | Zusätzlich Python 3 (getestet mit 3.12), das [NI LabVIEW Command Line Interface](https://www.ni.com/en/support/downloads/software-products/download.ni-labview-command-line-interface.html) als `LabVIEWCLI` im `PATH` und den lokalen LabVIEW-VI-Server nach Anleitung. |
| Prüf-VIs erzeugen oder VIs weiterentwickeln | [LabVIEW MCP v2.3.2](https://github.com/Zuehlke/labview-mcp/releases/tag/v2.3.2) mit dem mitgelieferten `pylabview`-Backend. Setze `LABVIEW_MCP_EXE` auf deine lokale `LabVIEWMCP.exe`. Das Python-Skript startet den Server selbst. |
| 3D-Modell öffnen oder Gerätegrafik rendern | Optional Blender 5.2. |

Die Anleitungen enthalten die Testbefehle für [PuT-3](PuT-3/ANLEITUNG.md#tests) und [PuT-4](PuT-4/ANLEITUNG.md#tests).

### Start

Führe die Befehle für deinen Versuch im Repository-Ordner unter Windows x64 aus.

#### PuT-3

~~~powershell
dotnet publish .\PuT-3\Workbench\Workbench.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=none -o .\PuT-3\Start
.\PuT-3\Start\PuT3.exe
~~~

In `PuT-3\LabVIEW` liegen **Virtual DAQ Signal erzeugen.vi** und **Virtual DAQ Signal erfassen.vi**. Für dein eigenes Blockdiagramm findest du im Unterordner **Bausteine** die SubVIs zum Einstellen und Ausführen eines Messauftrags.

Nach dem Klonen oder Aktualisieren bindest du **Virtual DAQ** mit dem [Installationsskript](PuT-3/Install-LabVIEW.ps1) in LabVIEW ein. Führe im Repository-Ordner aus und öffne anschließend LabVIEW.

~~~powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\PuT-3\Install-LabVIEW.ps1
~~~

#### PuT-4

~~~powershell
dotnet publish .\PuT-4\Workbench\Workbench.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=none -o .\PuT-4\Start
.\PuT-4\Start\PuT4.exe
~~~

Die Werkbank verwendet die VIs aus `PuT-4\LabVIEW`. Der Express-Knoten **PuT4 Virtual DAQ** enthält den Messassistenten und Funktionsgenerator. [PuT-4-Palette installieren](PuT-4/ANLEITUNG.md#labview-palette-installieren)

### Struktur

| Ordner | Inhalt |
| --- | --- |
| [PuT-3](PuT-3/) | Anleitung, LabVIEW-VIs mit Express-Knoten, Werkbankprojekt und Tests |
| [PuT-4](PuT-4/) | Anleitung, LabVIEW-VIs, Werkbankprojekt, Tests, Kommunikationsprofile und Blender-Modell des PT First Step V2 |
| [Gemeinsam/Workbench](Gemeinsam/Workbench/) | C#-/WPF-Quellen, Schaltungsmodell und Grafiken der gemeinsamen Steckwerkbank |
| [Gemeinsam/Modelle](Gemeinsam/Modelle/) | Blender-Modell von myDAQ und miniAdap-1 |
| [Gemeinsam/tools](Gemeinsam/tools/) | Generator für die DAQ-VIs, LabVIEW-MCP-Client und Render-Skript der Steckwerkbank |

### Lizenz

Die projekteeigenen Inhalte stehen unter der [MIT-Lizenz](LICENSE). Für NI LabVIEW und die externen Werkzeuge gelten deren jeweilige Lizenzbedingungen.

## English

Virtual wiring benches and LabVIEW VIs for the PuT-3 and PuT-4 lab exercises. Wire the connectors and set the jumpers on the bench. Configure measurement type, channel, sample rate and output in LabVIEW.

- **PuT-3** simulates the NI myDAQ and miniAdap-1 for signal acquisition, signal generation and other measurements. [PuT-3 setup guide](PuT-3/ANLEITUNG.md#english)
- **PuT-4** adds the PT First Step V2, serial communication through NI-VISA and a virtual Windows COM pair, and editable protocol profiles. [PuT-4 setup guide in German](PuT-4/ANLEITUNG.md)

<div align="center">

[![Quick start](https://img.shields.io/badge/Quick_start-24292f?style=for-the-badge)](#quick-start)
[![Requirements](https://img.shields.io/badge/Requirements-24292f?style=for-the-badge)](#requirements)
[![Layout](https://img.shields.io/badge/Layout-24292f?style=for-the-badge)](#layout)
[![PuT-3 tests](https://img.shields.io/badge/PuT--3_tests-24292f?style=for-the-badge)](PuT-3/ANLEITUNG.md#verification)
[![PuT-4 tests](https://img.shields.io/badge/PuT--4_tests-24292f?style=for-the-badge)](PuT-4/ANLEITUNG.md#tests)
[![MIT License](https://img.shields.io/badge/MIT%20License-24292f?style=for-the-badge)](#license)
[![Top](https://img.shields.io/badge/Top-24292f?style=for-the-badge)](#put-simulationen)

</div>

### Requirements

| Purpose | Requirements |
| --- | --- |
| Build the wiring benches from a clone and run their self-tests | Windows x64, PowerShell, and the [.NET 10 SDK](https://dotnet.microsoft.com/en-us/download/dotnet/10.0). Each build produces an EXE that bundles the .NET runtime. |
| Work through the exercise in LabVIEW | Licensed LabVIEW 2026 and the included VIs. Run LabVIEW and the wiring bench on the same machine. The simulation needs no physical myDAQ, NI-DAQmx, ELVISmx, or LabVIEW MCP. |
| Use serial communication in PuT-4 | NI-VISA and a virtual Windows COM pair. [COM pair and NI-VISA setup in German](PuT-4/ANLEITUNG.md#com-paar-und-ni-visa) |
| Run native LabVIEW tests | Python 3 (tested with 3.12), the [NI LabVIEW Command Line Interface](https://www.ni.com/en/support/downloads/software-products/download.ni-labview-command-line-interface.html) with `LabVIEWCLI` on your `PATH`, and the local LabVIEW VI Server as described in each guide. |
| Generate test VIs or develop VIs | [LabVIEW MCP v2.3.2](https://github.com/Zuehlke/labview-mcp/releases/tag/v2.3.2) with the bundled `pylabview` backend. Set `LABVIEW_MCP_EXE` to your local `LabVIEWMCP.exe`. The Python script starts the server. |
| Open the 3D model or render the equipment artwork | Optional Blender 5.2. |

See the test commands for [PuT-3](PuT-3/ANLEITUNG.md#verification) and [PuT-4](PuT-4/ANLEITUNG.md#tests).

### Quick start

- **PuT-3.** Run the [PuT-3 build and palette commands](#put-3). Open the sample VIs in `PuT-3\LabVIEW` or use **Virtual DAQ** in your own block diagram.
- **PuT-4.** Run the [PuT-4 build command](#put-4) and [install its LabVIEW palette](PuT-4/ANLEITUNG.md#labview-palette-installieren). Open the sample VIs in `PuT-4\LabVIEW` or use **PuT4 Virtual DAQ** in your own block diagram.

### Layout

| Folder | Contents |
| --- | --- |
| [PuT-3](PuT-3/) | Guide, LabVIEW VIs including the Express VI, workbench project and tests |
| [PuT-4](PuT-4/) | Guide, LabVIEW VIs, workbench project, tests, communication profiles and PT First Step V2 Blender model |
| [Gemeinsam/Workbench](Gemeinsam/Workbench/) | Shared C#/WPF sources, circuit model and workbench artwork |
| [Gemeinsam/Modelle](Gemeinsam/Modelle/) | Blender model of the myDAQ and miniAdap-1 |
| [Gemeinsam/tools](Gemeinsam/tools/) | DAQ VI generator, LabVIEW MCP client and workbench rendering script |

### License

The project's own content is available under the [MIT License](LICENSE). NI LabVIEW and third-party tools are subject to their respective licenses.

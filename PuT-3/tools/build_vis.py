"""Build native VIs through the installed LabVIEW MCP AIXML backend."""
from pathlib import Path
import json
import os
import shutil
import sys

ROOT = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(ROOT.parent / "Gemeinsam/tools"))

import daq_vis as daq
import express_vis as express
from daq_vis import cat, format_value, linked_subvi, subvi
from labview_client import LabviewClient
from vi_graph import Graph

BUILD = ROOT / ".build"
VI_DIR = ROOT / "LabVIEW"
INTERNAL_DIR = VI_DIR / "Intern"
TEST_DIR = BUILD / "native-test"
EXPRESS_BUILD = BUILD / "express-build"
NAMES = daq.DaqNames(
    transport="PuT3 TCP Austausch",
    core="PuT3 DAQ",
    configure="Virtual DAQ Messauftrag einstellen",
    execute="Virtual DAQ Daten lesen und schreiben",
    measure="Virtual DAQ Signal erfassen",
    generate="Virtual DAQ Signal erzeugen",
    cli="PuT3 CLI Messung",
)
EXPRESS = express.ExpressNames("PuT3", "Virtual DAQ", NAMES.core)


def cli_probe():
    g = Graph("PuT3 CLI Probe", "Fuehrt eine skalierbare native Test-Anfrage an die Steckwerkbank aus.")
    p = g.doc
    args = g.control(p, "Inputs", "array{string.String}", "[]", con=11)
    p[-1].set("connection", "recommended")
    result = linked_subvi(g, "PuT3 TCP Austausch", "|Intern|PuT3 TCP Austausch.vi",
        [("Anfrage", g.index(p, args, 0))], ["Antwort", "error out"])
    code = g.fields(p, result["error out"], ["code"])["code"]
    g.indicator(p, "Exit code", "int32", 0, code, con=3)
    g.indicator(p, "Output", "string", "", result["Antwort"], con=2)
    return g


def cli_errors():
    g = Graph("PuT3 CLI Fehlerliste", "Liest den Compile-Zustand anhand eines Dateipfads in der Testinstanz.")
    p = g.doc
    args = g.control(p, "Inputs", "array{string.String}", "[]", con=11)
    p[-1].set("connection", "recommended")
    path = g.one(p, "String To Path", [("string", g.index(p, args, 0))], "path")
    opened = g.node(p, "Open VI Reference", [("vi path", path)], ["vi reference", "error out"])
    diag = g.node(p, "Invoke Node", [("reference", opened["vi reference"]),
        ("error in (no error)", opened["error out"])], ["Errors", "Details", "error out"],
        target="Get Errors", type="{LV.VI}")
    flatten = [g.one(p, "Flatten To XML", [("anything", diag[n])], "xml string") for n in ("Errors", "Details", "error out")]
    code = g.fields(p, opened["error out"], ["code"])["code"]
    g.indicator(p, "Exit code", "int32", 0, code, con=3)
    g.indicator(p, "Output", "string", "", cat(g, *flatten), con=2)
    return g


def cli_generator():
    g = Graph("PuT3 CLI Generator", "Fuehrt den nativen LabVIEW-Funktionsgenerator mit einer bekannten Parametrierung aus.")
    p = g.doc
    args = g.control(p, "Inputs", "array{string.String}", "[]", con=11)
    p[-1].set("connection", "recommended")
    generator = subvi(g, NAMES.generate, [
        ("Physikalischer Kanal", g.index(p, args, 0)),
        ("Signalform", g.constant(p, "uint8{Sinus,Rechteck,Dreieck,Gleichspannung}", 1)),
        ("Frequenz Hz", g.constant(p, "double", 50)),
        ("Amplitude Vss", g.constant(p, "double", 5)),
        ("Offset V", g.constant(p, "double", 2.5)),
        ("Punkte pro Periode", g.constant(p, "int32", 100))],
        ["Status", "error out"])
    code = g.fields(p, generator["error out"], ["code"])["code"]
    g.indicator(p, "Exit code", "int32", 0, code, con=3)
    g.indicator(p, "Output", "string", "", cat(g, g.constant(p, "string", "RESULT|"),
        format_value(g, generator["Status"], "%.;%g")), con=2)
    return g


def cli_panel():
    g = Graph("PuT3 CLI Panel", "Oeffnet eine Pruefdatei in der separaten LabVIEW-Instanz.")
    p = g.doc
    args = g.control(p, "Inputs", "array{string.String}", "[]", con=11)
    p[-1].set("connection", "recommended")
    path = g.one(p, "String To Path", [("string", g.index(p, args, 0))], "path")
    opened = g.node(p, "Open VI Reference", [("vi path", path)], ["vi reference", "error out"])
    panel = g.one(p, "Invoke Node", [("reference", opened["vi reference"]),
        ("error in (no error)", opened["error out"]), ("Activate", g.constant(p, "bool", "true"))],
        "error out", target="FP.Open", type="{LV.VI}")
    info = g.fields(p, panel, ["code", "source"])
    g.indicator(p, "Exit code", "int32", 0, info["code"], con=3)
    g.indicator(p, "Output", "string", "", info["source"], con=2)
    return g


def build(client, graph, folder=VI_DIR):
    daq.compose_vi(client, graph, folder, BUILD)


if __name__ == "__main__":
    os.environ["AIXML2VI_TRY_WIRES"] = "Refnum.TCPNetConn"
    with LabviewClient("PuT3", BUILD) as client:
        if "--probe" in sys.argv:
            print(json.dumps(client.call("lvai_connector_pane"), ensure_ascii=True))
            for name, tool in client.tools.items():
                if any(s in name for s in ("run_vi", "errors", "express", "close_vi")):
                    print(name, json.dumps(tool["inputSchema"], ensure_ascii=True))
        elif "--express" in sys.argv:
            EXPRESS_BUILD.mkdir(parents=True, exist_ok=True)
            for name in ("PuT3 DAQ.vi", "PuT3 TCP Austausch.vi"):
                shutil.copy2(INTERNAL_DIR / name, EXPRESS_BUILD / name)
            express.prepare_express_build(client, EXPRESS, EXPRESS_BUILD, BUILD)
        elif "--express-run" in sys.argv:
            shutil.copytree(VI_DIR, TEST_DIR, dirs_exist_ok=True)
            build(client, express.cli_express_runtime(EXPRESS), TEST_DIR)
        elif "--panel" in sys.argv:
            build(client, cli_panel(), TEST_DIR)
            g = Graph("PuT3 Private Express Steckprobe", "Leeres Blockdiagramm fuer die Express-Konfigurationspruefung.")
            g.indicator(g.doc, "Steckprobe", "bool", "false", g.constant(g.doc, "bool", "true"))
            build(client, g, TEST_DIR)
        else:
            if "--cli" not in sys.argv:
                daq.build_daq_vis(client, NAMES, 48371, VI_DIR, BUILD)
            shutil.copytree(VI_DIR, TEST_DIR, dirs_exist_ok=True)
            for graph in (cli_probe(), cli_errors(), daq.cli_daq(NAMES), cli_generator()):
                build(client, graph, TEST_DIR)

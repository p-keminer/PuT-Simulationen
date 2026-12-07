"""Build the LabVIEW DAQ VIs for the PuT-4 workbench."""
import argparse
from dataclasses import replace
from pathlib import Path
import os
import shutil
import subprocess
import sys
import tempfile

ROOT = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(ROOT.parent / "Gemeinsam/tools"))

import daq_vis as daq
import express_vis as express
from labview_client import LabviewClient

OUTPUT = ROOT / "LabVIEW"
BUILD = ROOT / ".build"
DAQ_PORT = 48375
TEST_DIR = BUILD / "native-test"
NAMES = daq.DaqNames(
    transport="PuT4 TCP Austausch",
    core="PuT4 DAQ",
    configure="PuT4 DAQ Messauftrag einstellen",
    execute="PuT4 DAQ Daten lesen und schreiben",
    measure="PuT4 DAQ Signal erfassen",
    generate="PuT4 DAQ Signal erzeugen",
    cli="PuT4 CLI Messung",
)
EXPRESS_DAQ = replace(NAMES, core="PuT4 Express DAQ", transport="PuT4 Express TCP Austausch")
EXPRESS = express.ExpressNames("PuT4", "PuT4 Virtual DAQ", EXPRESS_DAQ.core)


def build_express(client, server_port):
    folder = Path(tempfile.mkdtemp(prefix="express-", dir=BUILD))
    daq.compose_vi(client, daq.transport(EXPRESS_DAQ, DAQ_PORT), folder, BUILD)
    daq.compose_vi(client, daq.acquire(EXPRESS_DAQ), folder, BUILD)
    express.prepare_express_build(client, EXPRESS, folder, BUILD)

    def run_vi(vi, *args):
        subprocess.run(
            ["LabVIEWCLI", "-OperationName", "RunVI", "-PortNumber", str(server_port),
             "-VIPath", str(folder / (vi + ".vi")), *map(str, args)],
            check=True, timeout=45, creationflags=subprocess.CREATE_NO_WINDOW,
        )

    source = folder / f"{EXPRESS.name}Source.llb"
    config = folder / f"_{EXPRESS.name}Config.llb"
    dialog = f"Configure {EXPRESS.name}.vi"
    help_vi = f"genHelp{EXPRESS.name}.vi"
    run_vi("PuT4 Express Creator", folder / f"{EXPRESS.name} Express Ausfuehrung.vi", folder)
    for member in (dialog, help_vi):
        run_vi("PuT4 Express Bibliotheksdatei speichern", folder / "members" / member, config / member)
    run_vi("PuT4 Express Dialog anordnen", config / dialog)

    target = OUTPUT / "Express"
    target.mkdir(exist_ok=True)
    for path in (source, config, folder / f"{EXPRESS_DAQ.core}.vi", folder / f"{EXPRESS_DAQ.transport}.vi"):
        shutil.copy2(path, target / path.name)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    modes = parser.add_mutually_exclusive_group()
    modes.add_argument("--cli", action="store_true", help="Build the DAQ command-line test VI")
    modes.add_argument("--express", action="store_true", help="Build the native Express libraries with NI LabVIEWCLI")
    modes.add_argument("--express-run", action="store_true", help="Build the Express command-line test VI")
    parser.add_argument("--vi-server-port", type=int, default=48372)
    parser.add_argument("--check", action="store_true", help="Check executable state of standalone VIs")
    args = parser.parse_args()

    os.environ["AIXML2VI_TRY_WIRES"] = "Refnum.TCPNetConn"
    with LabviewClient("PuT4", BUILD) as client:
        if args.express:
            build_express(client, args.vi_server_port)
        elif args.express_run:
            shutil.copytree(OUTPUT / "Express", TEST_DIR / "Express", dirs_exist_ok=True)
            daq.compose_vi(client, express.cli_express_runtime(EXPRESS, "Express"), TEST_DIR, BUILD)
        else:
            daq.build_daq_vis(client, NAMES, DAQ_PORT, OUTPUT, BUILD)
            if args.cli:
                shutil.copytree(OUTPUT, TEST_DIR, dirs_exist_ok=True)
                daq.compose_vi(client, daq.cli_daq(NAMES), TEST_DIR, BUILD)
        if args.check:
            for path in sorted(OUTPUT.rglob("*.vi")):
                state = client.call("lvai_exec_state", viPath=str(path), timeoutSeconds=25)
                if not state.get("ok") or state.get("broken"):
                    raise RuntimeError(f"{path.name}: {state}")
                print(f"Ausführbar: {path.name}")


if __name__ == "__main__":
    main()

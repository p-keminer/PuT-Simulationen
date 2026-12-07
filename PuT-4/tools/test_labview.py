"""Exercise PuT-4 DAQ VIs in an installed LabVIEW using NI LabVIEWCLI."""
import argparse
from pathlib import Path
import re
import subprocess


def exchange(vi, server_port, mode, channel, value="_"):
    result = subprocess.run(
        ["LabVIEWCLI", "-OperationName", "RunVI", "-PortNumber", str(server_port), "-VIPath", str(vi),
         str(mode), "myDAQ1/" + channel, "_", "1000", "1", "10", "0", str(value)],
        capture_output=True, encoding="mbcs", errors="replace", timeout=30,
        creationflags=subprocess.CREATE_NO_WINDOW,
    )
    match = re.search(r"^RESULT\|([^|]+)\|[^|]+\|([^\r\n]*)", result.stdout, re.M)
    if result.returncode or match is None or float(match[1]) != 0:
        raise RuntimeError(f"DAQ {channel}, Modus {mode}\n{result.stdout}\n{result.stderr}")
    return [float(item) for item in match[2].split()]


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--vi-server-port", type=int, default=48372)
    args = parser.parse_args()
    vi = Path(__file__).resolve().parents[1] / ".build/native-test/PuT4 CLI Messung.vi"
    if not vi.is_file():
        parser.error("Erzeuge zuerst das Prüf-VI mit build_vis.py --cli.")
    port = args.vi_server_port
    original = int(exchange(vi, port, 3, "port0")[0])
    try:
        exchange(vi, port, 4, "port0/line5", 1)
        if int(exchange(vi, port, 3, "port0")[0]) != (original | (1 << 5)):
            raise RuntimeError("DIO5 wurde beim Lesen des Ports nicht erkannt.")
        print("PASS LabVIEW → PuT-4: DO5 gesetzt, Port zurückgelesen")
    finally:
        exchange(vi, port, 4, "port0/line5", (original >> 5) & 1)
    try:
        exchange(vi, port, 2, "ao1", 1.25)
        print("PASS LabVIEW → PuT-4: AO1-Auftrag mit 1,25 V ausgeführt")
    finally:
        exchange(vi, port, 2, "ao1", 0)


if __name__ == "__main__":
    main()

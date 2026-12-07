"""Run transport checks through Windows NI-VISA against an isolated PuT-4 fixture."""
import argparse
import ctypes as c
import os
from pathlib import Path
import re
import struct
import subprocess
import sys
import tempfile
import time

U32 = c.c_uint32
P32 = c.POINTER(U32)
# IVI VISA C reference, installed visa.h: attributes, flush masks and timeout status.
TIMEOUT = 0x3FFF001A
BAUD = 0x3FFF0021
DATA_BITS = 0x3FFF0022
PARITY = 0x3FFF0023
STOP_BITS = 0x3FFF0024
FLOW_CONTROL = 0x3FFF0025
TERM_CHAR = 0x3FFF0018
TERM_ENABLED = 0x3FFF0038
END_IN = 0x3FFF00B3
END_OUT = 0x3FFF00B4
TIMEOUT_ERROR = 0xBFFF0015
DISCARD_IO = 64 | 128
ROOT = Path(__file__).resolve().parents[1]


def api():
    dll = "visa64.dll" if struct.calcsize("P") == 8 else "visa32.dll"
    visa = c.WinDLL(str(Path(os.environ["SystemRoot"]) / "System32" / dll))
    types = {
        "viOpenDefaultRM": [P32],
        "viFindRsrc": [U32, c.c_char_p, P32, P32, c.c_char_p],
        "viFindNext": [U32, c.c_char_p],
        "viOpen": [U32, c.c_char_p, U32, U32, P32],
        "viClose": [U32],
        "viSetAttribute": [U32, U32, c.c_size_t],
        "viFlush": [U32, c.c_uint16],
        "viWrite": [U32, c.c_char_p, U32, P32],
        "viRead": [U32, c.c_char_p, U32, P32],
    }
    for name, arguments in types.items():
        fn = getattr(visa, name)
        fn.argtypes = arguments
        fn.restype = c.c_int32
    return visa


def check(status, operation):
    if status < 0:
        raise RuntimeError(f"{operation}: VISA 0x{status & 0xffffffff:08X}")


def resources(visa, rm):
    handle, count = U32(), U32()
    name = c.create_string_buffer(256)
    status = visa.viFindRsrc(rm, b"ASRL?*::INSTR", c.byref(handle), c.byref(count), name)
    if status & 0xffffffff == 0xBFFF0011:  # no matching resource
        return []
    check(status, "viFindRsrc")
    try:
        values = [name.value.decode("ascii")]
        for _ in range(1, count.value):
            check(visa.viFindNext(handle, name), "viFindNext")
            values.append(name.value.decode("ascii"))
        return values
    finally:
        check(visa.viClose(handle), "viClose FindList")


def verify(visa, rm, resource):
    for _ in range(2):
        session = U32()
        check(visa.viOpen(rm, resource, 0, 1500, c.byref(session)), "viOpen")
        try:
            for attr, value in (
                (TIMEOUT, 1250), (BAUD, 9600), (DATA_BITS, 8), (PARITY, 0), (STOP_BITS, 10), (FLOW_CONTROL, 0),
                (TERM_ENABLED, 0), (END_IN, 0), (END_OUT, 0),
            ):
                check(visa.viSetAttribute(session, attr, value), f"viSetAttribute {attr:#x}")
            check(visa.viFlush(session, DISCARD_IO), "viFlush")
            count = U32()
            for part in (b"\xa5", b"\x00"):
                check(visa.viWrite(session, part, len(part), c.byref(count)), "viWrite")
                if count.value != len(part):
                    raise RuntimeError("VISA hat nur einen Teil der Anfrage geschrieben.")
            response = c.create_string_buffer(5)
            check(visa.viRead(session, response, 5, c.byref(count)), "viRead")
            if count.value != 5 or response.raw != b"\x00\x55\xff\r\n":
                raise RuntimeError(f"Unerwartete Antwort: {response.raw.hex()}")
            check(visa.viSetAttribute(session, TIMEOUT, 150), "viSetAttribute timeout")
            check(visa.viWrite(session, b"??", 2, c.byref(count)), "viWrite unknown")
            status = visa.viRead(session, response, 1, c.byref(count))
            if status & 0xffffffff != TIMEOUT_ERROR or count.value != 0:
                raise RuntimeError(f"Unbekannter Befehl: Timeout erwartet, VISA {status}, {count.value} Bytes")
        finally:
            check(visa.viClose(session), "viClose Sitzung")


def verify_labview(resource, folder):
    sys.path.insert(0, str(ROOT.parent / "Gemeinsam/tools"))
    from labview_client import LabviewClient

    xml = folder / "VISA Probe.xml"
    vi = folder / "PuT4 VISA Probe.vi"
    template = (ROOT / "tools/VISA-Probe.xml").read_text(encoding="utf-8")
    xml.write_text(template.replace("@RESOURCE@", resource.decode("ascii")), encoding="utf-8")
    with LabviewClient("PuT4-VISA-LabVIEW", ROOT / ".build") as client:
        composed = client.call("lvai_convert_aixml_to_vi", aiXmlFilePath=str(xml), viPath=str(vi),
                               checkExecutable=False, timeoutSeconds=25)
        if composed.get("errorCode") or not vi.is_file():
            raise RuntimeError(composed.get("errorMessage", composed))
        for _ in range(2):
            result = client.call("lvai_run_vi_and_read_values", viPath=str(vi), timeoutSeconds=15)
            values = result.get("values", {})
            if (not result.get("finished") or values.get("Error", {}).get("literal") != "[false,0,]"
                    or values.get("Response", {}).get("value") != "PUT4-VISA-PROBE\r\n"):
                raise RuntimeError(f"Unerwartetes Ergebnis des nativen Prüf-VIs: {result}")
    print("PASS LabVIEW: originales VISA Configure, Write, Read und Close zweimal ohne Fehler")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--pair", nargs=2, metavar=("LABVIEW_COM", "GERAETE_COM"))
    parser.add_argument("--bench", type=Path, default=ROOT / "Start/PuT4.exe")
    parser.add_argument("--labview", action="store_true", help="Native VISA-Knoten im laufenden LabVIEW mitprüfen")
    args = parser.parse_args()
    if args.labview and not args.pair:
        parser.error("--labview benötigt --pair.")
    visa = api()
    rm = U32()
    check(visa.viOpenDefaultRM(c.byref(rm)), "viOpenDefaultRM")
    try:
        print("NI-VISA ASRL-Ressourcen:", ", ".join(resources(visa, rm)) or "keine")
        if not args.pair:
            return
        client, device = (p.upper() for p in args.pair)
        if client == device or any(not re.fullmatch(r"COM[1-9][0-9]{0,3}", p) for p in (client, device)):
            parser.error("--pair erwartet zwei verschiedene COM-Ports.")
        resource = f"ASRL{client[3:]}::INSTR".encode("ascii")
        with tempfile.TemporaryDirectory(prefix="put4-visa-") as folder:
            marker = Path(folder) / "device"
            device_process = subprocess.Popen([str(args.bench.resolve()), "--visa-test-device", device, str(marker)],
                                              creationflags=subprocess.CREATE_NO_WINDOW)
            try:
                deadline = time.monotonic() + 12
                while time.monotonic() < deadline:
                    if marker.exists():
                        state = marker.read_text(encoding="utf-8")
                        if state == "READY":
                            break
                        if state.startswith("ERROR"):
                            raise RuntimeError(state)
                    if device_process.poll() is not None:
                        raise RuntimeError("Die PuT-4-Prüfgegenstelle wurde beendet.")
                    time.sleep(.1)
                else:
                    raise TimeoutError("COM-Geräteport nicht bereit.")
                verify(visa, rm, resource)
                print("PASS NI-VISA: Open, 9600 8N1, Flush, Write, fragmentierte binäre Antwort, Timeout, Close und erneut öffnen")
                if args.labview:
                    verify_labview(resource, Path(folder))
            finally:
                marker.unlink(missing_ok=True)
                try:
                    device_process.wait(timeout=5)
                except subprocess.TimeoutExpired:
                    device_process.terminate()
                    device_process.wait(timeout=5)
    finally:
        check(visa.viClose(rm), "viClose ResourceManager")


if __name__ == "__main__":
    try:
        main()
    except RuntimeError as error:
        raise SystemExit(str(error)) from None

"""AIXML graphs for the configurable LabVIEW Express DAQ node."""
from dataclasses import dataclass
import json

from daq_vis import (ARRAY, CONFIG, CONFIG_DEFAULT, MEASUREMENT_TYPE, TYPES, WAVEFORM_TYPE,
                     cat, compose_vi, format_value, linked_subvi, signal_buffer)
from vi_graph import Graph, ERROR


@dataclass(frozen=True)
class ExpressNames:
    trial: str
    name: str
    core: str


EXPRESS_MODES = "uint8{Wahl treffen,AI Signal erfassen,AO Werte ausgeben,DI Lesen,DO Schreiben,CTR Frequenz,DMM Widerstand,Ausgänge zurücksetzen,AO Signal erzeugen}"
EXPRESS_CHANNELS = ["", "myDAQ1/ai0", "myDAQ1/ai1", "myDAQ1/ao0", "myDAQ1/ao1", "myDAQ1/port0",
                    *[f"myDAQ1/port0/line{i}" for i in range(8)], "myDAQ1/ctr0", "myDAQ1/dmm"]
CHANNEL_TYPE = "uint8{Kanal waehlen," + ",".join(EXPRESS_CHANNELS[1:]) + "}"
PFI_TYPE = "uint8{PFI waehlen,PFI0,PFI1,PFI2,PFI3}"
EXPRESS_SETTINGS = [
    ("Messart", EXPRESS_MODES, 0), ("Kanal", CHANNEL_TYPE, 0),
    ("Abtastrate Hz", "double", 1000), ("Samples pro Block", "int32", 100),
    ("Spannungsbereich +/- V", "double", 10), ("Kontinuierlich", "bool", "false"),
    ("PFI Klemme", PFI_TYPE, 0), ("Signalform", WAVEFORM_TYPE, 0),
    ("Frequenz Hz", "double", 50), ("Amplitude Vss", "double", 2),
    ("Offset V", "double", 0), ("Punkte pro Periode", "int32", 100),
]
EXPRESS_OUTPUTS = ["Messwert", "Daten", "Signal", "Status", "error out"]
DIALOG_LABELS = {"Messart": "1. Messart", "Kanal": "2. Anschluss"}
DIALOG_HINT = "3. Einstellungen"
# Match the order of the public mode enum. Indexes refer to EXPRESS_CHANNELS.
AI_SETTINGS = ("Abtastrate Hz", "Samples pro Block", "Spannungsbereich +/- V", "Kontinuierlich")
AO_SETTINGS = ("Abtastrate Hz", "Spannungsbereich +/- V", "Kontinuierlich")
DC_SETTINGS = ("Signalform", "Offset V", "Spannungsbereich +/- V")
PERIODIC_SETTINGS = ("Frequenz Hz", "Amplitude Vss", "Punkte pro Periode")
EXPRESS_DIALOG_MODES = [
    ((), (), "Zuerst eine Messart auswählen."),
    ((1, 2), AI_SETTINGS, "Signal für den Graphen oder Daten für die einzelnen Spannungswerte verwenden."),
    ((3, 4), AO_SETTINGS, "Spannungswerte als Array mit Ausgabewerte verbinden."),
    (tuple(range(5, 14)), (), "Messwert liefert 0 oder 1 für eine Leitung, sonst den Portwert 0 bis 255."),
    (tuple(range(5, 14)), (), "Einen Wert an Ausgabewerte anschließen. Leitung 0 oder 1, Port 0 bis 255."),
    ((14,), (), "Signal an PFI1 / DIO1 (GATE) anschließen. Messwert liefert Hz."),
    ((15,), (), "Widerstand an die rote V/Ohm-Buchse und COM anschließen. Messwert liefert Ohm."),
    ((), (), "Stoppt AO0 und AO1 und schaltet alle DIO-Leitungen auf Eingang."),
    ((3, 4), DC_SETTINGS + PERIODIC_SETTINGS, "Der Analogausgang bleibt aktiv, bis er gestoppt oder neu eingestellt wird."),
]
EXPRESS_HELP_INPUT = ("cluster{array{ref{LV.GObject}.reference}.InstanceCtlRefs,"
    "array{ref{LV.Control}}.ConfigDlgCtlRefs,"
    "array{cluster{uint16.Ctl Type,string.Instance Ctl Label,string.Config Dialog Ctl Label}.  }.Control Data,"
    "ref{LV.VI}.viref Instance,array{int32}.Types,ref{LV.VI}.Config DialogVI}")


def express_engine(spec):
    g = Graph(f"{spec.name} Express Ausfuehrung", "Signal erzeugen oder erfassen. Pro Knoten eine Messart und einen Kanal konfigurieren. Messwert gibt z. B. den Widerstand in Ohm aus.")
    p = g.doc
    g.pattern = 4835
    c = {name: g.control(p, name, dtype, value, con=slot)
         for slot, (name, dtype, value) in enumerate(EXPRESS_SETTINGS)}
    external = g.control(p, "Ausgabewerte", ARRAY, "[]", con=12)
    for control in p.findall("Control"):
        control.set("connection", "recommended")
    mode = c["Messart"]
    generate = g.one(p, "Equal?", [("x", mode), ("y", g.constant(p, "uint8", 8))], "x = y?")
    operations = g.array(p, [g.constant(p, MEASUREMENT_TYPE, i) for i in range(len(TYPES))])
    task_mode = g.select(p, generate, g.constant(p, MEASUREMENT_TYPE, 2),
        g.one(p, "Index Array", [("array", operations), ("index", mode)], "element"))
    channels = g.constant(p, "array{string}", "[" + ",".join(EXPRESS_CHANNELS) + "]")
    counter = g.one(p, "Equal?", [("x", mode), ("y", g.constant(p, "uint8", 5))], "x = y?")
    buffer, rate = signal_buffer(g, c["Signalform"], c["Frequenz Hz"], c["Amplitude Vss"],
        c["Offset V"], c["Punkte pro Periode"])
    dc = g.one(p, "Equal?", [("x", c["Signalform"]), ("y", g.constant(p, "uint8", 3))], "x = y?")
    reset = g.one(p, "Equal?", [("x", mode), ("y", g.constant(p, "uint8", 7))], "x = y?")
    channel = g.one(p, "Index Array", [("array", channels), ("index", c["Kanal"])], "element")
    buffer = g.select(p, dc, g.array(p, [c["Offset V"]]), buffer)
    rate = g.select(p, dc, g.constant(p, "double", 1000), rate)
    configuration = g.bundle(p, CONFIG, CONFIG_DEFAULT, {
        "Messart": task_mode,
        "Kanal": g.select(p, reset, g.constant(p, "string", "myDAQ1/port0"), channel),
        "PFI": g.select(p, counter, g.constant(p, "string", "PFI1"), g.constant(p, "string", "")),
        "Rate": g.select(p, generate, rate, c["Abtastrate Hz"]),
        "Bereich": c["Spannungsbereich +/- V"], "Samples": c["Samples pro Block"],
        "Kontinuierlich": g.select(p, generate, g.constant(p, "bool", "true"), c["Kontinuierlich"])})
    result = linked_subvi(g, spec.core, f"|{spec.core}.vi",
        [("Auftrag", configuration), ("Ausgabewerte", g.select(p, generate, buffer, external))],
        ["Daten", "Signal", "Status", "error out"])
    size = g.one(p, "Array Size", [("array", result["Daten"])], "size(s)")
    measured = g.select(p, g.greater_zero(p, size), g.index(p, result["Daten"], 0),
        g.constant(p, "double", "NaN"))
    g.indicator(p, "Messwert", "double", 0, measured, con=20)
    g.indicator(p, "Daten", ARRAY, "[]", result["Daten"], con=21)
    g.indicator(p, "Signal", "doublewaveform", "", result["Signal"], style="graph21703", con=22)
    g.indicator(p, "Status", "double", 0, result["Status"], con=23)
    g.indicator(p, "error out", ERROR, "[false,0,]", result["error out"], con=27)
    return g


def cli_express(spec):
    g = Graph(f"{spec.trial} Express Creator", "Baut die Virtual-DAQ-Quelle und den Konfigurationsdialog mit dem NI Express VI Creator.")
    p = g.doc
    args = g.control(p, "Inputs", "array{string.String}", "[]", con=11)
    p[-1].set("connection", "recommended")
    paths = [g.one(p, "String To Path", [("string", g.index(p, args, i))], "path") for i in (0, 1)]
    links = []
    def wizard(target, inputs, outputs):
        result = g.call(p, target, inputs, outputs)
        uid = p.findall("Call")[-1].get("uid")
        links.append(f'<?lvmcp calllink uid="{uid}" tp="0" path="<project>|ExpressDev.llb|{target}" ?>')
        return result
    name = g.constant(p, "string", spec.name)
    result = wizard("byob_Convert VI to Block.vi", [
        ("selected VI", paths[0]), ("parent directory", paths[1]),
        ("block name", name)], ["block path", "sub-block comment", "error out"])
    names = [name for name, _, _ in EXPRESS_SETTINGS] + ["Ausgabewerte"] + EXPRESS_OUTPUTS
    rule = "uint16{Invalid Wire Rule,Required,Recommended,Optional}"
    terminal_info = ("cluster{array{bool}.Expandable,array{uint16}.Expand Type,array{bool}.Configurable,"
                     "array{uint16}.Config Type,array{" + rule + "}.connection type}")
    count = len(names)
    configured = len(EXPRESS_SETTINGS)
    # Express VI Creator's terminal kinds: input 0, indicator 6, error indicator 16.
    kinds = [0] * (configured + 1) + [6] * (len(EXPRESS_OUTPUTS) - 1) + [16]
    # Kind 1 creates a named configuration constant without an external connector.
    expandable_kinds = [1] * configured + kinds[configured:]
    info = g.constant(p, terminal_info, json.dumps(
        [[True] * count, expandable_kinds, [True] * configured + [False] * (count - configured),
         kinds, [2] * count], separators=(",", ":")).lower())
    terminal_names = g.constant(p, "array{string}", "[" + ",".join(names) + "]")
    controls = wizard("byob_Create Controls & Inds.vi", [
        ("VI path", result["block path"]), ("subVI info", result["sub-block comment"]),
        ("terminal names", terminal_names), ("terminal info", info),
        ("error in (no error)", result["error out"])],
        ["VI Refnum", "terminal info out", "error out"])
    source_closed = g.one(p, "Close Reference", [("reference", controls["VI Refnum"]),
        ("error in (no error)", controls["error out"])], "error out")
    config = wizard("byob_Create Config Page.vi", [
        ("parent directory", paths[1]), ("subVI info", result["sub-block comment"]),
        ("block name", name), ("block path", result["block path"]),
        ("terminal names", terminal_names), ("terminal info", controls["terminal info out"]),
        ("error in (no error)", source_closed)],
        ["config page path", "error out"])
    linked = wizard("byob_Link Block to ConfigPg.vi", [
        ("Block Path", result["block path"]), ("Config Page Path", config["config page path"]),
        ("error in (no error)", config["error out"])], ["link message", "error out"])
    inspected = wizard("byob_Get Config Page Info.vi", [
        ("block path", result["block path"]), ("block name", name),
        ("get minimal? (F)", g.constant(p, "bool", "true")),
        ("error in (no error)", linked["error out"])], ["config page path", "error out"])
    g.suffix = "\n".join(links)
    errors = g.fields(p, inspected["error out"], ["code", "source"])
    code = errors["code"]
    path_text = cat(g, g.one(p, "Path To String", [("path", inspected["config page path"])], "string"),
                    g.constant(p, "string", "\n"), linked["link message"], errors["source"])
    g.indicator(p, "Exit code", "int32", 0, code, con=3)
    g.indicator(p, "Output", "string", "", path_text, con=2)
    return g


def cli_express_runtime(spec, library_folder="Intern"):
    g = Graph(f"{spec.trial} CLI Express Lauf", "Prueft Messung und Signalerzeugung mit der nativen Express-Quelle.")
    p = g.doc
    args = g.control(p, "Inputs", "array{string.String}", "[]", con=11)
    p[-1].set("connection", "recommended")
    def enum_arg(arg, dtype, count):
        index = g.one(p, "Decimal String To Number", [("string", g.index(p, args, arg))], "number")
        values = g.array(p, [g.constant(p, dtype, i) for i in range(count)])
        return g.one(p, "Index Array", [("array", values), ("index", index)], "element")

    target = f"sub{spec.name}.vi"
    result = g.call(p, target, [
        ("Messart", enum_arg(0, EXPRESS_MODES, 9)),
        ("Kanal", enum_arg(1, CHANNEL_TYPE, len(EXPRESS_CHANNELS))),
        ("Signalform", g.constant(p, WAVEFORM_TYPE, 1)),
        ("Frequenz Hz", g.constant(p, "double", 50)),
        ("Amplitude Vss", g.constant(p, "double", 4)),
        ("Offset V", g.constant(p, "double", 2))],
        ["Messwert", "Status", "error out"])
    uid = p.findall("Call")[-1].get("uid")
    g.suffix = f'<?lvmcp calllink uid="{uid}" tp="1" path="|{library_folder}|{spec.name}Source.llb|{target}" ?>'
    code = g.fields(p, result["error out"], ["code"])["code"]
    g.indicator(p, "Exit code", "int32", 0, code, con=3)
    g.indicator(p, "Output", "string", "", cat(g, g.constant(p, "string", "RESULT|"),
        format_value(g, result["Status"], "%.;%g"), g.constant(p, "string", "|"),
        format_value(g, result["Messwert"], "%.;%.8g")), con=2)
    return g


def express_help(spec):
    g = Graph(f"genHelp{spec.name}", "Kontexthilfe fuer den Virtual-DAQ-Knoten.")
    p = g.doc
    g.pattern = 4824
    g.control(p, "Output Cluster", EXPRESS_HELP_INPUT, "[[],[],[],,[],]", con=0)
    p[-1].set("connection", "recommended")
    help_text = g.constant(p, "string", f"{spec.name}\n\nMessart und Kanal im Dialog einstellen. "
        "Messwert gibt z. B. den Widerstand in Ohm aus. Signal und Daten enthalten den erfassten Block. "
        "Ausgabewerte nimmt eigene AO- oder DO-Werte an. Status 0 bedeutet Erfolg.")
    g.indicator(p, "Help Description", "string", "", help_text, con=5)
    return g


def express_dialog(spec):
    g = Graph(f"Configure {spec.name}", "Messart, Anschluss und die zugehörigen Einstellungen des Express-VI.")
    g.pattern = 4806
    p = g.doc

    def indexed(parent, array, index):
        return g.one(parent, "Index Array", [("array", array), ("index", index)], "element")

    def equal(parent, a, b):
        return g.one(parent, "Equal?", [("x", a), ("y", b)], "x = y?")

    def enter(loop, name, value, indexed_input=False):
        tunnel = g.add(loop, "Tunnel", _id="In" + name, inputs="value:" + value)
        if indexed_input:
            tunnel.set("mode", "index")
        result = tunnel.get("uid") + ".value"
        tunnel.set("outputs", "value:" + result)
        return result

    def leave(loop, name, value):
        tunnel = g.add(loop, "Tunnel", _id="Out" + name, inputs="value:" + value)
        result = tunnel.get("uid") + ".value"
        tunnel.set("outputs", "value:" + result)
        return result

    def ni(target, inputs, outputs):
        name = target + ".vi"
        result = g.call(p, name, inputs, outputs)
        uid = p.findall("Call")[-1].get("uid")
        link = f'<?lvmcp calllink uid="{uid}" tp="0" path="<vilib>|express|express shared|{name}" ?>'
        g.suffix = "\n".join(filter(None, (getattr(g, "suffix", ""), link)))
        return result

    host = g.control(p, "subVI", "ref{LV.SubVI}", "", con=0)
    instance = g.control(p, "VI", "ref{LV.VI}", "", con=2)
    parent = g.control(p, "ParentVI", "ref{LV.VI}", "", con=3)
    for c in p.findall("Control"):
        c.set("connection", "recommended")
    chain = g.one(p, "Call Chain", [], "call chain")
    dialog = g.one(p, "Open VI Reference", [("vi path", g.index(p, chain, 0))], "vi reference")
    control_names = [name for name, _, _ in EXPRESS_SETTINGS]
    settings = g.constant(p, "array{cluster{uint16.Ctl Type,string.SourceVI Ctl Label,string.ConfigDiag Ctl Label}}",
        "[" + ",".join(f"[1,{name},{DIALOG_LABELS.get(name, '')}]" for name in control_names) + "]")
    existing = ni("ex_Read Properties", [("Control Data", settings), ("viref Configuration Dialog", dialog),
        ("viref Instance", instance)], ["viref Configuration Dialog out", "Output Cluster"])
    current = existing["viref Configuration Dialog out"]
    refs = g.fields(p, existing["Output Cluster"], ["ConfigDlgCtlRefs"])["ConfigDlgCtlRefs"]
    opened = g.one(p, "Invoke Node", [("reference", current), ("Activate", g.constant(p, "bool", "true"))],
        "error out", target="FP.Open", type="{LV.VI}")

    loop = g.add(p, "Structure", _name="While Loop")
    vi = enter(loop, "Dialog", current)
    ready = enter(loop, "Opened", opened)
    fields = enter(loop, "Controls", refs)
    live = {"Messart", "Kanal", "Signalform"}
    choices = {name: g.control(loop if name in live else p, DIALOG_LABELS.get(name, name), dtype, value)
               for name, dtype, value in EXPRESS_SETTINGS}
    ok = g.control(loop, "OK", "bool", "false", style="latched")
    cancel = g.control(loop, "Cancel", "bool", "false", style="latched")
    mode = choices["Messart"]
    channel = choices["Kanal"]
    dc = equal(loop, choices["Signalform"], g.constant(loop, "uint8", 3))
    generator = equal(loop, mode, g.constant(loop, "uint8", 8))
    dc_selected = g.select(loop, generator, dc, g.constant(loop, "bool", "false"))
    row = g.select(loop, dc_selected, g.constant(loop, "uint8", 9), mode)
    states = EXPRESS_DIALOG_MODES + [(EXPRESS_DIALOG_MODES[8][0], DC_SETTINGS, EXPRESS_DIALOG_MODES[8][2])]

    enabled = lambda v: "true" if v else "false"
    def vector(values):
        return "[" + ",".join(values) + "]"

    rules = []
    for channels, params, _ in states:
        visible = vector(enabled(name == "Messart" or (name == "Kanal" and channels) or name in params) for name in control_names)
        allowed = vector(enabled(index in channels) for index in range(len(EXPRESS_CHANNELS)))
        blocked = vector(str(index) for index in range(1, len(EXPRESS_CHANNELS)) if index not in channels)
        rules.append(vector((visible, allowed, blocked)))
    table = g.constant(loop, "array{cluster{array{bool}.Visible,array{bool}.Allowed,array{uint32}.Blocked}}", vector(rules))
    rule = g.fields(loop, indexed(loop, table, row), ["Visible", "Allowed", "Blocked"])
    valid = g.select(loop, equal(loop, mode, g.constant(loop, "uint8", 7)),
        g.constant(loop, "bool", "true"), indexed(loop, rule["Allowed"], channel))

    options = g.add(loop, "Structure", _name="For Loop", maxin="", maxout="")
    options.set("count", options.get("uid") + ".value")
    ref = enter(options, "Control", fields, True)
    visible = enter(options, "Visible", rule["Visible"], True)
    g.one(options, "Property Node", [("reference", ref), ("Visible", visible)], "error out", type="{LV.Control}", fields="write+Visible")
    enum = g.one(loop, "To More Specific Class", [("reference", g.index(loop, fields, 1)),
        ("target class", g.constant(loop, "ref{LV.Enum}", ""))], "specific class reference")
    g.one(loop, "Property Node", [("reference", enum), ("Disabled Items []", rule["Blocked"])],
        "error out", type="{LV.Enum}", fields="write+Disabled Items []")

    # The native dialog controls remain addressable by label for ex_Read/ex_Reconfigure.
    panel = g.one(loop, "Property Node", [("reference", vi), ("error in (no error)", ready)],
        "Front Panel", type="{LV.VI}", fields="read+Front Panel")
    controls = g.one(loop, "Property Node", [("reference", panel)], "Controls[]", type="{LV.Panel}", fields="read+Controls[]")
    # Find OK along with the other UI objects by name rather than relying on z-order.
    buttons = g.add(loop, "Structure", _name="For Loop", maxin="", maxout="")
    buttons.set("count", buttons.get("uid") + ".value")
    button = enter(buttons, "Control", controls, True)
    text_label = g.one(buttons, "Property Node", [("reference", button)], "Label.Text", type="{LV.Control}", fields="read+Label.Text")
    is_ok = equal(buttons, text_label, g.constant(buttons, "string", "OK"))
    case = g.add(buttons, "Structure", _name="Case Structure", selectin=is_ok)
    for n, value in (("In1", button), ("In2", enter(buttons, "Valid", valid))):
        g.add(case, "Tunnel", _id=n, inputs="value:" + value)
    g.add(case, "CaseFrame", selector="False", selectout="")
    selected = g.add(case, "CaseFrame", selector="True", selectout="")
    params = []
    for n in ("In1", "In2"):
        tunnel = g.add(selected, "Tunnel", _id=n)
        params.append(tunnel.get("uid") + ".value")
        tunnel.set("outputs", "value:" + params[-1])
    disabled = g.select(selected, params[1], g.constant(selected, "uint8", 0), g.constant(selected, "uint8", 2))
    g.one(selected, "Property Node", [("reference", params[0]), ("Disabled", disabled)], "error out", type="{LV.Control}", fields="write+Disabled")

    hints = g.array(loop, [g.constant(loop, "string", hint) for _, _, hint in states])
    g.indicator(loop, DIALOG_HINT, "string", "", indexed(loop, hints, row))
    accepted = g.select(loop, valid, ok, g.constant(loop, "bool", "false"))
    panel_open = g.one(loop, "Property Node", [("reference", vi), ("error in (no error)", ready)],
        "Front Panel Window:Open", type="{LV.VI}", fields="read+Front Panel Window\\3AOpen")
    stop = g.select(loop, panel_open, g.select(loop, cancel, g.constant(loop, "bool", "true"), accepted), g.constant(loop, "bool", "true"))
    g.node(loop, "Wait (ms)", [("milliseconds to wait", g.constant(loop, "uint32", 100))], [])
    g.add(loop, "Condition", value="stop", inputs="value:" + stop)
    finished = leave(loop, "Accepted", accepted)
    terminals = g.constant(p, "array{string}", "[Ausgabewerte," + ",".join(EXPRESS_OUTPUTS) + "]")
    ni("ex_Reconfigure", [("VI refnum", instance), ("Parent VI refnum", parent), ("subVI refnum", host),
        ("Data Valid", finished), ("Inputs/Outputs to Grow", terminals), ("Props Cluster", existing["Output Cluster"])], [])
    g.indicator(p, "Data Valid", "bool", "false", finished, con=1)
    return g


def cli_copy_express_member(spec):
    g = Graph(f"{spec.trial} Express Bibliotheksdatei speichern", "Speichert ein Express-Hilfs-VI in seiner LabVIEW-Bibliothek.")
    p = g.doc
    args = g.control(p, "Inputs", "array{string.String}", "[]", con=11)
    p[-1].set("connection", "recommended")
    source, destination = [g.one(p, "String To Path", [("string", g.index(p, args, index))], "path") for index in (0, 1)]
    opened = g.node(p, "Open VI Reference", [("vi path", source)], ["vi reference", "error out"])
    saved = g.one(p, "Invoke Node", [("reference", opened["vi reference"]),
        ("error in (no error)", opened["error out"]), ("Path to saved file", destination),
        ("Save a Copy", g.constant(p, "bool", "true"))], "error out", target="Save.Instrument", type="{LV.VI}")
    closed = g.one(p, "Close Reference", [("reference", opened["vi reference"]), ("error in (no error)", saved)], "error out")
    result = g.fields(p, closed, ["code", "source"])
    g.indicator(p, "Exit code", "int32", 0, result["code"], con=3)
    g.indicator(p, "Output", "string", "", result["source"], con=2)
    return g


def cli_express_layout(spec):
    g = Graph(f"{spec.trial} Express Dialog anordnen", "Ordnet die von LabVIEW erzeugten Dialogfelder in zwei Spalten an.")
    p = g.doc
    args = g.control(p, "Inputs", "array{string.String}", "[]", con=11)
    p[-1].set("connection", "recommended")
    path = g.one(p, "String To Path", [("string", g.index(p, args, 0))], "path")
    opened = g.node(p, "Open VI Reference", [("vi path", path)], ["vi reference", "error out"])
    vi = opened["vi reference"]
    panel = g.node(p, "Property Node", [("reference", vi), ("error in (no error)", opened["error out"])],
        ["Front Panel", "error out"], type="{LV.VI}", fields="read+Front Panel")
    objects = g.node(p, "Property Node", [("reference", panel["Front Panel"]),
        ("error in (no error)", panel["error out"])], ["Controls[]", "Decorations[]", "error out"],
        type="{LV.Panel}", fields="read+Controls[],read+Decorations[]")
    names = [DIALOG_LABELS.get(name, name) for name, _, _ in EXPRESS_SETTINGS] + ["OK", "Cancel", DIALOG_HINT]
    coords = [(36, 42), (325, 42), (36, 171), (260, 171), (36, 227), (260, 227),
              (36, 171), (36, 171), (260, 171), (425, 171), (260, 227), (425, 227),
              (385, 336), (487, 336), (36, 101)]
    labels = g.constant(p, "array{string}", "[" + ",".join(names) + "]")
    positions = g.constant(p, "array{cluster{int32.Left,int32.Top}}",
        "[" + ",".join(f"[{x},{y}]" for x, y in coords) + "]")
    enum_indices = g.constant(p, "array{int32}", "[0,1,6,7]")

    def edit_objects(items, error, edit):
        loop = g.add(p, "Structure", _name="For Loop", maxin="", maxout="")
        loop.set("count", loop.get("uid") + ".value")

        def enter(net, indexed=False):
            tunnel = g.add(loop, "Tunnel", _id="In" + str(len(loop)), inputs="value:" + net)
            if indexed:
                tunnel.set("mode", "index")
            inside = tunnel.get("uid") + ".value"
            tunnel.set("outputs", "value:" + inside)
            return inside

        item = enter(items, indexed=True)
        state = g.add(loop, "ShiftReg")
        left = g.add(state, "Left", inputs="value:" + error)
        error_in = left.get("uid") + ".value"
        left.set("outputs", "value:" + error_in)
        last = edit(loop, item, error_in, enter)
        right = g.add(state, "Right", inputs="value:" + last)
        error_out = right.get("uid") + ".value"
        right.set("outputs", "value:" + error_out)
        return error_out

    def place_control(loop, ref, error, enter):
        label = g.node(loop, "Property Node", [("reference", ref), ("error in (no error)", error)],
            ["Label.Text", "error out"], type="{LV.Control}", fields="read+Label.Text")
        index = g.one(loop, "Search 1D Array", [("1D array", enter(labels)),
            ("element", label["Label.Text"])], "index of element")
        visible = g.one(loop, "Greater Or Equal?", [("x", index), ("y", g.constant(loop, "int32", 0))], "x >= y?")
        position = g.one(loop, "Index Array", [("array", enter(positions)), ("index", index)], "element")
        placed = g.one(loop, "Property Node", [("reference", ref), ("error in (no error)", label["error out"]),
            ("Position", position), ("Visible", visible)], "error out",
            type="{LV.Control}", fields="write+Position,write+Visible")
        enum_index = g.one(loop, "Search 1D Array", [("1D array", enter(enum_indices)), ("element", index)], "index of element")
        is_enum = g.one(loop, "Greater Or Equal?", [("x", enum_index), ("y", g.constant(loop, "int32", 0))], "x >= y?")
        hint_index = g.constant(loop, "int32", len(names) - 1)
        type_index = g.select(loop, is_enum, g.constant(loop, "int32", 1),
            g.select(loop, g.one(loop, "Equal?", [("x", index), ("y", hint_index)], "x = y?"),
                g.constant(loop, "int32", 2), g.constant(loop, "int32", 0)))
        case = g.add(loop, "Structure", _name="Case Structure", selectin=type_index)
        for key, net in [("In1", ref), ("In2", placed)]:
            g.add(case, "Tunnel", _id=key, inputs="value:" + net)
        for selector in ("0, Default", "1", "2"):
            frame = g.add(case, "CaseFrame", selector=selector, selectout="")
            ref_tunnel = g.add(frame, "Tunnel", _id="In1")
            err_tunnel = g.add(frame, "Tunnel", _id="In2")
            err_in = err_tunnel.get("uid") + ".value"
            err_tunnel.set("outputs", "value:" + err_in)
            err_out = err_in
            if selector in ("1", "2"):
                control_ref = ref_tunnel.get("uid") + ".value"
                ref_tunnel.set("outputs", "value:" + control_ref)
                cls, prop, width = ("LV.Enum", "Named Numeric Size", 205) if selector == "1" else ("LV.String", "Size", 525)
                converted = g.node(frame, "To More Specific Class", [("reference", control_ref), ("error in", err_in),
                    ("target class", g.constant(frame, f"ref{{{cls}}}", ""))], ["specific class reference", "error out"])
                specific = converted["specific class reference"]
                size = g.node(frame, "Property Node", [("reference", specific), ("error in (no error)", converted["error out"])],
                    [prop, "error out"], type=f"{{{cls}}}", fields=f"read+{prop}")
                wider = g.one(frame, "Bundle By Name", [("input cluster", size[prop]),
                    ("Width", g.constant(frame, "int32", width))], "output cluster", fields="Width")
                err_out = g.one(frame, "Property Node", [("reference", specific), ("error in (no error)", size["error out"]),
                    (prop, wider)], "error out", type=f"{{{cls}}}", fields=f"write+{prop}")
            g.add(frame, "Tunnel", _id="Out1", inputs="value:" + err_out)
        result = g.add(case, "Tunnel", _id="Out1")
        net = result.get("uid") + ".value"
        result.set("outputs", "value:" + net)
        return net

    def hide_decoration(loop, ref, error, enter):
        return g.one(loop, "Property Node", [("reference", ref), ("error in (no error)", error),
            ("Visible", g.constant(loop, "bool", "false"))], "error out", type="{LV.Decoration}", fields="write+Visible")

    controls = edit_objects(objects["Controls[]"], objects["error out"], place_control)
    decorations = edit_objects(objects["Decorations[]"], controls, hide_decoration)
    bounds = g.constant(p, "cluster{int32.Left,int32.Top,int32.Right,int32.Bottom}", "[130,130,721,516]")
    origin = g.constant(p, "cluster{int32.X,int32.Y}", "[0,0]")
    sized = g.one(p, "Property Node", [("reference", vi), ("error in (no error)", decorations),
        ("Front Panel Window:Panel Bounds", bounds), ("Front Panel Window:Origin", origin)],
        "error out", type="{LV.VI}", fields="write+Front Panel Window\\3APanel Bounds,write+Front Panel Window\\3AOrigin")
    saved = g.one(p, "Invoke Node", [("reference", vi), ("error in (no error)", sized)], "error out",
        target="Save.Instrument", type="{LV.VI}")
    closed = g.one(p, "Close Reference", [("reference", vi), ("error in (no error)", saved)], "error out")
    result = g.fields(p, closed, ["code", "source"])
    g.indicator(p, "Exit code", "int32", 0, result["code"], con=3)
    g.indicator(p, "Output", "string", "", result["source"], con=2)
    return g


def prepare_express_build(client, spec, folder, build_dir):
    for graph, target in (
        (express_engine(spec), folder),
        (cli_express(spec), folder),
        (cli_express_layout(spec), folder),
        (express_dialog(spec), folder / "members"),
        (express_help(spec), folder / "members"),
        (cli_copy_express_member(spec), folder),
    ):
        compose_vi(client, graph, target, build_dir)

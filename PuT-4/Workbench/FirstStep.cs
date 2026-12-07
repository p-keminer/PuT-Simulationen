namespace PuT3;

internal sealed partial class Bench
{
    public FirstStep FirstStep { get; } = new();

    public bool AdapterBuzzer(Circuit circuit) => Powered && Adapter && Jumpers[5] != 0 &&
        Digital[5] == true && circuit.Value("DIO5") - circuit.Value("DGND") >= MyDaqLimits.DigitalHighMin;

    public void ResetPractice()
    {
        FirstStep.Reset();
        Cables.Clear();
        Array.Clear(Jumpers);
        Array.Clear(Buttons);
        Array.Fill(Pots, .5);
        Resistance = 1000;
        Usb = Adapter = true;
        ResetProtection(Clock.Elapsed.TotalSeconds);
    }
}

internal sealed record Reading(int Code, double Volts);

internal sealed class FirstStep
{
    public const double Reference = 2.5;
    public const string AnalogGround = "PT AGND";
    public const string Ground = "PT GND";
    public const string Supply = "PT VCC";
    public const string Bnc = "PT X2 BNC";
    public const string PcSerial = "PC RS-232";
    public const string DeviceSerial = "PT X8 RS-232";
    public static readonly (string From, string To)[] NullModemSignals =
        [("PC RX", "PT TX"), ("PC TX", "PT RX"), ("PC GND", Ground)];
    private static readonly string[] SerialPins =
        ["PC RS-232 Pin 2 (RX)", "PC RS-232 Pin 3 (TX)", "PC RS-232 Pin 5 (GND)", "PT X8.2 RXD", "PT X8.3 TXD", "PT X8.5 GND"];
    public static readonly string[] External = ["PT X5.1", "PT X5.3", "PT X5.4", "PT X5.5", "PT X3.2", "PT X3.3"];
    public static readonly Socket[] Sockets =
    [
        new(Bnc, "PT X2 innen", AnalogGround), new("PT J1.1 AGND", AnalogGround),
        new(PcSerial, PcSerial), new(DeviceSerial, DeviceSerial),
        new("PT X3.4 GND", Ground), new("PT X3.1 +5 V", Supply), new("PC RS-232 Pin 2 (RX)", "PC RX"),
        new("PC RS-232 Pin 3 (TX)", "PC TX"), new("PC RS-232 Pin 5 (GND)", "PC GND"),
        new("PT X8.2 RXD", "PT RX"), new("PT X8.3 TXD", "PT TX"), new("PT X8.5 GND", Ground),
        .. External.Select(pin => new Socket(pin, pin)),
        .. Enumerable.Range(0, 8).Select(i => new Socket($"PT J/P1.{i}", Pin(i))),
        .. Enumerable.Range(0, 5).Select(i => new Socket($"PT intern {i}", Local(i)))
    ];

    public static bool IsSerialConnector(Socket socket) => socket.Id is PcSerial or DeviceSerial;
    public static bool IsSerialPin(Socket socket) => SerialPins.Contains(socket.Id);
    public static bool IsNullModem(Socket a, Socket b) => IsSerialConnector(a) && IsSerialConnector(b) && a.Id != b.Id;

    public bool Power { get; private set; }
    public bool[] Buttons { get; } = new bool[4];
    public bool GroundBridge { get; set; }
    public bool Backlight { get; set; }
    public int[] Jumpers { get; } = new int[6]; // 0 offen, 1 = 1–2, 2 = 2–3
    public double[] Pots { get; } = [.5, .5];
    public bool Ready => Power && Clock.Elapsed.TotalMilliseconds >= 2000;
    private readonly System.Diagnostics.Stopwatch Clock = new();

    public void SetPower(bool value)
    {
        Power = value;
        if (value) Clock.Restart();
        else Clock.Reset();
    }

    public void Reset()
    {
        SetPower(false);
        GroundBridge = Backlight = false;
        Array.Clear(Jumpers);
        Array.Clear(Buttons);
        Array.Fill(Pots, .5);
    }

    private static string Pin(int channel) => $"PT P1.{channel}";
    private static string Local(int index) => $"PT lokal {index}";

    public IEnumerable<(string, string)> InternalWires()
    {
        if (GroundBridge) yield return (AnalogGround, Ground);
        for (int i = 0; i < Jumpers.Length; i++)
        {
            if (Jumpers[i] == 1) yield return (Pin(i), i == 0 ? "PT X2 innen" : Local(i - 1));
            if (Jumpers[i] == 2) yield return (Pin(i), External[i]);
        }
        for (int i = 0; i < Buttons.Length; i++)
            if (Buttons[i]) yield return (Local(i + 1), Ground);
    }

    public void AddComponents(List<Edge> edges, List<Source> sources)
    {
        if (!Power) return;
        sources.Add(new(Supply, Ground, 5, 1, .1, 0));
        for (int i = 0; i < 5; i++) edges.Add(new(Supply, Local(i), 10_000));
        // The firmware configures AN0/6/7 as analog. The other P1 pins retain a weak pull-up.
        for (int i = 1; i <= 5; i++) edges.Add(new(Supply, Pin(i), 100_000));
        for (int i = 0; i < 2; i++)
        {
            double lower = Math.Max(.01, Pots[i] * 10_000);
            edges.Add(new(Supply, Pin(i + 6), 20_000 - lower));
            edges.Add(new(AnalogGround, Pin(i + 6), lower));
        }
    }

    public Reading? ReadAdc(Circuit circuit, int channel, out string? fault)
    {
        fault = !Power ? "First Step ausgeschaltet." : channel == 0 && Jumpers[0] == 0 ?
            "AN0 ist offen (J10)." : !circuit.SharesNode(AnalogGround, Ground) ?
            "AGND und GND haben keinen gemeinsamen Bezug." : !circuit.Driven(Pin(channel)) ?
            $"AN{channel} hat keine Signalquelle." : null;
        if (fault is null && channel == 0 && !circuit.SharesNode(AnalogGround, "AGND") &&
            (circuit.SharesNode(Pin(channel), "AO0") || circuit.SharesNode(Pin(channel), "AO1")))
            fault = "Der gemeinsame Bezug zum Analogausgang fehlt. BNC-Schirm und Masse prüfen.";
        if (fault != null) return null;
        double volts = circuit.Value(Pin(channel)) - circuit.Value(AnalogGround);
        if (volts is < -.000001 or > Reference + .000001)
        {
            fault = $"AN{channel} liegt mit {volts:0.###} V außerhalb von 0–2,5 V.";
            return null;
        }
        int code = Math.Clamp((int)Math.Floor(volts * 1024 / Reference + 1e-8), 0, 1023);
        return new(code, code * Reference / 1024);
    }

    public int? ReadPort(Circuit circuit, int pin)
    {
        double voltage = circuit.Value(Pin(pin)) - circuit.Value(Ground);
        return LogicLevel(voltage);
    }

    public static int? LogicLevel(double voltage) => voltage switch
    {
        >= -.000001 and <= .8 => 0,
        >= 2 and <= 5.001 => 1,
        _ => null
    };

    public int? PressedButton(Circuit circuit)
    {
        int result = 0;
        for (int i = 1; i <= 4; i++)
        {
            int? state = ReadPort(circuit, i + 1);
            if (state == null) return null;
            if (state == 0) result = i;
        }
        return result;
    }

    public static bool SerialWired(Circuit circuit) =>
        circuit.SharesNode("PC RX", "PT TX") && circuit.SharesNode("PC TX", "PT RX") &&
        circuit.SharesNode("PC GND", Ground) && !circuit.SharesNode("PT RX", "PT TX") &&
        !circuit.SharesNode("PT RX", Ground) && !circuit.SharesNode("PT TX", Ground);
}

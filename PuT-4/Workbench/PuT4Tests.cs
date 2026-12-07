using System.IO;
using System.Net.Sockets;
using System.Text;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace PuT3;

internal static class PuT4Tests
{
    private const string Exercise = "Uebung-WS2526";
    private const string Firmware = "Firmware-2006";

    public static string Run(Bench model, string? screenshot)
    {
        var report = new List<string>();
        void Check(string label, bool pass)
        {
            if (!pass) throw new InvalidOperationException(string.Join(Environment.NewLine, report) + "\nFAIL " + label);
            report.Add("PASS " + label);
        }

        using var daq = new DaqServer(model, 0);
        daq.Start();
        Check("R2 Neutraler Start", !model.FirstStep.Power && model.Cables.Count == 0 &&
            model.Jumpers.All(x => x == 0) && model.FirstStep.Jumpers.All(x => x == 0));
        var window = new WorkbenchWindow(model, daq);
        var content = (FrameworkElement)window.Content;
        foreach (int width in new[] { 900, 1440 })
        {
            window.Width = width;
            window.Height = 900;
            window.Measure(new Size(width, 900));
            window.Arrange(new Rect(0, 0, width, 900));
            content.Measure(new Size(width, 900));
            content.Arrange(new Rect(0, 0, width, 900));
            content.UpdateLayout();
            window.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.Render);
            Check($"R2 WPF-Layout {width} px", content.ActualHeight == 900);
        }
        if (screenshot is not null)
        {
            var image = new RenderTargetBitmap(1440, 900, 96, 96, PixelFormats.Pbgra32);
            image.Render(content);
            var png = new PngBitmapEncoder();
            png.Frames.Add(BitmapFrame.Create(image));
            using var file = File.Create(screenshot);
            png.Save(file);
        }
        Button FindButton(string name) => Descendants(content).OfType<Button>().Single(button =>
            AutomationProperties.GetName(button) == name || button.Content as string == name);
        void Click(string name) => FindButton(name).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Click(FirstStep.PcSerial + " · Nullmodemkabel");
        Click(FirstStep.DeviceSerial + " · Nullmodemkabel");
        Check("Kabel mit zwei Klicks · eine Leitung für drei Signale", model.Cables.Count == 1 &&
            FirstStep.SerialWired(model.Observe(model.Clock.Elapsed.TotalSeconds)));
        model.Cables[0] = model.Cables[0] with { Fault = CableFault.Open };
        Check("Nullmodem-Kabelbruch unterbricht die Verbindung", !FirstStep.SerialWired(model.Observe(model.Clock.Elapsed.TotalSeconds)));
        var pot = Descendants(content).OfType<Slider>().Single(item => AutomationProperties.GetName(item) == "Potentiometer R6");
        pot.Value = .55;
        model.Usb = model.Adapter = false;
        model.FirstStep.SetPower(true);
        Click("Werkbank zurücksetzen");
        Check("Reset von Werkbank und R6-Regler", model is { Usb: true, Adapter: true } &&
            !model.FirstStep.Power && model.Cables.Count == 0 && model.Pots[0] == .5 && pot.Value == .5);
        window.Close();
        using (var client = new TcpClient("127.0.0.1", daq.BoundPort))
        using (var stream = client.GetStream())
        {
            stream.ReadTimeout = 2000;
            stream.Write("PING\n"u8);
            var header = new byte[8];
            stream.ReadExactly(header);
            var bytes = new byte[int.Parse(Encoding.ASCII.GetString(header))];
            stream.ReadExactly(bytes);
            Check("DAQ über TCP", Encoding.ASCII.GetString(bytes) == "0\t1");
        }

        double[] Ai() => daq.Execute("AI|myDAQ1/ai0||1000|1|10|0|");
        void Ao(double volts) => Check($"DAQ AO1 {volts} V",
            daq.Execute(FormattableString.Invariant($"AO|myDAQ1/ao1||1000|1|10|0|{volts}"))[0] == 0);
        double Now() => model.Clock.Elapsed.TotalSeconds;
        Circuit Observe() => model.Observe(Now());
        Reading? Adc(int n = 0) => model.FirstStep.ReadAdc(Observe(), n, out _);
        var pt = model.FirstStep;
        model.Jumpers[1] = 1;
        model.Pots[0] = .8;
        Check("H1 R6 getrennt", Ai()[0] == -3);
        model.Jumpers[3] = 2;
        Check("H1 R6 über J4 an AI0", Ai() is [0, var volts] && volts is > 5.9 and < 6.1);
        Ao(1.25);
        pt.SetPower(true);
        Check("H2 Unverdrahteter AN0 ungültig", Adc() == null);
        model.Connect("X3 AO1", FirstStep.Bnc);
        pt.Jumpers[0] = 1;
        Check("H2 J1 offen", Adc() == null);
        pt.GroundBridge = true;
        Check("H2 AO1 → AN0", Adc() is { Code: 512 });
        model.Cables[0] = model.Cables[0] with { Fault = CableFault.ScreenOpen };
        Check("H2 BNC-Schirm offen", Adc() == null);
        model.Cables[0] = model.Cables[0] with { Fault = CableFault.Intact };
        pt.Jumpers[0] = 2;
        Check("H2 Falsche Signalzuordnung", Adc() == null);
        pt.Jumpers[0] = 1;
        foreach (var (voltsIn, code) in new[] { (0.0, 0), (.707, 289), (1.25, 512), (2.5, 1023) })
        {
            Ao(voltsIn);
            Check($"H3 {voltsIn} V: Code {code}", Adc() is { } value && value.Code == code && value.Volts == code * 2.5 / 1024);
        }
        Ao(4);
        Check("H3 Überbereich ist ungültig", Adc() == null);
        Ao(1.25);
        Check("H4 Kein Taster", pt.PressedButton(Observe()) == 0);
        for (int i = 0; i < 4; i++)
        {
            pt.Buttons[i] = true;
            Check($"H4 T{i + 1} offen", pt.PressedButton(Observe()) == 0);
            pt.Jumpers[i + 2] = 1;
            Check($"H4 Active LOW T{i + 1}", pt.ReadPort(Observe(), i + 2) == 0 && pt.PressedButton(Observe()) == i + 1);
            pt.Buttons[i] = false;
        }
        pt.Buttons[0] = pt.Buttons[3] = true;
        Check("H4 Höchste Nummer bei mehreren Tastern", pt.PressedButton(Observe()) == 4);
        model.Jumpers[5] = 1;
        Ao(2.5);
        Check("H5 Kein Summer vom Analogwert", !model.AdapterBuzzer(Observe()));
        Check("H5 DAQ DO5 High", daq.Execute("DO|myDAQ1/port0/line5||1000|1|10|0|1")[0] == 0);
        Check("H5 Summer bei explizitem DO und J6", model.AdapterBuzzer(Observe()));
        model.Jumpers[5] = 0;
        Check("H5 Summer aus bei J6 offen", !model.AdapterBuzzer(Observe()));

        Ao(1.25);
        while (!pt.Ready) Thread.Sleep(20);
        var firmware = ProtocolProfile.Parse(ProtocolProfile.BuiltIn(Firmware));
        Transmission[] Send(ProtocolEngine engine, string request) => SendBytes(engine, Encoding.ASCII.GetBytes(request));
        Check("S2 Unverdrahtete serielle Schnittstelle", Send(new(firmware, model), "D").Length == 0);
        WireSerial(model);
        var engine = new ProtocolEngine(firmware, model);
        pt.Pots[0] = .7;
        pt.Pots[1] = .3;
        Check("S2 P/M/D/T: Quellen, Reihenfolge, Leerzeichen und LF",
            string.Concat(Send(engine, "PMDTcF?").Select(x => Encoding.ASCII.GetString(x.Bytes))) ==
            "1.748 ; 0.750 \n1.748\n1.250\n1.250;!4\n");
        var exercise = ProtocolProfile.Parse(ProtocolProfile.BuiltIn(Exercise));
        var renamed = exercise with { Rules = [exercise.Rules[0], exercise.Rules[1] with { Match = "Q" }] };
        var copy = ProtocolProfile.Parse(System.Text.Json.JsonSerializer.Serialize(renamed, ProtocolProfile.Json));
        Check("S3 F → Q ohne Neubuild", Send(new(copy, model), "FQ") is [var q] &&
            Encoding.ASCII.GetString(q.Bytes) == "1.250;4\r\n");
        var ws2526 = ProtocolProfile.Parse(ProtocolProfile.BuiltIn("Uebung-WS2526-hS"));
        var hs = new ProtocolEngine(ws2526, model);
        Check("WS2025/26 h und S · Antwortbytes und Groß-/Kleinschreibung",
            Send(hs, "cFHshS") is [var description, var measurement] &&
            description.Bytes.AsSpan().SequenceEqual("PT First Step V2\r\n"u8) &&
            measurement.Bytes.AsSpan().SequenceEqual("1.250;4\r\n"u8));
        pt.Buttons[0] = pt.Buttons[3] = false;
        Ao(.707);
        Check("WS2025/26 S · geänderter ADC-Wert und losgelassene Taster",
            Send(hs, "S") is [var released] && released.Bytes.AsSpan().SequenceEqual("0.706;0\r\n"u8));
        Ao(1.25);
        var response = new Reply([new(FieldSource.Hex, "00 FE"), new(FieldSource.AdcVolts, Channel: 0,
            Digits: 2, Width: 6, Pad: "0", Decimal: ",")], SeparatorHex: "3B", DelayMs: 50,
            FragmentSize: 2, FragmentDelayMs: 20);
        var framed = exercise with { Framing = new(FrameMode.Terminator, TerminatorHex: "0D0A"),
            Rules = [new("ff 00", response, true)] };
        var parser = new ProtocolEngine(ProtocolProfile.Parse(System.Text.Json.JsonSerializer.Serialize(framed, ProtocolProfile.Json)), model);
        Check("S4 Fragment ist noch keine Anfrage", SendBytes(parser, [255, 0, 13]).Length == 0);
        Check("S4/S5 Abschluss, binäre Felder und Format", SendBytes(parser, [10, 255, 0, 13, 10]) is [var first, var second] &&
            first.Bytes.SequenceEqual(second.Bytes) && Convert.ToHexString(second.Bytes) == "00FE3B3030312C3235");
        Check("S6 Verzögerung und Fragmentierung im Antwortplan",
            SendBytes(parser, [255, 0, 13, 10]) is [{ DelayMs: 50, FragmentSize: 2, FragmentDelayMs: 20 }]);
        var drop = framed with { Faults = new(Enabled: true, Drop: 1) };
        Check("S6 Reproduzierbarer Antwortausfall", SendBytes(new(drop, model), [255, 0, 13, 10]).Length == 0);
        var ambiguous = framed with { Framing = new(), Rules = [new("F", null), new("FF", null)] };
        bool rejected = false;
        try { ProtocolProfile.Parse(System.Text.Json.JsonSerializer.Serialize(ambiguous, ProtocolProfile.Json)); }
        catch (FormatException) { rejected = true; }
        Check("S7 Präfixkonflikt abgewiesen", rejected);
        return string.Join(Environment.NewLine, report);
    }

    private static Transmission[] SendBytes(ProtocolEngine engine, byte[] request)
    {
        var result = new List<Transmission>();
        foreach (byte value in request)
            if (engine.Receive(value, Environment.TickCount64, out var reply) && reply is not null) result.Add(reply);
        return [.. result];
    }

    private static IEnumerable<DependencyObject> Descendants(DependencyObject root)
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            DependencyObject child = VisualTreeHelper.GetChild(root, i);
            yield return child;
            foreach (var descendant in Descendants(child)) yield return descendant;
        }
    }

    private static void WireSerial(Bench model)
    {
        model.Connect(FirstStep.PcSerial, FirstStep.DeviceSerial);
    }

    // Isolated transport fixture. No exercise setup or student VI.
    public static int ServeVisaProbe(Bench model, string port, string marker)
    {
        var task = RunProbe();
        try { task.GetAwaiter().GetResult(); return 0; }
        catch (Exception e) { File.WriteAllText(marker, "ERROR " + e.Message); return 1; }
        async Task RunProbe()
        {
            WireSerial(model);
            model.FirstStep.SetPower(true);
            using var pause = new CancellationTokenSource(TimeSpan.FromSeconds(90));
            await Task.Delay(2050, pause.Token).ConfigureAwait(false);
            var settings = ProtocolProfile.Parse(ProtocolProfile.BuiltIn(Exercise)) with
            {
                Rules =
                [
                    new("A500", new([new(FieldSource.Hex, "0055FF0D0A")], FragmentSize: 2, FragmentDelayMs: 25), true),
                    new("*IDN?\n", new([new(FieldSource.Text, "PUT4-VISA-PROBE")], EndHex: "0D0A"))
                ],
                Framing = new(FrameMode.Token)
            };
            await using var serial = new SerialDevice(model);
            await serial.Connect(port, settings).ConfigureAwait(false);
            File.WriteAllText(marker, "READY");
            while (!pause.IsCancellationRequested && File.Exists(marker) && serial.Busy)
                await Task.Delay(100).ConfigureAwait(false);
        }
    }
}

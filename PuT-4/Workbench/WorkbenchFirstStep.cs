using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using Microsoft.Win32;
using Path = System.IO.Path;

namespace PuT3;

internal sealed partial class WorkbenchWindow
{
    private const string Firmware = "Firmware-2006";
    private const string Exercise = "Uebung-WS2526";
    private const double FirstStepTop = 720, FirstStepHeight = 620;
    private static readonly string SettingsDirectory = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PuT-Simulationen", "PuT-4");
    private string ProfilePath => Path.Combine(SettingsDirectory, "profil.json");
    private string SettingsPath => Path.Combine(SettingsDirectory, "anschluesse.json");
    private ProtocolProfile profile = ProtocolProfile.Parse(ProtocolProfile.BuiltIn(Exercise));
    private readonly TextBlock profileStatus = new() { TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock serialStatus = new() { TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock lastSerialIssue = new() { TextWrapping = TextWrapping.Wrap, Visibility = Visibility.Collapsed };
    private readonly TextBlock inputStatus = new() { TextWrapping = TextWrapping.Wrap, Visibility = Visibility.Collapsed };
    private ElectricalIssue? displayedInputIssue;
    private readonly TextBlock firstStepStatus = new() { TextWrapping = TextWrapping.Wrap };
    private readonly ComboBox clientPort = new() { IsEditable = true, MinWidth = 104 };
    private readonly ComboBox devicePort = new() { IsEditable = true, MinWidth = 104 };
    private readonly CheckBox exam = new() { Content = "Prüfmodus" };
    private readonly TextBlock buzzer = new();
    private readonly List<Action> resetControls = [];
    private readonly Dictionary<string, Point> ptAnchors = [];
    private SerialDevice? serial;
    private bool applying;
    private string? serialActionError;
    private string? connectedClient;
    private bool audible;
    private System.Media.SoundPlayer? tone;
    private TextBlock ptBoardStatus = null!;
    private readonly Ellipse[] ptLeds = new Ellipse[4];
    private Ellipse ptPowerLed = null!;
    private TextBlock lcd = null!;
    private Image firstStepArtwork = null!;
    private FrameworkElement serialPanel = null!;
    private FrameworkElement daqPanel = null!;
    private ScrollViewer pageScroll = null!;
    private readonly ScrollViewer stationScroll = new() { HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
    private readonly ScrollViewer sidebarScroll = new() { HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };

    private Button Action(string label, Action handler)
    {
        var button = new Button { Content = label, Style = (Style)FindResource("Action"), Margin = new Thickness(0, 3, 6, 3) };
        button.Click += (_, _) => handler();
        return button;
    }

    private void BuildFirstStep()
    {
        using var geometry = Application.GetResourceStream(PackUri("Assets/first-step-anschluesse.json")).Stream;
        foreach (var (key, xy) in JsonSerializer.Deserialize<Dictionary<string, double[]>>(geometry)!)
        {
            if (xy.Length != 2 || !double.IsFinite(xy[0]) || !double.IsFinite(xy[1]) ||
                xy[0] < 0 || xy[0] > BoardWidth || xy[1] < 0 || xy[1] > FirstStepHeight)
                throw new InvalidOperationException($"Ungültige First-Step-Bildposition für {key}.");
            ptAnchors.Add(key, new Point(xy[0], FirstStepTop + xy[1]));
        }
        using var pixels = Application.GetResourceStream(PackUri("Assets/first-step.png")).Stream;
        var bitmap = BitmapFrame.Create(pixels, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
        bitmap.Freeze();
        firstStepArtwork = new Image { Source = bitmap, Width = BoardWidth, Height = FirstStepHeight,
            Stretch = Stretch.Fill, IsHitTestVisible = false };
        Place(board, firstStepArtwork, 0, FirstStepTop);

        Brush ink = Theme("StageInk");
        Legend("PT First Step V2", 29, FirstStepTop + 30, 27, ink, bold: true);
        ptBoardStatus = Legend("Ausgeschaltet", 31, FirstStepTop + 66, 14, ink);
        lcd = Legend("", 516, FirstStepTop + 114, 11, ink);
        Point supply = ptAnchors["Power"];
        var switchPower = new CheckBox { Content = "Netzteil 9–12 V", Foreground = ink, FontWeight = FontWeights.SemiBold };
        switchPower.Click += (_, _) =>
        {
            lock (model.Gate) model.FirstStep.SetPower(switchPower.IsChecked == true);
            ReadBoard();
        };
        Place(board, switchPower, supply.X - 23, supply.Y - 9, 2);
        resetControls.Add(() => switchPower.IsChecked = false);
        ptPowerLed = Indicator(ptAnchors["D5"], 13);
        ptPowerLed.Fill = GlowingLed;

        BoardPin(FirstStep.Bnc, "X2 BNC", 72, -28);
        BoardPin("PT J1.1 AGND", "AGND", 41, 6);
        BoardPin("PT X3.1 +5 V", "1 +5", 34, -22);
        BoardPin("PT X3.2", "2", 32, -22);
        BoardPin("PT X3.3", "3", 32, 6);
        BoardPin("PT X3.4 GND", "4 GND", 34, 6);
        Legend("X5 / Mini-DIN", 126, FirstStepTop + 270, 14, ink, bold: true);
        foreach (string id in FirstStep.External.Take(4))
        {
            DrawBreakout(id);
            BoardPin(id, id[3..], 62, 6);
        }
        Legend("X8 / RS-232", 975, FirstStepTop + 137, 14, ink, bold: true);
        foreach (string id in new[] { "PT X8.2 RXD", "PT X8.3 TXD", "PT X8.5 GND" }) DrawBreakout(id);
        BoardPin("PT X8.2 RXD", "X8.2 RXD", 86, 4);
        BoardPin("PT X8.3 TXD", "X8.3 TXD", 86, 4);
        BoardPin("PT X8.5 GND", "X8.5 GND", 86, 4);
        var pcFace = new Border { CornerRadius = new CornerRadius(5), BorderThickness = new Thickness(1),
            BorderBrush = ColorOf("#92A8B5"), Background = ColorOf("#243946"), Padding = new Thickness(11, 4, 11, 4),
            Child = new TextBlock { Text = "PC / RS-232", Foreground = ink, FontWeight = FontWeights.SemiBold } };
        BuildSerialConnector(FirstStep.PcSerial, new Point(96, FirstStepTop + 503), 133, 35, pcFace);
        BuildSerialConnector(FirstStep.DeviceSerial, new Point(936, FirstStepTop + 213), 82, 145);
        foreach (var (id, label, x) in new[] { ("PC RS-232 Pin 2 (RX)", "2 RX", 59),
            ("PC RS-232 Pin 3 (TX)", "3 TX", 130), ("PC RS-232 Pin 5 (GND)", "5 GND", 201) })
        {
            ptAnchors.Add(id, new Point(x, FirstStepTop + 548));
            DrawBreakout(id);
            BoardPin(id, label, 61, 8);
        }

        BoardJumper("J1", ["Offen", "Zu"], v => model.FirstStep.GroundBridge = v == 1);
        BoardJumper("J2", ["Offen", "Zu"], v => model.FirstStep.Backlight = v == 1);
        for (int i = 0; i < 6; i++)
        {
            int index = i;
            BoardJumper($"J{10 + i}", ["Offen", "1–2", "2–3"], v => model.FirstStep.Jumpers[index] = v);
        }
        var hold = new CheckBox { Content = "Taster arretieren", Foreground = ink, ToolTip =
            "Optional für die Einzelarbeit. Ein Klick hält den Taster bis zum nächsten Klick gedrückt." };
        Place(board, hold, 30, FirstStepTop + 188, 2);
        resetControls.Add(() => hold.IsChecked = false);
        var pressedProperty = DependencyPropertyDescriptor.FromProperty(ButtonBase.IsPressedProperty, typeof(Button));
        for (int i = 0; i < 4; i++)
        {
            int index = i;
            var point = ptAnchors[$"T{i + 1}"];
            var key = new Button { Style = (Style)FindResource("Contact"), Width = 44, Height = 52 };
            var active = Indicator(point, 13);
            active.Fill = ColorOf("#C860AC98");
            AutomationProperties.SetName(key, $"First Step Taster T{i + 1}");
            bool pressed = false;
            void SetPressed(bool value)
            {
                pressed = value;
                lock (model.Gate) model.FirstStep.Buttons[index] = value;
                active.Visibility = value ? Visibility.Visible : Visibility.Hidden;
                key.ToolTip = hold.IsChecked == true ? (value ? "Zum Loslassen klicken" : "Zum Arretieren klicken") :
                    "Zum Betätigen Maus oder Leertaste gedrückt halten";
                AutomationProperties.SetHelpText(key, value ? "Gedrückt" : "Losgelassen");
                ReadBoard();
            }
            EventHandler pressedChanged = (_, _) =>
            {
                if (hold.IsChecked != true) SetPressed(key.IsPressed);
            };
            pressedProperty.AddValueChanged(key, pressedChanged);
            Closed += (_, _) => pressedProperty.RemoveValueChanged(key, pressedChanged);
            key.Click += (_, _) => { if (hold.IsChecked == true) SetPressed(!pressed); };
            hold.Click += (_, _) => SetPressed(false);
            key.ToolTip = "Zum Betätigen Maus oder Leertaste gedrückt halten";
            Place(board, key, point.X - 22, point.Y - 20, 2);
            ptLeds[i] = Indicator(ptAnchors[$"D{i + 1}"], 15);
            ptLeds[i].Fill = PowerLed;
            resetControls.Add(() => SetPressed(false));
        }
        for (int i = 0; i < 2; i++)
        {
            int index = i;
            var slider = new Slider { Minimum = 0, Maximum = 1, Value = .5, Width = 194, SmallChange = .01, LargeChange = .1 };
            string label = $"R{i + 10}";
            double top = FirstStepTop + 109 + 42 * i;
            Legend(label, 31, top, 13, ink, bold: true);
            var pot = ptAnchors[label];
            var knob = new Button { Width = 52, Height = 39, Style = (Style)FindResource("Contact"),
                ToolTip = $"Poti {label} einstellen" };
            AutomationProperties.SetName(knob, $"First Step Poti {label}");
            knob.Click += (_, _) => slider.Focus();
            Place(board, knob, pot.X - 26, pot.Y - 19, 2);
            AutomationProperties.SetName(slider, $"First Step {label}");
            slider.ValueChanged += (_, _) => { lock (model.Gate) model.FirstStep.Pots[index] = slider.Value; };
            Place(board, slider, 30, top + 17, 2);
            resetControls.Add(() => slider.Value = .5);
        }
    }

    private void BoardPin(string id, string label, double width, double labelOffset)
    {
        anchors.Add(id, ptAnchors[id]);
        Pin(Bench.Sockets[id], width, labelOffset < 0 ? -labelOffset + 1 : 11, labelOffset < 0 ? 11 : 23,
            label, labelOffset, Theme("StageInk"));
    }

    private void BuildSerialConnector(string id, Point point, double width, double height, UIElement? face = null)
    {
        var socket = Bench.Sockets[id];
        var button = new Button { Content = face, Style = (Style)FindResource("Contact"), Width = width, Height = height,
            ToolTip = Describe(socket) };
        anchors.Add(id, point);
        sockets.Add(id, button);
        AutomationProperties.SetName(button, id + " · Nullmodemkabel");
        button.Click += (_, _) => Plug(socket);
        Place(board, button, point.X - width / 2, point.Y - height / 2, 2);
    }

    private void DrawBreakout(string id)
    {
        var contact = Indicator(ptAnchors[id], 11);
        contact.Fill = ColorOf("#171F26");
        contact.Stroke = ColorOf("#BACBD4");
        contact.StrokeThickness = 1.5;
        contact.Visibility = Visibility.Visible;
    }

    private static string? DescribeFirstStepPort(string id) => id switch
    {
        FirstStep.Bnc => "Analogbuchse X2 am First Step. Der Außenkontakt ist AGND.",
        FirstStep.PcSerial or FirstStep.DeviceSerial => "Buchse für das Nullmodemkabel. RX und TX werden gekreuzt, GND wird durchverbunden.",
        "PT J1.1 AGND" => "Analoge Masse auf dem First Step.",
        "PT X3.1 +5 V" => "Geregelte 5-V-Versorgung des First Step.",
        "PT X3.4 GND" or "PT X8.5 GND" => "Digitale Masse auf dem First Step.",
        "PT X8.2 RXD" => "Empfangsleitung der First-Step-Schnittstelle.",
        "PT X8.3 TXD" => "Sendeleitung der First-Step-Schnittstelle.",
        "PC RS-232 Pin 2 (RX)" => "Empfangsleitung am PC.",
        "PC RS-232 Pin 3 (TX)" => "Sendeleitung am PC.",
        "PC RS-232 Pin 5 (GND)" => "Signalmasse der PC-Schnittstelle.",
        "PT X3.2" or "PT X3.3" => "Externer Anschluss an der Schraubklemme X3.",
        _ when id.StartsWith("PT X5.", StringComparison.Ordinal) => "Pin am Mini-DIN-Anschluss X5.",
        _ => null
    };

    private void BoardJumper(string name, string[] options, Action<int> update)
    {
        Point point = ptAnchors[name];
        bool captionOnLeft = name == "J2";
        double pinOffset = captionOnLeft ? 66 : 17;
        var caption = new TextBlock { Foreground = PhotoInk, FontSize = 11, FontWeight = FontWeights.SemiBold };
        var face = new Canvas { Width = captionOnLeft ? 81 : 96, Height = 20, IsHitTestVisible = false };
        var shunt = new Border { Width = 15, Height = 10, CornerRadius = new CornerRadius(2),
            Background = ColorOf("#537E9B"), BorderBrush = ColorOf("#B2C3C7"), BorderThickness = new Thickness(1) };
        Place(face, shunt, pinOffset - 8, 5);
        Place(face, new Border { Background = JumperLabel, Padding = new Thickness(3, 0, 3, 0),
            CornerRadius = new CornerRadius(3), Child = caption }, captionOnLeft ? 0 : 33, 2);
        var button = new Button { Content = face, Style = (Style)FindResource("Contact"), Width = face.Width + 2, Height = 21 };
        var menu = new ContextMenu { PlacementTarget = button, Placement = PlacementMode.Bottom };
        var items = options.Select(label => new MenuItem { Header = label, IsCheckable = true }).ToArray();
        void SetPosition(int value, bool refresh)
        {
            lock (model.Gate) update(value);
            caption.Text = $"{name} {options[value]}";
            AutomationProperties.SetName(button, $"First Step {caption.Text}");
            for (int i = 0; i < items.Length; i++) items[i].IsChecked = i == value;
            shunt.Visibility = value == 0 ? Visibility.Hidden : Visibility.Visible;
            Canvas.SetLeft(shunt, value == 2 ? pinOffset + 3 : pinOffset - 8);
            if (refresh) ReadBoard();
        }
        for (int i = 0; i < items.Length; i++)
        {
            int value = i;
            items[i].Click += (_, _) => SetPosition(value, true);
            menu.Items.Add(items[i]);
        }
        button.Click += (_, _) => menu.IsOpen = true;
        Place(board, button, point.X - pinOffset, point.Y - 10, 2);
        SetPosition(0, false);
        resetControls.Add(() => SetPosition(0, false));
    }

    private FrameworkElement BuildSerialPanel()
    {
        serial = new SerialDevice(model);
        var panel = new StackPanel();
        serialPanel = panel;
        panel.Children.Add(SectionHeading("Serielle Schnittstelle"));
        panel.Children.Add(firstStepStatus);
        panel.Children.Add(serialStatus);
        lastSerialIssue.Foreground = Theme("Quiet");
        panel.Children.Add(lastSerialIssue);
        var settings = new StackPanel();
        var setup = new Expander { Header = "COM-Paar und Profil", Content = settings, IsExpanded = true };
        panel.Children.Add(setup);
        var ports = new Grid { Margin = new Thickness(0, 6, 0, 3) };
        ports.ColumnDefinitions.Add(new());
        ports.ColumnDefinitions.Add(new());
        ports.Children.Add(PortField("LabVIEW", clientPort, 0));
        ports.Children.Add(PortField("Werkbank", devicePort, 1));
        settings.Children.Add(ports);
        LoadSettings();
        RefreshPorts();
        var portButtons = new WrapPanel();
        portButtons.Children.Add(Action("Paar erstellen", () => _ = RunSerialAction(async () =>
        {
            string a = PortValue(clientPort), b = PortValue(devicePort);
            await ComPair.Create(a, b);
            RefreshPorts();
            await Connect(a, b);
        })));
        portButtons.Children.Add(Action("Verbinden", () => _ = RunSerialAction(() => Connect(PortValue(clientPort), PortValue(devicePort)))));
        portButtons.Children.Add(Action("Trennen", () => _ = RunSerialAction(() => serial.DisposeAsync().AsTask())));
        portButtons.Children.Add(Action("Ports aktualisieren", RefreshPorts));
        portButtons.Children.Add(Action("HHD öffnen", () => OpenExternal(ComPair.FindHhdConfig() ?? "https://freevirtualserialports.com/")));
        settings.Children.Add(portButtons);
        settings.Children.Add(profileStatus);
        var more = new WrapPanel();
        var edit = Action("Profil bearbeiten", OpenProfileEditor);
        var diagnose = Action("RX/TX anzeigen", OpenTrace);
        var schematic = Action("Schaltplan", OpenSchematic);
        more.Children.Add(edit);
        more.Children.Add(diagnose);
        more.Children.Add(schematic);
        more.Children.Add(Action("Werkbank zurücksetzen", () => _ = RunSerialAction(ResetBench)));
        settings.Children.Add(more);
        var sound = new CheckBox { Content = "Summer hörbar" };
        sound.Click += (_, _) => { audible = sound.IsChecked == true; if (!audible) StopTone(); ReadBoard(); };
        settings.Children.Add(sound);
        settings.Children.Add(buzzer);
        settings.Children.Add(exam);
        exam.Click += (_, _) =>
        {
            edit.IsEnabled = diagnose.IsEnabled = schematic.IsEnabled = exam.IsChecked != true;
            UpdateProfileLabel();
        };
        UpdateProfileLabel();
        Closed += (_, _) => StopTone();
        return panel;
    }

    private FrameworkElement PortField(string title, ComboBox box, int column)
    {
        var field = new StackPanel { Margin = new Thickness(0, 0, 7, 0) };
        field.Children.Add(new Label { Content = title, Target = box, Padding = new Thickness(0, 0, 0, 3) });
        field.Children.Add(box);
        AutomationProperties.SetName(box, title + " COM-Port");
        Grid.SetColumn(field, column);
        return field;
    }

    private static string PortValue(ComboBox box) => box.Text.Trim().ToUpperInvariant();

    private void RefreshPorts()
    {
        string client = clientPort.Text, device = devicePort.Text;
        clientPort.ItemsSource = devicePort.ItemsSource = ComPair.Ports();
        clientPort.Text = string.IsNullOrEmpty(client) ? "COM81" : client;
        devicePort.Text = string.IsNullOrEmpty(device) ? "COM82" : device;
    }

    private void LoadSettings()
    {
        try
        {
            if (File.Exists(ProfilePath)) profile = ProtocolProfile.Parse(File.ReadAllText(ProfilePath));
            if (File.Exists(SettingsPath) && JsonSerializer.Deserialize<string[]>(File.ReadAllText(SettingsPath)) is [var a, var b])
            {
                clientPort.Text = a;
                devicePort.Text = b;
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or FormatException or JsonException)
        {
            serialStatus.Text = $"Lokale Einstellungen konnten nicht geladen werden. {e.Message}";
        }
    }

    private static void Save(string path, string json)
    {
        Directory.CreateDirectory(SettingsDirectory);
        string temp = path + "." + Guid.NewGuid().ToString("N");
        try { File.WriteAllText(temp, json); File.Move(temp, path, true); }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }

    private async Task Connect(string labView, string device)
    {
        if (ComPair.Number(labView) == 0 || ComPair.Number(device) == 0 ||
            ComPair.Number(labView) == ComPair.Number(device) || !ComPair.Ports().Contains(labView, StringComparer.OrdinalIgnoreCase))
            throw new IOException("Wähle zwei verschiedene vorhandene COM-Ports desselben Paars.");
        await serial!.Connect(device, profile);
        connectedClient = labView;
        Save(SettingsPath, JsonSerializer.Serialize(new[] { labView, device }));
    }

    private async Task RunSerialAction(Func<Task> handler)
    {
        if (applying || serial is null) return;
        applying = true;
        serialActionError = null;
        serialStatus.Text = "Serielle Schnittstelle wird eingerichtet …";
        try { await handler(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or FormatException or
            JsonException or ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception or TimeoutException)
        {
            serialActionError = e.Message;
            ShowMessage(e.Message);
        }
        finally { applying = false; ReadBoard(); }
    }

    private async Task ResetBench()
    {
        await serial!.DisposeAsync();
        lock (model.Gate)
        {
            model.ResetPractice();
            server.ClearActivity();
        }
        foreach (var reset in resetControls) reset();
        ResetSelection();
        SetPortHelp(null);
        RefreshCables();
        ShowMessage("Werkbank auf Startzustand zurückgesetzt. COM getrennt.");
    }

    private void UpdateProfileLabel() => profileStatus.Text = exam.IsChecked == true ? "Profil aktiv" :
        $"{profile.Name}\n{profile.Serial.BaudRate} Bd · {profile.Serial.DataBits} Datenbits · {profile.Serial.Parity}";

    private void UpdateFirstStep(Circuit circuit)
    {
        var pt = model.FirstStep;
        ptBoardStatus.Text = pt.Power ? pt.Ready ? "First Step bereit" : "First Step startet …" : "First Step aus";
        for (int i = 0; i < 4; i++)
            ptLeds[i].Visibility = pt.Power && pt.Buttons[i] ? Visibility.Visible : Visibility.Hidden;
        ptPowerLed.Visibility = pt.Power ? Visibility.Visible : Visibility.Hidden;
        lcd.Text = pt.Power && pt.Backlight ? "X4 · LCD-Beleuchtung an" : "";
        firstStepStatus.Text = $"{ptBoardStatus.Text} · RS-232 {(FirstStep.SerialWired(circuit) ? "gesteckt" : "offen / falsch gesteckt")}";
        if (!applying && serial is not null)
        {
            string resource = serial.Connected && connectedClient is { } client ?
                $" · LabVIEW ASRL{ComPair.Number(client)}::INSTR" : "";
            serialStatus.Text = serial.Status + resource + (serialActionError is { } error ? "\n" + error : "");
        }
        string? fault = exam.IsChecked != true ? serial?.Issue : null;
        lastSerialIssue.Text = fault is null ? "" : $"Letzte serielle Anfrage\n{fault}";
        lastSerialIssue.Visibility = fault is null ? Visibility.Collapsed : Visibility.Visible;
        UpdateInputDiagnosis(circuit);
        bool buzzing = model.AdapterBuzzer(circuit);
        buzzer.Text = buzzing ? "miniAdap-Summer aktiv" : "miniAdap-Summer aus";
        if (buzzing && audible && tone is null) StartTone();
        if (!buzzing) StopTone();
    }

    private void UpdateInputDiagnosis(Circuit circuit)
    {
        ElectricalIssue? issue = null;
        if (model.Powered && server.LastAnalogReading is { Status: -3, Channel: var channel })
        {
            string input = channel.EndsWith("/ai0", StringComparison.OrdinalIgnoreCase) ? "AI0" : "AI1";
            bool signalOpen = !circuit.Driven(input + "+");
            bool referenceOpen = !circuit.Driven(input + "-");
            issue = (signalOpen, referenceOpen) switch
            {
                (true, true) => new(input, $"An {input}+ fehlt ein Signal und an {input}− der Massebezug."),
                (true, false) => new(input + "+", $"An {input}+ fehlt eine verbundene Signalquelle."),
                (false, true) => new(input + "-", $"An {input}− fehlt der Massebezug."),
                _ => null
            };
        }
        if (Equals(displayedInputIssue, issue)) return;
        displayedInputIssue = issue;
        inputStatus.Text = issue?.Message ?? "";
        inputStatus.Visibility = issue is null ? Visibility.Collapsed : Visibility.Visible;
        RefreshPortHighlights(model.Cables);
    }

    private void OpenDaqLibrary()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            string labView = Path.Combine(directory.FullName, "LabVIEW");
            if (!File.Exists(Path.Combine(labView, "PuT4 DAQ Signal erfassen.vi"))) continue;
            OpenExternal(labView);
            return;
        }
        MessageBox.Show(this, "Öffne den Ordner PuT-4\\LabVIEW im Repository.", "PuT-4 DAQ");
    }

    private void StartTone()
    {
        // 300 ms at 8 kHz, mono PCM. Whole cycles avoid a click at the loop boundary.
        const int samples = 2400;
        var wave = new MemoryStream();
        using (var writer = new BinaryWriter(wave, System.Text.Encoding.ASCII, leaveOpen: true))
        {
            writer.Write("RIFF"u8); writer.Write(36 + samples * 2); writer.Write("WAVEfmt "u8);
            writer.Write(16); writer.Write((short)1); writer.Write((short)1); writer.Write(8000);
            writer.Write(16_000); writer.Write((short)2); writer.Write((short)16);
            writer.Write("data"u8); writer.Write(samples * 2);
            for (int i = 0; i < samples; i++) writer.Write((short)(2400 * Math.Sin(2 * Math.PI * 1200 * i / 8000)));
        }
        wave.Position = 0;
        tone = new System.Media.SoundPlayer(wave);
        tone.PlayLooping();
    }

    private void StopTone()
    {
        if (tone is null) return;
        tone.Stop();
        tone.Stream?.Dispose();
        tone.Dispose();
        tone = null;
    }

    private Window Dialog(string title, double width = 760, double height = 650) => new()
    {
        Title = title, Width = width, Height = height, Owner = this, WindowStartupLocation = WindowStartupLocation.CenterOwner,
        Background = Theme("Paper"), Foreground = Theme("Ink"), MinWidth = 500, MinHeight = 330, FontFamily = FontFamily
    };

    private void OpenProfileEditor()
    {
        if (applying) return;
        var window = Dialog("PuT-4 · Kommunikationsprofil");
        var root = new DockPanel { Margin = new Thickness(17) };
        var bar = new WrapPanel();
        var footer = new TextBlock { Text = "Übernehmen trennt den Geräteport und leert die Protokollpuffer.",
            TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 4) };
        var json = new TextBox { Text = JsonSerializer.Serialize(profile, ProtocolProfile.Json), FontFamily = new("Consolas"),
            AcceptsReturn = true, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, MaxLength = 256_000, Padding = new Thickness(10) };
        AutomationProperties.SetName(json, "Kommunikationsprofil als JSON");
        bar.Children.Add(Action("C-Firmware laden", () => json.Text = ProtocolProfile.BuiltIn(Firmware)));
        bar.Children.Add(Action("Übungsprofil laden", () => json.Text = ProtocolProfile.BuiltIn(Exercise)));
        bar.Children.Add(Action("Importieren", () => EditFile(() =>
        {
            var picker = new OpenFileDialog { Filter = "Kommunikationsprofil (*.json)|*.json" };
            if (picker.ShowDialog(window) == true)
            {
                if (new FileInfo(picker.FileName).Length > 512_000) throw new FormatException("Profildatei zu groß.");
                string candidate = File.ReadAllText(picker.FileName);
                ProtocolProfile.Parse(candidate);
                json.Text = candidate;
                footer.Text = "Profil geladen. Wähle Übernehmen, um es zu aktivieren.";
            }
        })));
        bar.Children.Add(Action("Als Kopie exportieren", () => EditFile(() =>
        {
            ProtocolProfile.Parse(json.Text);
            var picker = new SaveFileDialog { Filter = "Kommunikationsprofil (*.json)|*.json", FileName = "PuT4-Profil.json" };
            if (picker.ShowDialog(window) == true) File.WriteAllText(picker.FileName, json.Text);
        })));
        bar.Children.Add(Action("Übernehmen", () => EditFile(() =>
        {
            var parsed = ProtocolProfile.Parse(json.Text);
            Save(ProfilePath, json.Text);
            profile = parsed;
            UpdateProfileLabel();
            _ = RunSerialAction(() => serial!.DisposeAsync().AsTask());
            window.Close();
        })));
        DockPanel.SetDock(bar, Dock.Top); root.Children.Add(bar);
        DockPanel.SetDock(footer, Dock.Bottom); root.Children.Add(footer);
        root.Children.Add(json);
        window.Content = root;
        window.ShowDialog();

        void EditFile(Action handler)
        {
            try { handler(); }
            catch (Exception e) when (e is FormatException or JsonException or IOException or UnauthorizedAccessException)
            {
                footer.Text = e.Message;
            }
        }
    }

    private void OpenTrace()
    {
        var window = Dialog("PuT-4 · Serielle Rohbytes");
        var log = new TextBox { IsReadOnly = true, TextWrapping = TextWrapping.Wrap, FontFamily = new("Consolas"),
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Margin = new Thickness(16), Padding = new Thickness(10) };
        var refresh = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(350) };
        void Update()
        {
            string data = serial!.Trace();
            if (data.Length == 0) data = "Noch keine seriellen Daten.";
            if (log.Text == data) return;
            log.Text = data;
            log.ScrollToEnd();
        }
        refresh.Tick += (_, _) => Update();
        window.Closed += (_, _) => refresh.Stop();
        window.Content = log;
        Update();
        refresh.Start();
        window.ShowDialog();
    }

    private void OpenExternal(string target)
    {
        try { Process.Start(new ProcessStartInfo(target) { UseShellExecute = true }); }
        catch (System.ComponentModel.Win32Exception e) { ShowMessage(e.Message); }
    }
}

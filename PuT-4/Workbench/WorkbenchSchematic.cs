using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using Microsoft.Win32;
using Path = System.IO.Path;

namespace PuT3;

internal sealed partial class WorkbenchWindow
{
    private sealed record SchematicArea(string Name, string Description, Rect Bounds);
    private static readonly SchematicArea[] FirstStepAreas =
    [
        new("Versorgung & Referenz", "X1A / X1B → D6 / F1 → IC5 (7805). LT1009 speist VAREF. J1 verbindet AGND mit GND.", new(.085, .66, .30, .125)),
        new("X2 / AN0", "X2-Innenleiter → J10.1, P1.0/AN0 → J10.2, X5.1 → J10.3. Der X2-Schirm liegt an AGND.", new(.10, .497, .30, .135)),
        new("UART / MAX232", "X8.2 RXD → MAX232 → P3.0, P3.1 → MAX232 → X8.3 TXD, X8.5 → GND.", new(.09, .25, .22, .155)),
        new("T1–T4 und LEDs", "T1–T4 ziehen ihre Leitung nach GND. RN2 zieht getrennte Leitungen hoch. J12–J15 führen P1.2–P1.5 zu Taster/LED oder dem externen Anschluss.", new(.51, .29, .285, .323)),
        new("Potis R10 / R11", "R10 an AN6 und R11 an AN7. Je ein 10-kΩ-Vorwiderstand begrenzt den Bereich. Das Modell verwendet nominell 0–2,5 V.", new(.545, .615, .18, .14)),
        new("LCD und S1", "J2 schaltet die LCD-Beleuchtung. J11 verbindet P1.1 mit dem Active-LOW-Summer S1 oder X5.3.", new(.697, .164, .144, .135))
    ];
    private static readonly SchematicArea[] AdapterAreas =
    [
        new("R6 / AI0", "R6 liegt mit R2/R5 an ±15 V. J4 verbindet den Schleifer mit AI0+. J2 verbindet AI0− mit AGND.", new(.405, .24, .235, .272)),
        new("Analogausgang X3", "AO1 liegt am X3-Innenkontakt. Der Schirm ist mit AGND verbunden.", new(.23, .357, .12, .15)),
        new("Summer S1 / DIO5", "DIO5 → R1 → Q1. J6 legt 5 V an den Summer S1. Der Summer folgt dem DIO5-Ausgang.", new(.49, .676, .295, .103)),
        new("Masse und LEDs", "J1 verbindet AGND und GND. J7 schließt den Rückweg der LED-Gruppe über RN1.", new(.34, .536, .26, .14))
    ];

    private void OpenSchematic()
    {
        var window = Dialog("PuT-4 · Schaltpläne", 1050, 770);
        var tabs = new TabControl { Margin = new Thickness(13) };
        tabs.Items.Add(new TabItem { Header = "PT First Step V2", Content = Sheet("first-step.png", FirstStepAreas) });
        tabs.Items.Add(new TabItem { Header = "miniAdap-1", Content = Sheet("miniadap.png", AdapterAreas) });
        window.Content = tabs;
        window.ShowDialog();

        FrameworkElement Sheet(string fileName, SchematicArea[] areas)
        {
            var layout = new DockPanel { Margin = new Thickness(12) };
            var view = new Grid();
            var artwork = new Image { Stretch = Stretch.Fill };
            var mark = new Rectangle { Stroke = Theme("Focus"), StrokeThickness = 3,
                Fill = ColorOf("#25166275"), IsHitTestVisible = false };
            var overlay = new Canvas { IsHitTestVisible = false, Children = { mark } };
            view.Children.Add(artwork);
            view.Children.Add(overlay);
            var detail = new TextBlock { TextWrapping = TextWrapping.Wrap, MinHeight = 50 };
            var selection = new ComboBox { ItemsSource = areas, DisplayMemberPath = nameof(SchematicArea.Name),
                MinWidth = 205, HorizontalAlignment = HorizontalAlignment.Left };
            AutomationProperties.SetName(selection, "Baugruppe im Schaltplan");
            var toolbar = new WrapPanel();
            toolbar.Children.Add(selection);
            toolbar.Children.Add(Action("Schaltplanbild laden", () =>
            {
                var picker = new OpenFileDialog { Filter = "Gerenderte Schaltplanseite (*.png)|*.png" };
                if (picker.ShowDialog(window) == true) Load(picker.FileName);
            }));
            DockPanel.SetDock(toolbar, Dock.Top); layout.Children.Add(toolbar);
            DockPanel.SetDock(detail, Dock.Top); layout.Children.Add(detail);
            var box = new Viewbox { Stretch = Stretch.Uniform, Child = view };
            layout.Children.Add(box);
            selection.SelectionChanged += (_, _) => Update();
            selection.SelectedIndex = 0;
            string local = Path.Combine(SettingsDirectory, fileName);
            if (File.Exists(local)) Load(local);
            return layout;

            void Load(string path)
            {
                try
                {
                    using var stream = File.OpenRead(path);
                    var bitmap = BitmapFrame.Create(stream, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
                    artwork.Source = bitmap;
                    view.Width = bitmap.PixelWidth / 2d;
                    view.Height = bitmap.PixelHeight / 2d;
                    Update();
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException or NotSupportedException)
                {
                    detail.Text = e.Message;
                }
            }

            void Update()
            {
                if (selection.SelectedItem is not SchematicArea area) return;
                detail.Text = area.Description + (artwork.Source is null ?
                    "\nLade Seite 3 der Originaldokumentation als PNG, um die Baugruppe im Plan zu markieren." : "");
                mark.Visibility = artwork.Source is null ? Visibility.Collapsed : Visibility.Visible;
                if (artwork.Source is null) return;
                mark.Width = area.Bounds.Width * view.Width;
                mark.Height = area.Bounds.Height * view.Height;
                Canvas.SetLeft(mark, area.Bounds.X * view.Width);
                Canvas.SetTop(mark, area.Bounds.Y * view.Height);
            }
        }
    }
}

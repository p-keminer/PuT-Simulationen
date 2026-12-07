using System.IO;
using System.Net.Sockets;
using System.Windows;

namespace PuT3;

internal static class Program
{
    public const int DaqPort = 48375;

    [STAThread]
    public static int Main(string[] args)
    {
        var model = new Bench();
        Array.Clear(model.Jumpers);
        if (args is ["--self-test", var report, ..])
        {
            _ = new Application();
            try { File.WriteAllText(report, PuT4Tests.Run(model, args.Length > 2 ? args[2] : null)); return 0; }
            catch (Exception e) { File.WriteAllText(report, e.ToString()); return 1; }
        }
        if (args is ["--visa-test-device", var port, var marker])
            return PuT4Tests.ServeVisaProbe(model, port, marker);
        using var server = new DaqServer(model, DaqPort);
        try { server.Start(); }
        catch (SocketException)
        {
            MessageBox.Show($"Port {DaqPort} ist belegt. Schließe die andere PuT-4-Werkbank.", "PuT-4");
            return 1;
        }
        return new Application().Run(new WorkbenchWindow(model, server));
    }
}

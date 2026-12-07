using System.Diagnostics;
using System.IO;
using System.IO.Ports;
using System.Text.RegularExpressions;

namespace PuT3;

internal sealed class SerialDevice(Bench bench) : IAsyncDisposable
{
    private CancellationTokenSource? stop;
    private Task? worker;
    private readonly Queue<string> trace = new();
    private readonly object traceGate = new();
    public string Status { get; private set; } = "COM getrennt";
    public string? Issue { get; private set; }
    public bool Connected => worker is { IsCompleted: false } && Status.StartsWith("COM", StringComparison.Ordinal)
        && Status.EndsWith(" verbunden", StringComparison.Ordinal);
    public bool Busy => worker is { IsCompleted: false };

    public async Task Connect(string port, ProtocolProfile profile)
    {
        await DisposeAsync();
        if (!SerialPort.GetPortNames().Contains(port, StringComparer.OrdinalIgnoreCase))
            throw new IOException($"{port} ist in Windows nicht verfügbar.");
        stop = new();
        var token = stop.Token;
        Status = $"{port} wird geöffnet";
        Issue = null;
        var opened = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        worker = Task.Run(() => Serve(port, profile, opened, token));
        await opened.Task;
    }

    private void Serve(string port, ProtocolProfile profile, TaskCompletionSource opened, CancellationToken token)
    {
        try
        {
            var settings = profile.Serial;
            using var serial = new SerialPort(port, settings.BaudRate, settings.Parity, settings.DataBits, settings.StopBits)
            {
                Handshake = settings.FlowControl, ReadTimeout = 100, WriteTimeout = 1000,
                DtrEnable = true, RtsEnable = settings.FlowControl is Handshake.None or Handshake.XOnXOff
            };
            serial.Open();
            serial.DiscardInBuffer();
            serial.DiscardOutBuffer();
            var parser = new ProtocolEngine(profile, bench);
            Status = $"{port} verbunden";
            opened.TrySetResult();
            byte[] buffer = new byte[512];
            while (!token.IsCancellationRequested)
            {
                int count;
                try { count = serial.Read(buffer, 0, buffer.Length); }
                catch (TimeoutException) { continue; }
                Record("RX", buffer.AsSpan(0, count));
                for (int i = 0; i < count && !token.IsCancellationRequested; i++)
                {
                    if (!parser.Receive(buffer[i], Environment.TickCount64, out var reply)) continue;
                    Issue = parser.Issue;
                    if (reply is null) continue;
                    if (token.WaitHandle.WaitOne(reply.DelayMs)) return;
                    int fragment = reply.FragmentSize == 0 ? reply.Bytes.Length : reply.FragmentSize;
                    for (int offset = 0; offset < reply.Bytes.Length; offset += fragment)
                    {
                        if (token.IsCancellationRequested) return;
                        lock (bench.Gate)
                            if (!bench.FirstStep.Ready || !FirstStep.SerialWired(bench.Observe(bench.Clock.Elapsed.TotalSeconds)))
                                break;
                        int size = Math.Min(fragment, reply.Bytes.Length - offset);
                        serial.Write(reply.Bytes, offset, size);
                        Record("TX", reply.Bytes.AsSpan(offset, size));
                        if (offset + size < reply.Bytes.Length && token.WaitHandle.WaitOne(reply.FragmentDelayMs)) return;
                    }
                }
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException
            or ArgumentException or TimeoutException)
        {
            Status = $"COM getrennt · {e.Message}";
            opened.TrySetException(e);
        }
    }

    private void Record(string direction, ReadOnlySpan<byte> bytes)
    {
        lock (traceGate)
        {
            if (trace.Count >= 64) trace.Dequeue();
            trace.Enqueue($"{DateTime.Now:HH:mm:ss.fff} {direction} {Convert.ToHexString(bytes)}");
        }
    }

    public string Trace()
    {
        lock (traceGate) return string.Join(Environment.NewLine, trace);
    }

    public async ValueTask DisposeAsync()
    {
        if (stop is null) return;
        stop.Cancel();
        try { if (worker is not null) await worker.ConfigureAwait(false); }
        finally
        {
            stop.Dispose();
            stop = null;
            worker = null;
            Status = "COM getrennt";
            Issue = null;
            lock (traceGate) trace.Clear();
        }
    }
}

internal static partial class ComPair
{
    public static string[] Ports() => SerialPort.GetPortNames().OrderBy(p => Number(p)).ToArray();

    public static int Number(string port) => PortName().IsMatch(port) && int.TryParse(port.AsSpan(3), out int n) ? n : 0;

    [GeneratedRegex(@"\ACOM[1-9][0-9]{0,3}\z", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex PortName();

    public static string? FindHhdTool()
    {
        foreach (string folder in new[] { Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86) }.Distinct())
        {
            var vendor = Path.Combine(folder, "HHD Software");
            if (!Directory.Exists(vendor)) continue;
            var cli = Directory.EnumerateFiles(vendor, "rspcli.exe", new EnumerationOptions
            {
                RecurseSubdirectories = true, MaxRecursionDepth = 4, IgnoreInaccessible = true,
                AttributesToSkip = FileAttributes.ReparsePoint
            }).FirstOrDefault();
            if (cli is not null) return cli;
        }
        return null;
    }

    public static string? FindHhdConfig()
    {
        if (FindHhdTool() is not { } cli) return null;
        string config = Path.Combine(Path.GetDirectoryName(cli)!, "vspcfg.exe");
        return File.Exists(config) ? config : null;
    }

    public static async Task Create(string labView, string device)
    {
        int a = Number(labView), b = Number(device);
        if (a == 0 || b == 0 || a == b) throw new IOException("Zwei verschiedene Windows-Portnamen eingeben, z. B. COM81 und COM82.");
        if (Ports().Any(p => Number(p) == a || Number(p) == b))
            throw new IOException("Mindestens einer der gewünschten Ports ist belegt. Zwei freie Nummern wählen oder das vorhandene Paar verbinden.");
        string cli = FindHhdTool() ?? throw new IOException("HHD rspcli.exe fehlt. Installiere den Treiber über den Hersteller.");
        // HHD ships this CLI with a requireAdministrator manifest. Windows opens the UAC prompt.
        var start = new ProcessStartInfo(cli, $"-create bridge --bridge-ports {a},{b}")
        {
            UseShellExecute = true, Verb = "runas", WindowStyle = ProcessWindowStyle.Hidden
        };
        using var process = await Task.Run(() => Process.Start(start)) ?? throw new IOException("HHD-Kommando konnte nicht gestartet werden.");
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        try { await process.WaitForExitAsync(deadline.Token); }
        catch (OperationCanceledException)
        {
            if (!process.HasExited) process.Kill();
            throw new IOException("HHD antwortet nicht. Prüfe die Portliste und die Treiberkonfiguration.");
        }
        if (process.ExitCode == unchecked((int)0x80080066))
            throw new IOException("Die HHD-Kommandozeile benötigt eine Lizenz. Öffne HHD und lege dort eine lokale Brücke an. Wähle danach Ports aktualisieren und Verbinden.");
        if (process.ExitCode != 0)
            throw new IOException($"HHD meldet 0x{process.ExitCode:X8}. Prüfe die HHD-Portliste oder lege dort eine lokale Brücke an.");
        for (int i = 0; i < 20; i++)
        {
            var ports = Ports();
            if (ports.Any(p => Number(p) == a) && ports.Any(p => Number(p) == b)) return;
            await Task.Delay(150);
        }
        throw new IOException("HHD hat bestätigt, aber Windows listet das Paar noch nicht. Aktualisiere die Portliste.");
    }
}

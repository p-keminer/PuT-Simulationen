using System.Globalization;
using System.IO;
using System.IO.Ports;
using System.Reflection;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Unicode;

namespace PuT3;

internal enum FrameMode { Token, FixedLength, Terminator }
internal enum FieldSource { Text, Hex, AdcVolts, AdcCode, Button, Port }

internal sealed record SerialSettings(int BaudRate = 9600, int DataBits = 8, Parity Parity = Parity.None,
    StopBits StopBits = StopBits.One, Handshake FlowControl = Handshake.None);

internal sealed record Framing(FrameMode Mode = FrameMode.Token, int Length = 1, string TerminatorHex = "",
    int InterByteTimeoutMs = 0);

internal sealed record Field(FieldSource Source, string Value = "", int Channel = 0, int Digits = 3,
    int Width = 0, string Pad = " ", string Decimal = ".");

internal sealed record Reply(Field[] Fields, string PrefixHex = "", string SeparatorHex = "", string SuffixHex = "",
    string EndHex = "", int DelayMs = 0, int FragmentSize = 0, int FragmentDelayMs = 0);

internal sealed record Rule(string Match, Reply? Reply, bool Hex = false);

internal sealed record FaultSettings(bool Enabled = false, int Seed = 42, double Drop = 0, double Truncate = 0,
    double Corrupt = 0, int AdditionalDelayMs = 0);

internal sealed record ProtocolProfile(int SchemaVersion, string Name, string Provenance, SerialSettings Serial,
    Framing Framing, Rule[] Rules, Reply? Unknown = null, FaultSettings? Faults = null)
{
    public static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Encoder = JavaScriptEncoder.Create(UnicodeRanges.BasicLatin, UnicodeRanges.Latin1Supplement, UnicodeRanges.GeneralPunctuation),
        WriteIndented = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: false) }
    };
    public static string BuiltIn(string name)
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream($"PuT4.Profile.{name}.json") ??
            throw new InvalidOperationException($"Profil {name} fehlt.");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    public static ProtocolProfile Parse(string text)
    {
        if (text.Length > 256_000) throw new FormatException("Das Profil darf höchstens 256.000 Zeichen enthalten.");
        var profile = JsonSerializer.Deserialize<ProtocolProfile>(text, Json) ?? throw new FormatException("Profil fehlt.");
        profile.Validate();
        return profile;
    }

    private void Validate()
    {
        Check(SchemaVersion == 1, "schemaVersion muss 1 sein.");
        Check(!string.IsNullOrWhiteSpace(Name) && Name.Length <= 100 && !string.IsNullOrWhiteSpace(Provenance)
            && Provenance.Length <= 500, "Name (max. 100 Zeichen) und Herkunft (max. 500 Zeichen) fehlen oder sind zu lang.");
        Check(Serial is { BaudRate: >= 50 and <= 4_000_000, DataBits: >= 5 and <= 8, StopBits: not StopBits.None },
            "Ungültige serielle Parameter.");
        Check(Framing is { Length: >= 1 and <= 512, InterByteTimeoutMs: >= 0 and <= 60_000 }, "Ungültiges Anfrageframing.");
        byte[] end = Bytes(Framing.TerminatorHex, true);
        Check(Framing.Mode != FrameMode.Terminator || end.Length is >= 1 and <= 16, "Ein Terminator benötigt 1–16 Bytes.");
        Check(Rules is { Length: > 0 and <= 128 }, "Das Profil benötigt 1–128 Befehlsregeln.");
        var tokens = new List<byte[]>();
        foreach (var rule in Rules)
        {
            Check(rule is not null, "Leere Befehlsregel.");
            byte[] token = Bytes(rule.Match, rule.Hex);
            Check(token.Length is >= 1 and <= 512, "Ein Befehl benötigt 1–512 Bytes.");
            Check(Framing.Mode != FrameMode.FixedLength || token.Length == Framing.Length,
                $"Befehl \"{rule.Match}\" passt nicht zur festen Anfragelänge.");
            Check(Framing.Mode != FrameMode.Terminator || token.Concat(end).ToArray().AsSpan().IndexOf(end) == token.Length,
                $"Befehl \"{rule.Match}\" überlappt den Terminator.");
            Check(!tokens.Any(other => token.AsSpan().SequenceEqual(other) ||
                Framing.Mode == FrameMode.Token && (token.AsSpan().StartsWith(other) || other.AsSpan().StartsWith(token))),
                $"Befehl \"{rule.Match}\" ist doppelt oder überlappt einen anderen Befehl.");
            tokens.Add(token);
            ValidateReply(rule.Reply);
        }
        ValidateReply(Unknown);
        Check(Faults is null || Faults is { Drop: >= 0 and <= 1, Truncate: >= 0 and <= 1,
            Corrupt: >= 0 and <= 1, AdditionalDelayMs: >= 0 and <= 60_000 }, "Ungültige Störparameter.");
    }

    private static void ValidateReply(Reply? reply)
    {
        if (reply is null) return;
        Check(reply is { DelayMs: >= 0 and <= 60_000, FragmentSize: >= 0 and <= 4096, FragmentDelayMs: >= 0 and <= 60_000 }
            && reply.Fields is { Length: <= 32 }, "Ungültige Antwortparameter.");
        int maxLength = Bytes(reply.PrefixHex, true).Length + Bytes(reply.SuffixHex, true).Length + Bytes(reply.EndHex, true).Length +
            Math.Max(0, reply.Fields.Length - 1) * Bytes(reply.SeparatorHex, true).Length;
        foreach (var field in reply.Fields)
        {
            Check(field is { Channel: >= 0 and <= 7, Digits: >= 0 and <= 9, Width: >= 0 and <= 64 } &&
                field.Pad is { Length: 1 } && field.Pad[0] is >= ' ' and <= '~' &&
                field.Decimal is "." or ",", "Ungültiges Antwortfeld.");
            maxLength += field.Source switch
            {
                FieldSource.Text => Bytes(field.Value, false).Length,
                FieldSource.Hex => Bytes(field.Value, true).Length,
                _ => Math.Max(field.Width, 16)
            };
        }
        Check(maxLength <= 4096, "Eine Antwort darf höchstens 4096 Bytes enthalten.");
    }

    private static void Check([System.Diagnostics.CodeAnalysis.DoesNotReturnIf(false)] bool condition, string message)
    {
        if (!condition) throw new FormatException(message);
    }

    public static byte[] Bytes(string? value, bool hex)
    {
        Check(value is not null, "Bytefeld fehlt.");
        if (hex) return Convert.FromHexString(string.Concat(value.Where(c => !char.IsWhiteSpace(c))));
        Check(value.All(c => c <= 127), "Textfelder erlauben ASCII. Verwende Hex für andere Bytes.");
        return Encoding.ASCII.GetBytes(value);
    }
}

internal sealed record Transmission(byte[] Bytes, int DelayMs, int FragmentSize, int FragmentDelayMs);

internal sealed class ProtocolEngine(ProtocolProfile profile, Bench bench)
{
    private readonly (byte[] Token, Reply? Reply)[] rules = profile.Rules
        .Select(r => (ProtocolProfile.Bytes(r.Match, r.Hex), r.Reply)).ToArray();
    private readonly byte[] end = ProtocolProfile.Bytes(profile.Framing.TerminatorHex, true);
    private readonly byte[] pending = new byte[528];
    private readonly Random random = new(profile.Faults?.Seed ?? 42);
    private int length;
    private bool oversize;
    private long lastByte;
    public string? Issue { get; private set; }

    // False means an incomplete frame. True with null means a complete frame with no reply.
    public bool Receive(byte value, long now, out Transmission? transmission)
    {
        transmission = null;
        int timeout = profile.Framing.InterByteTimeoutMs;
        if ((length > 0 || oversize) && timeout > 0 && now - lastByte >= timeout)
        {
            length = 0;
            oversize = false;
        }
        lastByte = now;
        pending[length++] = value;
        int payloadLength = length;
        var frame = pending.AsSpan(0, length);
        switch (profile.Framing.Mode)
        {
            case FrameMode.Token:
                bool prefix = false;
                foreach (var rule in rules)
                {
                    if (frame.SequenceEqual(rule.Token)) return Finish(rule.Reply, out transmission);
                    prefix |= rule.Token.AsSpan().StartsWith(frame);
                }
                if (prefix) return false;
                return Finish(profile.Unknown, out transmission);
            case FrameMode.FixedLength:
                if (length < profile.Framing.Length) return false;
                break;
            case FrameMode.Terminator:
                if (!frame.EndsWith(end))
                {
                    if (length == pending.Length)
                    {
                        frame[^(end.Length - 1)..].CopyTo(pending);
                        length = end.Length - 1;
                        oversize = true;
                    }
                    return false;
                }
                payloadLength -= end.Length;
                break;
        }
        if (!oversize)
            foreach (var rule in rules)
                if (pending.AsSpan(0, payloadLength).SequenceEqual(rule.Token))
                    return Finish(rule.Reply, out transmission);
        return Finish(profile.Unknown, out transmission);
    }

    private bool Finish(Reply? reply, out Transmission? transmission)
    {
        length = 0;
        oversize = false;
        transmission = null;
        Issue = null;
        byte[] answer;
        lock (bench.Gate)
        {
            if (!bench.FirstStep.Ready) { Issue = "First Step ausgeschaltet oder startet."; return true; }
            var circuit = bench.Observe(bench.Clock.Elapsed.TotalSeconds);
            if (!FirstStep.SerialWired(circuit)) { Issue = "RS-232: RX, TX und Masse prüfen."; return true; }
            if (reply == null) return true;
            using var data = new MemoryStream();
            data.Write(ProtocolProfile.Bytes(reply.PrefixHex, true));
            for (int i = 0; i < reply.Fields.Length; i++)
            {
                if (i > 0) data.Write(ProtocolProfile.Bytes(reply.SeparatorHex, true));
                if (Format(reply.Fields[i], circuit) is not { } bytes) return true;
                data.Write(bytes);
            }
            data.Write(ProtocolProfile.Bytes(reply.SuffixHex, true));
            data.Write(ProtocolProfile.Bytes(reply.EndHex, true));
            answer = data.ToArray();
        }
        int delay = reply.DelayMs;
        if (profile.Faults is { Enabled: true } faults)
        {
            if (random.NextDouble() < faults.Drop) return true;
            if (answer.Length > 0 && random.NextDouble() < faults.Truncate) Array.Resize(ref answer, answer.Length - 1);
            if (answer.Length > 0 && random.NextDouble() < faults.Corrupt) answer[random.Next(answer.Length)] ^= 1;
            delay += faults.AdditionalDelayMs;
        }
        if (answer.Length > 0) transmission = new(answer, delay, reply.FragmentSize, reply.FragmentDelayMs);
        return true;
    }

    private byte[]? Format(Field field, Circuit circuit)
    {
        string? value;
        if (field.Source is FieldSource.Text or FieldSource.Hex)
            return ProtocolProfile.Bytes(field.Value, field.Source == FieldSource.Hex);
        if (field.Source is FieldSource.AdcVolts or FieldSource.AdcCode)
        {
            var result = bench.FirstStep.ReadAdc(circuit, field.Channel, out string? fault);
            if (result is null) { Issue = fault; return null; }
            value = field.Source == FieldSource.AdcCode ? result.Code.ToString(CultureInfo.InvariantCulture) :
                result.Volts.ToString("F" + field.Digits, CultureInfo.InvariantCulture).Replace(".", field.Decimal);
        }
        else
        {
            int? level = field.Source == FieldSource.Button ? bench.FirstStep.PressedButton(circuit) :
                bench.FirstStep.ReadPort(circuit, field.Channel);
            if (level is null) { Issue = "Undefinierter P1-Pegel."; return null; }
            value = level.Value.ToString(CultureInfo.InvariantCulture);
        }
        return Encoding.ASCII.GetBytes(value.PadLeft(field.Width, field.Pad[0]));
    }
}

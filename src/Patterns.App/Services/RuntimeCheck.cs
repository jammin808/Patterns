using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using Patterns.Core.Services;
using Patterns.Rendering;
using SkiaSharp;

namespace Patterns.App.Services;

/// <summary>
/// <c>Patterns.exe --verify-runtime</c> (round 64): the built exe proves its own runtime without
/// opening a window — Skia draws and reads a pixel back, the shaper and the fonts that travel lay a
/// line out in each script they carry, libVLC loads and a LibVLC instance is
/// made from the folder beside the exe (or the machine's), the audio endpoints enumerate on
/// Windows, and the modules report what this process loaded. Round 89 (L26): on Windows the web
/// path too — a browser made as a page source makes one opens a page, its document script speaks
/// and a script answers (<see cref="WebView2Probe"/>). The report goes to the console and,
/// with <c>--report &lt;path&gt;</c>, to a file; the exit code is 0 when everything the check
/// requires is there — libVLC only with <c>--require-vlc</c>, which the full bundle's CI run
/// passes; the WebView2 runtime itself only with <c>--require-webview2</c>, though a runtime that
/// is there and cannot open a page always fails — and 1 otherwise. A wrong or missing native
/// runtime fails the build that made it, instead of a show.
/// </summary>
public static class RuntimeCheck
{
    public static int Run(string[] args)
    {
        var requireVlc = Array.IndexOf(args, "--require-vlc") >= 0;
        var requireWebView2 = Array.IndexOf(args, "--require-webview2") >= 0;
        var at = Array.IndexOf(args, "--report");
        var report = at >= 0 && at + 1 < args.Length ? args[at + 1] : null;
        var lines = new List<string>();
        var ok = true;

        var version = typeof(RuntimeCheck).Assembly.GetName().Version?.ToString() ?? "dev";
        lines.Add($"Patterns runtime check · {version} · .NET {Environment.Version} · {RuntimeInformation.OSDescription} · {RuntimeInformation.ProcessArchitecture}");
        lines.Add($"Exe: {Environment.ProcessPath ?? "(unknown)"}");

        try
        {
            using var surface = SKSurface.Create(new SKImageInfo(64, 64, SKColorType.Bgra8888, SKAlphaType.Premul));
            surface.Canvas.Clear(new SKColor(200, 30, 30));
            using var image = surface.Snapshot();
            using var pixels = image.PeekPixels();
            var pixel = pixels.GetPixelColor(3, 3);
            if (pixel.Red != 200 || pixel.Green != 30) { ok = false; lines.Add($"Skia: FAILED — drew red, read {pixel}"); }
            else lines.Add("Skia: ok — drew and read a pixel back");
        }
        catch (Exception ex)
        {
            ok = false;
            lines.Add($"Skia: FAILED — {ex.GetType().Name}: {ex.Message}");
        }

        try
        {
            var book = new FontBook();                                                               // its own, so the look-up it times is a first one
            var (drawn, words) = TextWords((text, asked) => LineShaper.Lay(text, asked, book));
            if (!drawn) ok = false;
            lines.Add(words);
        }
        catch (Exception ex)
        {
            ok = false;
            lines.Add($"Text: FAILED — {ex.GetType().Name}: {ex.Message}");
        }

        try
        {
            var vlc = VlcRuntime.Create(out var failure);
            if (vlc is null)
            {
                lines.Add($"libVLC: not loaded — {failure}");
                if (requireVlc) ok = false;
            }
            else
            {
                lines.Add($"libVLC: ok — {vlc.Version}");
                vlc.Dispose();
            }
        }
        catch (Exception ex)
        {
            lines.Add($"libVLC: FAILED — {ex.GetType().Name}: {ex.Message}");
            if (requireVlc) ok = false;
        }

        if (OperatingSystem.IsWindows())
        {
            try
            {
                lines.Add(AudioEndpoints());
            }
            catch (Exception ex)
            {
                ok = false;
                lines.Add($"Audio endpoints: FAILED — {ex.GetType().Name}: {ex.Message}");
            }
        }
        else
        {
            lines.Add("Audio endpoints: not on this platform (Windows only)");
        }

        if (OperatingSystem.IsWindows())
        {
            var (outcome, words) = WebView2Probe.Run();
            switch (outcome)
            {
                case WebView2Probe.Outcome.Ok:
                    lines.Add($"WebView2: ok — {words}");
                    break;
                case WebView2Probe.Outcome.Absent:
                    lines.Add($"WebView2: not installed — {words}");
                    if (requireWebView2) ok = false;
                    break;
                default:
                    ok = false;
                    lines.Add($"WebView2: FAILED — {words}");
                    break;
            }
        }
        else
        {
            lines.Add("WebView2: not on this platform (Windows only)");
        }

        lines.Add(Modules.Words());
        lines.Add(ok ? "RUNTIME OK" : "RUNTIME FAILED");

        var text = string.Join(Environment.NewLine, lines);
#pragma warning disable RS0030 // --verify-runtime is a console verdict by design: it prints
        Console.WriteLine(text);
        if (report is not null)
        {
            try { File.WriteAllText(report, text + Environment.NewLine); }
            catch (Exception ex) { Console.WriteLine($"(the report could not be written to {report}: {ex.Message})"); }
        }
#pragma warning restore RS0030
        return ok ? 0 : 1;
    }

    /// <summary>The scripts whose fonts travel with the app, each with a word that only a shaper draws right.</summary>
    private static readonly (string Script, string Word)[] CarriedScripts = { ("Arabic", "محمد"), ("Hebrew", "דוד"), ("Devanagari", "प्रिया"), ("Thai", "น้ำ") };

    /// <summary>
    /// What this machine makes of a text that is not plain, asked through <paramref name="lay"/>. A carried script has to be laid
    /// out in its own carried face, in the weight a plain line takes and in the one a bold name takes: another font standing in for
    /// one that did not travel would hide the loss here and not on the next machine. Chinese is the machine's own, so a machine without it is told and is no failure.
    /// </summary>
    public static (bool Ok, string Words) TextWords(Func<string, SKTypeface, LineLayout> lay)
    {
        var weights = new[] { (Name: "Regular", Asked: Typefaces.Regular), (Name: "SemiBold", Asked: Typefaces.SemiBold) };   // read here, where a Skia that does not load is caught
        var lost = (from s in CarriedScripts
                    from w in weights
                    where !IsLaidIn(lay(s.Word, w.Asked), $"Noto Sans {s.Script}", w.Asked.FontWeight)
                    select $"{s.Script} {w.Name}").ToList();
        var asked = Stopwatch.GetTimestamp();
        var chinese = lay("中", Typefaces.Regular);
        var ms = Stopwatch.GetElapsedTime(asked).TotalMilliseconds;
        var ok = lost.Count == 0 && !chinese.Failed;
        var carried = lost.Count == 0
            ? "Arabic, Hebrew, Devanagari and Thai laid out"
            : $"{string.Join(", ", lost)} not laid out in the font that travels";
        var han = chinese.Failed ? "中: could not be laid out"
            : chinese.Missing.Length > 0 ? "中: no font here"
            : string.Create(CultureInfo.InvariantCulture, $"中 by '{chinese.Runs[0].Face.FamilyName}' in {ms:0} ms");
        return (ok, $"Text: {(ok ? "ok" : "FAILED")} — {carried}; {han}");
    }

    private static bool IsLaidIn(LineLayout line, string family, int weight)
        => !line.Failed && line.Missing.Length == 0 && line.Runs.Count > 0
           && line.Runs.All(r => r.Face.FamilyName.StartsWith(family, StringComparison.Ordinal) && r.Face.FontWeight == weight);

    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    private static string AudioEndpoints()
    {
        using var enumerator = new NAudio.CoreAudioApi.MMDeviceEnumerator();
        var render = enumerator.EnumerateAudioEndPoints(NAudio.CoreAudioApi.DataFlow.Render, NAudio.CoreAudioApi.DeviceState.Active).Count;
        var capture = enumerator.EnumerateAudioEndPoints(NAudio.CoreAudioApi.DataFlow.Capture, NAudio.CoreAudioApi.DeviceState.Active).Count;
        return $"Audio endpoints: ok — {render} render, {capture} capture";
    }
}

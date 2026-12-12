using System.Net.WebSockets;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json.Nodes;

// Das Plugin steuert Windows-Programme über Windows-APIs und läuft nur unter Windows.
[assembly: System.Runtime.Versioning.SupportedOSPlatform("windows")]

namespace CopilotControl;

/// <summary>
/// Copilot-Taste für BullDeck (Stream-Deck-Plugin-Format):
///  • Word, Excel, PowerPoint, Outlook (klassisch und neu), OneNote, Edge aktiv → Copilot-Bereich ein-/ausblenden
///  • sonst → Copilot-App nach vorne holen bzw. starten (ist sie schon vorne: minimieren)
/// Start: CopilotControl.exe -port P -pluginUUID U -registerEvent registerPlugin -info {...}
///        CopilotControl.exe probe [--all]   → nach 5 s: aktives Fenster und Copilot-Schaltflächen (copilot-probe.log)
/// </summary>
public static class CopilotControlPlugin
{
    public const string ActionUuid = "com.github.bullworks-at.copilotcontrol.toggle";

    [DllImport("user32.dll")] static extern bool SetProcessDpiAwarenessContext(IntPtr ctx);

    sealed class Ctx { public JsonObject Settings = new(); public string Title = ""; public string? Image; }

    static readonly Dictionary<string, Ctx> Contexts = new();
    static readonly object Lock = new();
    static ClientWebSocket? _ws;
    static readonly SemaphoreSlim SendLock = new(1, 1);
    static Worker _worker = null!;
    static Desktop _desktop = null!;
    static Timer? _tick;

    // Zuletzt gesehenes Ziel (Anzeige auf der Taste)
    static Target _target = Target.App;
    static bool? _paneOpen;
    static string? _icon;
    static IntPtr _lastWindow;

    public static int Main(string[] args)
    {
        try { SetProcessDpiAwarenessContext(new IntPtr(-4)); } catch (EntryPointNotFoundException) { }
        _worker = new Worker();
        _desktop = new Desktop();
        if (args.Length > 0 && args[0] == "probe") return Probe(args.Contains("--all"));

        Log.ToFile(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "bullworks-at", "CopilotControl", "copilot-control.log"));
        string Arg(string n) { int i = Array.IndexOf(args, n); return i >= 0 && i + 1 < args.Length ? args[i + 1] : throw new ArgumentException($"{n} fehlt"); }
        var port = int.Parse(Arg("-port"));
        var uuid = Arg("-pluginUUID");
        var reg = Arg("-registerEvent");

        _ws = new ClientWebSocket();
        _ws.ConnectAsync(new Uri($"ws://127.0.0.1:{port}"), default).GetAwaiter().GetResult();
        Send(new JsonObject { ["event"] = reg, ["uuid"] = uuid });
        Log.Info("Copilot-Control-Plugin verbunden");

        // Alle 0,5 s: welches Programm ist vorne, ist der Copilot-Bereich offen?
        _tick = new Timer(_ => Poll(), null, 500, 500);

        var buf = new byte[1 << 16];
        while (_ws.State == WebSocketState.Open)
        {
            var ms = new MemoryStream();
            WebSocketReceiveResult r;
            try
            {
                do { r = _ws.ReceiveAsync(buf, default).GetAwaiter().GetResult(); ms.Write(buf, 0, r.Count); }
                while (!r.EndOfMessage && r.MessageType != WebSocketMessageType.Close);
            }
            catch (WebSocketException) { break; }
            if (r.MessageType == WebSocketMessageType.Close) break;
            try { Handle(JsonNode.Parse(Encoding.UTF8.GetString(ms.ToArray()))!.AsObject()); }
            catch (Exception e) { Log.Error("Nachricht: " + e.Message); }
        }
        _tick.Dispose();
        _worker.Dispose();
        return 0;
    }

    static void Send(JsonObject m)
    {
        var ws = _ws;
        if (ws?.State != WebSocketState.Open) return;
        SendLock.Wait();
        try { ws.SendAsync(Encoding.UTF8.GetBytes(m.ToJsonString()), WebSocketMessageType.Text, true, default).GetAwaiter().GetResult(); }
        catch (Exception) { }
        finally { SendLock.Release(); }
    }

    static void Handle(JsonObject m)
    {
        var ev = (string?)m["event"]; var ctx = (string?)m["context"];
        var settings = m["payload"]?["settings"] as JsonObject;
        switch (ev)
        {
            case "willAppear":
                if ((string?)m["action"] != ActionUuid) return;
                lock (Lock) Contexts[ctx!] = new Ctx { Settings = (JsonObject?)settings?.DeepClone() ?? new JsonObject() };
                UpdateKey(ctx!);
                break;
            case "willDisappear":
                lock (Lock) Contexts.Remove(ctx!);
                break;
            case "didReceiveSettings":
                lock (Lock) if (Contexts.TryGetValue(ctx!, out var c)) c.Settings = (JsonObject?)settings?.DeepClone() ?? new JsonObject();
                UpdateKey(ctx!);
                break;
            case "titleParametersDidChange":
                lock (Lock) if (Contexts.TryGetValue(ctx!, out var tc)) tc.Title = (string?)m["payload"]?["title"] ?? "";
                UpdateKey(ctx!);
                break;
            case "keyDown":
                Press(ctx!);
                break;
        }
    }

    static KeySettings SettingsOf(string ctx)
    {
        lock (Lock) return Contexts.TryGetValue(ctx, out var c) ? KeySettings.Parse(c.Settings) with { Title = c.Title } : KeySettings.Parse(null);
    }

    static void Press(string ctx)
    {
        var s = SettingsOf(ctx);
        // Ein Tastendruck am Deck ändert das aktive Fenster nicht – es ist noch das Programm, in dem du arbeitest.
        var (hwnd, proc) = Desktop.Foreground();
        var t = Targets.Classify(proc);
        if (t == Target.App)
        {
            Desktop.App(hwnd, proc, s.MinimizeApp, s.AppUri);
            return;
        }
        _worker.Post(() =>
        {
            if (_desktop.Toggle(hwnd, t))
            {
                Log.Info($"Copilot in {Targets.Label(t)} umgeschaltet");
                Thread.Sleep(400);
                SetState(t, _desktop.PaneOpen(hwnd));
                return;
            }
            if (Targets.FallbackShortcut(t) is { } combo)
            {
                Log.Info($"Copilot-Schaltfläche in {Targets.Label(t)} nicht gefunden – Tastenkombination {combo}");
                Input.Combo(combo);
                return;
            }
            Log.Warn($"Copilot-Schaltfläche in {Targets.Label(t)} nicht gefunden (Lizenz? Menüband ausgeblendet?) – öffne die Copilot-App");
            Send(new JsonObject { ["event"] = "showAlert", ["context"] = ctx });
            Desktop.App(hwnd, proc, false, s.AppUri);
        });
    }

    static void Poll()
    {
        bool any; lock (Lock) any = Contexts.Count > 0;
        if (!any || _worker.Pending > 2) return;
        var (hwnd, proc, pid) = Desktop.ForegroundEx();
        var t = Targets.Classify(proc);
        // Symbol des Programms, auf das der nächste Druck wirkt (bei „App“: die Copilot-App, falls sie läuft)
        var icon = t == Target.App ? CopilotAppIcon() : AppIcons.ForExe(AppIcons.ExePath(pid));
        if (icon != _icon) { _icon = icon; _target = (Target)(-1); }   // erzwingt neues Bild
        if (t == Target.App) { _lastWindow = IntPtr.Zero; SetState(t, null); return; }
        // Suche/Zustand auf dem UI-Automation-Thread; neue Fenster werden einmal durchsucht
        _worker.Post(() =>
        {
            if (hwnd != _lastWindow) { _lastWindow = hwnd; _desktop.Button(hwnd, t); }
            SetState(t, _desktop.PaneOpen(hwnd));
        });
    }

    static string? _appIcon;
    static long _appIconAt = -100_000;

    /// <summary>Symbol der Copilot-App (alle 10 s neu nachsehen, ob sie läuft).</summary>
    static string? CopilotAppIcon()
    {
        if (Environment.TickCount64 - _appIconAt < 10_000) return _appIcon;
        _appIconAt = Environment.TickCount64;
        return _appIcon = AppIcons.ForExe(AppIcons.ExePathOf(Targets.AppProcesses)) ?? _appIcon;
    }

    static void SetState(Target t, bool? open)
    {
        if (t == _target && open == _paneOpen) return;
        _target = t; _paneOpen = open;
        List<string> all;
        lock (Lock) all = Contexts.Keys.ToList();
        foreach (var c in all) UpdateKey(c);
    }

    static void UpdateKey(string ctx)
    {
        var img = KeyImages.DataUrl(KeyView.For(_target, _paneOpen, SettingsOf(ctx), _icon));
        lock (Lock) { if (!Contexts.TryGetValue(ctx, out var c) || c.Image == img) return; c.Image = img; }
        Send(new JsonObject { ["event"] = "setImage", ["context"] = ctx, ["payload"] = new JsonObject { ["image"] = img, ["target"] = 0 } });
    }

    static int Probe(bool all)
    {
        Console.WriteLine("Klicke in den nächsten 5 Sekunden in das Programm, das geprüft werden soll (Word, Outlook, Edge …).");
        for (int i = 5; i > 0; i--) { Console.Write($"{i} "); Thread.Sleep(1000); }
        Console.WriteLine();
        var text = $"Copilot Control probe {DateTime.Now:yyyy-MM-dd HH:mm:ss}\n" + _worker.Run(() => _desktop.Probe(all)).GetAwaiter().GetResult();
        Console.WriteLine(text);
        var log = Path.Combine(AppContext.BaseDirectory, "copilot-probe.log");
        File.WriteAllText(log, text);
        Console.WriteLine($"Gespeichert: {log}");
        return 0;
    }
}

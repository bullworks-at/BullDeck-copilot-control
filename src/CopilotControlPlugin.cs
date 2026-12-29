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
    /// <summary>Diktat vom Tablet: gedrückt halten und sprechen, der Text landet im Copilot-Eingabefeld (über BullDeck).</summary>
    public const string DictateUuid = "com.github.bullworks-at.copilotcontrol.dictate";
    /// <summary>Senden: Enter im Copilot-Eingabefeld.</summary>
    public const string SendUuid = "com.github.bullworks-at.copilotcontrol.send";
    /// <summary>Löschen: laufendes Diktat abbrechen, sonst den zuletzt diktierten Text wieder entfernen.</summary>
    public const string ClearUuid = "com.github.bullworks-at.copilotcontrol.clear";

    // Zuletzt eingefügtes Diktat (zum Löschen): Fenster, Ziel, Länge
    static IntPtr _lastInsertWindow; static Target _lastInsertTarget; static int _lastInsertLength;

    [DllImport("user32.dll")] static extern bool SetProcessDpiAwarenessContext(IntPtr ctx);

    sealed class Ctx
    {
        public string Action = ActionUuid; public JsonObject Settings = new(); public string Title = ""; public string? Image;
        // Diktat: läuft es, und in welchem Fenster wurde es begonnen
        public bool Listening, Answered, Unavailable; public int Session; public IntPtr Window; public Target Target;
    }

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
                var act = (string?)m["action"];
                if (act is not (ActionUuid or DictateUuid or SendUuid or ClearUuid)) return;
                lock (Lock) Contexts[ctx!] = new Ctx { Action = act, Settings = (JsonObject?)settings?.DeepClone() ?? new JsonObject() };
                UpdateKey(ctx!);
                // BullDeck fragen, ob das Tablet diktieren kann (OpenDeck/Stream Deck antworten nicht → Taste bleibt normal)
                if (act == DictateUuid)
                    Send(new JsonObject { ["event"] = "bulldeck.dictation", ["context"] = ctx, ["payload"] = new JsonObject { ["action"] = "status" } });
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
                switch (ActionOf(ctx!))
                {
                    case DictateUuid: DictateStart(ctx!); break;
                    case SendUuid: SendEnter(ctx!); break;
                    case ClearUuid: Clear(); break;
                    case ActionUuid: Press(ctx!); break;
                }
                break;
            case "keyUp":
                if (ActionOf(ctx!) == DictateUuid) DictateStop(ctx!);
                break;
            case "bulldeck.dictation":
                OnDictation(ctx!, m["payload"] as JsonObject);
                break;
        }
    }

    static string? ActionOf(string ctx) { lock (Lock) return Contexts.TryGetValue(ctx, out var c) ? c.Action : null; }

    static string Str(JsonObject? s, string k) => s?[k] is JsonValue v && v.TryGetValue<string>(out var x) ? x.Trim() : "";

    // ------------------------------------------------------------------ Diktat vom Tablet

    /// <summary>
    /// Taste gedrückt: Fenster merken und BullDeck bitten, am Tablet zuzuhören (Ereignis „bulldeck.dictation“, nur BullDeck).
    /// Loslassen beendet; der erkannte Text kommt zurück und wird ins Copilot-Eingabefeld getippt.
    /// </summary>
    static void DictateStart(string ctx)
    {
        var (hwnd, proc) = Desktop.Foreground();
        string lang; int session;
        lock (Lock)
        {
            if (!Contexts.TryGetValue(ctx, out var c)) return;
            if (c.Unavailable) { Send(new JsonObject { ["event"] = "showAlert", ["context"] = ctx }); return; }
            c.Window = hwnd; c.Target = Targets.Classify(proc); c.Listening = true; c.Answered = false;
            lang = Str(c.Settings, "lang");
            session = ++c.Session;
        }
        // Ohne BullDeck (OpenDeck, Stream Deck) kommt keine Antwort: nach 4 s wieder normal anzeigen
        Task.Delay(4000).ContinueWith(_ => Expire(ctx, session, needAnswer: true));
        UpdateKey(ctx);
        Send(new JsonObject { ["event"] = "bulldeck.dictation", ["context"] = ctx, ["payload"] = new JsonObject { ["action"] = "start", ["lang"] = lang } });
    }

    static void DictateStop(string ctx)
    {
        int session;
        lock (Lock) { if (!Contexts.TryGetValue(ctx, out var c)) return; session = c.Session; }
        Send(new JsonObject { ["event"] = "bulldeck.dictation", ["context"] = ctx, ["payload"] = new JsonObject { ["action"] = "stop" } });
        // Sicherung: kommt nach dem Loslassen kein Ergebnis mehr, Taste nach 15 s wieder normal
        Task.Delay(15000).ContinueWith(_ => Expire(ctx, session, needAnswer: false));
    }

    static void Expire(string ctx, int session, bool needAnswer)
    {
        lock (Lock)
        {
            if (!Contexts.TryGetValue(ctx, out var c) || c.Session != session || !c.Listening) return;
            if (needAnswer && c.Answered) return;
            c.Listening = false;
        }
        if (needAnswer) { Log.Warn("Diktat: keine Antwort – nur mit BullDeck und verbundenem Tablet"); Send(new JsonObject { ["event"] = "showAlert", ["context"] = ctx }); }
        UpdateKey(ctx);
    }

    static void OnDictation(string ctx, JsonObject? p)
    {
        var state = Str(p, "state");
        var text = p?["text"] is JsonValue tv && tv.TryGetValue<string>(out var t) ? t : "";
        IntPtr hwnd; Target target; bool autoSend;
        lock (Lock)
        {
            if (!Contexts.TryGetValue(ctx, out var c)) return;
            if (state is "available" or "unavailable" && !c.Listening)
            {
                c.Unavailable = state == "unavailable";
                hwnd = IntPtr.Zero; target = Target.App; autoSend = false;
                goto update;
            }
            c.Answered = true;
            if (state is "final" or "stopped" or "error" or "unavailable") c.Listening = false;
            hwnd = c.Window; target = c.Target; autoSend = Str(c.Settings, "autoSend") == "1";
        }
        update:
        UpdateKey(ctx);
        if (state is "available") return;
        switch (state)
        {
            case "final" when text.Trim().Length > 0:
                _worker.Post(() => InsertText(hwnd, target, text.Trim(), autoSend));
                break;
            case "error" or "unavailable":
                Log.Warn($"Diktat: {Str(p, "error")}");
                Send(new JsonObject { ["event"] = "showAlert", ["context"] = ctx });
                break;
        }
    }

    /// <summary>Text ins Copilot-Eingabefeld des gemerkten Fensters tippen (Fenster vorher nach vorne holen).</summary>
    static void InsertText(IntPtr hwnd, Target target, string text, bool send)
    {
        if (hwnd != IntPtr.Zero && Desktop.Foreground().hwnd != hwnd) WindowFocus.Activate(hwnd);
        _desktop.FocusInput(hwnd, target);
        Input.Type(text);
        if (send) { Thread.Sleep(60); Input.Combo("enter"); }
        lock (Lock) { _lastInsertWindow = send ? IntPtr.Zero : hwnd; _lastInsertTarget = target; _lastInsertLength = send ? 0 : text.Length; }
        Log.Info($"Diktat eingefügt ({text.Length} Zeichen) in {Targets.Label(target)}{(send ? ", gesendet" : "")}");
    }

    /// <summary>
    /// Löschen-Taste: läuft ein Diktat, wird es abgebrochen (nichts wird eingefügt). Sonst wird der zuletzt
    /// diktierte (noch nicht gesendete) Text entfernt – im gefundenen Copilot-Eingabefeld ganz geleert,
    /// sonst nur so viele Zeichen zurück, wie eingefügt wurden (damit nie etwas anderes gelöscht wird).
    /// </summary>
    static void Clear()
    {
        List<string> running;
        lock (Lock) running = Contexts.Where(c => c.Value.Action == DictateUuid && c.Value.Listening).Select(c => c.Key).ToList();
        if (running.Count > 0)
        {
            foreach (var c in running)
            {
                lock (Lock) if (Contexts.TryGetValue(c, out var k)) { k.Listening = false; k.Session++; }
                Send(new JsonObject { ["event"] = "bulldeck.dictation", ["context"] = c, ["payload"] = new JsonObject { ["action"] = "cancel" } });
                UpdateKey(c);
            }
            Log.Info("Diktat abgebrochen");
            return;
        }
        IntPtr hwnd; Target t; int len;
        lock (Lock) { hwnd = _lastInsertWindow; t = _lastInsertTarget; len = _lastInsertLength; _lastInsertLength = 0; }
        if (hwnd == IntPtr.Zero || len == 0) return;
        _worker.Post(() =>
        {
            if (Desktop.Foreground().hwnd != hwnd) WindowFocus.Activate(hwnd);
            if (_desktop.FocusInput(hwnd, t)) { Input.Combo("ctrl+a"); Input.Combo("delete"); }
            else for (int i = 0; i < len; i++) Input.Combo("backspace");
            Log.Info("Diktierten Text gelöscht");
        });
    }

    /// <summary>Senden-Taste: Copilot-Eingabefeld suchen (falls gefunden) und Enter drücken.</summary>
    static void SendEnter(string ctx)
    {
        var (hwnd, proc) = Desktop.Foreground();
        var t = Targets.Classify(proc);
        lock (Lock) _lastInsertLength = 0;   // gesendet: nichts mehr zum Löschen
        _worker.Post(() => { _desktop.FocusInput(hwnd, t); Input.Combo("enter"); });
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
        lock (Lock) all = Contexts.Where(c => c.Value.Action == ActionUuid).Select(c => c.Key).ToList();
        foreach (var c in all) UpdateKey(c);
    }

    static void UpdateKey(string ctx)
    {
        string img;
        lock (Lock)
        {
            if (!Contexts.TryGetValue(ctx, out var k)) return;
            img = k.Action switch
            {
                DictateUuid => KeyImages.DataUrl(k.Unavailable ? KeyImages.DictateUnavailableSvg() : KeyImages.DictateSvg(k.Listening, k.Title)),
                SendUuid => KeyImages.DataUrl(KeyImages.SendSvg(k.Title)),
                ClearUuid => KeyImages.DataUrl(KeyImages.ClearSvg(k.Title)),
                _ => KeyImages.DataUrl(KeyView.For(_target, _paneOpen, KeySettings.Parse(k.Settings) with { Title = k.Title }, _icon)),
            };
        }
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

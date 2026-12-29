using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace CopilotControl;

/// <summary>
/// Zugriff auf Windows: aktives Fenster, Copilot-Schaltfläche per UI Automation suchen und auslösen,
/// Copilot-App öffnen. Alle UI-Automation-Aufrufe laufen auf einem eigenen MTA-Thread (siehe <see cref="Worker"/>).
/// </summary>
public sealed class Desktop
{
    delegate bool EnumProc(IntPtr h, IntPtr l);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport("user32.dll")] static extern bool EnumChildWindows(IntPtr parent, EnumProc cb, IntPtr l);
    [DllImport("user32.dll")] static extern bool IsWindow(IntPtr h);
    [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr h, int cmd);
    [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr h, uint flags);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowTextW(IntPtr h, StringBuilder s, int n);
    [DllImport("user32.dll")] static extern IntPtr SendMessageTimeoutW(IntPtr h, uint msg, IntPtr w, IntPtr l, uint flags, uint timeout, out IntPtr result);

    const uint WM_GETOBJECT = 0x003D, GA_ROOT = 2;
    const int SW_MINIMIZE = 6;
    static readonly IntPtr OBJID_CLIENT = new(-4);

    IUIAutomation? _uia;
    IUIAutomation Uia => _uia ??= (IUIAutomation)new CUIAutomation();

    /// <summary>Gefundene Copilot-Schaltfläche je Fenster (null = gesucht, nicht gefunden) und Zeitpunkt der Suche.</summary>
    readonly Dictionary<IntPtr, (IUIAutomationElement? el, long at)> _found = new();
    readonly Dictionary<IntPtr, long> _nudged = new();

    /// <summary>Aktives Hauptfenster und sein Prozessname.</summary>
    public static (IntPtr hwnd, string process) Foreground() { var f = ForegroundEx(); return (f.hwnd, f.process); }

    /// <summary>Aktives Hauptfenster, Prozessname und Prozess-ID.</summary>
    public static (IntPtr hwnd, string process, int pid) ForegroundEx()
    {
        var h = GetForegroundWindow();
        if (h == IntPtr.Zero) return (IntPtr.Zero, "", 0);
        var root = GetAncestor(h, GA_ROOT);
        if (root != IntPtr.Zero) h = root;
        GetWindowThreadProcessId(h, out var pid);
        try { using var p = Process.GetProcessById((int)pid); return (h, p.ProcessName, (int)pid); }
        catch (ArgumentException) { return (h, "", (int)pid); }
        catch (InvalidOperationException) { return (h, "", (int)pid); }
    }

    /// <summary>Chromium/WebView2 baut den Bedienungshilfen-Baum erst nach WM_GETOBJECT auf.</summary>
    void Nudge(IntPtr top)
    {
        var now = Environment.TickCount64;
        if (_nudged.TryGetValue(top, out var t) && now - t < 20_000) return;
        if (_nudged.Count > 200) _nudged.Clear();
        _nudged[top] = now;
        var hs = new List<IntPtr> { top };
        EnumChildWindows(top, (h, _) => { hs.Add(h); return true; }, IntPtr.Zero);
        foreach (var h in hs) SendMessageTimeoutW(h, WM_GETOBJECT, IntPtr.Zero, OBJID_CLIENT, 0x0002, 250, out _);
    }

    IEnumerable<IUIAutomationElement> Clickables(IntPtr hwnd)
    {
        IUIAutomationElementArray? all;
        try { all = Uia.ElementFromHandle(hwnd).FindAll(UiaIds.ScopeDescendants, Uia.CreateTrueCondition()); }
        catch (COMException) { yield break; }
        catch (InvalidCastException) { yield break; }
        if (all == null) yield break;
        int n;
        try { n = all.Length; } catch (COMException) { yield break; }
        for (int i = 0; i < n; i++)
        {
            IUIAutomationElement el; int type;
            try { el = all.GetElement(i); type = el.CurrentControlType; } catch (COMException) { continue; }
            if (type is UiaIds.ButtonControl or UiaIds.SplitButtonControl or UiaIds.MenuItemControl or UiaIds.TabItemControl or UiaIds.ListItemControl)
                yield return el;
        }
    }

    /// <summary>Copilot-Schaltfläche im Fenster; bevorzugt eine mit Umschalt-Funktion (zeigt, ob der Bereich offen ist).</summary>
    IUIAutomationElement? Search(IntPtr hwnd, Target target)
    {
        if (Targets.IsChromium(target)) { Nudge(hwnd); Thread.Sleep(150); }
        IUIAutomationElement? first = null;
        foreach (var el in Clickables(hwnd))
        {
            string name;
            try { name = el.CurrentName ?? ""; } catch (COMException) { continue; }
            if (!Targets.ButtonNames.IsMatch(name)) continue;
            if (Pattern<IUIAutomationTogglePattern>(el, UiaIds.TogglePattern) != null) return el;
            first ??= el;
        }
        return first;
    }

    /// <summary>Gespeicherte Schaltfläche (falls noch gültig), sonst neu suchen – höchstens alle 10 s, wenn nichts gefunden wurde.</summary>
    internal IUIAutomationElement? Button(IntPtr hwnd, Target target, bool force = false)
    {
        if (hwnd == IntPtr.Zero || !IsWindow(hwnd)) return null;
        var now = Environment.TickCount64;
        if (_found.TryGetValue(hwnd, out var c))
        {
            if (c.el != null)
            {
                try { _ = c.el.CurrentName; return c.el; } catch (COMException) { }   // Element weg → neu suchen
            }
            else if (!force && now - c.at < 10_000) return null;
        }
        if (_found.Count > 100) _found.Clear();
        var el = Search(hwnd, target);
        _found[hwnd] = (el, now);
        if (el == null) Log.Debug($"Copilot-Schaltfläche in {Targets.Label(target)} nicht gefunden");
        return el;
    }

    static T? Pattern<T>(IUIAutomationElement el, int id) where T : class
    {
        try
        {
            var iid = typeof(T).GUID;
            var p = el.GetCurrentPatternAs(id, ref iid);
            if (p == IntPtr.Zero) return null;
            var o = (T)Marshal.GetObjectForIUnknown(p);
            Marshal.Release(p);
            return o;
        }
        catch (COMException) { return null; }
        catch (InvalidCastException) { return null; }
    }

    /// <summary>
    /// Eingabefeld von Copilot im Fenster suchen und hineinsetzen (Fokus). false = nicht gefunden –
    /// dann bleibt der Fokus, wo er ist (z. B. schon im Copilot-Feld).
    /// </summary>
    public bool FocusInput(IntPtr hwnd, Target target)
    {
        if (hwnd == IntPtr.Zero || !IsWindow(hwnd)) return false;
        if (Targets.IsChromium(target) || target == Target.App) { Nudge(hwnd); Thread.Sleep(100); }
        IUIAutomationElementArray? all;
        try { all = Uia.ElementFromHandle(hwnd).FindAll(UiaIds.ScopeDescendants, Uia.CreateTrueCondition()); }
        catch (COMException) { return false; }
        catch (InvalidCastException) { return false; }
        if (all == null) return false;
        int n;
        try { n = all.Length; } catch (COMException) { return false; }
        IUIAutomationElement? edit = null;
        for (int i = 0; i < n && edit == null; i++)
        {
            try
            {
                var el = all.GetElement(i);
                var type = el.CurrentControlType;
                if (type is not (UiaIds.EditControl or UiaIds.DocumentControl)) continue;
                var name = el.CurrentName ?? "";
                // In der Copilot-App ist das einzige Eingabefeld gemeint, auch ohne passende Beschriftung
                if (Targets.InputNames.IsMatch(name) || (target == Target.App && type == UiaIds.EditControl)) edit = el;
            }
            catch (COMException) { }
        }
        if (edit == null) { Log.Debug($"Copilot-Eingabefeld in {Targets.Label(target)} nicht gefunden"); return false; }
        try { edit.SetFocus(); Thread.Sleep(80); return true; }
        catch (COMException e) { Log.Debug("Eingabefeld: " + e.Message); return false; }
    }

    /// <summary>Ist der Copilot-Bereich offen? null = nicht feststellbar. Sucht nicht neu (nur gespeicherte Schaltfläche).</summary>
    public bool? PaneOpen(IntPtr hwnd)
    {
        if (!_found.TryGetValue(hwnd, out var c) || c.el == null) return null;
        try { return Pattern<IUIAutomationTogglePattern>(c.el, UiaIds.TogglePattern)?.CurrentToggleState is int s ? s == 1 : null; }
        catch (COMException) { return null; }
    }

    /// <summary>Copilot-Bereich umschalten. false = Schaltfläche nicht gefunden bzw. nicht auslösbar.</summary>
    public bool Toggle(IntPtr hwnd, Target target)
    {
        var el = Button(hwnd, target, force: true);
        if (el == null) return false;
        try
        {
            if (Pattern<IUIAutomationTogglePattern>(el, UiaIds.TogglePattern) is { } tp) { tp.Toggle(); return true; }
            if (Pattern<IUIAutomationInvokePattern>(el, UiaIds.InvokePattern) is { } ip) { ip.Invoke(); return true; }
        }
        catch (COMException e) { Log.Debug("Copilot-Schaltfläche: " + e.Message); }
        _found.Remove(hwnd);
        return false;
    }

    /// <summary>Copilot-App: ist sie vorne, wird sie minimiert (optional); sonst nach vorne geholt bzw. gestartet.</summary>
    public static void App(IntPtr foreground, string foregroundProcess, bool minimizeIfFront, string? uri)
    {
        if (minimizeIfFront && Targets.AppProcesses.Contains(foregroundProcess, StringComparer.OrdinalIgnoreCase))
        {
            ShowWindow(foreground, SW_MINIMIZE);
            return;
        }
        if (WindowFocus.Activate(Targets.AppProcesses)) return;
        var cmd = string.IsNullOrWhiteSpace(uri) ? Targets.DefaultAppUri : uri.Trim();
        try { Process.Start(new ProcessStartInfo(cmd) { UseShellExecute = true }); }
        catch (Exception e) { Log.Error($"Copilot-App starten ({cmd}): {e.Message}"); }
    }

    /// <summary>Diagnose: aktives Fenster und alle Schaltflächen, deren Name „Copilot“ enthält (mit --all: alle).</summary>
    public string Probe(bool all)
    {
        var sb = new StringBuilder();
        var (h, proc) = Foreground();
        var t = Targets.Classify(proc);
        var title = new StringBuilder(512);
        GetWindowTextW(h, title, title.Capacity);
        sb.AppendLine($"Aktives Fenster: \"{title}\"  Prozess: {proc}  → Ziel: {t} ({Targets.Label(t)})");
        if (h == IntPtr.Zero) return sb.ToString();
        Nudge(h);
        Thread.Sleep(800);
        int count = 0;
        foreach (var el in Clickables(h))
        {
            try
            {
                var name = el.CurrentName ?? "";
                if (!all && !name.Contains("copilot", StringComparison.OrdinalIgnoreCase)) continue;
                bool toggle = Pattern<IUIAutomationTogglePattern>(el, UiaIds.TogglePattern) != null;
                sb.AppendLine($"  [{el.CurrentControlType}] \"{name}\"  id={el.CurrentAutomationId}  {(Targets.ButtonNames.IsMatch(name) ? "← erkannt" : "")}{(toggle ? " (umschaltbar)" : "")}");
                count++;
            }
            catch (COMException) { }
        }
        sb.AppendLine(count == 0 ? "  (keine passenden Schaltflächen)" : $"  {count} Schaltflächen");
        var found = Search(h, t);
        sb.AppendLine($"Copilot-Schaltfläche: {(found != null ? "gefunden" : "NICHT gefunden")}");
        return sb.ToString();
    }
}

/// <summary>Ein MTA-Thread, auf dem alle UI-Automation-Aufrufe nacheinander laufen.</summary>
public sealed class Worker : IDisposable
{
    readonly System.Collections.Concurrent.BlockingCollection<Action> _q = new();
    readonly Thread _t;

    public Worker()
    {
        _t = new Thread(() => { foreach (var a in _q.GetConsumingEnumerable()) { try { a(); } catch (Exception e) { Log.Error(e.Message); } } })
        { IsBackground = true, Name = "copilot-uia" };
        _t.SetApartmentState(ApartmentState.MTA);
        _t.Start();
    }

    public void Post(Action a) => _q.Add(a);

    public Task<T> Run<T>(Func<T> f)
    {
        var tcs = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        _q.Add(() => { try { tcs.SetResult(f()); } catch (Exception e) { tcs.SetException(e); } });
        return tcs.Task;
    }

    /// <summary>Wartende Aufträge (zum Überspringen von Abfragen, wenn viel los ist).</summary>
    public int Pending => _q.Count;

    public void Dispose() => _q.CompleteAdding();
}

using System.Text.RegularExpressions;

namespace CopilotControl;

/// <summary>Wohin ein Druck auf die Copilot-Taste wirkt.</summary>
public enum Target { App, Word, Excel, PowerPoint, Outlook, OutlookNew, OneNote, Edge }

/// <summary>Zuordnung Programm → Ziel und was die Taste dazu zeigt (ohne Windows-Zugriffe, testbar).</summary>
public static class Targets
{
    static readonly Dictionary<string, Target> ByProcess = new(StringComparer.OrdinalIgnoreCase)
    {
        ["WINWORD"] = Target.Word,
        ["EXCEL"] = Target.Excel,
        ["POWERPNT"] = Target.PowerPoint,
        ["OUTLOOK"] = Target.Outlook,     // klassisches Outlook
        ["olk"] = Target.OutlookNew,      // neues Outlook
        ["ONENOTE"] = Target.OneNote,
        ["msedge"] = Target.Edge,
    };

    /// <summary>Prozessname (ohne .exe) des aktiven Fensters → Ziel; alles andere öffnet die Copilot-App.</summary>
    public static Target Classify(string? processName)
    {
        if (string.IsNullOrEmpty(processName)) return Target.App;
        var n = processName.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? processName[..^4] : processName;
        return ByProcess.TryGetValue(n, out var t) ? t : Target.App;
    }

    public static bool IsOffice(Target t) => t is Target.Word or Target.Excel or Target.PowerPoint or Target.Outlook or Target.OutlookNew or Target.OneNote;

    /// <summary>Chromium-basiert (neues Outlook, Edge): Bedienungshilfen erst „anstupsen“.</summary>
    public static bool IsChromium(Target t) => t is Target.OutlookNew or Target.Edge;

    public static string Label(Target t) => t switch
    {
        Target.Word => "Word",
        Target.Excel => "Excel",
        Target.PowerPoint => "PowerPoint",
        Target.Outlook or Target.OutlookNew => "Outlook",
        Target.OneNote => "OneNote",
        Target.Edge => "Edge",
        _ => "App",
    };

    /// <summary>
    /// Copilot-Schaltfläche im Menüband bzw. in der Edge-Leiste: Beschriftung beginnt mit „Copilot“
    /// (auch „Microsoft 365 Copilot“, „Copilot (Strg+Umschalt+.)“), aber keine Werbe-/Hilfeeinträge.
    /// </summary>
    public static readonly Regex ButtonNames = new(
        @"^\s*(microsoft\s+365\s+)?copilot\s*(\(.*\))?\s*$|^\s*copilot\s*[-–:]\s*(bereich|chat|pane|öffnen|open)",
        RegexOptions.IgnoreCase);

    /// <summary>
    /// Eingabefeld des Copilot-Bereichs (Edit/Document): Beschriftung nennt Copilot oder ist eine typische
    /// Aufforderung („Nachricht an Copilot“, „Frag Copilot“, „Ask Copilot“, „Message Copilot“ …). Nicht an allen Versionen verifiziert.
    /// </summary>
    public static readonly Regex InputNames = new(
        @"copilot|^\s*(nachricht|message|frag|fragen|ask|prompt|chat)\b",
        RegexOptions.IgnoreCase);

    /// <summary>Tastenkombination, falls die Schaltfläche nicht gefunden wird (null = keine).</summary>
    public static string? FallbackShortcut(Target t) => t == Target.Edge ? "ctrl+shift+." : null;

    /// <summary>Prozessnamen der Copilot-App (privat bzw. Microsoft 365 Copilot).</summary>
    public static readonly string[] AppProcesses = ["Copilot", "M365Copilot", "Microsoft.Copilot"];

    /// <summary>Startbefehl der Copilot-App, wenn sie nicht läuft.</summary>
    public const string DefaultAppUri = "ms-copilot:";
}

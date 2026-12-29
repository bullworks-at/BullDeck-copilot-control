using System.Globalization;
using System.Security;
using System.Text;
using System.Text.Json.Nodes;

namespace CopilotControl;

/// <summary>Einstellungen der Taste.</summary>
public sealed record KeySettings(bool MinimizeApp, string AppUri)
{
    /// <summary>Anzeigetext der Taste (titleParametersDidChange); leer = „Copilot“.</summary>
    public string Title { get; init; } = "";

    public static KeySettings Parse(JsonObject? s)
    {
        string Str(string k) => s?[k] is JsonValue v && v.TryGetValue<string>(out var x) ? x.Trim() : "";
        return new KeySettings(Str("appPress") != "front", Str("appUri"));
    }
}

/// <summary>
/// Was die Taste zeigt: oben Anzeigetext bzw. „Copilot“, darunter groß das Symbol des Programms,
/// auf das der nächste Druck wirkt (<paramref name="Icon"/> = PNG-Data-URL; null = eigenes Funkel-Symbol).
/// </summary>
public sealed record KeyView(string Caption, string Target, bool? PaneOpen, string? Icon = null)
{
    public static KeyView For(Target t, bool? paneOpen, KeySettings s, string? icon = null) =>
        new(s.Title.Length > 0 ? s.Title : "Copilot", Targets.Label(t), Targets.IsOffice(t) || t == CopilotControl.Target.Edge ? paneOpen : null, icon);
}

/// <summary>Tastenbild als SVG (144×144), ohne Hintergrund – die Tastenfarbe aus BullDeck bleibt sichtbar.</summary>
public static class KeyImages
{
    const string Fg = "#FFFFFF", Muted = "#9AA0A8", Accent = "#56B4E9";

    /// <summary>Eigenes Funkel-Symbol (kein Copilot-Logo).</summary>
    static string Sparkle(string color) =>
        $"<path d='M12 2.8l1.9 5.4a3 3 0 0 0 1.8 1.8l5.4 1.9-5.4 1.9a3 3 0 0 0-1.8 1.8L12 21l-1.9-5.4a3 3 0 0 0-1.8-1.8L2.9 11.9l5.4-1.9a3 3 0 0 0 1.8-1.8z' fill='none' stroke='{color}' stroke-width='1.4' stroke-linejoin='round'/>" +
        $"<path d='M19 2.5v3.4M17.3 4.2h3.4' stroke='{color}' stroke-width='1.3' stroke-linecap='round'/>";

    public static string Svg(KeyView v)
    {
        bool open = v.PaneOpen == true;
        var sb = new StringBuilder("<svg xmlns='http://www.w3.org/2000/svg' width='144' height='144' viewBox='0 0 144 144'>");
        // Keine Beschriftung oben. Programmsymbol (aus der .exe gelesen) groß in der Mitte, wie ein Icon bei „Programm/Befehl starten“; ohne Symbol das eigene Funkel-Symbol
        if (v.Icon != null) sb.Append("<image x='23' y='23' width='98' height='98' href='").Append(v.Icon).Append("'/>");
        else sb.Append("<g transform='translate(23 23) scale(4.0833)'>").Append(Sparkle(open ? Accent : Fg)).Append("</g>");
        if (open) sb.Append("<rect x='40' y='128' width='64' height='6' rx='3' fill='").Append(Accent).Append("'/>");
        return sb.Append("</svg>").ToString();
    }

    /// <summary>Diktat-Taste: Mikrofon; hört zu = roter Hintergrund und „hört zu“ (wie im Plugin Dictation).</summary>
    public static string DictateSvg(bool listening, string caption)
    {
        const string c = Fg;
        var sb = new StringBuilder("<svg xmlns='http://www.w3.org/2000/svg' width='144' height='144' viewBox='0 0 144 144'>");
        if (listening) sb.Append("<rect width='144' height='144' fill='#C62828'/>");
        sb.Append("<g transform='translate(42 22) scale(2.5)' fill='none' stroke='").Append(c).Append("' stroke-width='1.8' stroke-linecap='round' stroke-linejoin='round'>")
          .Append("<rect x='8' y='2' width='8' height='13' rx='4'/><path d='M4 11a8 8 0 0 0 16 0M12 19v3'/></g>");
        sb.Append(Text(listening ? "hört zu" : Fit(caption.Length > 0 ? caption : "Diktat", 12), 72, 126, 20, listening ? Fg : Muted, "600"));
        return sb.Append("</svg>").ToString();
    }

    /// <summary>Diktat-Taste, wenn das Tablet nicht diktieren kann: durchgestrichenes Mikrofon und „nicht verfügbar“.</summary>
    public static string DictateUnavailableSvg()
    {
        var sb = new StringBuilder("<svg xmlns='http://www.w3.org/2000/svg' width='144' height='144' viewBox='0 0 144 144'>");
        sb.Append("<g transform='translate(42 14) scale(2.5)' fill='none' stroke='").Append(Muted).Append("' stroke-width='1.8' stroke-linecap='round' stroke-linejoin='round'>")
          .Append("<rect x='8' y='2' width='8' height='13' rx='4'/><path d='M4 11a8 8 0 0 0 16 0M12 19v3M3 3l18 18'/></g>");
        sb.Append(Text("nicht", 72, 112, 19, Muted, "600"));
        sb.Append(Text("verfügbar", 72, 134, 19, Muted, "600"));
        return sb.Append("</svg>").ToString();
    }

    /// <summary>Senden-Taste: Papierflieger und „Senden“.</summary>
    public static string SendSvg(string caption)
    {
        var sb = new StringBuilder("<svg xmlns='http://www.w3.org/2000/svg' width='144' height='144' viewBox='0 0 144 144'>");
        sb.Append("<g transform='translate(40 20) scale(2.6)' fill='none' stroke='").Append(Fg).Append("' stroke-width='1.7' stroke-linejoin='round' stroke-linecap='round'>")
          .Append("<path d='M3 11.5L21 3l-5.5 18-4-7.5z'/><path d='M11.5 13.5L21 3'/></g>");
        sb.Append(Text(Fit(caption.Length > 0 ? caption : "Senden", 12), 72, 126, 20, Muted, "600"));
        return sb.Append("</svg>").ToString();
    }

    /// <summary>Löschen-Taste: Rücktaste mit Kreuz und „Löschen“.</summary>
    public static string ClearSvg(string caption)
    {
        var sb = new StringBuilder("<svg xmlns='http://www.w3.org/2000/svg' width='144' height='144' viewBox='0 0 144 144'>");
        sb.Append("<g transform='translate(40 22) scale(2.6)' fill='none' stroke='").Append(Fg).Append("' stroke-width='1.7' stroke-linejoin='round' stroke-linecap='round'>")
          .Append("<path d='M8 5h12a1 1 0 0 1 1 1v12a1 1 0 0 1-1 1H8l-6-7z'/><path d='M11 9l6 6M17 9l-6 6'/></g>");
        sb.Append(Text(Fit(caption.Length > 0 ? caption : "Löschen", 12), 72, 126, 20, Muted, "600"));
        return sb.Append("</svg>").ToString();
    }

    public static string DataUrl(string svg) => "data:image/svg+xml;base64," + Convert.ToBase64String(Encoding.UTF8.GetBytes(svg));

    public static string DataUrl(KeyView v) => "data:image/svg+xml;base64," + Convert.ToBase64String(Encoding.UTF8.GetBytes(Svg(v)));

    static string Text(string s, float x, float y, float size, string color, string weight) =>
        $"<text x='{F(x)}' y='{F(y)}' font-family='Segoe UI, Arial, sans-serif' font-size='{F(size)}' font-weight='{weight}' fill='{color}' text-anchor='middle'>{SecurityElement.Escape(s)}</text>";

    static string F(float f) => f.ToString("0.##", CultureInfo.InvariantCulture);

    public static string Fit(string s, int max) => s.Length <= max ? s : s[..(max - 1)].TrimEnd() + "…";
}

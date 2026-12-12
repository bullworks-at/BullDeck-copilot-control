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

/// <summary>Was die Taste zeigt: oben Anzeigetext bzw. „Copilot“, Mitte Symbol, unten das Ziel.</summary>
public sealed record KeyView(string Caption, string Target, bool? PaneOpen)
{
    public static KeyView For(Target t, bool? paneOpen, KeySettings s) =>
        new(s.Title.Length > 0 ? s.Title : "Copilot", Targets.Label(t), Targets.IsOffice(t) || t == CopilotControl.Target.Edge ? paneOpen : null);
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
        sb.Append(Text(Fit(v.Caption, 14), 72, 25, 19, Muted, "600"));
        sb.Append("<g transform='translate(42.5 31) scale(2.45)'>").Append(Sparkle(open ? Accent : Fg)).Append("</g>");
        sb.Append(Text(Fit(v.Target, 12), 72, 128, 21, Fg, "700"));
        if (open) sb.Append("<rect x='40' y='134' width='64' height='5' rx='2.5' fill='").Append(Accent).Append("'/>");
        return sb.Append("</svg>").ToString();
    }

    public static string DataUrl(KeyView v) => "data:image/svg+xml;base64," + Convert.ToBase64String(Encoding.UTF8.GetBytes(Svg(v)));

    static string Text(string s, float x, float y, float size, string color, string weight) =>
        $"<text x='{F(x)}' y='{F(y)}' font-family='Segoe UI, Arial, sans-serif' font-size='{F(size)}' font-weight='{weight}' fill='{color}' text-anchor='middle'>{SecurityElement.Escape(s)}</text>";

    static string F(float f) => f.ToString("0.##", CultureInfo.InvariantCulture);

    public static string Fit(string s, int max) => s.Length <= max ? s : s[..(max - 1)].TrimEnd() + "…";
}

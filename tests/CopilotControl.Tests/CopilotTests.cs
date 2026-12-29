using System.Text.Json.Nodes;
using System.Xml.Linq;
using Xunit;

namespace CopilotControl.Tests;

public class TargetTests
{
    [Theory]
    [InlineData("WINWORD", Target.Word)]
    [InlineData("winword.exe", Target.Word)]
    [InlineData("EXCEL", Target.Excel)]
    [InlineData("POWERPNT", Target.PowerPoint)]
    [InlineData("OUTLOOK", Target.Outlook)]
    [InlineData("olk", Target.OutlookNew)]
    [InlineData("ONENOTE", Target.OneNote)]
    [InlineData("msedge", Target.Edge)]
    [InlineData("explorer", Target.App)]
    [InlineData("Fusion360", Target.App)]
    [InlineData("", Target.App)]
    [InlineData(null, Target.App)]
    public void Classifies_foreground_program(string? process, Target expected) =>
        Assert.Equal(expected, Targets.Classify(process));

    [Fact]
    public void Office_and_chromium()
    {
        Assert.True(Targets.IsOffice(Target.OutlookNew));
        Assert.False(Targets.IsOffice(Target.Edge));
        Assert.True(Targets.IsChromium(Target.Edge));
        Assert.True(Targets.IsChromium(Target.OutlookNew));
        Assert.False(Targets.IsChromium(Target.Word));
        Assert.Equal("Outlook", Targets.Label(Target.OutlookNew));
        Assert.Equal("ctrl+shift+.", Targets.FallbackShortcut(Target.Edge));
        Assert.Null(Targets.FallbackShortcut(Target.Word));
    }

    [Theory]
    [InlineData("Copilot")]
    [InlineData("Microsoft 365 Copilot")]
    [InlineData("Copilot (Strg+Umschalt+.)")]
    [InlineData("Copilot (Ctrl+Shift+.)")]
    [InlineData("copilot")]
    public void Copilot_button_names(string name) => Assert.Matches(Targets.ButtonNames, name);

    [Theory]
    [InlineData("Mit Copilot entwerfen")]
    [InlineData("Copilot Pro testen")]
    [InlineData("Über Copilot")]
    [InlineData("Start")]
    public void Ignores_other_copilot_entries(string name) => Assert.DoesNotMatch(Targets.ButtonNames, name);

    [Theory]
    [InlineData("Nachricht an Copilot")]
    [InlineData("Message Copilot")]
    [InlineData("Frag Copilot")]
    [InlineData("Ask anything")]
    public void Copilot_input_names(string name) => Assert.Matches(Targets.InputNames, name);

    [Theory]
    [InlineData("Dokument1 - Word")]
    [InlineData("Seitenleiste")]
    public void Ignores_other_inputs(string name) => Assert.DoesNotMatch(Targets.InputNames, name);
}

public class ViewTests
{
    [Fact]
    public void Shows_target_and_title()
    {
        var s = KeySettings.Parse(null);
        Assert.Equal(new KeyView("Copilot", "Word", true), KeyView.For(Target.Word, true, s));
        Assert.Equal(new KeyView("Copilot", "App", null), KeyView.For(Target.App, true, s));
        Assert.Equal("KI", KeyView.For(Target.Edge, null, s with { Title = "KI" }).Caption);
    }

    [Fact]
    public void Settings_defaults()
    {
        var s = KeySettings.Parse(null);
        Assert.True(s.MinimizeApp);
        Assert.Equal("", s.AppUri);
        var f = KeySettings.Parse(JsonNode.Parse("""{"appPress":"front","appUri":" ms-copilot: "}""") as JsonObject);
        Assert.False(f.MinimizeApp);
        Assert.Equal("ms-copilot:", f.AppUri);
    }

    [Fact]
    public void App_icon_replaces_name()
    {
        var png = Png.Encode(2, 1, [255, 0, 0, 255, 0, 0, 255, 128]);
        Assert.Equal(new byte[] { 0x89, 0x50, 0x4E, 0x47 }, png[..4]);
        var url = "data:image/png;base64," + Convert.ToBase64String(png);
        var svg = KeyImages.Svg(KeyView.For(Target.Word, false, KeySettings.Parse(null), url));
        XElement.Parse(svg);
        Assert.Contains(url, svg);
        Assert.DoesNotContain(">Word<", svg);
        Assert.DoesNotContain(">Copilot<", svg);   // keine Beschriftung oben
    }

    [Fact]
    public void Svg_is_valid_and_marks_open_pane()
    {
        var open = KeyImages.Svg(new KeyView("A&B", "Word", true));
        XElement.Parse(open);
        Assert.DoesNotContain("A&amp;B", open);
        Assert.Contains("#56B4E9", open);
        var closed = KeyImages.Svg(new KeyView("Copilot", "App", null));
        Assert.DoesNotContain("#56B4E9", closed);
        Assert.DoesNotContain("<rect width='144'", closed);
    }

    [Fact]
    public void Dictate_and_send_keys()
    {
        var idle = KeyImages.DictateSvg(false, "");
        XElement.Parse(idle);
        Assert.Contains(">Diktat<", idle);
        Assert.DoesNotContain("#C62828", idle);
        var on = KeyImages.DictateSvg(true, "");
        XElement.Parse(on);
        Assert.Contains("#C62828", on);
        Assert.Contains(">hört zu<", on);
        var send = KeyImages.SendSvg("");
        XElement.Parse(send);
        Assert.Contains(">Senden<", send);
        var na = KeyImages.DictateUnavailableSvg();
        XElement.Parse(na);
        Assert.Contains(">verfügbar<", na);
        var clear = KeyImages.ClearSvg("");
        XElement.Parse(clear);
        Assert.Contains(">Löschen<", clear);
    }
}

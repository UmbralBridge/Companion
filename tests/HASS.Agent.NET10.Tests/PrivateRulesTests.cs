using System.Text.Json;
using HASS.Agent.Companion.PrivateAccess;
using Microsoft.Win32;

namespace HASS.Agent.Companion.Tests;

public sealed class PrivateRulesTests
{
    private readonly PrivateRules _rules = new(false, false,
        [new(RuleKind.Foreground, "VLC.exe", "Movie time"), new(RuleKind.Window, "private"),
         new(RuleKind.Media, "film"), new(RuleKind.Playing)]);

    [Fact]
    public void OnlyBooleanResultsLeaveThePcWhenTitlesAreDisabled()
    {
        var (window, media, rules) = _rules.Report(true, "vlc", "Private document", "Film", false);
        Assert.Empty(window);
        Assert.Empty(media);
        Assert.True(rules["rule_1"]);
        Assert.True(rules["rule_2"]);
        Assert.True(rules["rule_3"]);
        Assert.False(rules["rule_4"]);
        Assert.DoesNotContain("Film", JsonSerializer.Serialize(rules));
        Assert.Empty(_rules.Report(false, "vlc", "Private", "Film", true).Rules);
        Assert.False(_rules.Report(true, "vlc", "", "", null).Rules.ContainsKey("rule_4"));
    }

    [Fact]
    public void RuleNamesRequireSupportAndAnAvailableResult()
    {
        var results = _rules.Report(true, "other", "", "", false).Rules;
        Assert.False(results["rule_1"]);
        Assert.Equal("Movie time", Assert.Single(_rules.NamesFor(results, true)!).Value);
        Assert.Null(_rules.NamesFor(results, false));
        Assert.Null(_rules.NamesFor(_rules.Report(false, "", "", "", null).Rules, true));
        Assert.Equal("", JsonSerializer.Deserialize<LocalRule>("""{"Kind":1,"Text":"vlc"}""")!.Name);
    }

    [Fact]
    public void RunningRuleMatchesExecutableWithoutExtension()
    {
        var rule = new LocalRule(RuleKind.Running, "vlc.exe");
        Assert.True(rule.Evaluate("", "", "", null, name => name == "vlc"));
        Assert.False(rule.Evaluate("", "", "", null, _ => false));
        Assert.Null(rule.Evaluate("", "", "", null, _ => null));
    }

    [Fact]
    public void ProfileProtectsRuleTextAndRestoresBothPrivacySettings()
    {
        var path = @"Software\HASS.Agent.NET10.Tests\" + Guid.NewGuid().ToString("N");
        var profile = new PrivateProfile(path);
        try
        {
            profile.SaveRules(_rules);
            var restored = profile.ReadRules();
            Assert.False(restored.SendMedia);
            Assert.False(restored.SendWindow);
            Assert.Equal(_rules.Slots, restored.Slots);
            using var key = Registry.CurrentUser.OpenSubKey(path);
            var bytes = Assert.IsType<byte[]>(key!.GetValue("RulesV1"));
            Assert.DoesNotContain("VLC.exe", System.Text.Encoding.UTF8.GetString(bytes));
            Assert.DoesNotContain("Movie time", System.Text.Encoding.UTF8.GetString(bytes));
        }
        finally { Registry.CurrentUser.DeleteSubKey(path, false); }
    }
}

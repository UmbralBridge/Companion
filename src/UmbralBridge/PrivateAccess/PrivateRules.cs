using System.Diagnostics;

namespace UmbralBridge.Companion.PrivateAccess;

internal enum RuleKind { Off, Foreground, Running, Window, Media, Playing }

internal sealed record LocalRule(RuleKind Kind = RuleKind.Off, string Text = "", string Name = "")
{
    internal bool? Evaluate(string process, string window, string media, bool? playing, Func<string, bool?> running)
    {
        if (Kind == RuleKind.Playing) return playing;
        var pattern = Text.Trim();
        if (pattern.Length == 0) return null;
        var executable = pattern.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? pattern[..^4] : pattern;
        return Kind switch
        {
            RuleKind.Foreground when process.Length > 0 => process.Equals(executable, StringComparison.OrdinalIgnoreCase),
            RuleKind.Running when executable.Length > 0 => running(executable),
            RuleKind.Window => window.Contains(pattern, StringComparison.OrdinalIgnoreCase),
            RuleKind.Media => media.Contains(pattern, StringComparison.OrdinalIgnoreCase),
            _ => null
        };
    }
}

internal sealed record PrivateRules(bool SendWindow, bool SendMedia, LocalRule[] Slots)
{
    internal static PrivateRules Default => new(true, true, [new(), new(), new(), new()]);

    internal Dictionary<string, string>? NamesFor(Dictionary<string, bool> results, bool supported)
    {
        if (!supported || results.Count == 0) return null;
        var names = new Dictionary<string, string>();
        for (int i = 0; i < Slots.Length; i++)
        {
            var key = $"rule_{i + 1}";
            var name = Slots[i].Name.Trim();
            if (results.ContainsKey(key) && name.Length > 0) names[key] = name;
        }
        return names.Count == 0 ? null : names;
    }

    internal (string Window, string Media, Dictionary<string, bool> Rules) Report(
        bool unlocked, string process, string window, string media, bool? playing)
    {
        var results = new Dictionary<string, bool>();
        if (!unlocked) return ("", "", results);
        for (int i = 0; i < Slots.Length; i++)
        {
            if (Slots[i].Evaluate(process, window, media, playing, Running) is bool result)
                results[$"rule_{i + 1}"] = result;
        }
        return (SendWindow ? window[..Math.Min(window.Length, 512)] : "",
                SendMedia ? media[..Math.Min(media.Length, 512)] : "", results);
    }

    private static bool? Running(string name)
    {
        try
        {
            using var current = Process.GetCurrentProcess();
            var matches = Process.GetProcessesByName(name);
            try { return matches.Any(p => p.SessionId == current.SessionId); }
            finally { foreach (var process in matches) process.Dispose(); }
        }
        catch (Exception) { return null; }
    }
}

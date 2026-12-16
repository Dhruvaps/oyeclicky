using System.Text.RegularExpressions;

namespace OyeClicky;

public enum DesktopMode { Guide, Review, AssistedDrive }

public enum Permission { Denied, Confirm, Execute }

public sealed record Routine(string Action, string App, string Text)
{
    public static Routine? Parse(string prompt)
    {
        var command = prompt.Trim().TrimEnd('.', '!', '?').Trim();
        const RegexOptions options = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;
        var match = Regex.Match(command, @"^open (?:(?:windows|the) )*(file explorer|explorer|calculator|notepad|(?:google )?chrome)$", options);
        if (match.Success) return new("open", AppName(match.Groups[1].Value), "");
        match = Regex.Match(command, @"^switch to (file explorer|explorer|calculator|notepad|(?:google )?chrome)$", options);
        if (match.Success) return new("switch", AppName(match.Groups[1].Value), "");
        match = Regex.Match(command, @"^search for (.{1,256}?) (?:in|on) (?:a )?new (?:chrome tab|tab in (?:google )?chrome)$", options);
        if (match.Success && !match.Groups[1].Value.Any(char.IsControl)) return new("search", "chrome", match.Groups[1].Value);
        match = Regex.Match(prompt.Trim(), @"^open (?:windows )?notepad and type ([^\p{Cc}]{1,512})$", options);
        if (match.Success) return new("type", "notepad", match.Groups[1].Value);
        match = Regex.Match(command, @"^scroll (up|down)$", options);
        return match.Success ? new("scroll", "", match.Groups[1].Value.ToLowerInvariant()) : null;
    }

    static string AppName(string value) => value.ToLowerInvariant() switch {
        "file explorer" => "explorer",
        "google chrome" => "chrome",
        var app => app
    };

    public string Description => Action switch {
        "type" => $"Open a blank Notepad document and type\n{Text}",
        "search" => $"Open a Chrome tab and send this query to Google\n{Text}",
        "scroll" => $"Scroll the active document {Text}",
        _ => $"{Action} {App}"
    };
}

public static class DesktopPolicy
{
    // Automatic execution is restricted to actions independently authorized by the user's command.
    public static Permission Decide(DesktopMode mode, Routine? routine, bool scopedAction = false) => mode switch {
        DesktopMode.Guide => Permission.Denied,
        DesktopMode.AssistedDrive when routine != null || scopedAction => Permission.Execute,
        _ => Permission.Confirm
    };
}

// Collect one finalized transcript per key press. Endpoint detection may
// finish before release. Releasing early waits for recorder finalization.
public sealed class VoiceSubmission
{
    bool released;
    bool completed;
    bool consumed;
    string? transcript;

    public string? Release()
    {
        released = true;
        return Take();
    }

    public string? Complete(string text)
    {
        if (completed) return null;
        completed = true;
        transcript = text.Trim();
        return Take();
    }

    string? Take()
    {
        if (!released || !completed || consumed) return null;
        consumed = true;
        return string.IsNullOrWhiteSpace(transcript) ? null : transcript;
    }
}

public sealed record WindowLabel(int Id, string App, string Title)
{
    public bool IsNamedIn(string request)
    {
        bool Contains(string text) => text.Trim().Length >= 3 && Regex.IsMatch(request,
            @"(?<![\p{L}\p{N}])" + Regex.Escape(text.Trim()) + @"(?![\p{L}\p{N}])",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        return Contains(App) || Contains(Title) ||
            (Title.Contains("ChatGPT", StringComparison.OrdinalIgnoreCase) && Contains("ChatGPT")) ||
            (App.Equals("explorer", StringComparison.OrdinalIgnoreCase) && Contains("File Explorer"));
    }
}

public sealed class ActionScope(string request, nint initialWindow)
{
    public bool Permits(Proposal action, nint currentWindow, WindowLabel? window)
    {
        const RegexOptions options = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;
        return action.Action switch {
            "open" => AllowsOpen(action.Value),
            "scroll" => action.Value is "up" or "down" &&
                Regex.IsMatch(request, @"\bscroll (?:the page )?" + action.Value + @"\b", options) &&
                (currentWindow!=0 && currentWindow==initialWindow || window?.IsNamedIn(request)==true),
            "switchWindow" => window?.IsNamedIn(request)==true &&
                Regex.IsMatch(request, @"\b(?:switch to|activate|focus|bring up)\b", options),
            _ => false
        };
    }

    bool AllowsOpen(string app)
    {
        string pattern = app switch {
            "chrome" => "(?:google )?chrome",
            "explorer" => "(?:windows )?(?:file )?explorer",
            "notepad" => "(?:windows )?notepad",
            "calculator" => "(?:windows )?calculator",
            _ => ""
        };
        return pattern.Length>0 && Regex.IsMatch(request, @"(?:^|\band\s+|[;,]\s*)open (?:the )?" + pattern + @"\b",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    }
}

public sealed class TaskActions
{
    readonly HashSet<(string Action, nint Window, string Identity, string Value)> dispatched = [];

    public bool TryDispatch(Proposal proposal, nint window, string identity) =>
        dispatched.Add((proposal.Action, window, identity, proposal.Value));
}

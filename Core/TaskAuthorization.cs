using System.Text.RegularExpressions;

namespace OyeClicky;

public enum TaskPermission { Denied, Authorized, GrantScope, ConfirmAction }

public sealed record DesktopTarget(nint Handle, int Pid, string App, string Title, string? Site = null)
{
    public bool IsWindow => Handle != 0 && Pid > 0;

    public bool SameScope(DesktopTarget other) =>
        Handle == other.Handle && Pid == other.Pid &&
        string.Equals(App, other.App, StringComparison.OrdinalIgnoreCase) &&
        string.Equals(Site, other.Site, StringComparison.OrdinalIgnoreCase);

    public bool MatchesRequest(string request) =>
        new WindowLabel(0, App, Title).IsNamedIn(request) ||
        (CalculatorApp(App) && new WindowLabel(0, "Calculator", "").IsNamedIn(request));

    internal static bool CalculatorApp(string app) => app.Equals("CalculatorApp", StringComparison.OrdinalIgnoreCase)
        || app.Equals("calculator", StringComparison.OrdinalIgnoreCase) || app.Equals("calc", StringComparison.OrdinalIgnoreCase);
}

public sealed record ActionEvidence(Proposal Proposal, DesktopTarget Target,
    string Control = "", string Container = "", string Destination = "", bool Grounded = false);

/// <summary>Authorizes one request on a verified desktop scope. Calling code obtains evidence from Windows, not Codex.</summary>
public sealed class TaskAuthorization(DesktopMode mode, string request, DesktopTarget? initial, CancellationToken token, IReadOnlySet<string>? permittedApps = null) : IDisposable
{
    static readonly Regex Verb = new(@"\b(open|launch|start|switch|activate|focus|bring|click|tap|press|type|enter|write|fill|scroll|move|drag|navigate|browse|go to|search|calculate|compute|expand|collapse|select|pick|choose|use|play|pause|stop|sort|filter|change|copy|edit|create|convert|uppercase|lowercase|rewrite|summarize|transform|format|replace)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);
    static readonly Regex Intent = new(@"^\s*(?:(?:please|now|then)\s+)*(?:(?:can|could|would|will)\s+you\s+)?(?:" + Verb.ToString() + ")",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);
    static readonly Regex Sensitive = new(@"\b(delete|remove|erase|wipe|reset|format|overwrite|replace all|discard|empty (the )?recycle bin|uninstall|install|disable|grant|permissions?|administrator|elevat\w*|uac|security|firewall|antivirus|bitlocker|registry|powershell|command prompt|terminal|credentials?|pass\s?word|passkey|social security|credit card|account number|pin code|sign[ -]?in|log[ -]?in|oauth|verify identity|2fa|mfa|one[- ]time code|api key|secret|private key|send|submit|publish|post|share|invite|upload|synchroniz\w*|transfer|payment|pay|buy|purchase|checkout|place order|confirm order|subscribe|book|accept terms|agree|bank|wallet|pin|restore|shutdown|shut down|restart|kill|deploy|production)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);
    static readonly Regex Ambiguous = new(@"^\s*(ok|yes|continue|confirm|allow|apply|save|done|next|finish|run|execute|close|cancel)\s*[.!…]?\s*$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);
    static readonly Regex DeniedApp = new(@"^(consent|credentialuibroker|winlogon|logonui|lsass|regedit|cmd|powershell|pwsh|windowsterminal|wt|openconsole|conhost|taskmgr|msiexec|mmc)$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);
    static readonly HashSet<string> NavigationKeys = new(StringComparer.OrdinalIgnoreCase)
        {"Tab","Shift+Tab","Escape","Ctrl+A","Ctrl+C","Ctrl+Z","Ctrl+F","Alt+Left","Alt+Right"};
    static readonly HashSet<string> RoutineSteps = new(StringComparer.Ordinal)
        {"open","switch","switchWindow","newTab","search","click","doubleClick","type","key","scroll","expand","drag"};

    readonly bool explicitTask = Intent.IsMatch(request) && !Regex.IsMatch(request, @"^\s*(?:please\s+)?(?:do not|don't|never)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    readonly bool sensitiveRequest = Sensitive.IsMatch(request);
    readonly bool inputRequested=Regex.IsMatch(request,
        @"\b(type|enter|write|fill|edit|compose|draft|search|look up|find|calculate|compute|create|convert|uppercase|lowercase|rewrite|summarize|transform|format|replace)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    readonly bool requestNamesInitial = initial?.MatchesRequest(request)==true;
    readonly bool potentialOtherTarget = initial!=null && !initial.MatchesRequest(request) && Regex.IsMatch(request,
        @"\b(?:open|launch|start|switch to)\b",RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    DesktopTarget? approved;
    DesktopTarget? observed;
    bool revoked;
    bool scopeChanged;
    bool changedWithinApp;
    public int Revision { get; private set; }

    public TaskPermission Evaluate(ActionEvidence evidence)
    {
        if (revoked || token.IsCancellationRequested || mode==DesktopMode.Guide) return TaskPermission.Denied;
        var (action,target,control,container,destination,grounded) = evidence;
        if (!RoutineSteps.Contains(action.Action) || DeniedApp.IsMatch(target.App) ||
            (target.IsWindow && !grounded)) return TaskPermission.Denied;
        if (observed is { } prior && !prior.SameScope(target)) {
            approved=null;
            Revision++;
            scopeChanged=true;
            changedWithinApp=SameApp(prior.App,target.App);
        }
        observed=target;
        if (mode==DesktopMode.Review || IsSensitive(evidence)) return TaskPermission.ConfirmAction;

        if (approved?.SameScope(target)==true) return TaskPermission.Authorized;
        if (explicitTask && permittedApps!=null && permittedApps.Contains(target.App) &&
            (action.Action!="type" || inputRequested))
            return TaskPermission.Authorized;
        if (!target.IsWindow && action.Action is not ("open" or "newTab")) return TaskPermission.Denied;
        if (explicitTask && (action.Action!="type" || inputRequested)) {
            if (target.MatchesRequest(request) && (!changedWithinApp ||
                (target.Site==null && new WindowLabel(0,"",target.Title).IsNamedIn(request)) ||
                target.Site is {Length:>0} site && request.Contains(site,StringComparison.OrdinalIgnoreCase)))
                return TaskPermission.Authorized;
            if (!scopeChanged && !potentialOtherTarget && initial?.SameScope(target)==true &&
                (requestNamesInitial || action.Action is not ("open" or "switch" or "switchWindow")))
                return TaskPermission.Authorized;
        }
        return TaskPermission.GrantScope;
    }

    bool IsSensitive(ActionEvidence evidence)
    {
        var (action,target,control,container,destination,_) = evidence;
        if (sensitiveRequest || Sensitive.IsMatch(target.Title) || Sensitive.IsMatch(control) ||
            Sensitive.IsMatch(container) || Sensitive.IsMatch(destination) ||
            (action.Action=="type" && Sensitive.IsMatch(action.Value))) return true;
        if (action.Action=="drag" && target.App.Equals("explorer",StringComparison.OrdinalIgnoreCase)) return true;
        if (action.Action=="key" && !NavigationKeys.Contains(action.Value)) return true;
        if (action.Action is "click" or "doubleClick" or "drag") {
            if (string.IsNullOrWhiteSpace(control) || Ambiguous.IsMatch(control)) return true;
            // Buttons lacking useful labels cannot inherit a grant in a browser or remote window.
            if (target.Site is { Length:>0 } && Regex.IsMatch(control, @"^(go|open|yes|ok|proceed|complete)$",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)) return true;
        }
        if (action.Action=="search") {
            // The next step transmits the query. Require it to appear verbatim in the user's task.
            return !Regex.IsMatch(request, @"\b(?:search|look up|find)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)
                || string.IsNullOrWhiteSpace(action.Value) || !request.Contains(action.Value,StringComparison.OrdinalIgnoreCase);
        }
        return false;
    }

    public void Grant(DesktopTarget target)
    {
        token.ThrowIfCancellationRequested();
        if(revoked || mode!=DesktopMode.AssistedDrive) throw new InvalidOperationException("Task authorization is no longer active.");
        approved=target;
        observed=target;
    }

    // An approval for launching authorizes the verified window returned by that launch only.
    public void BindLaunch(DesktopTarget launch, DesktopTarget window)
    {
        token.ThrowIfCancellationRequested();
        if(revoked || launch.IsWindow || !window.IsWindow || observed!=launch || !SameApp(launch.App,window.App)) return;
        if(approved==launch || explicitTask && launch.MatchesRequest(request)) approved=window;
        observed=window;
    }

    static bool SameApp(string a,string b) =>
        a.Equals(b,StringComparison.OrdinalIgnoreCase) || DesktopTarget.CalculatorApp(a) && DesktopTarget.CalculatorApp(b);

    public void Dispose()
    {
        revoked=true;
        approved=null;
        observed=null;
    }
}

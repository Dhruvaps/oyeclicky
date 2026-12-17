using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using OyeClicky;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;

sealed partial class Assistant
{
    readonly ProviderRouter providers = new();
    bool codexSignedIn;
    static string ProviderFile => Path.Combine(home, "providers.json");

    sealed record StoredProviders(
        string? OllamaEndpoint, bool OllamaEnabled, string? OllamaModel,
        string? FreeLlmEndpoint, bool FreeLlmEnabled, string? FreeLlmModel,
        string? OpenAiEndpoint, bool OpenAiEnabled, string? OpenAiModel, string? OpenAiKeyProtected,
        RoutingConfig Routing,
        string[]? FavoriteModels = null,
        string[]? RecentModels = null);

    readonly HashSet<string> favoriteModels = new(StringComparer.OrdinalIgnoreCase);
    readonly List<string> recentModels = [];

    [StructLayout(LayoutKind.Sequential)]
    struct DataBlob { public int Size; public nint Data; }
    [DllImport("crypt32", SetLastError = true)]
    static extern bool CryptProtectData(ref DataBlob input, string? desc, nint entropy, nint reserved, nint prompt, int flags, out DataBlob output);
    [DllImport("crypt32", SetLastError = true)]
    static extern bool CryptUnprotectData(ref DataBlob input, nint desc, nint entropy, nint reserved, nint prompt, int flags, out DataBlob output);
    [DllImport("kernel32")]
    static extern nint LocalFree(nint mem);

    static string? ProtectSecret(string? plain)
    {
        if (string.IsNullOrEmpty(plain)) return null;
        byte[] raw = Encoding.UTF8.GetBytes(plain);
        var handle = GCHandle.Alloc(raw, GCHandleType.Pinned);
        try {
            var inBlob = new DataBlob { Size = raw.Length, Data = handle.AddrOfPinnedObject() };
            if (!CryptProtectData(ref inBlob, "OyeClicky", 0, 0, 0, 0x01, out var outBlob)) return null;
            try {
                byte[] enc = new byte[outBlob.Size];
                Marshal.Copy(outBlob.Data, enc, 0, enc.Length);
                return Convert.ToBase64String(enc);
            } finally { LocalFree(outBlob.Data); }
        } finally {
            Array.Clear(raw);
            handle.Free();
        }
    }

    static string? UnprotectSecret(string? b64)
    {
        if (string.IsNullOrEmpty(b64)) return null;
        byte[] enc = Convert.FromBase64String(b64);
        var handle = GCHandle.Alloc(enc, GCHandleType.Pinned);
        try {
            var inBlob = new DataBlob { Size = enc.Length, Data = handle.AddrOfPinnedObject() };
            if (!CryptUnprotectData(ref inBlob, 0, 0, 0, 0, 0x01, out var outBlob)) return null;
            try {
                byte[] raw = new byte[outBlob.Size];
                Marshal.Copy(outBlob.Data, raw, 0, raw.Length);
                return Encoding.UTF8.GetString(raw);
            } finally { LocalFree(outBlob.Data); }
        } catch { return null; }
        finally { handle.Free(); }
    }

    void LoadProviderConfig()
    {
        if (ProviderRouter.DetectFreeLlmApiPort() is { } port)
            UpdateProfile("freellmapi", p => p with { Endpoint = $"http://127.0.0.1:{port}/v1" });
        try {
            if (!File.Exists(ProviderFile)) return;
            var stored = JsonSerializer.Deserialize<StoredProviders>(File.ReadAllText(ProviderFile));
            if (stored == null) return;
            UpdateProfile("ollama", p => p with {
                Endpoint = string.IsNullOrWhiteSpace(stored.OllamaEndpoint) ? p.Endpoint : stored.OllamaEndpoint,
                Enabled = stored.OllamaEnabled,
                DefaultModel = string.IsNullOrWhiteSpace(stored.OllamaModel) ? p.DefaultModel : stored.OllamaModel
            });
            UpdateProfile("freellmapi", p => p with {
                Endpoint = string.IsNullOrWhiteSpace(stored.FreeLlmEndpoint) ? p.Endpoint : stored.FreeLlmEndpoint,
                Enabled = stored.FreeLlmEnabled,
                DefaultModel = string.IsNullOrWhiteSpace(stored.FreeLlmModel) ? p.DefaultModel : stored.FreeLlmModel
            });
            UpdateProfile("openai", p => p with {
                Endpoint = string.IsNullOrWhiteSpace(stored.OpenAiEndpoint) ? p.Endpoint : stored.OpenAiEndpoint,
                Enabled = stored.OpenAiEnabled,
                DefaultModel = string.IsNullOrWhiteSpace(stored.OpenAiModel) ? p.DefaultModel : stored.OpenAiModel,
                ApiKey = UnprotectSecret(stored.OpenAiKeyProtected)
            });
            if (stored.Routing != null) providers.Routing = stored.Routing;
            if (stored.FavoriteModels != null) foreach (var m in stored.FavoriteModels) favoriteModels.Add(m);
            if (stored.RecentModels != null) { recentModels.Clear(); recentModels.AddRange(stored.RecentModels); }
        } catch { /* Ignore corrupt provider config and keep defaults. */ }
    }

    void SaveProviderConfig()
    {
        try {
            Directory.CreateDirectory(home);
            var ollama = providers.Profiles.First(p => p.Id == "ollama");
            var free = providers.Profiles.First(p => p.Id == "freellmapi");
            var oai = providers.Profiles.First(p => p.Id == "openai");
            var stored = new StoredProviders(
                ollama.Endpoint, ollama.Enabled, ollama.DefaultModel,
                free.Endpoint, free.Enabled, free.DefaultModel,
                oai.Endpoint, oai.Enabled, oai.DefaultModel, ProtectSecret(oai.ApiKey),
                providers.Routing,
                [.. favoriteModels],
                [.. recentModels.Take(12)]);
            File.WriteAllText(ProviderFile, JsonSerializer.Serialize(stored, new JsonSerializerOptions { WriteIndented = true }));
        } catch (IOException) { }
    }

    void UpdateProfile(string id, Func<ProviderProfile, ProviderProfile> update)
    {
        int idx = providers.Profiles.FindIndex(p => p.Id == id);
        if (idx >= 0) providers.Profiles[idx] = update(providers.Profiles[idx]);
    }

    void RecordRecentModel(string providerId, string model)
    {
        if (string.IsNullOrWhiteSpace(model)) return;
        string key = $"{providerId}:{model}";
        recentModels.RemoveAll(r => r.Equals(key, StringComparison.OrdinalIgnoreCase));
        recentModels.Insert(0, key);
        if (recentModels.Count > 12) recentModels.RemoveAt(recentModels.Count - 1);
    }

    UIElement ProviderControls()
    {
        LoadProviderConfig();
        string[] ids = ["codex", "freellmapi", "ollama", "openai"];
        string[] names = ["Codex (ChatGPT • Subscription)", "FreeLLMAPI (Local • Free-tier)", "Ollama (Local)", "OpenAI-Compatible (Paid)"];
        int IndexOf(string id) => Math.Max(0, Array.IndexOf(ids, id));

        var modeBox = new ComboBox {
            Header = "Routing mode",
            ItemsSource = new[] { "Smart Routing (capable fallback)", "Strict Provider (never fall back)" },
            SelectedIndex = providers.Routing.Mode == RoutingMode.Strict ? 1 : 0
        };
        var presetBox = new ComboBox {
            Header = "Routing profile",
            ItemsSource = new[] { "Balanced", "Fast", "Maximum Intelligence", "Custom" },
            SelectedIndex = (int)providers.Routing.Preset
        };
        var convBox = new ComboBox { Header = "Conversation", ItemsSource = names, SelectedIndex = IndexOf(providers.Routing.ConversationProviderId) };
        var visBox = new ComboBox { Header = "Visual reasoning", ItemsSource = names, SelectedIndex = IndexOf(providers.Routing.VisualProviderId) };
        var autoBox = new ComboBox { Header = "Desktop automation", ItemsSource = names, SelectedIndex = IndexOf(providers.Routing.AutomationProviderId) };
        var reasonBox = new ComboBox { Header = "Complex reasoning", ItemsSource = names, SelectedIndex = IndexOf(providers.Routing.ReasoningProviderId) };
        var drawBox = new ComboBox { Header = "Drawing generation", ItemsSource = names, SelectedIndex = IndexOf(providers.Routing.DrawingProviderId) };
        var fallback = new ToggleSwitch { Header = "Allow fallback between authorized providers (Smart mode)", IsOn = providers.Routing.AllowFallback };

        var discoveredModels = new Dictionary<string, string[]>(StringComparer.Ordinal);
        var modelSearch = new TextBox { PlaceholderText = "Search discovered models…", Width = 220 };
        var modelFilter = new ComboBox { ItemsSource = new[] { "All", "Favorites", "Recent" }, SelectedIndex = 0 };
        var modelCards = new StackPanel { Spacing = 6 };
        var roleTarget = new ComboBox {
            Header = "Assign clicked model to",
            ItemsSource = new[] { "Conversation", "Visual", "Automation", "Reasoning", "Drawing" },
            SelectedIndex = 0
        };

        void RefreshModelCards()
        {
            modelCards.Children.Clear();
            string query = modelSearch.Text.Trim();
            string filter = modelFilter.SelectedItem?.ToString() ?? "All";
            var items = new List<(string ProviderId, string ProviderName, string Model, bool Vision, string Tier)>();
            foreach (var p in providers.Profiles) {
                string tier = p.Tier switch { UsageTier.Local => "Local", UsageTier.FreeTier => "Free-tier", UsageTier.Subscription => "Subscription", _ => "Paid" };
                var list = discoveredModels.TryGetValue(p.Id, out var found) && found.Length > 0 ? found : [p.DefaultModel];
                foreach (var m in list) {
                    if (string.IsNullOrWhiteSpace(m)) continue;
                    string key = $"{p.Id}:{m}";
                    if (filter == "Favorites" && !favoriteModels.Contains(key)) continue;
                    if (filter == "Recent" && !recentModels.Contains(key)) continue;
                    if (query.Length > 0 && !m.Contains(query, StringComparison.OrdinalIgnoreCase) && !p.Name.Contains(query, StringComparison.OrdinalIgnoreCase)) continue;
                    items.Add((p.Id, p.Name, m, p.SupportsVision, tier));
                }
            }
            foreach (var item in items.Take(12)) {
                string key = $"{item.ProviderId}:{item.Model}";
                bool fav = favoriteModels.Contains(key);
                var header = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
                header.Children.Add(new TextBlock { Text = item.Model, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center });
                header.Children.Add(LiquidGlass.Pill(item.Tier, item.Tier == "Local" ? "#49F093" : item.Tier == "Free-tier" ? "#62DCCB" : "#79A9FF"));
                if (item.Vision) header.Children.Add(LiquidGlass.Pill("Vision", "#C588FF"));

                var star = new Button { Content = fav ? "★" : "☆", Padding = new Thickness(6, 2, 6, 2) };
                star.Click += (_, _) => {
                    if (!favoriteModels.Add(key)) favoriteModels.Remove(key);
                    SaveProviderConfig();
                    RefreshModelCards();
                };
                var useBtn = new Button { Content = "Assign", Padding = new Thickness(8, 2, 8, 2) };
                useBtn.Click += (_, _) => {
                    int idx = IndexOf(item.ProviderId);
                    switch (roleTarget.SelectedIndex) {
                        case 1: visBox.SelectedIndex = idx; providers.Routing = providers.Routing with { VisualProviderId = item.ProviderId, VisualModel = item.Model }; break;
                        case 2: autoBox.SelectedIndex = idx; providers.Routing = providers.Routing with { AutomationProviderId = item.ProviderId, AutomationModel = item.Model }; break;
                        case 3: reasonBox.SelectedIndex = idx; providers.Routing = providers.Routing with { ReasoningProviderId = item.ProviderId, ReasoningModel = item.Model }; break;
                        case 4: drawBox.SelectedIndex = idx; providers.Routing = providers.Routing with { DrawingProviderId = item.ProviderId, DrawingModel = item.Model }; break;
                        default: convBox.SelectedIndex = idx; providers.Routing = providers.Routing with { ConversationProviderId = item.ProviderId, ConversationModel = item.Model }; break;
                    }
                    UpdateProfile(item.ProviderId, p => p with { DefaultModel = item.Model, Enabled = true });
                    RecordRecentModel(item.ProviderId, item.Model);
                    SaveProviderConfig();
                    RefreshModelCards();
                };
                var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Children = { star, useBtn } };
                var cardBody = new StackPanel { Spacing = 4, Children = { header, new TextBlock { Text = item.ProviderName, FontSize = 11.5, Opacity = 0.72 }, row } };
                modelCards.Children.Add(LiquidGlass.Card(cardBody, new Thickness(10, 8, 10, 8)));
            }
            if (modelCards.Children.Count == 0)
                modelCards.Children.Add(new TextBlock { Text = "No models match the current filter.", Opacity = 0.7 });
        }

        modelSearch.TextChanged += (_, _) => RefreshModelCards();
        modelFilter.SelectionChanged += (_, _) => RefreshModelCards();

        // Provider configuration cards
        var free = providers.Profiles.First(p => p.Id == "freellmapi");
        var freeOn = new ToggleSwitch { Header = "Enable FreeLLMAPI", IsOn = free.Enabled };
        var freeUrl = new TextBox { Header = "API Endpoint", Text = free.Endpoint };
        var freeModel = new TextBox { Header = "Model", Text = free.DefaultModel };
        var freeStatus = new TextBlock { Text = "Port auto-detected from FreeLLMAPI config when available.", TextWrapping = TextWrapping.Wrap, FontSize = 11.5, Opacity = 0.8 };
        var freeTest = new Button { Content = "Test & Discover" };
        freeTest.Click += async (_, _) => {
            freeStatus.Text = "Probing FreeLLMAPI…";
            var prof = providers.Profiles.First(p => p.Id == "freellmapi") with { Endpoint = freeUrl.Text.Trim(), Enabled = true };
            var res = await ProviderRouter.TestConnectionAsync(prof, CancellationToken.None);
            freeStatus.Text = res.Ok ? res.Message : $"Connection failed: {res.Message}";
            if (res.Ok && res.Models.Length > 0) {
                discoveredModels["freellmapi"] = res.Models;
                if (string.IsNullOrWhiteSpace(freeModel.Text)) freeModel.Text = res.Models[0];
                RefreshModelCards();
            }
        };
        var freeCard = LiquidGlass.Card(new StackPanel {
            Spacing = 6,
            Children = {
                new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Children = {
                    new TextBlock { Text = "FreeLLMAPI (Local)", FontWeight = FontWeights.SemiBold },
                    LiquidGlass.Pill("Free-tier", "#62DCCB"),
                    LiquidGlass.Pill("Vision", "#C588FF")
                }},
                freeOn, freeUrl, freeModel, freeTest, freeStatus
            }
        });

        var ollama = providers.Profiles.First(p => p.Id == "ollama");
        var ollamaOn = new ToggleSwitch { Header = "Enable Ollama", IsOn = ollama.Enabled };
        var ollamaUrl = new TextBox { Header = "Endpoint", Text = ollama.Endpoint };
        var ollamaModel = new TextBox { Header = "Model", Text = ollama.DefaultModel };
        var ollamaStatus = new TextBlock { TextWrapping = TextWrapping.Wrap, FontSize = 11.5, Opacity = 0.8 };
        var ollamaTest = new Button { Content = "Test & Discover" };
        ollamaTest.Click += async (_, _) => {
            ollamaStatus.Text = "Probing Ollama…";
            var prof = providers.Profiles.First(p => p.Id == "ollama") with { Endpoint = ollamaUrl.Text.Trim(), Enabled = true };
            var res = await ProviderRouter.TestConnectionAsync(prof, CancellationToken.None);
            ollamaStatus.Text = res.Ok ? res.Message : $"Connection failed: {res.Message}";
            if (res.Ok && res.Models.Length > 0) {
                discoveredModels["ollama"] = res.Models;
                if (string.IsNullOrWhiteSpace(ollamaModel.Text)) ollamaModel.Text = res.Models[0];
                RefreshModelCards();
            }
        };
        var ollamaCard = LiquidGlass.Card(new StackPanel {
            Spacing = 6,
            Children = {
                new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Children = {
                    new TextBlock { Text = "Ollama (Local)", FontWeight = FontWeights.SemiBold },
                    LiquidGlass.Pill("Local", "#49F093"),
                    LiquidGlass.Pill("JSON", "#40E9FF")
                }},
                ollamaOn, ollamaUrl, ollamaModel, ollamaTest, ollamaStatus
            }
        });

        var oai = providers.Profiles.First(p => p.Id == "openai");
        var oaiOn = new ToggleSwitch { Header = "Enable OpenAI-Compatible", IsOn = oai.Enabled };
        var oaiUrl = new TextBox { Header = "Endpoint base URL", Text = oai.Endpoint };
        var oaiModel = new TextBox { Header = "Model", Text = oai.DefaultModel };
        var oaiKey = new PasswordBox { Header = "API key (DPAPI encrypted)", Password = oai.ApiKey ?? "" };
        var oaiStatus = new TextBlock { TextWrapping = TextWrapping.Wrap, FontSize = 11.5, Opacity = 0.8 };
        var oaiTest = new Button { Content = "Test & Discover" };
        oaiTest.Click += async (_, _) => {
            oaiStatus.Text = "Testing endpoint…";
            var prof = providers.Profiles.First(p => p.Id == "openai") with { Endpoint = oaiUrl.Text.Trim(), ApiKey = oaiKey.Password, Enabled = true };
            var res = await ProviderRouter.TestConnectionAsync(prof, CancellationToken.None);
            oaiStatus.Text = res.Ok ? res.Message : $"Connection failed: {res.Message}";
            if (res.Ok && res.Models.Length > 0) {
                discoveredModels["openai"] = res.Models;
                RefreshModelCards();
            }
        };
        var oaiCard = LiquidGlass.Card(new StackPanel {
            Spacing = 6,
            Children = {
                new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Children = {
                    new TextBlock { Text = "OpenAI-Compatible", FontWeight = FontWeights.SemiBold },
                    LiquidGlass.Pill("Paid", "#79A9FF"),
                    LiquidGlass.Pill("Vision", "#C588FF")
                }},
                oaiOn, oaiUrl, oaiModel, oaiKey, oaiTest, oaiStatus
            }
        });

        var detectAll = new Button { Content = "Auto-detect local AI servers" };
        var savedNote = new TextBlock { TextWrapping = TextWrapping.Wrap, FontSize = 12 };
        detectAll.Click += async (_, _) => {
            savedNote.Text = "Scanning local FreeLLMAPI & Ollama…";
            if (ProviderRouter.DetectFreeLlmApiPort() is { } p) freeUrl.Text = $"http://127.0.0.1:{p}/v1";
            var fRes = await ProviderRouter.TestConnectionAsync(providers.Profiles.First(x => x.Id == "freellmapi") with { Endpoint = freeUrl.Text.Trim(), Enabled = true }, CancellationToken.None);
            var oRes = await ProviderRouter.TestConnectionAsync(providers.Profiles.First(x => x.Id == "ollama") with { Endpoint = ollamaUrl.Text.Trim(), Enabled = true }, CancellationToken.None);
            if (fRes.Ok) discoveredModels["freellmapi"] = fRes.Models;
            if (oRes.Ok) discoveredModels["ollama"] = oRes.Models;
            freeStatus.Text = fRes.Ok ? fRes.Message : "Offline / not running";
            ollamaStatus.Text = oRes.Ok ? oRes.Message : "Offline / not running";
            savedNote.Text = $"FreeLLMAPI: {(fRes.Ok ? "Online" : "Offline")} • Ollama: {(oRes.Ok ? "Online" : "Offline")}";
            RefreshModelCards();
        };

        var save = new Button { Content = "Save Model Studio settings" };
        save.Click += (_, _) => {
            UpdateProfile("ollama", p => p with { Enabled = ollamaOn.IsOn, Endpoint = ollamaUrl.Text.Trim(), DefaultModel = ollamaModel.Text.Trim() });
            UpdateProfile("freellmapi", p => p with { Enabled = freeOn.IsOn, Endpoint = freeUrl.Text.Trim(), DefaultModel = freeModel.Text.Trim() });
            UpdateProfile("openai", p => p with { Enabled = oaiOn.IsOn, Endpoint = oaiUrl.Text.Trim(), DefaultModel = oaiModel.Text.Trim(), ApiKey = oaiKey.Password });
            providers.Routing = providers.Routing with {
                Mode = modeBox.SelectedIndex == 1 ? RoutingMode.Strict : RoutingMode.Smart,
                Preset = (RoutingPreset)Math.Clamp(presetBox.SelectedIndex, 0, 3),
                ConversationProviderId = ids[Math.Max(0, convBox.SelectedIndex)],
                VisualProviderId = ids[Math.Max(0, visBox.SelectedIndex)],
                AutomationProviderId = ids[Math.Max(0, autoBox.SelectedIndex)],
                ReasoningProviderId = ids[Math.Max(0, reasonBox.SelectedIndex)],
                DrawingProviderId = ids[Math.Max(0, drawBox.SelectedIndex)],
                AllowFallback = fallback.IsOn
            };
            SaveProviderConfig();
            savedNote.Text = $"Saved ({providers.Routing.Mode} mode).";
        };

        RefreshModelCards();
        return new Expander {
            Header = "AI Model Studio & Providers",
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            Content = new StackPanel {
                Spacing = 8,
                Children = {
                    LiquidGlass.SectionHeader("Routing Strategy", "Choose Strict Provider or Smart Routing with role-specific assignments."),
                    modeBox, presetBox, fallback,
                    convBox, visBox, autoBox, reasonBox, drawBox,
                    detectAll, savedNote, save,
                    LiquidGlass.SectionHeader("Providers", "Test connections and discover authorized models."),
                    freeCard, ollamaCard, oaiCard,
                    LiquidGlass.SectionHeader("Model Catalog", "Search, favorite, and assign discovered models to roles."),
                    roleTarget,
                    new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Children = { modelSearch, modelFilter } },
                    modelCards
                }
            }
        };
    }
}

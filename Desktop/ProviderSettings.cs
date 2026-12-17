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
        RoutingConfig Routing);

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
                providers.Routing);
            File.WriteAllText(ProviderFile, JsonSerializer.Serialize(stored, new JsonSerializerOptions { WriteIndented = true }));
        } catch (IOException) { }
    }

    void UpdateProfile(string id, Func<ProviderProfile, ProviderProfile> update)
    {
        int idx = providers.Profiles.FindIndex(p => p.Id == id);
        if (idx >= 0) providers.Profiles[idx] = update(providers.Profiles[idx]);
    }

    UIElement ProviderControls()
    {
        LoadProviderConfig();
        string[] ids = ["codex", "ollama", "freellmapi", "openai"];
        string[] names = ["Codex (ChatGPT • Subscription)", "Ollama (Local)", "FreeLLMAPI (Local • Free-tier)", "OpenAI-Compatible (Paid)"];
        int IndexOf(string id) => Math.Max(0, Array.IndexOf(ids, id));

        var convBox = new ComboBox { Header = "Conversation provider", ItemsSource = names, SelectedIndex = IndexOf(providers.Routing.ConversationProviderId) };
        var visBox = new ComboBox { Header = "Visual reasoning provider", ItemsSource = names, SelectedIndex = IndexOf(providers.Routing.VisualProviderId) };
        var autoBox = new ComboBox { Header = "Complex automation provider", ItemsSource = names, SelectedIndex = IndexOf(providers.Routing.AutomationProviderId) };
        var fallback = new ToggleSwitch { Header = "Allow automatic fallback between authorized providers", IsOn = providers.Routing.AllowFallback };

        var ollamaOn = new ToggleSwitch { Header = "Enable Ollama (Local)", IsOn = providers.Profiles.First(p => p.Id == "ollama").Enabled };
        var ollamaUrl = new TextBox { Header = "Ollama URL", Text = providers.Profiles.First(p => p.Id == "ollama").Endpoint };
        var ollamaModel = new TextBox { Header = "Ollama model", Text = providers.Profiles.First(p => p.Id == "ollama").DefaultModel };
        var discover = new Button { Content = "Discover Ollama models" };
        var ollamaStatus = new TextBlock { TextWrapping = TextWrapping.Wrap };
        discover.Click += async (_, _) => {
            try {
                var found = await ProviderRouter.DiscoverOllamaModels(ollamaUrl.Text, CancellationToken.None);
                ollamaStatus.Text = found.Length == 0 ? "No local models found" : "Found: " + string.Join(", ", found.Take(8));
                if (found.Length > 0 && string.IsNullOrWhiteSpace(ollamaModel.Text)) ollamaModel.Text = found[0];
            } catch (Exception ex) { ollamaStatus.Text = ex.Message; }
        };

        var freeOn = new ToggleSwitch { Header = "Enable FreeLLMAPI (Local free-tier proxy)", IsOn = providers.Profiles.First(p => p.Id == "freellmapi").Enabled };
        var freeUrl = new TextBox { Header = "FreeLLMAPI URL", Text = providers.Profiles.First(p => p.Id == "freellmapi").Endpoint };
        var freeModel = new TextBox { Header = "FreeLLMAPI model", Text = providers.Profiles.First(p => p.Id == "freellmapi").DefaultModel };

        var oaiOn = new ToggleSwitch { Header = "Enable OpenAI-Compatible endpoint", IsOn = providers.Profiles.First(p => p.Id == "openai").Enabled };
        var oaiUrl = new TextBox { Header = "Endpoint base URL", Text = providers.Profiles.First(p => p.Id == "openai").Endpoint };
        var oaiModel = new TextBox { Header = "Model name", Text = providers.Profiles.First(p => p.Id == "openai").DefaultModel };
        var oaiKey = new PasswordBox { Header = "API key (DPAPI encrypted locally)", Password = providers.Profiles.First(p => p.Id == "openai").ApiKey ?? "" };

        var save = new Button { Content = "Save provider settings" };
        var savedNote = new TextBlock { TextWrapping = TextWrapping.Wrap };
        save.Click += (_, _) => {
            UpdateProfile("ollama", p => p with { Enabled = ollamaOn.IsOn, Endpoint = ollamaUrl.Text.Trim(), DefaultModel = ollamaModel.Text.Trim() });
            UpdateProfile("freellmapi", p => p with { Enabled = freeOn.IsOn, Endpoint = freeUrl.Text.Trim(), DefaultModel = freeModel.Text.Trim() });
            UpdateProfile("openai", p => p with { Enabled = oaiOn.IsOn, Endpoint = oaiUrl.Text.Trim(), DefaultModel = oaiModel.Text.Trim(), ApiKey = oaiKey.Password });
            providers.Routing = providers.Routing with {
                ConversationProviderId = ids[Math.Max(0, convBox.SelectedIndex)],
                VisualProviderId = ids[Math.Max(0, visBox.SelectedIndex)],
                AutomationProviderId = ids[Math.Max(0, autoBox.SelectedIndex)],
                AllowFallback = fallback.IsOn
            };
            SaveProviderConfig();
            savedNote.Text = "Provider routing saved.";
        };

        return new Expander {
            Header = "AI Providers & Routing",
            Content = new StackPanel {
                Spacing = 6,
                Children = {
                    convBox, visBox, autoBox, fallback,
                    ollamaOn, ollamaUrl, ollamaModel, discover, ollamaStatus,
                    freeOn, freeUrl, freeModel,
                    oaiOn, oaiUrl, oaiModel, oaiKey,
                    save, savedNote
                }
            }
        };
    }
}

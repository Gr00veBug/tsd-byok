using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using Newtonsoft.Json;

namespace TsdByok
{
    public enum AudioMode
    {
        /// <summary>Send audio to the chat model if it is known to accept audio, otherwise transcribe first.</summary>
        Auto,
        /// <summary>Send the WAV as an OpenAI-style input_audio part; the model writes brother: itself.</summary>
        AudioToChat,
        /// <summary>POST the WAV to {stt}/audio/transcriptions, then send the text.</summary>
        TranscribeFirst
    }

    /// <summary>One provider configuration. Any OpenAI-compatible chat-completions endpoint.</summary>
    public class ProviderProfile
    {
        public string Name = "Custom";
        public string Preset = "Custom";
        public string BaseUrl = "";
        public string ApiKeyStored = "";              // DPAPI-protected ("dpapi:...") or plain ("plain:...")
        public string AuthHeaderName = "Authorization";
        public string AuthHeaderFormat = "Bearer {key}";
        public string ExtraHeaders = "";              // one "Name: value" per line
        public string ExtraBodyJson = "";             // JSON object deep-merged into every chat request
        public string ChatModel = "";
        public AudioMode AudioMode = AudioMode.TranscribeFirst;
        public bool? AudioVerified;                   // set by "Test audio"; used by Auto
        public string SttBaseUrl = "";                // empty = BaseUrl
        public string SttApiKeyStored = "";           // empty = same key
        public string SttModel = "";
        public bool SttSendLanguage = true;
        public float Temperature = 0.8f;
        public int MaxTokens = 300;
        public int TimeoutSec = 15;
        public int HistoryTurns = 12;
        public bool JsonModeWhenSceneAsks = true;
        public double PriceInPerMillion;              // optional, for the cost estimate
        public double PriceOutPerMillion;
        public string Hint = "";

        [JsonIgnore]
        public string ApiKey
        {
            get => KeyProtector.Unprotect(ApiKeyStored);
            set => ApiKeyStored = KeyProtector.Protect(value);
        }

        [JsonIgnore]
        public string SttApiKey
        {
            get => KeyProtector.Unprotect(SttApiKeyStored);
            set => SttApiKeyStored = KeyProtector.Protect(value);
        }

        [JsonIgnore]
        public string EffectiveSttBaseUrl => string.IsNullOrWhiteSpace(SttBaseUrl) ? BaseUrl : SttBaseUrl;
        [JsonIgnore]
        public string EffectiveSttKey => string.IsNullOrEmpty(SttApiKeyStored) ? ApiKey : SttApiKey;

        public ProviderProfile Clone() => JsonConvert.DeserializeObject<ProviderProfile>(JsonConvert.SerializeObject(this));
    }

    public class ModSettings
    {
        public bool Enabled = true;
        public bool AllowFallbackToDeveloperModels = false;
        public bool BypassGeminiExplicitCache = true;
        public string MenuKey = "F10";
        public int ActiveProfile;
        public List<ProviderProfile> Profiles = new List<ProviderProfile>();

        [JsonIgnore] public ProviderProfile Active =>
            Profiles.Count == 0 ? null : Profiles[Math.Max(0, Math.Min(ActiveProfile, Profiles.Count - 1))];

        public static string Dir { get; private set; }
        public static string FilePath => Path.Combine(Dir, "settings.json");
        public static string PromptDir => Path.Combine(Dir, "Prompts");

        public static ModSettings Load(string configDir)
        {
            Dir = Path.Combine(configDir, "TsdByok");
            Directory.CreateDirectory(Dir);
            Directory.CreateDirectory(PromptDir);
            ModSettings s = null;
            bool scrub = false;
            try
            {
                if (File.Exists(FilePath))
                {
                    string raw = File.ReadAllText(FilePath);
                    // 0.1.0 dev builds wrote the decrypted key as "EffectiveSttKey": rewrite the file without it.
                    scrub = raw.Contains("\"EffectiveSttKey\"");
                    s = JsonConvert.DeserializeObject<ModSettings>(raw);
                }
            }
            catch (Exception e)
            {
                Plugin.Log("settings.json unreadable, using defaults: " + e.Message);
                try { File.Copy(FilePath, FilePath + ".bad", true); } catch { }
            }
            s ??= new ModSettings();
            if (s.Profiles.Count == 0)
            {
                s.Profiles.Add(Presets.Create("Venice"));
                s.ActiveProfile = 0;
            }
            if (scrub)
            {
                s.Save();
                Plugin.Log("settings.json: removed a plain-text key copy written by an earlier build.");
            }
            return s;
        }

        public void Save()
        {
            try
            {
                string tmp = FilePath + ".tmp";
                File.WriteAllText(tmp, JsonConvert.SerializeObject(this, Formatting.Indented));
                if (File.Exists(FilePath)) File.Delete(FilePath);
                File.Move(tmp, FilePath);
            }
            catch (Exception e)
            {
                Plugin.Log("Could not save settings: " + e.Message);
            }
        }
    }

    public static class Presets
    {
        public static readonly string[] Names = { "Venice", "OpenAI", "OpenRouter", "Groq", "Ollama", "LM Studio", "Custom" };

        public static ProviderProfile Create(string preset)
        {
            var p = new ProviderProfile { Name = preset, Preset = preset };
            switch (preset)
            {
                case "Venice":
                    p.BaseUrl = "https://api.venice.ai/api/v1";
                    p.SttModel = "openai/whisper-large-v3";
                    p.ExtraBodyJson = "{\"venice_parameters\":{\"include_venice_system_prompt\":false,\"disable_thinking\":true,\"strip_thinking_response\":true}}";
                    p.Hint = "Pick a model with 'Fetch models'. Models marked [audio] can hear you directly (Audio mode: Auto).";
                    break;
                case "OpenAI":
                    p.BaseUrl = "https://api.openai.com/v1";
                    p.SttModel = "whisper-1";
                    p.Hint = "Fetch models, pick a chat model. Audio-capable models can use 'Send audio to chat model'.";
                    break;
                case "OpenRouter":
                    p.BaseUrl = "https://openrouter.ai/api/v1";
                    p.ExtraHeaders = "X-Title: TSD BYOK mod";
                    p.AudioMode = AudioMode.AudioToChat;
                    p.Hint = "OpenRouter has no transcription endpoint: pick an audio-input model, or set a separate STT provider below.";
                    break;
                case "Groq":
                    p.BaseUrl = "https://api.groq.com/openai/v1";
                    p.SttModel = "whisper-large-v3";
                    p.Hint = "Fast STT + text models. Fetch models to pick one.";
                    break;
                case "Ollama":
                    p.BaseUrl = "http://127.0.0.1:11434/v1";
                    p.AuthHeaderName = "";
                    p.Hint = "Local, no key. Ollama has no transcription endpoint: set STT base URL to a local whisper server or another provider.";
                    break;
                case "LM Studio":
                    p.BaseUrl = "http://127.0.0.1:1234/v1";
                    p.AuthHeaderName = "";
                    p.Hint = "Local, no key. Set an STT provider unless your model accepts audio.";
                    break;
                default:
                    p.Hint = "Any OpenAI-compatible endpoint: base URL ends before /chat/completions.";
                    break;
            }
            return p;
        }
    }

    /// <summary>Windows DPAPI (CurrentUser) so keys in settings.json are not plain text. Falls back to plain.</summary>
    public static class KeyProtector
    {
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct DATA_BLOB { public int cbData; public IntPtr pbData; }

        [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern bool CryptProtectData(ref DATA_BLOB pDataIn, string szDataDescr, IntPtr pOptionalEntropy, IntPtr pvReserved, IntPtr pPromptStruct, int dwFlags, ref DATA_BLOB pDataOut);

        [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern bool CryptUnprotectData(ref DATA_BLOB pDataIn, IntPtr ppszDataDescr, IntPtr pOptionalEntropy, IntPtr pvReserved, IntPtr pPromptStruct, int dwFlags, ref DATA_BLOB pDataOut);

        [DllImport("kernel32.dll")] private static extern IntPtr LocalFree(IntPtr hMem);

        public static bool LastWasPlain { get; private set; }

        public static string Protect(string plain)
        {
            if (string.IsNullOrEmpty(plain)) return "";
            try
            {
                byte[] r = Run(Encoding.UTF8.GetBytes(plain), protect: true);
                LastWasPlain = false;
                return "dpapi:" + Convert.ToBase64String(r);
            }
            catch
            {
                LastWasPlain = true;
                return "plain:" + plain;
            }
        }

        public static string Unprotect(string stored)
        {
            if (string.IsNullOrEmpty(stored)) return "";
            if (stored.StartsWith("plain:")) return stored.Substring(6);
            if (!stored.StartsWith("dpapi:")) return stored;
            try { return Encoding.UTF8.GetString(Run(Convert.FromBase64String(stored.Substring(6)), protect: false)); }
            catch { return ""; }
        }

        private static byte[] Run(byte[] input, bool protect)
        {
            var inBlob = new DATA_BLOB { cbData = input.Length, pbData = Marshal.AllocHGlobal(input.Length) };
            var outBlob = new DATA_BLOB();
            try
            {
                Marshal.Copy(input, 0, inBlob.pbData, input.Length);
                bool ok = protect
                    ? CryptProtectData(ref inBlob, "TsdByok", IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, 1, ref outBlob)
                    : CryptUnprotectData(ref inBlob, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, 1, ref outBlob);
                if (!ok) throw new InvalidOperationException("DPAPI failed " + Marshal.GetLastWin32Error());
                var r = new byte[outBlob.cbData];
                Marshal.Copy(outBlob.pbData, r, 0, outBlob.cbData);
                return r;
            }
            finally
            {
                Marshal.FreeHGlobal(inBlob.pbData);
                if (outBlob.pbData != IntPtr.Zero) LocalFree(outBlob.pbData);
            }
        }
    }
}

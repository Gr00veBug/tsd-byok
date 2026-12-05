using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using HarmonyLib;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace TsdByok
{
    /// <summary>IMGUI dev-tool window. Toggle with the configured key (default F10).</summary>
    public class ModMenu : MonoBehaviour
    {
        private static readonly string[] Tabs = { "Provider", "Live", "Prompts", "Log" };
        private static readonly string[] AudioModes = { "Auto", "Send audio to chat model", "Transcribe first" };

        private bool _open;
        private int _tab;
        private Rect _win = new Rect(40, 40, 760, 620);
        private Vector2 _scroll, _modelScroll, _promptScroll, _logScroll;
        private KeyCode _key = KeyCode.F10;
        private CursorLockMode _prevLock;
        private bool _prevVisible;

        private int _keyBufProfile = -1;
        private string _keyBuf = "", _sttKeyBuf = "";
        private bool _showKey;
        private string _status = "";
        private bool _busy;
        private List<ModelInfo> _models;
        private string _modelFilter = "";
        private string _expName = "", _expFolder = "", _expLang = "";
        private bool _showPresets;

        private void Start()
        {
            if (!Enum.TryParse(Plugin.Settings.MenuKey, true, out _key)) _key = KeyCode.F10;
        }

        private void Update()
        {
            if (Input.GetKeyDown(_key)) Toggle();
            if (_open) BlockGameUi();
            if (_open && (Cursor.lockState != CursorLockMode.None || !Cursor.visible))
            {
                // Some scenes re-lock the cursor every frame; keep it free while the menu is open.
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
            }
        }

        // IMGUI does not stop clicks from reaching the game's own uGUI buttons underneath the window
        // (a click on the model list could press "Continue"). While the menu is open, an invisible
        // full-screen canvas on top of the game's UI swallows those clicks. The game's input is untouched.
        private GameObject _blocker;

        private void BlockGameUi()
        {
            if (_blocker == null)
            {
                _blocker = new GameObject("TsdByokClickBlocker");
                DontDestroyOnLoad(_blocker);
                var canvas = _blocker.AddComponent<Canvas>();
                canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                canvas.sortingOrder = 32767;
                _blocker.AddComponent<GraphicRaycaster>();
                var img = new GameObject("Shield").AddComponent<Image>();
                img.transform.SetParent(_blocker.transform, false);
                img.color = new Color(0f, 0f, 0f, 0f);
                img.raycastTarget = true;
                var rt = img.rectTransform;
                rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
                rt.offsetMin = Vector2.zero; rt.offsetMax = Vector2.zero;
            }
            if (!_blocker.activeSelf) _blocker.SetActive(true);
        }

        private void RestoreGameUi()
        {
            if (_blocker != null) _blocker.SetActive(false);
        }

        private void OnDisable() => RestoreGameUi();

        private void LateUpdate()
        {
            if (_open) { Cursor.lockState = CursorLockMode.None; Cursor.visible = true; }
        }

        private void Toggle()
        {
            _open = !_open;
            if (_open)
            {
                _prevLock = Cursor.lockState; _prevVisible = Cursor.visible;
                Cursor.lockState = CursorLockMode.None; Cursor.visible = true;
            }
            else
            {
                Cursor.lockState = _prevLock; Cursor.visible = _prevVisible;
                RestoreGameUi();
                Plugin.Settings.Save();
                ClearByokUnavailable();
            }
        }

        private void OnGUI()
        {
            if (!_open) return;
            GUI.depth = -1000;
            _win = GUILayout.Window(0x7B5D, _win, DrawWindow, $"TSD BYOK {Plugin.Version}   ({_key} to close)");
        }

        private static Texture2D _bg;

        private void DrawWindow(int id)
        {
            // The default IMGUI skin is see-through; put a solid panel behind the controls so text stays readable.
            if (_bg == null)
            {
                _bg = new Texture2D(1, 1) { hideFlags = HideFlags.HideAndDontSave };
                _bg.SetPixel(0, 0, new Color(0.11f, 0.12f, 0.14f, 0.97f));
                _bg.Apply();
            }
            GUI.DrawTexture(new Rect(2, 18, _win.width - 4, _win.height - 20), _bg);
            _tab = GUILayout.Toolbar(_tab, Tabs);
            GUILayout.Space(4);
            _scroll = GUILayout.BeginScrollView(_scroll);
            try
            {
                switch (_tab)
                {
                    case 0: DrawProvider(); break;
                    case 1: DrawLive(); break;
                    case 2: DrawPrompts(); break;
                    case 3: DrawLog(); break;
                }
            }
            catch (Exception e) { GUILayout.Label("UI error: " + e.Message); }
            GUILayout.EndScrollView();
            if (!string.IsNullOrEmpty(_status)) GUILayout.Label(_status);
            GUI.DragWindow(new Rect(0, 0, 10000, 22));
        }

        // ------------------------------------------------------------------ Provider
        private void DrawProvider()
        {
            var s = Plugin.Settings;
            bool en = GUILayout.Toggle(s.Enabled, " Use my own provider (BYOK)   — routing changes apply on the next scene load");
            if (en != s.Enabled) { s.Enabled = en; s.Save(); }
            bool fb = GUILayout.Toggle(s.AllowFallbackToDeveloperModels, " Fall back to the game's built-in models if mine fails (uses the developer's budget)");
            if (fb != s.AllowFallbackToDeveloperModels) { s.AllowFallbackToDeveloperModels = fb; s.Save(); }

            GUILayout.Space(6);
            GUILayout.BeginHorizontal();
            GUILayout.Label("Profile:", GUILayout.Width(60));
            if (GUILayout.Button("<", GUILayout.Width(26))) { s.ActiveProfile = (s.ActiveProfile + s.Profiles.Count - 1) % s.Profiles.Count; _models = null; s.Save(); }
            GUILayout.Label($"{s.ActiveProfile + 1}/{s.Profiles.Count}", GUILayout.Width(40));
            if (GUILayout.Button(">", GUILayout.Width(26))) { s.ActiveProfile = (s.ActiveProfile + 1) % s.Profiles.Count; _models = null; s.Save(); }
            if (GUILayout.Button("New from preset…")) _showPresets = !_showPresets;
            if (GUILayout.Button("Duplicate")) { s.Profiles.Add(s.Active.Clone()); s.ActiveProfile = s.Profiles.Count - 1; s.Save(); }
            if (s.Profiles.Count > 1 && GUILayout.Button("Delete")) { s.Profiles.RemoveAt(s.ActiveProfile); s.ActiveProfile = 0; s.Save(); }
            GUILayout.EndHorizontal();

            if (_showPresets)
            {
                GUILayout.BeginHorizontal();
                foreach (var name in Presets.Names)
                    if (GUILayout.Button(name))
                    {
                        s.Profiles.Add(Presets.Create(name));
                        s.ActiveProfile = s.Profiles.Count - 1; _showPresets = false; _models = null; s.Save();
                    }
                GUILayout.EndHorizontal();
            }

            var p = s.Active;
            if (_keyBufProfile != s.ActiveProfile) { _keyBuf = p.ApiKey; _sttKeyBuf = p.SttApiKey; _keyBufProfile = s.ActiveProfile; }
            if (!string.IsNullOrEmpty(p.Hint)) GUILayout.Label("<i>" + p.Hint + "</i>");

            p.Name = Field("Profile name", p.Name);
            p.BaseUrl = Field("Base URL", p.BaseUrl);
            GUILayout.BeginHorizontal();
            GUILayout.Label("API key", GUILayout.Width(150));
            string nk = _showKey ? GUILayout.TextField(_keyBuf) : GUILayout.PasswordField(_keyBuf, '•');
            if (nk != _keyBuf) { _keyBuf = nk; p.ApiKey = nk.Trim(); }
            _showKey = GUILayout.Toggle(_showKey, "show", GUILayout.Width(50));
            GUILayout.EndHorizontal();
            if (KeyProtector.LastWasPlain && !string.IsNullOrEmpty(_keyBuf)) GUILayout.Label("⚠ Windows DPAPI unavailable: key is stored as plain text in settings.json");
            p.AuthHeaderName = Field("Auth header name", p.AuthHeaderName);
            p.AuthHeaderFormat = Field("Auth header value", p.AuthHeaderFormat);

            GUILayout.BeginHorizontal();
            GUILayout.Label("Chat model", GUILayout.Width(150));
            p.ChatModel = GUILayout.TextField(p.ChatModel ?? "");
            GUI.enabled = !_busy;
            if (GUILayout.Button("Fetch models", GUILayout.Width(110))) Run(FetchModels);
            GUI.enabled = true;
            GUILayout.EndHorizontal();
            DrawModelPicker(p);

            GUILayout.Label("Audio mode");
            int am = GUILayout.Toolbar((int)p.AudioMode, AudioModes);
            if (am != (int)p.AudioMode) p.AudioMode = (AudioMode)am;
            GUILayout.Label(p.AudioMode == AudioMode.Auto
                ? "Auto: audio goes straight to the chat model only if 'Test audio' (or the provider's model list) says it can hear. Currently: " + (p.AudioVerified == true ? "audio → chat" : "transcribe first")
                : p.AudioMode == AudioMode.AudioToChat ? "The chat model must accept input_audio (it also writes the brother: transcript)." : "Speech-to-text first (two requests per turn), then a text-only chat model.");

            p.SttModel = Field("STT model", p.SttModel);
            p.SttBaseUrl = Field("STT base URL (blank = same)", p.SttBaseUrl);
            GUILayout.BeginHorizontal();
            GUILayout.Label("STT key (blank = same)", GUILayout.Width(150));
            string sk = _showKey ? GUILayout.TextField(_sttKeyBuf) : GUILayout.PasswordField(_sttKeyBuf, '•');
            if (sk != _sttKeyBuf) { _sttKeyBuf = sk; p.SttApiKey = sk.Trim(); }
            GUILayout.EndHorizontal();

            GUILayout.BeginHorizontal();
            GUILayout.Label($"Temperature {p.Temperature:F2}", GUILayout.Width(150));
            p.Temperature = (float)Math.Round(GUILayout.HorizontalSlider(p.Temperature, 0f, 2f), 2);
            GUILayout.EndHorizontal();
            p.MaxTokens = IntField("Max output tokens", p.MaxTokens);
            p.TimeoutSec = IntField("Timeout (s)", p.TimeoutSec);
            p.HistoryTurns = IntField("History turns sent", p.HistoryTurns);
            p.JsonModeWhenSceneAsks = GUILayout.Toggle(p.JsonModeWhenSceneAsks, " Use JSON mode when a scene asks for JSON (RoadTest)");
            GUILayout.Label("Extra headers (one 'Name: value' per line)");
            p.ExtraHeaders = GUILayout.TextArea(p.ExtraHeaders ?? "", GUILayout.MinHeight(36));
            GUILayout.Label("Extra request body JSON (merged into every chat request)");
            p.ExtraBodyJson = GUILayout.TextArea(p.ExtraBodyJson ?? "", GUILayout.MinHeight(36));
            p.PriceInPerMillion = DoubleField("$ per 1M input tokens", p.PriceInPerMillion);
            p.PriceOutPerMillion = DoubleField("$ per 1M output tokens", p.PriceOutPerMillion);

            GUILayout.Space(6);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Save")) { s.Save(); ClearByokUnavailable(); _status = "Saved to " + ModSettings.FilePath; }
            GUI.enabled = !_busy;
            if (GUILayout.Button("Test connection")) Run(TestConnection);
            if (GUILayout.Button("Test audio")) Run(TestAudio);
            GUI.enabled = true;
            GUILayout.EndHorizontal();
        }

        private void DrawModelPicker(ProviderProfile p)
        {
            if (_models == null || _models.Count == 0) return;
            GUILayout.BeginHorizontal();
            GUILayout.Label($"{_models.Count} models  filter:", GUILayout.Width(150));
            _modelFilter = GUILayout.TextField(_modelFilter);
            if (GUILayout.Button("close", GUILayout.Width(50))) _models = null;
            GUILayout.EndHorizontal();
            if (_models == null) return;
            _modelScroll = GUILayout.BeginScrollView(_modelScroll, GUILayout.Height(140));
            foreach (var m in _models)
            {
                if (_modelFilter.Length > 0 && m.ToString().IndexOf(_modelFilter, StringComparison.OrdinalIgnoreCase) < 0) continue;
                if (GUILayout.Button(m.ToString(), GUI.skin.label))
                {
                    p.ChatModel = m.Id;
                    if (m.AudioInput.HasValue) p.AudioVerified = m.AudioInput;
                    _status = "Model set: " + m.Id + (m.AudioInput == true ? " (accepts audio)" : "");
                }
            }
            GUILayout.EndScrollView();
        }

        // ------------------------------------------------------------------ Live
        private void DrawLive()
        {
            var s = Plugin.Settings;
            var router = ModelRouter.Instance;
            GUILayout.Label("<b>Routing</b>");
            if (router == null) GUILayout.Label("ModelRouter not created yet (start a driving scene).");
            else
            {
                var t = Traverse.Create(router);
                string pn = t.Field("_promptName").GetValue<string>(), dpn = t.Field("_defaultPromptName").GetValue<string>();
                GUILayout.Label($"Active model slot: {router.ActiveModelId ?? "(none)"}   platform: {router.ActivePlatformId?.ToString() ?? "-"}");
                GUILayout.Label($"BYOK: {(s.Enabled ? "ON" : "OFF")}{(router.ActiveModelId == BuildPrioritySlotsPatch.SlotId ? "  → your provider is live" : s.Enabled ? "  (reload the scene to switch)" : "")}");
                GUILayout.Label($"Scene prompt: {pn ?? "(scene)Prompt"}   fallback: {dpn}");
                var r = FindResolution(pn, dpn);
                GUILayout.Label(r == null ? "Prompt file: (not resolved yet)" : $"Prompt file: {r.ResourcePath}  [{r.Source}]  lang={r.Lang}");
                if (r != null && r.Source == "override") GUILayout.Label("  " + r.Path);
            }

            GUILayout.Space(8);
            GUILayout.Label("<b>Last turn</b>");
            if (TurnLog.At == default) GUILayout.Label("No BYOK turn yet.");
            else
            {
                GUILayout.Label($"{TurnLog.At:HH:mm:ss}  {TurnLog.Host}  {TurnLog.Model}  ({TurnLog.Mode})");
                GUILayout.Label($"Latency {TurnLog.LatencyMs:F0} ms" + (TurnLog.SttMs > 0 ? $" (STT {TurnLog.SttMs:F0} ms)" : "") + $"   tokens in/out {TurnLog.PromptTokens}/{TurnLog.CompletionTokens}");
                if (!string.IsNullOrEmpty(TurnLog.Error)) GUILayout.Label("<color=#ff7070>Error: " + TurnLog.Error + "</color>");
                GUILayout.Label("Heard: " + (TurnLog.Transcript ?? "-"));
                GUILayout.Label("Reply:");
                GUILayout.TextArea(TurnLog.Reply ?? "", GUILayout.MinHeight(60));
                if (!string.IsNullOrEmpty(TurnLog.MissingFields))
                    GUILayout.Label("Fields named in the prompt but absent from the reply (some are optional): " + TurnLog.MissingFields);
            }
            GUILayout.Space(8);
            var ap = s.Active;
            GUILayout.Label($"Session: {TurnLog.Turns} turns, {TurnLog.SessionPromptTokens:N0} in / {TurnLog.SessionCompletionTokens:N0} out tokens" +
                            (ap != null && (ap.PriceInPerMillion > 0 || ap.PriceOutPerMillion > 0) ? $", ≈ ${TurnLog.EstimatedCost(ap):F4}" : ""));
            if (GUILayout.Button("Reset session counters", GUILayout.Width(200)))
            { TurnLog.Turns = 0; TurnLog.SessionPromptTokens = 0; TurnLog.SessionCompletionTokens = 0; }
        }

        private static PromptPatches.Resolution FindResolution(string pn, string dpn)
        {
            PromptPatches.Resolution best = null;
            foreach (var r in PromptPatches.Seen.Values)
            {
                bool match = (pn != null && string.Equals(r.PromptName, pn, StringComparison.OrdinalIgnoreCase))
                             || (best == null && dpn != null && string.Equals(r.PromptName, dpn, StringComparison.OrdinalIgnoreCase));
                if (!match) continue;
                if (best == null || r.At >= best.At || !string.Equals(best.PromptName, pn, StringComparison.OrdinalIgnoreCase)) best = r;
            }
            return best;
        }

        // ------------------------------------------------------------------ Prompts
        private void DrawPrompts()
        {
            var router = ModelRouter.Instance;
            PromptPatches.Resolution r = null;
            if (router != null)
            {
                var t = Traverse.Create(router);
                r = FindResolution(t.Field("_promptName").GetValue<string>(), t.Field("_defaultPromptName").GetValue<string>());
            }
            GUILayout.Label("Overrides folder: " + ModSettings.PromptDir);
            GUILayout.Label("Layout: Prompts/<PromptName>/[<model folder>/]<lang>.txt  — same as the game's Resources/AI. Your file wins over the built-in one.");
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Open folder")) Application.OpenURL("file:///" + ModSettings.PromptDir.Replace('\\', '/'));
            GUI.enabled = router != null;
            if (GUILayout.Button("Reload prompt now")) Run(ReloadPrompt);
            GUI.enabled = true;
            GUILayout.EndHorizontal();

            GUILayout.Space(6);
            if (r == null) GUILayout.Label("Active prompt: not resolved yet (start a driving scene).");
            else
            {
                GUILayout.Label($"Active prompt: {r.ResourcePath}  [{r.Source}]");
                GUILayout.BeginHorizontal();
                if (r.Source == "built-in" && GUILayout.Button("Export to overrides (then edit + Reload)")) Export(r.PromptName, r.Folder, r.Lang);
                if (r.Source == "override" && GUILayout.Button("Remove override (back to built-in)"))
                {
                    try { File.Move(r.Path, r.Path + ".disabled-" + DateTime.Now.ToString("yyyyMMddHHmmss")); _status = "Override disabled; press Reload."; }
                    catch (Exception e) { _status = e.Message; }
                }
                GUILayout.EndHorizontal();
            }

            GUILayout.Space(6);
            GUILayout.Label("Export any built-in prompt (names as in the game's AI folder, e.g. DefaultSystemPrompt, MazeSystemPrompt; folder optional e.g. _default; lang e.g. en, ko, zh-CN, en_gemma):");
            GUILayout.BeginHorizontal();
            _expName = GUILayout.TextField(_expName, GUILayout.Width(220));
            _expFolder = GUILayout.TextField(_expFolder, GUILayout.Width(160));
            if (string.IsNullOrEmpty(_expLang)) _expLang = PromptPatches.LastLang ?? "en";
            _expLang = GUILayout.TextField(_expLang, GUILayout.Width(80));
            if (GUILayout.Button("Export")) Export(_expName.Trim(), string.IsNullOrWhiteSpace(_expFolder) ? null : _expFolder.Trim(), _expLang.Trim());
            GUILayout.EndHorizontal();

            if (router != null && !string.IsNullOrEmpty(router.ActivePromptText))
            {
                GUILayout.Space(6);
                string text = router.ActivePromptText;
                GUILayout.Label($"Prompt text the model is getting now ({text.Length} chars, placeholders filled; per-turn situation text is added on top):");
                _promptScroll = GUILayout.BeginScrollView(_promptScroll, GUILayout.Height(260));
                GUILayout.TextArea(text.Length > 12000 ? text.Substring(0, 12000) + "\n…(truncated in view)" : text);
                GUILayout.EndScrollView();
            }
        }

        private void Export(string name, string folder, string lang)
        {
            if (string.IsNullOrEmpty(name) || string.IsNullOrEmpty(lang)) { _status = "Prompt name and lang are required."; return; }
            var res = new PromptPatches.Resolution { PromptName = name, Folder = folder, Lang = lang, Source = "built-in" };
            string text = PromptPatches.ReadTemplate(res);
            if (text == null) { _status = "Not found in the game: Resources/" + res.ResourcePath; return; }
            string dest = PromptPatches.OverrideFile(name, folder, lang);
            if (File.Exists(dest)) { _status = "Override already exists: " + dest; return; }
            Directory.CreateDirectory(Path.GetDirectoryName(dest));
            File.WriteAllText(dest, text);
            _status = "Exported to " + dest + " — edit it, then press Reload prompt now.";
            Plugin.Log("exported " + res.ResourcePath + " → " + dest);
        }

        // ------------------------------------------------------------------ Log
        private void DrawLog()
        {
            if (GUILayout.Button("Clear", GUILayout.Width(80))) lock (Plugin.RecentLog) Plugin.RecentLog.Clear();
            _logScroll = GUILayout.BeginScrollView(_logScroll, GUILayout.Height(480));
            lock (Plugin.RecentLog)
                for (int i = Plugin.RecentLog.Count - 1; i >= 0; i--) GUILayout.Label(Plugin.RecentLog[i]);
            GUILayout.EndScrollView();
        }

        // ------------------------------------------------------------------ actions
        private async void Run(Func<Awaitable> work)
        {
            if (_busy) return;
            _busy = true;
            try { await work(); }
            catch (Exception e) { _status = "Error: " + OpenAICompatClient.Redact(e.Message); Plugin.Log(_status); }
            finally { _busy = false; }
        }

        private async Awaitable FetchModels()
        {
            _status = "Fetching models…";
            _models = await OpenAICompatClient.ListModelsAsync(Plugin.Settings.Active);
            _status = $"{_models.Count} models. Click one to select it.";
        }

        private async Awaitable TestConnection()
        {
            var p = Plugin.Settings.Active;
            _status = "Testing " + p.BaseUrl + " …";
            if (string.IsNullOrWhiteSpace(p.ChatModel))
            {
                var ms = await OpenAICompatClient.ListModelsAsync(p);
                _status = $"OK: endpoint answered with {ms.Count} models. Now pick a chat model.";
                return;
            }
            float t0 = Time.realtimeSinceStartup;
            var r = await OpenAICompatClient.ChatAsync(p, new JArray
            {
                new JObject { ["role"] = "system", ["content"] = "Reply with exactly: ok" },
                new JObject { ["role"] = "user", ["content"] = "ping" }
            }, null, Math.Max(10, p.TimeoutSec), CancellationToken.None, 16);
            _status = $"OK ({(Time.realtimeSinceStartup - t0) * 1000f:F0} ms): '{Short(r.Text)}'";
            Plugin.Settings.Save();
            ClearByokUnavailable();
        }

        private async Awaitable TestAudio()
        {
            var p = Plugin.Settings.Active;
            byte[] wav = Resources.Load<TextAsset>("sample_audio_for_latency_test")?.bytes;   // the game's own test clip
            if (wav == null) { _status = "The game's sample clip was not found."; return; }
            _status = "Testing audio: speech-to-text, then audio → chat (up to a minute)…";
            string sttResult, chatResult;

            if (string.IsNullOrWhiteSpace(p.SttModel)) sttResult = "STT: not configured";
            else
            {
                try { sttResult = "STT OK: '" + Short(await OpenAICompatClient.TranscribeAsync(p, wav, ByokLlmManager.IsoLang(PromptPatches.LastLang), 30f, CancellationToken.None)) + "'"; }
                catch (Exception e) { sttResult = "STT failed: " + Short(OpenAICompatClient.Redact(e.Message)); }
            }

            if (string.IsNullOrWhiteSpace(p.ChatModel)) chatResult = "audio→chat: no chat model";
            else
            {
                try
                {
                    var r = await OpenAICompatClient.ChatAsync(p, new JArray
                    {
                        new JObject { ["role"] = "system", ["content"] = "Transcribe the attached audio exactly. Output only the words." },
                        new JObject
                        {
                            ["role"] = "user",
                            ["content"] = new JArray
                            {
                                new JObject { ["type"] = "input_audio", ["input_audio"] = new JObject { ["data"] = Convert.ToBase64String(wav), ["format"] = "wav" } }
                            }
                        }
                    }, null, 30f, CancellationToken.None, 80);
                    bool ok = !string.IsNullOrWhiteSpace(r.Text);
                    p.AudioVerified = ok;
                    chatResult = ok ? "audio→chat OK: '" + Short(r.Text) + "'" : "audio→chat: empty reply";
                }
                catch (Exception e)
                {
                    p.AudioVerified = false;
                    Plugin.Log("audio→chat test failed: " + OpenAICompatClient.Redact(e.Message));
                    chatResult = "audio→chat: this model doesn't take audio (" + HttpCode(e.Message) + "). Auto mode will transcribe first. Details in Log.";
                }
            }
            Plugin.Settings.Save();
            _status = sttResult + "\n" + chatResult;
            Plugin.Log("test audio: " + _status.Replace("\n", " | "));
        }

        private async Awaitable ReloadPrompt()
        {
            AIPromptLoader.ClearCache();
            bool ok = await ModelRouter.Instance.ReloadPromptAsync("byok-reload", clearMemory: false);
            _status = ok ? "Prompt reloaded; the next turn uses it." : "Reload: unchanged or deferred (see Log / game log). It applies on the next turn or scene.";
        }

        /// <summary>
        /// The router remembers failed models for the whole game session. After the player fixes the
        /// key or model, forget the BYOK slot's failure so the next scene load retries it.
        /// </summary>
        public static void ClearByokUnavailable()
        {
            var router = ModelRouter.Instance;
            if (router == null) return;
            var item = (LlmPlatformId.Local, BuildPrioritySlotsPatch.SlotId);
            var t = Traverse.Create(router);
            bool a = t.Field("_unavailableModels").GetValue<HashSet<(LlmPlatformId, string)>>()?.Remove(item) ?? false;
            bool b = t.Field("_credentialBlockedModels").GetValue<HashSet<(LlmPlatformId, string)>>()?.Remove(item) ?? false;
            if (a || b) Plugin.Log("cleared the router's 'unavailable' mark on the BYOK slot (reload the scene to retry)");
        }

        // ------------------------------------------------------------------ widgets
        private static string Field(string label, string value)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label(label, GUILayout.Width(150));
            value = GUILayout.TextField(value ?? "");
            GUILayout.EndHorizontal();
            return value;
        }

        private static int IntField(string label, int value)
        {
            string s = Field(label, value.ToString());
            return int.TryParse(s, out int v) ? Math.Max(0, v) : value;
        }

        private readonly Dictionary<string, string> _numBuf = new Dictionary<string, string>();

        private double DoubleField(string label, double value)
        {
            string key = Plugin.Settings.ActiveProfile + "|" + label;
            if (!_numBuf.TryGetValue(key, out string buf)) buf = value.ToString(System.Globalization.CultureInfo.InvariantCulture);
            buf = Field(label, buf);
            _numBuf[key] = buf;
            return double.TryParse(buf, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double v) ? Math.Max(0, v) : value;
        }

        private static string HttpCode(string msg)
        {
            var m = System.Text.RegularExpressions.Regex.Match(msg ?? "", @"HTTP (\d{3})");
            return m.Success ? "HTTP " + m.Groups[1].Value : "request failed";
        }

        private static string Short(string s) => string.IsNullOrEmpty(s) ? "" : (s.Length > 160 ? s.Substring(0, 160) + "…" : s).Replace("\n", " ");
    }
}

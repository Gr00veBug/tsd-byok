using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.Networking;

namespace TsdByok
{
    public class ModelInfo
    {
        public string Id;
        public bool? AudioInput;   // only known when the provider reports it (Venice: model_spec.capabilities)
        public bool? Vision;
        public string Note;
        public override string ToString() => Id + (AudioInput == true ? "  [audio]" : "") + (Vision == true ? " [vision]" : "") + (string.IsNullOrEmpty(Note) ? "" : "  " + Note);
    }

    public class ChatResult
    {
        public string Text;
        public int PromptTokens;
        public int CompletionTokens;
        public string RawJson;
    }

    /// <summary>Minimal OpenAI-compatible client on UnityWebRequest (main thread, Awaitable).</summary>
    public static class OpenAICompatClient
    {
        public static string Join(string baseUrl, string path)
        {
            baseUrl = (baseUrl ?? "").Trim().TrimEnd('/');
            // Accept a pasted full endpoint, e.g. ".../v1/chat/completions".
            foreach (var tail in new[] { "/chat/completions", "/audio/transcriptions", "/models" })
                if (baseUrl.EndsWith(tail, StringComparison.OrdinalIgnoreCase))
                    baseUrl = baseUrl.Substring(0, baseUrl.Length - tail.Length);
            return baseUrl + path;
        }

        private static void ApplyHeaders(UnityWebRequest req, ProviderProfile p, string key)
        {
            if (!string.IsNullOrWhiteSpace(p.AuthHeaderName) && !string.IsNullOrEmpty(key))
                req.SetRequestHeader(p.AuthHeaderName.Trim(), (p.AuthHeaderFormat ?? "Bearer {key}").Replace("{key}", key));
            if (string.IsNullOrWhiteSpace(p.ExtraHeaders)) return;
            foreach (var line in p.ExtraHeaders.Split('\n'))
            {
                int i = line.IndexOf(':');
                if (i <= 0) continue;
                string n = line.Substring(0, i).Trim(), v = line.Substring(i + 1).Trim();
                if (n.Length > 0) req.SetRequestHeader(n, v);
            }
        }

        private static async Awaitable Send(UnityWebRequest req, float timeoutSec, CancellationToken ct, string what)
        {
            using var scope = new LlmRequestScope(timeoutSec, ct, what);
            await scope.SendAsync(req);
            if (req.result != UnityWebRequest.Result.Success)
            {
                string body = req.downloadHandler?.text ?? "";
                if (body.Length > 600) body = body.Substring(0, 600) + "...";
                throw new LlmHttpException((int)req.responseCode, null,
                    $"{what} failed: HTTP {req.responseCode} {req.error} {Redact(body)}");
            }
        }

        public static string Redact(string s)
        {
            if (string.IsNullOrEmpty(s)) return s;
            var p = Plugin.Settings?.Active;
            string k = p?.ApiKey;
            if (!string.IsNullOrEmpty(k) && k.Length > 6) s = s.Replace(k, "***");
            return s;
        }

        public static async Awaitable<List<ModelInfo>> ListModelsAsync(ProviderProfile p, CancellationToken ct = default)
        {
            using var req = UnityWebRequest.Get(Join(p.BaseUrl, "/models"));
            ApplyHeaders(req, p, p.ApiKey);
            await Send(req, 20f, ct, "List models");
            var list = new List<ModelInfo>();
            var root = JToken.Parse(req.downloadHandler.text);
            var data = root is JArray a ? a : (root["data"] as JArray ?? root["models"] as JArray);
            if (data == null) return list;
            foreach (var m in data)
            {
                string id = (string)m["id"] ?? (string)m["name"];
                if (string.IsNullOrEmpty(id)) continue;
                var info = new ModelInfo { Id = id };
                var caps = m["model_spec"]?["capabilities"];                 // Venice
                if (caps != null)
                {
                    info.AudioInput = (bool?)caps["supportsAudioInput"];
                    info.Vision = (bool?)caps["supportsVision"];
                }
                var modalities = m["architecture"]?["input_modalities"] as JArray;   // OpenRouter
                if (modalities != null)
                {
                    info.AudioInput = modalities.Any(t => (string)t == "audio");
                    info.Vision = modalities.Any(t => (string)t == "image");
                }
                string type = (string)m["type"];
                if (type != null && type != "text" && type != "chat") info.Note = "(" + type + ")";
                list.Add(info);
            }
            list.Sort((x, y) => string.Compare(x.Id, y.Id, StringComparison.OrdinalIgnoreCase));
            return list;
        }

        public static async Awaitable<string> TranscribeAsync(ProviderProfile p, byte[] wav, string lang, float timeoutSec, CancellationToken ct)
        {
            if (string.IsNullOrWhiteSpace(p.SttModel))
                throw new InvalidOperationException("Transcribe-first mode needs an STT model (Provider tab).");
            string boundary = "----tsdbyok" + Guid.NewGuid().ToString("N");
            var ms = new MemoryStream();
            void Field(string name, string value)
            {
                Write(ms, $"--{boundary}\r\nContent-Disposition: form-data; name=\"{name}\"\r\n\r\n{value}\r\n");
            }
            Field("model", p.SttModel.Trim());
            Field("response_format", "json");
            if (p.SttSendLanguage && !string.IsNullOrEmpty(lang)) Field("language", lang);
            Write(ms, $"--{boundary}\r\nContent-Disposition: form-data; name=\"file\"; filename=\"speech.wav\"\r\nContent-Type: audio/wav\r\n\r\n");
            ms.Write(wav, 0, wav.Length);
            Write(ms, $"\r\n--{boundary}--\r\n");

            using var req = new UnityWebRequest(Join(p.EffectiveSttBaseUrl, "/audio/transcriptions"), "POST")
            {
                uploadHandler = new UploadHandlerRaw(ms.ToArray()),
                downloadHandler = new DownloadHandlerBuffer()
            };
            req.SetRequestHeader("Content-Type", "multipart/form-data; boundary=" + boundary);
            var sttProfile = p;
            ApplyHeaders(req, sttProfile, p.EffectiveSttKey);
            await Send(req, timeoutSec, ct, "Transcription");
            string body = req.downloadHandler.text ?? "";
            try { return ((string)JObject.Parse(body)["text"] ?? "").Trim(); }
            catch { return body.Trim(); }
        }

        public static async Awaitable<ChatResult> ChatAsync(ProviderProfile p, JArray messages, JObject responseFormat, float timeoutSec, CancellationToken ct, int? maxTokensOverride = null)
        {
            var body = new JObject
            {
                ["model"] = p.ChatModel,
                ["messages"] = messages,
                ["temperature"] = p.Temperature,
                ["max_tokens"] = maxTokensOverride ?? p.MaxTokens,
                ["stream"] = false
            };
            if (responseFormat != null) body["response_format"] = responseFormat;
            if (!string.IsNullOrWhiteSpace(p.ExtraBodyJson))
            {
                try
                {
                    body.Merge(JObject.Parse(p.ExtraBodyJson), new JsonMergeSettings { MergeArrayHandling = MergeArrayHandling.Replace });
                }
                catch (Exception e) { Plugin.Log("Extra body JSON ignored (invalid): " + e.Message); }
            }

            using var req = new UnityWebRequest(Join(p.BaseUrl, "/chat/completions"), "POST")
            {
                uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(body.ToString(Newtonsoft.Json.Formatting.None))),
                downloadHandler = new DownloadHandlerBuffer()
            };
            req.SetRequestHeader("Content-Type", "application/json");
            ApplyHeaders(req, p, p.ApiKey);
            await Send(req, timeoutSec, ct, "Chat completion");

            string raw = req.downloadHandler.text;
            var root = JObject.Parse(raw);
            var msg = root["choices"]?[0]?["message"];
            string text = msg?["content"]?.Type == JTokenType.Array
                ? string.Concat(((JArray)msg["content"]).Select(t => (string)t["text"] ?? ""))
                : (string)msg?["content"];
            return new ChatResult
            {
                Text = StripThinking(text),
                PromptTokens = (int?)root["usage"]?["prompt_tokens"] ?? 0,
                CompletionTokens = (int?)root["usage"]?["completion_tokens"] ?? 0,
                RawJson = raw
            };
        }

        public static string StripThinking(string s)
        {
            if (string.IsNullOrEmpty(s)) return s;
            int end = s.LastIndexOf("</think>", StringComparison.OrdinalIgnoreCase);
            if (end >= 0) s = s.Substring(end + 8);
            return s.Trim();
        }

        private static void Write(Stream s, string text)
        {
            var b = Encoding.UTF8.GetBytes(text);
            s.Write(b, 0, b.Length);
        }
    }

    internal static class LinqLite
    {
        public static bool Any(this JArray a, Func<JToken, bool> f) { foreach (var t in a) if (f(t)) return true; return false; }
        public static IEnumerable<string> Select(this JArray a, Func<JToken, string> f) { foreach (var t in a) yield return f(t); }
    }
}

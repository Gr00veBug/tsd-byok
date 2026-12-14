using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Threading;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace TsdByok
{
    /// <summary>What the menu's Live tab shows about the most recent turn.</summary>
    public static class TurnLog
    {
        public static string Model, Mode, Transcript, Reply, Error, MissingFields, Host;
        public static float LatencyMs, SttMs;
        public static int PromptTokens, CompletionTokens, Turns;
        public static long SessionPromptTokens, SessionCompletionTokens;
        public static DateTime At;

        public static double EstimatedCost(ProviderProfile p) =>
            p == null ? 0 : SessionPromptTokens / 1e6 * p.PriceInPerMillion + SessionCompletionTokens / 1e6 * p.PriceOutPerMillion;
    }

    /// <summary>
    /// Plugs into the game's LegacyTurnBasedLlmSession exactly like the shipped OpenAIManager does,
    /// but talks to the player's own OpenAI-compatible provider.
    /// </summary>
    public class ByokLlmManager : ILLMMnager, ILlmHeardTranscript, ILlmTurnHistory
    {
        private static readonly string[] KnownFields =
        {
            "horizontal_action", "vertical_action", "emotion", "sister", "brother", "actions", "later",
            "promise", "topic", "thought", "wiper", "stop", "order", "is_order", "transcription"
        };

        private readonly string _systemPrompt;
        private readonly Dictionary<string, object> _responseFormat;
        private readonly List<(string role, string text)> _history = new List<(string, string)>();

        public string LastHeardTranscript { get; private set; }

        // ILlmTurnHistory (game 2026-12-10+): the game rewrites or drops the sister's last line (reply guards,
        // suppressed lines, Maze) and expects the model's own history to follow. TracksTurns stays false so the
        // session keeps recording turns exactly as before; we only follow the edits.
        private string _recordedAssistant;
        public bool TracksTurns => false;
        public string LastUserTranscript { get; private set; }
        public string LastAssistantRaw { get; private set; }
        public bool LastTurnRecorded => _recordedAssistant != null;

        public ByokLlmManager(string systemPrompt, Dictionary<string, object> responseFormat)
        {
            _systemPrompt = systemPrompt ?? "";
            _responseFormat = responseFormat;
        }

        public void AddChatHistory(ChatElement chat)
        {
            if (string.IsNullOrWhiteSpace(chat.text)) return;
            _history.Add((chat.chracter == CharacterType.brother ? "user" : "assistant", chat.text));
            TrimHistory();
        }

        public async Awaitable<string> GetResponse(byte[] audioData, string additionalInfo = null, float timeoutSec = 0f, CancellationToken cancellationToken = default)
        {
            var p = Plugin.Settings.Active;
            if (p == null) throw new InvalidOperationException("TSD BYOK: no provider profile configured (press " + Plugin.Settings.MenuKey + ").");
            if (string.IsNullOrWhiteSpace(p.ChatModel)) throw new InvalidOperationException("TSD BYOK: no chat model selected (press " + Plugin.Settings.MenuKey + ").");

            float timeout = timeoutSec > 0f ? Math.Max(timeoutSec, p.TimeoutSec) : p.TimeoutSec;
            bool audioToChat = p.AudioMode == AudioMode.AudioToChat || (p.AudioMode == AudioMode.Auto && p.AudioVerified == true);
            float t0 = Time.realtimeSinceStartup;
            TurnLog.Model = p.ChatModel;
            TurnLog.Host = SafeHost(p.BaseUrl);
            TurnLog.Mode = audioToChat ? "audio → chat" : "transcribe → chat";
            TurnLog.Error = null;
            TurnLog.SttMs = 0;
            LastHeardTranscript = null;
            _recordedAssistant = null;

            try
            {
                string transcript = null;
                bool silent = false;
                if (!audioToChat && (audioData == null || audioData.Length == 0 || IsSilentWav(audioData)))
                {
                    silent = true;   // skip STT: speech-to-text models tend to invent words ("Thank you.") from silence
                }
                else if (!audioToChat)
                {
                    float s0 = Time.realtimeSinceStartup;
                    transcript = await OpenAICompatClient.TranscribeAsync(p, audioData, IsoLang(PromptPatches.LastLang), timeout, cancellationToken);
                    TurnLog.SttMs = (Time.realtimeSinceStartup - s0) * 1000f;
                    LastHeardTranscript = transcript;
                    // Silence is a normal turn: the game sends a silent clip when the sister should speak first
                    // (idle chatter, incidents) and expects "brother: none" back. Always ask the model.
                    if (string.IsNullOrWhiteSpace(transcript)) silent = true;
                }

                var messages = new JArray
                {
                    new JObject { ["role"] = "system", ["content"] = _systemPrompt + (additionalInfo ?? "") }
                };
                foreach (var (role, text) in _history)
                    messages.Add(new JObject { ["role"] = role, ["content"] = text });

                if (audioToChat)
                {
                    messages.Add(new JObject
                    {
                        ["role"] = "user",
                        ["content"] = new JArray
                        {
                            new JObject { ["type"] = "text", ["text"] = "(Brother's voice is attached. Follow the output format.)" },
                            new JObject
                            {
                                ["type"] = "input_audio",
                                ["input_audio"] = new JObject { ["data"] = Convert.ToBase64String(audioData ?? Array.Empty<byte>()), ["format"] = "wav" }
                            }
                        }
                    });
                }
                else
                {
                    messages.Add(new JObject { ["role"] = "user", ["content"] = silent ? "(silence: Bro said nothing this turn)" : transcript ?? "" });
                }

                JObject fmt = null;
                if (p.JsonModeWhenSceneAsks && _responseFormat != null && _responseFormat.TryGetValue("response_mime_type", out var mime) && (mime as string) == "application/json")
                    fmt = new JObject { ["type"] = "json_object" };

                ChatResult r = await OpenAICompatClient.ChatAsync(p, messages, fmt, timeout, cancellationToken);
                string reply = r.Text ?? "";

                // The game reads the transcript from a "brother:" field; add it when the model didn't.
                if (transcript != null && fmt == null && reply.IndexOf("brother:", StringComparison.OrdinalIgnoreCase) < 0
                    && reply.IndexOf("transcription:", StringComparison.OrdinalIgnoreCase) < 0)
                    reply = reply.TrimEnd() + " brother: " + (silent ? "none" : transcript);

                if (transcript == null) LastHeardTranscript = ExtractBrother(reply);

                _history.Add(("user", silent ? "(silence)" : transcript ?? LastHeardTranscript ?? "(voice)"));
                _history.Add(("assistant", reply));
                TrimHistory();
                _recordedAssistant = reply;
                LastAssistantRaw = LlmTranscriptLabel.StripTimestamps(reply);
                // Same value the session stores for this turn, so its own memory copy can follow edits too.
                LlmTranscriptLabel.TrySplit(reply, out _, out string splitTranscript);
                LastUserTranscript = splitTranscript ?? TranscriptContextEcho.Strip(LastHeardTranscript, additionalInfo) ?? string.Empty;

                TurnLog.LatencyMs = (Time.realtimeSinceStartup - t0) * 1000f;
                TurnLog.Transcript = silent ? "(silence)" : LastHeardTranscript;
                TurnLog.Reply = reply;
                TurnLog.PromptTokens = r.PromptTokens;
                TurnLog.CompletionTokens = r.CompletionTokens;
                TurnLog.SessionPromptTokens += r.PromptTokens;
                TurnLog.SessionCompletionTokens += r.CompletionTokens;
                TurnLog.Turns++;
                TurnLog.MissingFields = MissingFields(_systemPrompt, reply);
                TurnLog.At = DateTime.Now;
                Plugin.Log($"turn ok {TurnLog.Mode} {p.ChatModel} {TurnLog.LatencyMs:F0}ms tokens {r.PromptTokens}/{r.CompletionTokens}"
                           + (string.IsNullOrEmpty(TurnLog.MissingFields) ? "" : " missing: " + TurnLog.MissingFields));
                return reply;
            }
            catch (Exception e)
            {
                TurnLog.Error = OpenAICompatClient.Redact(e.Message);
                TurnLog.LatencyMs = (Time.realtimeSinceStartup - t0) * 1000f;
                TurnLog.At = DateTime.Now;
                Plugin.Log("turn failed: " + TurnLog.Error);
                throw;
            }
        }

        public bool ReplaceLastSisterLine(string newLine, out string replacedRaw)
        {
            replacedRaw = null;
            int last = _history.Count - 1;
            if (_recordedAssistant == null || string.IsNullOrEmpty(newLine) || last < 0
                || _history[last].role != "assistant" || _history[last].text != _recordedAssistant)
                return false;
            replacedRaw = SisterLineText.Replace(_recordedAssistant, newLine);
            _history[last] = ("assistant", replacedRaw);
            _recordedAssistant = replacedRaw;
            LastAssistantRaw = LlmTranscriptLabel.StripTimestamps(replacedRaw);
            Plugin.Log("game edited the sister's last line → \"" + newLine + "\" (history updated)");
            return true;
        }

        public bool RemoveLastTurn()
        {
            int last = _history.Count - 1;
            if (_recordedAssistant == null || last < 1 || _history[last].text != _recordedAssistant || _history[last - 1].role != "user")
                return false;
            _history.RemoveRange(last - 1, 2);
            _recordedAssistant = null;
            Plugin.Log("game removed the last turn (history updated)");
            return true;
        }

        private void TrimHistory()
        {
            int max = Math.Max(0, Plugin.Settings.Active?.HistoryTurns ?? 12) * 2;
            while (_history.Count > max) _history.RemoveAt(0);
        }

        /// <summary>True when a 16-bit PCM WAV never rises above about -40 dBFS.</summary>
        public static bool IsSilentWav(byte[] wav)
        {
            try
            {
                if (wav.Length < 44 || wav[0] != 'R' || wav[1] != 'I' || wav[8] != 'W') return false;
                int pos = 12, bits = 16;
                while (pos + 8 <= wav.Length)
                {
                    int size = BitConverter.ToInt32(wav, pos + 4);
                    string id = System.Text.Encoding.ASCII.GetString(wav, pos, 4);
                    if (id == "fmt ") bits = BitConverter.ToInt16(wav, pos + 22);
                    else if (id == "data")
                    {
                        if (bits != 16) return false;
                        int end = Math.Min(wav.Length - 1, pos + 8 + size);
                        for (int i = pos + 8; i + 1 < end; i += 2)
                            if (Math.Abs((int)BitConverter.ToInt16(wav, i)) > 330) return false;
                        return true;
                    }
                    if (size < 0) return false;
                    pos += 8 + size + (size & 1);
                }
            }
            catch { }
            return false;
        }

        private static string ExtractBrother(string reply)
        {
            var m = Regex.Match(reply ?? "", @"(?:brother|transcription)\s*:\s*(.+)$", RegexOptions.IgnoreCase | RegexOptions.Singleline);
            return m.Success ? m.Groups[1].Value.Trim() : null;
        }

        /// <summary>Heuristic: field labels that appear in the prompt's text but not in the reply.</summary>
        public static string MissingFields(string prompt, string reply)
        {
            var missing = new List<string>();
            foreach (var f in KnownFields)
            {
                string label = f + ":";
                if (prompt.IndexOf(label, StringComparison.OrdinalIgnoreCase) >= 0
                    && (reply ?? "").IndexOf(label, StringComparison.OrdinalIgnoreCase) < 0
                    && f != "transcription" && f != "thought")
                    missing.Add(f);
            }
            return string.Join(", ", missing);
        }

        public static string IsoLang(string gameLang)
        {
            if (string.IsNullOrEmpty(gameLang)) return null;
            int i = gameLang.IndexOf('-');
            return (i > 0 ? gameLang.Substring(0, i) : gameLang).ToLowerInvariant();
        }

        private static string SafeHost(string url)
        {
            try { return new Uri(OpenAICompatClient.Join(url, "")).Host; } catch { return url; }
        }
    }
}

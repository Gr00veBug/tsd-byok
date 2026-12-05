using System;
using System.Collections.Generic;
using System.IO;
using HarmonyLib;
using UnityEngine;

namespace TsdByok
{
    /// <summary>Routing: make the player's provider the only (or first) model slot.</summary>
    [HarmonyPatch(typeof(ModelRoutingConfig), nameof(ModelRoutingConfig.BuildPrioritySlots),
        new[] { typeof(string), typeof(bool), typeof(bool), typeof(bool), typeof(ModelRoutingConfig.SceneRoutingOverride) })]
    internal static class BuildPrioritySlotsPatch
    {
        public const string SlotId = "byok";

        private static void Postfix(bool gemmaInUse, ModelRoutingConfig.SceneRoutingOverride sceneOverride, ref List<LlmModelSlotConfig> __result)
        {
            var s = Plugin.Settings;
            if (s == null || !s.Enabled) return;

            var p = s.Active;
            if (sceneOverride != null && sceneOverride.useDefaultConfig) sceneOverride = null;
            var slot = new LlmModelSlotConfig
            {
                modelId = SlotId,
                apiModelName = p?.ChatModel ?? "",
                displayName = "BYOK: " + (p?.Name ?? "?") + " / " + (p?.ChatModel ?? "?"),
                platformId = LlmPlatformId.Local,          // CredentialHub: AlwaysReadyCredential, no Steam token exchange
                enabled = true,
                enableOnlyWithGemma = false,
                maxLatencyMsOverride = 30000f,
                maxLatencyMsWithGemmaOverride = 30000f,
                turnTimeoutSecOverride = Math.Max(5, p?.TimeoutSec ?? 15) + 5,
                GemmaInUse = gemmaInUse,
                IgnoreLatency = true,
                RoutingProfile = sceneOverride == null ? null : ModelRoutingConfig.ProfileKey(sceneOverride)
            };

            var list = new List<LlmModelSlotConfig> { slot };
            if (s.AllowFallbackToDeveloperModels && __result != null)
                foreach (var x in __result) if (x != null && x.modelId != SlotId) list.Add(x);
            __result = list;
        }
    }

    /// <summary>Session: the game's own turn-based wrapper around our manager.</summary>
    [HarmonyPatch(typeof(LlmSessionFactory), nameof(LlmSessionFactory.Create))]
    internal static class SessionFactoryPatch
    {
        private static bool Prefix(LlmModelSlotConfig slot, string systemPrompt, Dictionary<string, object> responseFormat, ref ILlmSession __result)
        {
            if (slot == null || slot.modelId != BuildPrioritySlotsPatch.SlotId) return true;
            __result = new LegacyTurnBasedLlmSession(slot, systemPrompt, responseFormat,
                (prompt, fmt) => new ByokLlmManager(prompt, fmt));
            Plugin.Log("session created for BYOK slot (" + (Plugin.Settings.Active?.ChatModel ?? "?") + ")");
            return false;
        }
    }

    /// <summary>Gemini explicit caches carry the shipped prompt server-side and ignore overrides.</summary>
    [HarmonyPatch(typeof(GeminiExplicitCache), nameof(GeminiExplicitCache.Resolve))]
    internal static class GeminiCachePatch
    {
        private static bool Prefix(ref string __result)
        {
            if (Plugin.Settings == null || !Plugin.Settings.BypassGeminiExplicitCache) return true;
            __result = null;
            return false;
        }
    }

    /// <summary>Prompt overrides + tracking of which prompt file is live.</summary>
    [HarmonyPatch(typeof(AIPromptLoader), "TryLoadCached")]
    internal static class PromptPatches
    {
        public class Resolution
        {
            public string PromptName, Folder, Lang, Source, Path;
            public DateTime At;
            public string ResourcePath => string.IsNullOrEmpty(Folder) ? $"AI/{PromptName}/{Lang}" : $"AI/{PromptName}/{Folder}/{Lang}";
            public string OverridePath => OverrideFile(PromptName, Folder, Lang);
        }

        public static Resolution Last;
        public static string LastLang;
        public static readonly Dictionary<string, Resolution> Seen = new Dictionary<string, Resolution>();

        public static string OverrideFile(string promptName, string folder, string lang) =>
            string.IsNullOrEmpty(folder)
                ? System.IO.Path.Combine(ModSettings.PromptDir, promptName, lang + ".txt")
                : System.IO.Path.Combine(ModSettings.PromptDir, promptName, folder, lang + ".txt");

        private static bool Prefix(string promptName, string modelIdOrDefaultFolder, string lang, ref string __result, ref bool __state)
        {
            __state = false;
            if (string.IsNullOrEmpty(promptName)) return true;
            LastLang = lang;
            string file = FindOverride(promptName, modelIdOrDefaultFolder, lang);
            if (file == null) return true;
            try
            {
                __result = File.ReadAllText(file);
                __state = true;
                Record(promptName, modelIdOrDefaultFolder, lang, "override", file);
                return false;
            }
            catch (Exception e)
            {
                Plugin.Log("override unreadable, using built-in: " + file + " (" + e.Message + ")");
                return true;
            }
        }

        private static void Postfix(string promptName, string modelIdOrDefaultFolder, string lang, string __result, bool __state)
        {
            if (!__state && __result != null && !string.IsNullOrEmpty(promptName))
                Record(promptName, modelIdOrDefaultFolder, lang, "built-in", "Resources/" + new Resolution { PromptName = promptName, Folder = modelIdOrDefaultFolder, Lang = lang }.ResourcePath);
        }

        /// <summary>
        /// Exact folder first. For the BYOK slot (folder "byok"), the game then tries _default and the root;
        /// an override placed in either of those is honoured through the normal fallback.
        /// Paths are matched case-insensitively (Windows).
        /// </summary>
        private static string FindOverride(string promptName, string folder, string lang)
        {
            string f = OverrideFile(promptName, folder, lang);
            return File.Exists(f) ? f : null;
        }

        private static void Record(string promptName, string folder, string lang, string source, string path)
        {
            var r = new Resolution { PromptName = promptName, Folder = folder, Lang = lang, Source = source, Path = path, At = DateTime.Now };
            Last = r;
            Seen[(promptName + "|" + folder + "|" + lang).ToLowerInvariant()] = r;
        }

        /// <summary>Raw template (placeholders intact) of a resolution, from the override or the game's Resources.</summary>
        public static string ReadTemplate(Resolution r)
        {
            if (r == null) return null;
            if (r.Source == "override" && File.Exists(r.Path)) return File.ReadAllText(r.Path);
            var ta = Resources.Load<TextAsset>(r.ResourcePath);
            return ta != null ? ta.text : null;
        }
    }
}

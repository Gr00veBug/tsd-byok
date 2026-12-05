using System;
using System.Collections.Generic;
using BepInEx;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;

namespace TsdByok
{
    [BepInPlugin(Guid, "TSD BYOK", Version)]
    [BepInProcess("teach_sister_to_drive.exe")]
    public class Plugin : BaseUnityPlugin
    {
        public const string Guid = "tsd.byok";
        public const string Version = "0.2.0";

        public static ModSettings Settings { get; private set; }
        public static readonly List<string> RecentLog = new List<string>();
        private static ManualLogSource _log;

        private void Awake()
        {
            _log = Logger;
            Settings = ModSettings.Load(Paths.ConfigPath);

            var harmony = new Harmony(Guid);
            harmony.PatchAll(typeof(Plugin).Assembly);
            foreach (var m in harmony.GetPatchedMethods())
                Log("patched " + m.DeclaringType?.Name + "." + m.Name);

            var host = new GameObject("TsdByokMenu");
            DontDestroyOnLoad(host);
            host.hideFlags = HideFlags.HideAndDontSave;
            host.AddComponent<ModMenu>();

            Log($"TSD BYOK {Version} loaded. BYOK {(Settings.Enabled ? "ON" : "OFF")}, profile '{Settings.Active?.Name}', " +
                $"model '{Settings.Active?.ChatModel}'. Menu: {Settings.MenuKey}. Config: {ModSettings.Dir}");
        }

        public static void Log(string msg)
        {
            msg = OpenAICompatClient.Redact(msg);
            _log?.LogInfo(msg);
            lock (RecentLog)
            {
                RecentLog.Add(DateTime.Now.ToString("HH:mm:ss ") + msg);
                if (RecentLog.Count > 80) RecentLog.RemoveAt(0);
            }
        }
    }
}

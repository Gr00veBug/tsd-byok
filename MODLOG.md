# MODLOG: TSD BYOK

## Versions
- Game: Teach my little sister how to drive Demo, Steam app 3950270, build 27114610, Unity 6000.0.77f1, Mono
- BepInEx 5.4.23.6 win_x64 (installed 2026-12-04 into the game root)
- Build: .NET SDK 8.0.302, netstandard2.1 compiled against the game's own mscorlib/netstandard (NoStdLib)

## Backups / restore
- PlayerPrefs: `%USERPROFILE%\Documents\tstd\backups\tsd-playerprefs-2026-12-04.reg` (restore: `reg import <file>`)
- Remove the loader: delete `winhttp.dll`, `doorstop_config.ini`, `.doorstop_version`, `BepInEx\` from the game root.

## Route
BepInEx + HarmonyX patches (the game has no mod API):
- `ModelRoutingConfig.BuildPrioritySlots(string,bool,bool,bool,SceneRoutingOverride)` postfix → only slot `byok` (platform `Local` = `AlwaysReadyCredential`)
- `LlmSessionFactory.Create` prefix → `LegacyTurnBasedLlmSession` + `ByokLlmManager`
- `AIPromptLoader.TryLoadCached` prefix/postfix → overrides + live-prompt tracking
- `GeminiExplicitCache.Resolve` prefix → null (inline prompt)

## Engine facts
- All routing consumers (ModelRouter, ModelLatencyProbe via GetActivePrioritySlots, CredentialHub warm-up) go through BuildPrioritySlots.
- `ModelRouter.ReloadPromptAsync` exists and defers while a turn is in flight; `AIPromptLoader.ClearCache()` must run first.
- The legacy managers (OpenAIManager) are stateless; memory is only imported on reconnect → the BYOK manager keeps its own capped history.
- Test clip: `Resources.Load<TextAsset>("sample_audio_for_latency_test")` is a 16 kHz mono WAV.

## Log
- 2026-12-04: plugin builds cleanly (0 warnings/errors).
- 2026-12-04: first launch via Steam: BepInEx 5.4.23.6 attaches under Unity 6000.0.77; all 4 patches applied
  (BuildPrioritySlots, LlmSessionFactory.Create, GeminiExplicitCache.Resolve, AIPromptLoader.TryLoadCached); menu host created.
- Gotcha: the router keeps failed models in an in-memory `_unavailableModels` set for the whole game session. If the BYOK slot
  fails before a key/model is set, it stays blocked → the menu now clears that mark on Save / successful Test / closing the menu.
- Gotcha: the running game locks BepInEx/plugins/TsdByok/TsdByok.dll; close the game before redeploying.
- (superseded) full voice turn: verified 2026-12-04, see below.
- 2026-12-04 (release prep): FULL VOICE PATH VERIFIED in game with Venice qwen-3-8-27b (transcribe → chat):
  loading probe ok, scene turns "Play turn 1.45s ok", sister lines rendered from the model; ~2.9k in / ~50 out tokens per turn.
  Prompt export → edit → Reload verified (prompt reloaded 9694 → 9748 chars, source shown as [override]).
- Fixed: settings.json serialized the computed `EffectiveSttKey` (plain-text key). Now [JsonIgnore]; old files are scrubbed on load.
- Fixed: the shipped DLL embedded the local PDB path (Windows user name). Release builds now use DebugType none + PathMap.
- Fixed: silent turns. The game sends silent audio when the sister should speak first (idle_musing / incidents) and expects
  "brother: none". Transcribe mode used to return "" (→ "FAIL: empty model response", demotion pressure). Now silence (RMS check
  or empty transcript) is sent as "(silence: Bro said nothing this turn)" and STT is skipped for silent clips.
- Fixed: IMGUI clicks fell through to the game's uGUI (a click on the model list pressed "Continue"). An invisible
  ScreenSpaceOverlay canvas (sortingOrder 32767) swallows clicks while the menu is open. Disabling EventSystem was tried
  first and abandoned.
- Gotcha: the game's main menu ignores synthetic SendInput clicks/keys (um win drive), but IMGUI accepts them. A human had to press Continue.
- Gotcha: Venice qwen-3-8-27b rejects input_audio with HTTP 400; Auto mode falls back to transcribe-first as designed.
- Release: dist/TsdByok-0.1.0-with-BepInEx.zip (main) and dist/TsdByok-0.1.0-mod-only.zip; um publish check PASS.
- 2026-12-04: 0.2.0 = repackage only. Source pushed to github.com/Gr00veBug/tsd-byok, LICENSE copyright set to Gr00veBug.
  Zips rebuilt from the same code (same BepInEx 5.4.23.6 zip, SHA-256 6c57a714…0755); hashes in publish/NEXUS_GUIDE.md.
- 2026-12-13: game updated to Steam build 27286533 (Dec 10: custom 3D models, voices, official Mods menu + ModBuilder).
  All hooks/reflected members unchanged (BuildPrioritySlots, LlmSessionFactory.Create, GeminiExplicitCache.Resolve,
  AIPromptLoader.TryLoadCached, ReloadPromptAsync, _promptName/_defaultPromptName/_unavailableModels/_credentialBlockedModels).
  0.2.0 loads fine on it. Official mod format ("tsd-sister-mod" v1) only has types model/voice and blocks .dll/.exe/scripts,
  so BYOK stays on BepInEx.
- New in the game: ILlmTurnHistory / ISisterLineEditable. ModelRouter.ReplaceLastSisterLine / RemoveLastTurn rewrite the
  sister's last line (SisterReplyGuards, suppressed lines -> "none", Maze). 0.3.0 implements ILlmTurnHistory with
  TracksTurns=false (session bookkeeping unchanged) and edits our private history to match (mirrors QwenAIManager).
- 0.3.0 verified: builds against 27286533, loads, 4 patches applied, menu opens, Test connection OK (668 ms).

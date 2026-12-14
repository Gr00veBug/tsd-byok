# TSD BYOK: bring your own AI to *Teach my little sister how to drive*

Play **Teach my little sister how to drive (Demo)** with **your own AI provider and API key**. An in-game menu (**F10**) lets you pick the provider and model, watch every AI turn live, and edit the sister's prompts while you play.

![The sister's lines come from your own model](publish/screenshots/00-gameplay.jpg)

> ### A note from the mod author
> I made this mod so people can use their own models, and to hopefully take some of the cost off the developer when people want to mess with the game and build more features or game modes. With this mod, the AI calls go to **your** provider and **your** bill, not the developer's.
>
> This is an unofficial fan mod. It is not made by or affiliated with the game's developer.

---

## What it does
- **Bring your own key.** Works with any OpenAI-compatible API: Venice, OpenAI, OpenRouter, Groq, Ollama, LM Studio, or a custom URL. There are presets for each, and you can set any base URL, key, auth header, extra headers and extra request fields.
- **The game's own cloud AI is never contacted** while the mod is on: no model requests, no latency probes, no token warm-ups. An optional fallback toggle turns them back on if your provider fails. It is **off** by default.
- **Works with text-only models too.** The game sends your voice as audio. The mod can turn it into text first (speech-to-text), so any chat model can play the sister.
- **Live dev tools:** which model and prompt are active, the last reply, what she heard, latency, tokens per turn and per session, and a cost estimate.
- **Prompt modding:** export any built-in prompt, edit it, and hot-reload it without restarting.
- The game's **local** Gemma model still runs on your GPU for fast steering, free, as in the normal game.

## Requirements
- *Teach my little sister how to drive Demo* on Steam (Windows), the December 10, 2026 update (Steam build 27286533) or newer. Steam updates the demo automatically. For the older December 4 build, use TSD BYOK 0.2.0.
- **BepInEx 5.4.23.x (win x64)**, included in the "with BepInEx" download.
- An API key from a provider you choose, or a local server such as Ollama or LM Studio, which needs no key.

## Install (2 minutes)
1. **Open the game folder.** In Steam, right-click the game → **Manage** → **Browse local files**. You should see `teach_sister_to_drive.exe`.
2. **Extract** `TsdByok-0.3.0-with-BepInEx.zip` into that folder. Choose "replace" if asked. You should now see `winhttp.dll`, `doorstop_config.ini` and a `BepInEx` folder next to the `.exe`.
3. **Start the game** and press **F10** on the title screen.

Already have BepInEx 5 installed? Use `TsdByok-0.3.0-mod-only.zip` instead. It only adds `BepInEx/plugins/TsdByok/TsdByok.dll`.

**Uninstall:** delete `BepInEx/plugins/TsdByok`. To remove BepInEx too, also delete `winhttp.dll`, `doorstop_config.ini`, `.doorstop_version` and the `BepInEx` folder. The game is unchanged on disk; the mod only works while it's loaded.

## Set up your provider (F10 → Provider)
![Provider tab](publish/screenshots/01-provider.png)

1. Pick a provider with **New from preset…**, or edit the default Venice profile.
2. Paste your **API key**. It's stored encrypted with Windows DPAPI, readable only by your Windows account.
3. Click **Fetch models** and click a model to select it. Type in the filter box to search. Models marked `[audio]` can listen to your voice directly.
4. Click **Test connection**, then **Test audio**. Test audio uses the game's own sample clip and shows whether your model can take audio or should get a transcript.
5. Load a driving scene. **Live** should say `byok → your provider is live`.


| Preset | Base URL | Notes |
|---|---|---|
| Venice | `https://api.venice.ai/api/v1` | Venice's own system prompt and thinking are turned off for you; speech-to-text uses `openai/whisper-large-v3` |
| OpenAI | `https://api.openai.com/v1` | speech-to-text uses `whisper-1` |
| OpenRouter | `https://openrouter.ai/api/v1` | many models; check which accept audio |
| Groq | `https://api.groq.com/openai/v1` | very fast; speech-to-text uses `whisper-large-v3` |
| Ollama | `http://127.0.0.1:11434/v1` | local, no key; needs a speech-to-text server for "Transcribe first" |
| LM Studio | `http://127.0.0.1:1234/v1` | local, no key |
| Custom | anything | change the auth header for providers like Azure (`api-key: {key}`) |

**Audio mode:**
- **Transcribe first:** speech-to-text, then any chat model. Works everywhere, but makes two requests per turn.
- **Send audio to chat model:** one request, only for models that accept audio input.
- **Auto:** uses audio when the provider's model list or **Test audio** says it works, otherwise transcribes first.

Routing changes (BYOK on/off, fallback) apply on the next scene load. Model, key and all other settings apply from the next turn.

## Live tab
![Live tab](publish/screenshots/05-live.png)

Shows the active model slot, the scene's prompt and whether it's built-in or your override, and for the last turn: latency, tokens in/out, what she heard (`(silence)` when you said nothing), and the raw reply the game parsed. Fill in your provider's price per 1M tokens on the Provider tab to get a session cost estimate.

## Prompt modding (F10 → Prompts)
![Prompts tab](publish/screenshots/06-prompts.png)

1. Click **Export to overrides**. The active prompt is copied to `BepInEx/config/TsdByok/Prompts/<PromptName>/en.txt`, with placeholders like `{{SisterName}}` left in.
2. Edit it in any text editor.
3. Press **Reload prompt now**. The next turn uses your version, and the prompt line shows `[override]`.
4. **Remove override** puts the built-in prompt back.

Keep the **output format** section's field names (`horizontal_action:`, `vertical_action:`, `emotion:`, `sister:`, `brother:` and any extra ones the scene uses). The game reads those to steer the car and show her lines. Overrides mirror the game's `Resources/AI` layout: `Prompts/<PromptName>/[<model folder>/]<lang>.txt`.

## What it costs
You pay your provider directly. From testing:
- A turn sends roughly **3,000 input tokens** (the scene prompt plus the situation) and gets about **50 output tokens** back.
- She also talks on her own, for example when you're quiet or after a crash. Those turns cost the same.
- Each scene load sends one short test turn. This is the game's own latency check, now pointed at your provider.

Cheap, fast models are fine. Models that follow instructions well give the best results, and very small models sometimes drop fields.

## The game's own Mods menu
The December 10 update added an official Mods menu for **3D models and voices**. Those mods work alongside TSD BYOK: they change how she looks and sounds, and TSD BYOK changes which AI writes her lines.

TSD BYOK can't be an official mod itself. The game's mod format only accepts models and voices and deliberately refuses code (`.dll`, `.exe`, scripts), so it stays a BepInEx plugin.

## Troubleshooting
- **F10 does nothing:** check that `BepInEx/LogOutput.log` exists and contains `TSD BYOK ... loaded`. If the file is missing, BepInEx isn't loading: make sure `winhttp.dll` is next to `teach_sister_to_drive.exe`.
- **She doesn't answer:** open **Live**, which shows the last error, or the **Log** tab. Usual causes are a wrong key or model name, or a model that rejects audio while Audio mode is "Send audio".
- **"Unavailable" after fixing the key:** close the menu with F10, which clears the game's failure mark, then reload the scene.
- **Typing in the menu while driving:** keys may also reach the game. It's easiest to set things up on the title screen.
- Logs: `BepInEx/LogOutput.log` (lines tagged `[TSD BYOK]`). API keys are never written to logs.

## Known limitations
- Single-player only. Use at your own risk: a game update can change the code this mod hooks into.

## Privacy
- Your key is stored DPAPI-encrypted in `BepInEx/config/TsdByok/settings.json` and is only sent to the URL you configure.
- The mod makes no requests of its own beyond the provider URLs you set. No telemetry.

## Credits
- [BepInEx](https://github.com/BepInEx/BepInEx) (LGPL-2.1) and [HarmonyX](https://github.com/BepInEx/HarmonyX) (MIT). See `THIRD_PARTY_NOTICES.txt`.
- Built with AI assistance: written with **Claude (Anthropic)** in Claude Code, from reading the game's decompiled code to find the hook points. No game files or decompiled code are included.
- *Teach my little sister how to drive* belongs to its developer. This mod is unofficial.

## License
MIT for the mod's code (see `LICENSE`). Source: https://github.com/Gr00veBug/tsd-byok

## Build from source
```
dotnet build -c Release                                   # GameDir defaults to C:\Steam\steamapps\common\teach sister to drive Demo
dotnet build -c Release -p:GameDir="D:\Games\teach sister to drive Demo"
```
The build references the game's `Managed/*.dll` and `BepInEx/core` from your own install. Nothing from the game is copied into the output.

To make the release zips: `python tools/pack.py <BepInEx_win_x64_5.4.23.6.zip> <version>`. The script checks the BepInEx zip against the official release hash.

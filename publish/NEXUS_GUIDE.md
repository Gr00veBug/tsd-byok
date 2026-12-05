# Publishing TSD BYOK on Nexus Mods

The game isn't on Nexus yet. Nexus has no separate request form: you request a new game by **starting a mod upload** for it, and the game approval team reviews it. Source: https://help.nexusmods.com/article/104-how-can-i-add-a-new-game-to-nexus-mods (updated Nov 8, 2026).

## Step 1: Request the game by starting the upload
1. Log in and go to **https://www.nexusmods.com/mods/add**, or click **Upload Mod** under the Mods tab.
2. In the game field, type the game's **official title** exactly as the store spells it. First check that it isn't already listed, including other spellings.
   - Use the main game's title from its Steam store page, most likely **Teach my little sister how to drive**, not the "Demo" app name. Nexus approves "legitimate standalone titles".
   - The help article doesn't say whether games that are only out as a demo are accepted. Expect the team to decide.
3. If it isn't found, click **Create Draft**. The request goes to the game approval team, and you carry on with the upload as usual.
4. Nexus only approves a new game if it has **"ready" mods** that follow the file submission guidelines: https://help.nexusmods.com/article/28-file-submission-guidelines. So finish the whole page (files, description, images) in the draft.
5. There's no fixed review time ("as soon as possible"). If your mod meets the criteria and it's been **more than 7 business days**, email **support@nexusmods.com** about your request.

Nexus contacts uploaders whose name differs from the mod's listed author. Upload it under your own account as the author.

## Step 2: Fill in the mod page
| Field | Suggested value |
|---|---|
| Mod name | TSD BYOK - Bring Your Own AI Key |
| Version | 0.2.0 |
| Category | Utilities (or Gameplay / AI, whichever the new game page offers) |
| Summary (short) | Use your own AI provider and API key for the sister. Works with Venice, OpenAI, OpenRouter, Groq, Ollama, LM Studio and any OpenAI-compatible API. In-game menu (F10) with live turn viewer and prompt editing. |
| Requirements | BepInEx 5.4.23.x (win x64), included in the main file; https://github.com/BepInEx/BepInEx/releases |
| Language | English |
| AI disclosure | The mod's code was written with AI assistance (Claude). If the upload form asks about AI-generated content, declare it. There are no AI-generated art or audio assets. |
| Permissions | Your choice. The code is MIT licensed, so "others may use and modify with credit" matches it. |
| Description | Paste `NEXUS_DESCRIPTION.bbcode` |

## Step 3: Files
Upload both from `dist/`:

| File | Category on Nexus | Description |
|---|---|---|
| `TsdByok-0.2.0-with-BepInEx.zip` | **Main file** | Everything in one zip. Extract into the game folder (next to `teach_sister_to_drive.exe`). Includes an unmodified copy of BepInEx 5.4.23.6. |
| `TsdByok-0.2.0-mod-only.zip` | **Optional file** | For people who already have BepInEx 5. Only adds `BepInEx/plugins/TsdByok/`. |

Both zips are laid out to extract straight into the game folder, so mod managers that "extract to game root" also work.

SHA-256 (as built 2026-12-04, v0.2.0):
- with-BepInEx: `4546d70479031fd08c0ba9cd5b0a086dc397bb1278d854a2a347b1267fac792c`
- mod-only: `989758964ecead8366508481dd1fb180970bd7ae0f1531c48311146c6f2a33a4`

### Uploading 0.2.0 as an update
Upload both 0.2.0 zips with the same categories, and archive the 0.1.0 files ("Old versions"). Set the page version to 0.2.0. Changelog for Nexus:
- Source code is now on GitHub: https://github.com/Gr00veBug/tsd-byok
- License updated (MIT, copyright Gr00veBug).
- No gameplay changes from 0.1.0; no need to update your settings.

## Step 4: Banner and images
**Banner (1300×372):** `banner-1300x372.png`, with her line "As a large language model, I cannot turn left." `banner-1300x372-alt.png` is the other version ("Wait... is my brain running on YOUR API key now?!").

**Images, in this order:**
1. `screenshots/00-gameplay.jpg`: her line from your own model. **Use this as the main image.**
2. `screenshots/01-provider.png`: provider setup
3. `screenshots/05-live.png`: live turn inspector
4. `screenshots/06-prompts.png`: prompt tools (built-in prompt text blurred)
5. `screenshots/07-log.png`: log

## Before you press Publish
- [ ] Read the whole page once in preview.
- [ ] Optional: a 20–45 s clip of her talking with the menu open makes a good first video.

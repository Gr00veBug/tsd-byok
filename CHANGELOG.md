# Changelog

## 0.2.0 (2026-12-04)
- Source code is now on GitHub: https://github.com/Gr00veBug/tsd-byok
- License updated: MIT, copyright Gr00veBug (replaces the placeholder author name).
- No gameplay or code changes from 0.1.0.

## 0.1.0 (2026-12-04)
First public release. Tested with Teach my little sister how to drive Demo v1.3.5 (Steam build 27114610) and BepInEx 5.4.23.6.

- Route the sister's cloud AI to any OpenAI-compatible provider with your own key (Venice, OpenAI, OpenRouter, Groq, Ollama, LM Studio, custom).
- Audio modes: send audio to the chat model, or transcribe first (speech-to-text, then any text model), or Auto.
- In-game menu (F10): provider profiles, model picker, connection and audio tests, live turn inspector with token and cost counters, prompt export, override and hot reload, log.
- Keys are stored encrypted with Windows DPAPI and are redacted from logs.
- The game's own cloud models are not used unless you turn on the fallback toggle.

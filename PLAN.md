# markquill — Plan

## Scope

A small, native-feeling Windows 10/11 desktop Markdown editor focused on:

- Fast, distraction-free editing of `.md` files.
- Accurate side-by-side live preview.
- A reusable snippet library with slash-triggered expansion.
- An **optional** local-AI writing assistant (no cloud, opt-in).
- A polished Windows installer + portable build.

Scope is deliberately narrow so it can ship incrementally, issue by issue.

## Architecture / tech approach

- **Language/UI:** .NET 8 + WPF (native Windows, single-file publish, no runtime install for self-contained builds). WinUI 3 considered as an alternative but WPF chosen for maturity and packaging simplicity.
- **Markdown rendering:** [Markdig](https://github.com/xoofx/markdig) for CommonMark + GFM (tables, task lists, front-matter) → HTML, rendered in a WebView2 preview pane.
- **Editor:** text editor control (AvalonEdit) with Markdown syntax highlighting.
- **Snippets:** JSON-backed snippet store in `%APPDATA%\markquill\snippets.json`; slash trigger (`/name`) expands inline.
- **Local-AI client:** thin HTTP client targeting an OpenAI-compatible `/v1/chat/completions` endpoint (llama.cpp server) or the Ollama native API. Endpoint + model configurable; auto-detect on `localhost`. All calls local; feature hidden if unreachable.
- **Config:** per-user JSON settings under `%APPDATA%\markquill`.

## Milestones

- **M1 — Editor shell:** window, new/open/save `.md`, recent files, dirty-state prompts.
- **M2 — Live preview:** Markdig + WebView2 pane, scroll sync, toggle (`Ctrl+P`).
- **M3 — Snippets:** built-in snippets (table, front-matter, callout, code block), user-defined snippets, slash expansion UI.
- **M4 — Local-AI assist:** settings for endpoint/model, connection probe, Tighten / Summarize / Suggest heading / Fix grammar actions on a selection.
- **M5 — Packaging:** MSIX / Inno Setup installer + portable zip, icon/branding, Releases automation.

## Non-goals

- No cloud sync, accounts, or telemetry.
- No WYSIWYG rich-text editing (Markdown source stays the source of truth).
- No cross-platform builds in v1 (Windows-first; macOS/Linux out of scope).
- No bundled AI model — users bring their own local runtime (Ollama / llama.cpp).
- No plugin ecosystem in v1.

## Packaging target for Windows

- Primary: **MSIX** package for clean install/update, plus an **Inno Setup** `.exe` installer for users who prefer classic setup.
- Secondary: **portable** self-contained single-folder zip (no install, no admin).
- Distribution via GitHub Releases with versioned artifacts.

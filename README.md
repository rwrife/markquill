# markquill

[![Windows CI](https://github.com/rwrife/markquill/actions/workflows/windows-ci-release.yml/badge.svg)](https://github.com/rwrife/markquill/actions/workflows/windows-ci-release.yml)

> Distraction-free Windows markdown authoring suite — live preview, snippets, and optional local-AI writing assist. Offline & privacy-first.

## Overview

**markquill** is a lightweight Windows 10/11 desktop app for writing Markdown. It pairs a clean, distraction-free editor with an instant live preview, a reusable snippet library, and an *optional* local-AI writing assistant that runs entirely on your machine. No account, no cloud, no telemetry — your documents never leave your PC.

markquill is aimed at people who write a lot of Markdown: README authors, note-takers, bloggers, docs writers, and developers who want a fast native editor instead of a heavyweight IDE or a browser-based tool.

## Motivation

Most Markdown editors force a tradeoff: either a bloated Electron IDE, a web app that wants your files in the cloud, or a bare text editor with no preview. Writers on Windows deserve a small, fast, native-feeling tool that:

- Opens instantly and stays out of the way.
- Shows an accurate live preview beside your text.
- Remembers the boilerplate you retype constantly (tables, callouts, front-matter).
- Can *optionally* help with phrasing, summaries, and headings using a **tiny local model** — with zero cloud dependency.

## Use cases

- Drafting and maintaining project `README.md` / `CONTRIBUTING.md` files.
- Personal notes and daily journaling in plain, portable Markdown.
- Writing blog posts with YAML front-matter and code blocks.
- Cleaning up pasted rich text into tidy Markdown.
- Using local AI to tighten a paragraph, suggest a heading, or summarize a long note — offline.

## How to use (Windows-first quickstart)

1. Download the latest `markquill-setup.exe` (or portable `markquill.zip`) from the Releases page.
2. Run the installer, or unzip the portable build anywhere.
3. Launch **markquill** from the Start Menu.
4. `Ctrl+O` to open a `.md` file, or start typing in a new document.
5. The preview pane updates live as you type. Toggle it with `Ctrl+P`.
6. Press `Ctrl+S` to save.

### Example workflow

```
1. Ctrl+N              → new document
2. Type "/table"       → snippet expands into a starter Markdown table
3. Ctrl+P              → toggle live preview on/off
4. Select a paragraph, Ctrl+Shift+A → "Tighten this" (local-AI assist, optional)
5. Ctrl+S              → save as notes.md
```

## Local-AI integration (optional)

markquill works fully without any AI. When you *do* want assistance, it can talk to a **local tiny model** — nothing is sent to the cloud:

- **Ollama-compatible** endpoint (default `http://localhost:11434`) running a small model such as `qwen2.5:0.5b`, `llama3.2:1b`, or a MiniCPM-family model.
- Or a **llama.cpp** server exposing an OpenAI-compatible `/v1/chat/completions` endpoint.

Assist actions (all opt-in, all local):
- **Tighten** — rewrite a selection more concisely.
- **Summarize** — TL;DR of a section.
- **Suggest heading** — propose a heading for the current section.
- **Fix grammar** — light copy-edit without changing meaning.

If no local model is detected, these actions are simply hidden — the editor stays 100% functional.

## Windows packaging (M5)

This repo now includes first-class Windows packaging assets for a **portable build** and an **Inno Setup installer**.

### Build portable + installer artifacts

From a Windows PowerShell prompt:

```powershell
pwsh ./scripts/package-windows.ps1 -Version 0.5.0
```

What this does:

1. Runs `dotnet publish` as a **self-contained win-x64 build** (no .NET runtime install required).
2. Produces a portable zip at `artifacts/portable/markquill-<version>-win-x64-portable.zip`.
3. Builds an installer with `packaging/markquill.iss` when Inno Setup (`iscc`) is installed.

If Inno Setup is not installed yet, you can still produce the portable zip with:

```powershell
pwsh ./scripts/package-windows.ps1 -Version 0.5.0 -SkipInstaller
```

### Automated CI + tagged releases

The `windows-ci-release` workflow (`.github/workflows/windows-ci-release.yml`) provides:

- PR validation on `windows-latest` (`dotnet restore` + `dotnet build`, and `dotnet test` when test projects exist).
- Tag-triggered release packaging for tags matching `v*`.
- Automatic GitHub Release publication with generated release notes and attached artifacts:
  - `markquill-setup-<version>.exe`
  - `markquill-<version>-win-x64-portable.zip`

To publish a new release:

```bash
git tag v0.5.0
git push origin v0.5.0
```

### Installer behavior

The Inno Setup installer:

- installs to `Program Files\\markquill`,
- creates a Start Menu entry,
- optionally creates a desktop shortcut,
- includes the default uninstaller.

## Current status / milestones

🚧 **Bootstrapping.** Docs and backlog are being set up. See `PLAN.md` for scope and milestones.

- [ ] M1 — Editor shell + open/save (.md)
- [ ] M2 — Live preview pane
- [ ] M3 — Snippet library + slash-expansion
- [ ] M4 — Optional local-AI assist
- [ ] M5 — Windows installer + portable build

---

Part of the `auto-tool-lab` experiment. Topics: `auto-tool-lab`, `windows-utility`, `local-ai`.

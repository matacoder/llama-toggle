# LlamaToggle

[![build](https://github.com/matacoder/llama-toggle/actions/workflows/ci.yml/badge.svg)](https://github.com/matacoder/llama-toggle/actions/workflows/ci.yml)
[![release](https://img.shields.io/github/v/release/matacoder/llama-toggle?sort=semver)](https://github.com/matacoder/llama-toggle/releases/latest)
[![license](https://img.shields.io/github/license/matacoder/llama-toggle)](LICENSE)

A tiny, self-contained Windows tray app that **deploys and runs a local
[llama.cpp](https://github.com/ggml-org/llama.cpp) server by itself** — no
scripts, no SDK. On a fresh machine (just the GPU driver installed) it downloads
llama.cpp + the CUDA runtime, downloads NSSM, downloads the model **with a
visible progress bar**, registers an auto-starting Windows service, opens the
firewall, and gives you one-click start/stop with live GPU/throughput stats and
**swappable model profiles**.

Built and tuned for a single **RTX 3090 (24 GB)** running a best-in-class model
at the largest context that fits — switch profiles when a better model ships.

UI in **English or Russian** (switchable in-app, default English).

---

## Download

Grab the latest `LlamaToggle.exe` from
**[Releases](https://github.com/matacoder/llama-toggle/releases/latest)** — a
single self-contained executable (UAC manifest and icon embedded; .NET Framework
4.x ships with Windows). Put it in **its own folder** and run it.

> Unsigned binary: SmartScreen may warn on first run — *More info → Run anyway* —
> or build it yourself (below). Install in a path **without spaces**.

---

## Features

- **Self-provisioning** ("Install / Repair"): fetches the latest llama.cpp
  Windows CUDA-12 build + cudart from GitHub Releases and NSSM, **downloads the
  GGUF model directly from HuggingFace with a progress bar**, registers a
  crash-restarting auto-start service, opens the firewall (LAN + Tailscale) and
  starts it. Idempotent — re-running only fetches what's missing.
- **Runs fully offline at runtime**: the model is passed to llama-server via
  `-m <local file>`, so a network blip never breaks startup.
- **Model profiles** (in-app editor, live argument preview): HF repo, quant,
  context, `-ngl`, port, VRAM and extra flags. "Apply" = stop → reconfigure → start.
- **Live stats card**: GPU name, VRAM bar, utilization, temperature, power, and
  **generation speed (tok/s)** read from llama-server's `/metrics`.
- **One-click start/stop**, system-tray icon coloured by status, hide-to-tray.
- **Start with Windows** (Task Scheduler `ONLOGON /RL HIGHEST` — elevated, no UAC
  prompt, starts minimized).
- **English / Russian UI**, tooltips throughout, dark native Win11 styling.

---

## Performance

Measured on this machine (RTX 3090 24 GB, driver default clocks) with the default
profile — Qwen3.6-27B Q4_K_M, 96k context, Q8 KV cache, MTP speculative decoding:

| Metric | Value |
|--------|-------|
| Generation | **~53–54 tok/s** |
| Prompt (prefill) | ~185 tok/s |
| VRAM used | ~24.0 GB / 24 GB |

Generation throughput is reported live in the app (from `/metrics`). MTP
speculative decoding is the main reason it lands above the ~30–35 tok/s a 27B Q4
model would otherwise do on a 3090.

---

## Why this model and this config (June 2026)

This is a snapshot of "best that fits a 24 GB card right now" — profiles exist so
you can move on when that changes.

- **Model — `unsloth/Qwen3.6-27B-MTP-GGUF`.** As of June 2026, Qwen3.6-27B is a
  top open-weights model in the class that fits a single 24 GB GPU. The **MTP**
  build ships a Multi-Token-Prediction draft head, which llama.cpp uses for
  **speculative decoding** — a big, free speedup with identical output.
- **Quant — `Q4_K_M`.** The sweet spot for 24 GB: near-fp16 quality while leaving
  enough room for a large KV cache. Q5/Q6 wouldn't leave room for 96k context;
  Q3 loses quality.
- **Context — 96k (`-c 98304`).** 128k fits but pins VRAM at ~99% with zero
  headroom (risky for the display / other apps). 96k frees a couple of GB and
  still covers virtually every real task.
- **KV cache — Q8 (`-ctk q8_0 -ctv q8_0`).** Halves KV memory vs f16 with
  negligible quality loss — what makes 96k practical at all.
- **`-ngl 99 --no-mmap -fa on`.** Everything on the GPU, fully resident (no
  mmap paging), flash attention on.
- **Why pin CUDA 12 builds:** the CUDA 13.x Windows builds had a regression at the
  time; CUDA 12 is stable on the 3090.

When a better model ships, add a profile (HF repo + quant + context), click
**Apply**, and the app downloads it and reconfigures the service.

---

## Portable layout

Everything lives next to the executable, so the whole folder is movable:

```
<folder>\
├─ LlamaToggle.exe
├─ profiles.json          # created on first run
├─ settings.json          # UI language
├─ llama\                 # llama.cpp + CUDA runtime (downloaded)
├─ nssm\                  # service manager (downloaded)
└─ models\                # GGUF files (downloaded)
```

> A Windows service stores absolute paths, so if you move the folder, click
> **Install / Repair** once to re-register the service at the new location.

---

## Build from source

No .NET SDK — compiles with `csc.exe` from the in-box .NET Framework, to one exe:

```powershell
.\make-icon.ps1   # (optional) regenerate app.ico
.\build.ps1       # produce LlamaToggle.exe
```

CI builds the same way on every push; tagging `v*` builds and attaches the exe to
a GitHub Release (`.github/workflows/`).

---

## Requirements
- Windows 10/11, **NVIDIA GPU driver** (CUDA build + `nvidia-smi`).
- Internet on first run (llama.cpp ~250 MB + cudart ~360 MB + NSSM + the model).

## Troubleshooting
| Symptom | Cause / fix |
|---------|-------------|
| "Not installed — click Install" | Click **Install / Repair**. |
| GitHub/HF download fails (403/SSL) | Transient network/rate limit — retry; partial files are cleaned up. |
| Long model download | First run pulls ~17 GB — the progress bar shows it. |
| GPU: N/A | `nvidia-smi` not on PATH; does not affect start/stop. |
| No window after autostart | By design — it's in the tray. Double-click the icon. |

## License
[MIT](LICENSE) © 2026 Denis Matakov

# PHASE 2 · 08 — Multimodal agents: images, audio, documents

> Part of the MAF learning path for Semantic Kernel developers. See the [roadmap](../../README.md) and [API cheat sheet](../../CHEATSHEET.md).

## What this lesson teaches

| Demo | Concept | Production pattern |
|---|---|---|
| 1 | `TextContent`, `DataContent` (bytes + media type), `UriContent` in one `ChatMessage` | Same message type for every modality |
| 2 | Sending an image file to an agent with `agent.RunAsync(chatMessage)` | Uploads from blob storage or HTTP requests |
| 3 | A custom `IChatClient` that routes by modality and validates media type and size | Image → vision model, text → cheaper model; reject bad uploads before paying |
| 4 | Extract, then reason: deterministic extraction, `RunAsync<Invoice>` structured output, cross-check | Document Intelligence / PdfPig / OCR + LLM |
| 5 | Real vision model call (`AI:VisionModel`, default `google/gemma-4-31b-it:free`) | — |

The image (red top, blue bottom PNG) and audio (440 Hz WAV) are generated in code, so the lesson has no binary assets.

## SK → MAF

| Semantic Kernel | MAF / Microsoft.Extensions.AI |
|---|---|
| `ImageContent` | `DataContent("image/png")` or `UriContent` |
| `AudioContent` | `DataContent("audio/wav")` |
| `ChatHistory.AddUserMessage(items)` | `new ChatMessage(ChatRole.User, [contents...])` |

## Run

```powershell
cd "C:\Rishwanth\Pracs\Dot_Net\M-Agent Framework"
dotnet run --project "Phase - 2 (Engineering Layer)\08-MultimodalAgents"            # offline demos 1–4
dotnet run --project "Phase - 2 (Engineering Layer)\08-MultimodalAgents" -- --live  # + real vision model
```

Free OpenRouter models share a daily request quota. If `--live` returns HTTP 429, wait for the quota to reset, or set `AI__VisionModel` to another vision model.

Read [Program.cs](./Program.cs) top to bottom.

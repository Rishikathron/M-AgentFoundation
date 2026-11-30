# PHASE 1 · 05 — STRUCTURED OUTPUT

> Part of the **MAF learning path** — see the [root README](../../README.md) for the full roadmap and the [CHEATSHEET](../../CHEATSHEET.md) for API tables.

## What this lesson teaches

```text
 WHAT YOU ALREADY KNOW (Semantic Kernel)
   new OpenAIPromptExecutionSettings { ResponseFormat = typeof(MyType) }
   then JsonSerializer.Deserialize<MyType>(result.ToString()).

 WHAT CHANGES IN MAF
   • agent.RunAsync<T>(...) does it all: builds the JSON schema from T,
     asks the model for JSON, deserializes → response.Result is a T.
   • Works with records, nested types, enums, arrays.
   • [Description] on properties becomes part of the schema (= better data).

 DEMOS
   1. The JSON schema MAF generates from a C# type (no model call)
   2. Extract a typed, nested object from free text with RunAsync<T>
```

Everything is in [Program.cs](./Program.cs) — read the numbered demos top-to-bottom; each one is commented.

## Run

```powershell
cd "C:\Rishwanth\Pracs\Dot_Net\M-Agent Framework"
dotnet run --project "Phase - 1 (Core Agents)\05-StructuredOutput"
```



| | |
|---|---|
| Live model requests (first run) | ~3 |
| Re-runs | free — answers are replayed from `.maf-cache` (set `MAF_NO_CACHE=1` to force fresh calls) |

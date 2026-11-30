// ╔══════════════════════════════════════════════════════════════════════════════╗
// ║  PHASE 2 · 08 — MULTIMODAL AGENTS (images, audio, documents)                   ║
// ╠══════════════════════════════════════════════════════════════════════════════╣
// ║  WHAT YOU ALREADY KNOW (Semantic Kernel)                                       ║
// ║    ChatHistory.AddUserMessage([new TextContent(..), new ImageContent(..)])    ║
// ║                                                                              ║
// ║  WHAT CHANGES IN MAF (Microsoft.Extensions.AI content types)                  ║
// ║    TextContent           → text                                              ║
// ║    DataContent           → raw bytes + media type ("image/png", "audio/wav", ║
// ║                            "application/pdf"); sent inline as base64          ║
// ║    UriContent            → a URL the provider downloads itself               ║
// ║    One ChatMessage can hold many contents → agent.RunAsync(message).          ║
// ║                                                                              ║
// ║  HOW REAL SYSTEMS DO IT                                                      ║
// ║    • Route by modality: images → vision model, text → cheaper text model.    ║
// ║    • Validate media type and size BEFORE paying for the call.                ║
// ║    • Documents: extract text first (OCR / Document Intelligence / PdfPig),   ║
// ║      then let the LLM reason over text and return STRUCTURED output.         ║
// ║                                                                              ║
// ║  Demos 1–4 run OFFLINE. Demo 5 calls a real vision model only with --live.    ║
// ╚══════════════════════════════════════════════════════════════════════════════╝
using System.IO.Compression;
using System.Text;
using MafLearning.Shared;
using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;

bool live = args.Contains("--live");

Ui.Title("Phase 2 · 08 — Multimodal agents");

await Ui.RunDemosAsync(
    ("Demo 1: One message, many content types", ContentTypesAsync),
    ("Demo 2: Sending an image to an agent", ImageToAgentAsync),
    ("Demo 3: Modality routing + media validation", ModalityRoutingAsync),
    ("Demo 4: Documents — extract, then reason (structured output)", ExtractThenReasonAsync),
    ("Demo 5: LIVE vision model (opt-in with --live)", LiveVisionAsync));

// ── Demo 1 ────────────────────────────────────────────────────────────────────────────
// What a multimodal message actually is: a list of typed contents.
Task ContentTypesAsync()
{
    var message = new ChatMessage(ChatRole.User,
    [
        new TextContent("Compare the chart with the recording and the contract."),
        new DataContent(Media.CreatePng(4, 4), "image/png"),                     // bytes in memory
        new UriContent(new Uri("https://example.com/chart.png"), "image/png"),   // provider downloads
        new DataContent(Media.CreateWav(seconds: 0.1), "audio/wav"),
        new DataContent(Encoding.UTF8.GetBytes("%PDF-1.4 ..."), "application/pdf"),
    ]);

    foreach (AIContent c in message.Contents)
    {
        string info = c switch
        {
            TextContent t => $"text         \"{t.Text}\"",
            DataContent d => $"data         {d.MediaType,-16} {d.Data.Length,6} bytes  (sent as {d.Uri[..30]}…)",
            UriContent u => $"uri          {u.MediaType,-16} {u.Uri}",
            _ => c.GetType().Name,
        };
        Ui.Info(info);
    }
    Ui.Info("message.Text only returns the text parts: \"" + message.Text + "\"");
    return Task.CompletedTask;
}

// ── Demo 2 ────────────────────────────────────────────────────────────────────────────
// An agent receives the image exactly like text — just a richer ChatMessage.
async Task ImageToAgentAsync()
{
    // Fake vision model: "sees" the image by reading the bytes we sent it.
    var fakeVision = new ScriptedChatClient((messages, _) =>
    {
        DataContent? image = messages.SelectMany(m => m.Contents).OfType<DataContent>().FirstOrDefault(d => d.HasTopLevelMediaType("image"));
        return ScriptedChatClient.Reply(image is null
            ? "I did not receive an image."
            : $"I received a {image.MediaType} image of {image.Data.Length} bytes.");
    });

    AIAgent agent = fakeVision.AsAIAgent(name: "Vision", instructions: "Describe images briefly.");

    byte[] png = Media.CreatePng(64, 64);
    string path = Path.Combine(Path.GetTempPath(), "maf-flag.png");
    await File.WriteAllBytesAsync(path, png);

    // Real apps: bytes come from an upload, blob storage or disk.
    var question = new ChatMessage(ChatRole.User,
    [
        new TextContent("What is in this picture?"),
        new DataContent(await File.ReadAllBytesAsync(path), "image/png"),
    ]);

    Ui.User($"What is in this picture?  [+ {Path.GetFileName(path)}]");
    Ui.Agent("Vision", (await agent.RunAsync(question)).Text);
    File.Delete(path);
}

// ── Demo 3 ────────────────────────────────────────────────────────────────────────────
// A custom IChatClient that picks the model by modality and rejects bad uploads.
async Task ModalityRoutingAsync()
{
    var textModel = new ScriptedChatClient((_, _) => ScriptedChatClient.Reply("(answered by the cheap TEXT model)"), "text-model");
    var visionModel = new ScriptedChatClient((_, _) => ScriptedChatClient.Reply("(answered by the VISION model)"), "vision-model");

    IChatClient router = new ModalityRouterChatClient(textModel, visionModel, maxBytes: 20_000_000);
    AIAgent agent = router.AsAIAgent(name: "Assistant", instructions: "Help the user.");

    var cases = new (string Label, ChatMessage Message)[]
    {
        ("text only", new ChatMessage(ChatRole.User, "Summarise our refund policy.")),
        ("text + image", new ChatMessage(ChatRole.User, [new TextContent("What's on this receipt?"), new DataContent(Media.CreatePng(8, 8), "image/png")])),
        ("unsupported .exe", new ChatMessage(ChatRole.User, [new TextContent("Run this"), new DataContent(new byte[] { 0x4D, 0x5A }, "application/x-msdownload")])),
    };

    foreach ((string label, ChatMessage message) in cases)
    {
        Ui.User($"[{label}] {message.Text}");
        try { Ui.Agent("Assistant", (await agent.RunAsync(message)).Text); }
        catch (NotSupportedException ex) { Ui.Warn($"rejected before any model call: {ex.Message}"); }
    }
    Ui.Info($"calls → text model: {textModel.CallCount}, vision model: {visionModel.CallCount}");
}

// ── Demo 4 ────────────────────────────────────────────────────────────────────────────
// Documents: extraction is a separate, deterministic step; the LLM gets TEXT and returns JSON.
async Task ExtractThenReasonAsync()
{
    // Step 1 — "extract". Real systems: Azure Document Intelligence, PdfPig, Tesseract OCR…
    byte[] uploadedFile = Encoding.UTF8.GetBytes("""
        INVOICE  INV-2041
        Vendor: Contoso Cloud Ltd
        Date: 2025-03-14
        Line: GPU hours x 120 @ 2.50
        Line: Storage TB x 4 @ 20.00
        Total due: 380.00 EUR
        """);
    string extractedText = DocumentExtractor.Extract(uploadedFile, "text/plain");
    Ui.Info($"extracted {extractedText.Length} characters of text from the document");

    // Step 2 — reason. The fake LLM returns the JSON a real model would produce.
    var fakeLlm = new ScriptedChatClient((messages, _) => ScriptedChatClient.Reply("""
        {"invoiceNumber":"INV-2041","vendor":"Contoso Cloud Ltd","total":380.00,"currency":"EUR","lineCount":2}
        """));
    AIAgent agent = fakeLlm.AsAIAgent(name: "InvoiceReader", instructions: "Extract invoice fields as JSON.");

    AgentResponse<Invoice> result = await agent.RunAsync<Invoice>($"Read this invoice:\n{extractedText}");
    Invoice invoice = result.Result;
    Ui.Agent("InvoiceReader", $"{invoice.InvoiceNumber} from {invoice.Vendor}: {invoice.Total} {invoice.Currency} ({invoice.LineCount} lines)");

    // Step 3 — never trust model maths: verify against the extracted text.
    bool totalMatches = extractedText.Contains(invoice.Total.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture));
    Ui.Info($"cross-check total against source text: {(totalMatches ? "OK" : "MISMATCH → send to human review")}");
}

// ── Demo 5 ────────────────────────────────────────────────────────────────────────────
async Task LiveVisionAsync()
{
    if (!live)
    {
        Ui.Info("skipped. Run with --live to send a generated image to " + AIClients.Config.VisionModel);
        return;
    }

    AIAgent agent = AIClients.CreateChatClient(AIClients.Config.VisionModel)
        .AsAIAgent(name: "Vision", instructions: "You describe images in one short sentence.");

    var message = new ChatMessage(ChatRole.User,
    [
        new TextContent("Which colours do you see in this image, top half and bottom half?"),
        new DataContent(Media.CreatePng(64, 64), "image/png"),
    ]);

    Ui.User("Which colours do you see? [+ generated 64x64 PNG: red top, blue bottom]");
    Ui.Agent("Vision", (await agent.RunAsync(message)).Text);
}

// ══════════════════════════════════════════════════════════════════════════════════════

public sealed record Invoice(string InvoiceNumber, string Vendor, decimal Total, string Currency, int LineCount);

/// <summary>Chooses the model by what the message contains; rejects unsupported uploads early.</summary>
public sealed class ModalityRouterChatClient(IChatClient textClient, IChatClient visionClient, long maxBytes) : IChatClient
{
    private static readonly string[] AllowedMediaTypes = ["image/png", "image/jpeg", "image/webp", "image/gif"];

    public Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default) =>
        Pick(messages).GetResponseAsync(messages, options, cancellationToken);

    public IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default) =>
        Pick(messages).GetStreamingResponseAsync(messages, options, cancellationToken);

    private IChatClient Pick(IEnumerable<ChatMessage> messages)
    {
        DataContent[] files = [.. messages.SelectMany(m => m.Contents).OfType<DataContent>()];
        foreach (DataContent file in files)
        {
            if (!AllowedMediaTypes.Contains(file.MediaType)) throw new NotSupportedException($"media type '{file.MediaType}' is not allowed");
            if (file.Data.Length > maxBytes) throw new NotSupportedException($"file is larger than {maxBytes} bytes");
        }
        return files.Length > 0 ? visionClient : textClient;
    }

    public object? GetService(Type serviceType, object? serviceKey = null) => textClient.GetService(serviceType, serviceKey);
    public void Dispose() { textClient.Dispose(); visionClient.Dispose(); }
}

/// <summary>Stand-in for OCR / Document Intelligence: turns an uploaded file into text.</summary>
public static class DocumentExtractor
{
    public static string Extract(byte[] file, string mediaType) => mediaType switch
    {
        "text/plain" or "text/csv" => Encoding.UTF8.GetString(file),
        _ => throw new NotSupportedException($"plug in a real extractor for {mediaType} (e.g. Document Intelligence for PDFs)"),
    };
}

/// <summary>Generates tiny media files in code so the lesson needs no binary assets.</summary>
public static class Media
{
    /// <summary>A PNG whose top half is red and bottom half is blue.</summary>
    public static byte[] CreatePng(int width, int height)
    {
        using var raw = new MemoryStream();
        for (int y = 0; y < height; y++)
        {
            raw.WriteByte(0); // filter: none
            for (int x = 0; x < width; x++)
            {
                if (y < height / 2) { raw.WriteByte(220); raw.WriteByte(30); raw.WriteByte(30); }
                else { raw.WriteByte(30); raw.WriteByte(60); raw.WriteByte(220); }
            }
        }

        using var compressed = new MemoryStream();
        using (var z = new ZLibStream(compressed, CompressionLevel.Optimal, leaveOpen: true)) raw.WriteTo(z);

        using var png = new MemoryStream();
        png.Write([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);
        byte[] header = [.. BigEndian(width), .. BigEndian(height), 8, 2, 0, 0, 0]; // 8-bit RGB
        WriteChunk(png, "IHDR", header);
        WriteChunk(png, "IDAT", compressed.ToArray());
        WriteChunk(png, "IEND", []);
        return png.ToArray();
    }

    /// <summary>A 16-bit mono WAV containing a 440 Hz tone.</summary>
    public static byte[] CreateWav(double seconds, int sampleRate = 16_000)
    {
        int samples = (int)(seconds * sampleRate);
        using var ms = new MemoryStream();
        using var w = new BinaryWriter(ms);
        w.Write("RIFF"u8); w.Write(36 + samples * 2); w.Write("WAVE"u8);
        w.Write("fmt "u8); w.Write(16); w.Write((short)1); w.Write((short)1); w.Write(sampleRate); w.Write(sampleRate * 2); w.Write((short)2); w.Write((short)16);
        w.Write("data"u8); w.Write(samples * 2);
        for (int i = 0; i < samples; i++) w.Write((short)(Math.Sin(2 * Math.PI * 440 * i / sampleRate) * 8000));
        w.Flush();
        return ms.ToArray();
    }

    private static void WriteChunk(Stream s, string type, byte[] data)
    {
        byte[] typeBytes = Encoding.ASCII.GetBytes(type);
        s.Write(BigEndian(data.Length));
        s.Write(typeBytes);
        s.Write(data);
        s.Write(BigEndian((int)Crc32([.. typeBytes, .. data])));
    }

    private static byte[] BigEndian(int value) => [(byte)(value >> 24), (byte)(value >> 16), (byte)(value >> 8), (byte)value];

    private static uint Crc32(byte[] bytes)
    {
        uint crc = 0xFFFFFFFF;
        foreach (byte b in bytes)
        {
            crc ^= b;
            for (int k = 0; k < 8; k++) crc = (crc & 1) != 0 ? (crc >> 1) ^ 0xEDB88320 : crc >> 1;
        }
        return ~crc;
    }
}

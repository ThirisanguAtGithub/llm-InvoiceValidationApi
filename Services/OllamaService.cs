using System.Text;
using System.Text.Json;
using InvoiceValidationApi.Models;

namespace InvoiceValidationApi.Services;

public interface IOllamaService
{
    Task<ExtractedDocument> ExtractDocumentFieldsAsync(string documentText, string documentType);
    Task<(bool isMatch, string confidence)> CompareDescriptionsAsync(string descA, string descB);
    Task<string> GenerateExplanationAsync(object checkSummary, string verdict);
}

public class OllamaService : IOllamaService
{
    private readonly HttpClient _httpClient;
    private readonly string _model;
    private readonly ILogger<OllamaService> _logger;

    public OllamaService(HttpClient httpClient, IConfiguration config, ILogger<OllamaService> logger)
    {
        _httpClient = httpClient;
        _httpClient.BaseAddress = new Uri(config["Ollama:BaseUrl"] ?? "http://localhost:11434");
        _model = config["Ollama:Model"] ?? "llama3.1";
        _logger = logger;
    }

    public async Task<ExtractedDocument> ExtractDocumentFieldsAsync(string documentText, string documentType)
    {
        // documentType is "Purchase Order" or "Invoice" - helps the model apply the right framing
        var prompt = $@"You are extracting structured data from a {documentType} document.

Read the text below and return ONLY a single valid JSON object (no markdown, no code fences, no explanation text before or after) with exactly these keys:
- document_number (the {documentType} number/ID)
- po_number_reference (the PO number this refers to; if this document IS the PO, repeat the document_number)
- vendor (vendor/supplier name)
- item_description (primary item or service description; if multiple line items exist, summarize as one combined description)
- quantity (numeric only, no units or text)
- unit_rate (numeric only)
- amount (total amount, numeric only)
- tax (tax amount, numeric only; use 0 if not mentioned)
- site_location (delivery/site location if mentioned, otherwise null)

If a field cannot be found, use null for that key. Do not guess or invent values.

Document text:
{documentText}

Return only the JSON object.";

        var raw = await CallOllamaAsync(prompt);
        return ParseExtractedDocument(raw);
    }

    public async Task<(bool isMatch, string confidence)> CompareDescriptionsAsync(string descA, string descB)
    {
        var prompt = $@"Do these two item/service descriptions refer to the same underlying product or work item?
They may be worded differently (synonyms, abbreviations, different units) but still refer to the same thing.

Description 1: {descA}
Description 2: {descB}

Respond with ONLY a JSON object, no other text: {{""is_match"": true/false, ""confidence"": ""high""|""medium""|""low""}}";

        var raw = await CallOllamaAsync(prompt);
        try
        {
            var cleaned = CleanJson(raw);
            using var doc = JsonDocument.Parse(cleaned);
            var root = doc.RootElement;
            var isMatch = root.GetProperty("is_match").GetBoolean();
            var confidence = root.GetProperty("confidence").GetString() ?? "low";
            return (isMatch, confidence);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to parse description match response: {Raw}", raw);
            // Fail safe: treat unparseable responses as a mismatch requiring human review
            return (false, "low");
        }
    }

    public async Task<string> GenerateExplanationAsync(object checkSummary, string verdict)
    {
        var summaryJson = JsonSerializer.Serialize(checkSummary);

        var prompt = $@"You are summarizing an invoice-vs-purchase-order validation result for a finance reviewer.
Do NOT recalculate or second-guess any numbers below - simply explain the results in 2-3 plain sentences.

Verdict: {verdict}
Check results: {summaryJson}

Write a short, clear explanation a finance reviewer can read in a few seconds. If verdict is NEEDS_REVIEW, state exactly which field(s) failed and by how much. Return plain text only, no JSON.";

        var raw = await CallOllamaAsync(prompt);
        return raw.Trim();
    }

    private async Task<string> CallOllamaAsync(string prompt)
    {
        var payload = new
        {
            model = _model,
            prompt,
            stream = false,
            options = new { temperature = 0 } // deterministic-as-possible output for extraction/matching
        };

        var content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json");
        var response = await _httpClient.PostAsync("/api/generate", content);
        response.EnsureSuccessStatusCode();

        var responseBody = await response.Content.ReadAsStringAsync();
        using var doc = JsonDocument.Parse(responseBody);
        return doc.RootElement.GetProperty("response").GetString() ?? string.Empty;
    }

    private ExtractedDocument ParseExtractedDocument(string raw)
    {
        try
        {
            var cleaned = CleanJson(raw);
            using var doc = JsonDocument.Parse(cleaned);
            var root = doc.RootElement;

            return new ExtractedDocument
            {
                DocumentNumber = GetString(root, "document_number"),
                PoNumberReference = GetString(root, "po_number_reference"),
                Vendor = GetString(root, "vendor"),
                ItemDescription = GetString(root, "item_description"),
                Quantity = GetDecimal(root, "quantity"),
                UnitRate = GetDecimal(root, "unit_rate"),
                Amount = GetDecimal(root, "amount"),
                Tax = GetDecimal(root, "tax"),
                SiteLocation = GetString(root, "site_location")
            };
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to parse extraction JSON: {Raw}", raw);
            // Return an empty/incomplete document - the pipeline's validation checkpoint
            // will catch this via IsComplete() and route to manual review.
            return new ExtractedDocument();
        }
    }

    private static string CleanJson(string raw)
    {
        // Local models sometimes wrap JSON in ```json ... ``` fences despite instructions.
        var trimmed = raw.Trim();
        if (trimmed.StartsWith("```"))
        {
            var firstNewline = trimmed.IndexOf('\n');
            trimmed = trimmed[(firstNewline + 1)..];
            var lastFence = trimmed.LastIndexOf("```");
            if (lastFence >= 0) trimmed = trimmed[..lastFence];
        }
        return trimmed.Trim();
    }

    private static string? GetString(JsonElement root, string prop)
    {
        if (!root.TryGetProperty(prop, out var el)) return null;
        return el.ValueKind == JsonValueKind.Null ? null : el.GetString();
    }

    private static decimal? GetDecimal(JsonElement root, string prop)
    {
        if (!root.TryGetProperty(prop, out var el)) return null;
        if (el.ValueKind == JsonValueKind.Null) return null;
        if (el.ValueKind == JsonValueKind.Number && el.TryGetDecimal(out var d)) return d;
        if (el.ValueKind == JsonValueKind.String && decimal.TryParse(el.GetString(), out var parsed)) return parsed;
        return null;
    }
}

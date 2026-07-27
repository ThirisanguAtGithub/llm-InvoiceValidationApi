# Invoice Validation API

Validates vendor invoices (PDF) against Purchase Orders (PDF) using:
- A **local LLM (Llama 3.1 via Ollama)** for document field extraction and semantic item-description matching
- **Deterministic C# code** for numeric checks (amount, quantity, rate) — kept out of the LLM for auditability
- **SQLite** for persisting POs, Invoices, and validation results
- **Swagger UI** as the demo interface

100% free, runs fully on your local machine, no API keys or subscriptions required.

## Prerequisites

1. **.NET 8 SDK** installed
2. **Ollama** installed and running (https://ollama.com)
3. Pull the model once:
   ```bash
   ollama pull llama3.1
   ```
4. Confirm Ollama is serving locally:
   ```bash
   curl http://localhost:11434/api/tags
   ```

## Run the API

```bash
cd InvoiceValidationApi
dotnet restore
dotnet run
```

Swagger UI will open at the app's root URL (e.g. `http://localhost:5000` or `https://localhost:5001`) — check the console output for the exact port.

## Endpoints

| Method | Route | Purpose |
|---|---|---|
| POST | `/api/validate-invoice` | Upload PO PDF + Invoice PDF (multipart form), runs full pipeline, returns verdict |
| GET | `/api/validation-results/{id}` | Retrieve a specific past validation result |
| GET | `/api/validation-results?status=NEEDS_REVIEW` | List/filter results (APPROVED / NEEDS_REVIEW / MANUAL_REVIEW_REQUIRED) |

## Pipeline

```
Upload PO + Invoice PDFs
        |
PDF -> raw text (PdfPig)
        |
LLM extracts structured fields from BOTH documents (Ollama / Llama 3.1)
        |
Extraction validation checkpoint --(incomplete)--> MANUAL_REVIEW_REQUIRED, stop
        |
Deterministic code compares: amount, quantity, rate (with tolerance)
        +
LLM semantically compares item descriptions
        |
Verdict computed by rule (all pass -> APPROVED, else -> NEEDS_REVIEW)
LLM generates a plain-language explanation from the check results
        |
Saved to SQLite (PurchaseOrders, Invoices, ValidationResults)
Original PDFs retained under /uploads for traceability
```

## Configuration

See `appsettings.json`:
- `Ollama:Model` — change to `mistral` or `phi3` if you want to compare accuracy/speed
- `ValidationSettings:AmountTolerancePercent` / `RateTolerancePercent` — tolerance thresholds
- `Storage:PoFolder` / `InvoiceFolder` — where uploaded PDFs are retained

## Design notes (for write-up)

- **Why the LLM doesn't do the math**: LLMs predict tokens, not compute exact arithmetic reliably at scale, and their output isn't deterministic or auditable. Numeric comparisons (amount/qty/rate) are handled by plain C# so results are 100% reproducible and defensible in a financial audit.
- **Why the LLM is used for extraction and description matching**: vendors don't follow a single invoice template, so rule-based/regex extraction breaks constantly. Item descriptions are worded differently ("OPC 50kg Cement" vs "Ordinary Portland Cement bag") — this needs semantic understanding, not string matching.
- **Extraction failures vs genuine mismatches are handled differently**: a document that fails to extract cleanly is routed to `MANUAL_REVIEW_REQUIRED` (a data-quality issue) and never reaches the comparison step, so it's never confused with a genuine billing discrepancy (`NEEDS_REVIEW`).

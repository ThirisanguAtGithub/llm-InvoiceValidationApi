using InvoiceValidationApi.Data;
using InvoiceValidationApi.Models;

namespace InvoiceValidationApi.Services;

public interface IValidationPipelineService
{
    Task<ValidationResponseDto> ValidateAsync(string poFilePath, string invoiceFilePath);
}

public class ValidationPipelineService : IValidationPipelineService
{
    private readonly IPdfTextExtractorService _pdfExtractor;
    private readonly IOllamaService _ollama;
    private readonly IComparisonService _comparison;
    private readonly AppDbContext _db;
    private readonly ILogger<ValidationPipelineService> _logger;

    public ValidationPipelineService(
        IPdfTextExtractorService pdfExtractor,
        IOllamaService ollama,
        IComparisonService comparison,
        AppDbContext db,
        ILogger<ValidationPipelineService> logger)
    {
        _pdfExtractor = pdfExtractor;
        _ollama = ollama;
        _comparison = comparison;
        _db = db;
        _logger = logger;
    }

    public async Task<ValidationResponseDto> ValidateAsync(string poFilePath, string invoiceFilePath)
    {
        // ---- Step 1: PDF -> raw text ----
        var poText = _pdfExtractor.ExtractText(poFilePath);
        var invoiceText = _pdfExtractor.ExtractText(invoiceFilePath);

        // ---- Step 1 (LLM): extract structured fields from both documents ----
        var poExtracted = await _ollama.ExtractDocumentFieldsAsync(poText, "Purchase Order");
        var invoiceExtracted = await _ollama.ExtractDocumentFieldsAsync(invoiceText, "Invoice");

        // ---- Step 1.5: extraction validation checkpoint ----
        if (!poExtracted.IsComplete() || !invoiceExtracted.IsComplete())
        {
            var issue = !poExtracted.IsComplete()
                ? "Required fields could not be extracted from the PO document."
                : "Required fields could not be extracted from the Invoice document.";

            var incompleteInvoiceEntity = await SaveInvoiceRecord(invoiceExtracted, invoiceFilePath, extractionOk: false, issue);

            var failResult = new ValidationResultEntity
            {
                InvoiceId = incompleteInvoiceEntity.Id,
                PurchaseOrderId = null,
                FinalVerdict = "MANUAL_REVIEW_REQUIRED",
                Explanation = issue + " Please check the source PDF manually - it may be a poor scan or missing key fields."
            };
            _db.ValidationResults.Add(failResult);
            await _db.SaveChangesAsync();

            return new ValidationResponseDto
            {
                ValidationResultId = failResult.Id,
                InvoiceNumber = invoiceExtracted.DocumentNumber ?? "UNKNOWN",
                PoNumber = poExtracted.DocumentNumber,
                Vendor = invoiceExtracted.Vendor ?? "UNKNOWN",
                FinalVerdict = failResult.FinalVerdict,
                Explanation = failResult.Explanation
            };
        }

        // ---- Persist PO and Invoice records now that extraction succeeded ----
        var poEntity = await SavePoRecord(poExtracted, poFilePath);
        var invoiceEntity = await SaveInvoiceRecord(invoiceExtracted, invoiceFilePath, extractionOk: true, null);

        // ---- Step 2a: deterministic numeric comparisons (NOT LLM) ----
        var amountCheck = _comparison.CheckAmount(invoiceExtracted.Amount!.Value, poExtracted.Amount!.Value);
        var qtyCheck = _comparison.CheckQuantity(invoiceExtracted.Quantity!.Value, poExtracted.Quantity!.Value);
        var rateCheck = _comparison.CheckRate(invoiceExtracted.UnitRate!.Value, poExtracted.UnitRate!.Value);

        // ---- Step 2b: LLM semantic comparison of item description ----
        var (descMatch, descConfidence) = await _ollama.CompareDescriptionsAsync(
            invoiceExtracted.ItemDescription!, poExtracted.ItemDescription!);

        var descCheck = new FieldCheckResult
        {
            Result = descMatch,
            Note = descMatch ? "Descriptions refer to the same item" : "Descriptions do not appear to match"
        };

        // ---- Step 3: verdict (deterministic rule) + LLM explanation ----
        var allPass = amountCheck.Result && qtyCheck.Result && rateCheck.Result && descMatch;
        var verdict = allPass ? "APPROVED" : "NEEDS_REVIEW";

        var checkSummary = new
        {
            amount = amountCheck,
            quantity = qtyCheck,
            rate = rateCheck,
            description = new { match = descMatch, confidence = descConfidence }
        };

        var explanation = await _ollama.GenerateExplanationAsync(checkSummary, verdict);

        var resultEntity = new ValidationResultEntity
        {
            InvoiceId = invoiceEntity.Id,
            PurchaseOrderId = poEntity.Id,
            AmountMatch = amountCheck.Result,
            AmountDiffPercent = amountCheck.DiffPercent ?? 0,
            QuantityMatch = qtyCheck.Result,
            RateMatch = rateCheck.Result,
            RateDiffPercent = rateCheck.DiffPercent ?? 0,
            DescriptionMatch = descMatch,
            DescriptionMatchConfidence = descConfidence,
            FinalVerdict = verdict,
            Explanation = explanation
        };
        _db.ValidationResults.Add(resultEntity);
        await _db.SaveChangesAsync();

        return new ValidationResponseDto
        {
            ValidationResultId = resultEntity.Id,
            InvoiceNumber = invoiceExtracted.DocumentNumber!,
            PoNumber = poExtracted.DocumentNumber,
            Vendor = invoiceExtracted.Vendor!,
            AmountCheck = amountCheck,
            QuantityCheck = qtyCheck,
            RateCheck = rateCheck,
            DescriptionCheck = descCheck,
            FinalVerdict = verdict,
            Explanation = explanation
        };
    }

    private async Task<PurchaseOrderEntity> SavePoRecord(ExtractedDocument doc, string filePath)
    {
        var entity = new PurchaseOrderEntity
        {
            PoNumber = doc.DocumentNumber!,
            Vendor = doc.Vendor!,
            ItemDescription = doc.ItemDescription!,
            Quantity = doc.Quantity!.Value,
            UnitRate = doc.UnitRate!.Value,
            Amount = doc.Amount!.Value,
            Tax = doc.Tax ?? 0,
            SiteLocation = doc.SiteLocation,
            PdfFilePath = filePath
        };
        _db.PurchaseOrders.Add(entity);
        await _db.SaveChangesAsync();
        return entity;
    }

    private async Task<InvoiceEntity> SaveInvoiceRecord(ExtractedDocument doc, string filePath, bool extractionOk, string? issue)
    {
        var entity = new InvoiceEntity
        {
            InvoiceNumber = doc.DocumentNumber ?? "UNKNOWN",
            PoNumber = doc.PoNumberReference ?? string.Empty,
            Vendor = doc.Vendor ?? "UNKNOWN",
            ItemDescription = doc.ItemDescription ?? string.Empty,
            Quantity = doc.Quantity ?? 0,
            UnitRate = doc.UnitRate ?? 0,
            Amount = doc.Amount ?? 0,
            Tax = doc.Tax ?? 0,
            SiteLocation = doc.SiteLocation,
            PdfFilePath = filePath,
            ExtractionSuccessful = extractionOk,
            ExtractionIssue = issue
        };
        _db.Invoices.Add(entity);
        await _db.SaveChangesAsync();
        return entity;
    }
}

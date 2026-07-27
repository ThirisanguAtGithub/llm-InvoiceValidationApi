namespace InvoiceValidationApi.Models;

/// <summary>
/// Wrapping the two upload files in a model (instead of two loose IFormFile
/// action parameters) avoids a known Swashbuckle schema-generation failure
/// that causes Swagger UI's "Failed to load API definition" error.
/// </summary>
public class InvoiceValidationRequest
{
    public IFormFile PoFile { get; set; } = default!;
    public IFormFile InvoiceFile { get; set; } = default!;
}

/// <summary>
/// The schema we ask the LLM to extract from BOTH the PO and the Invoice text.
/// Kept identical for both documents so the comparison step is symmetric.
/// </summary>
public class ExtractedDocument
{
    public string? DocumentNumber { get; set; }   // PO number or Invoice number
    public string? PoNumberReference { get; set; } // On invoices: the PO it refers to. On POs: same as DocumentNumber.
    public string? Vendor { get; set; }
    public string? ItemDescription { get; set; }
    public decimal? Quantity { get; set; }
    public decimal? UnitRate { get; set; }
    public decimal? Amount { get; set; }
    public decimal? Tax { get; set; }
    public string? SiteLocation { get; set; }

    /// <summary>True only if all required fields extracted cleanly.</summary>
    public bool IsComplete()
    {
        return !string.IsNullOrWhiteSpace(DocumentNumber)
            && !string.IsNullOrWhiteSpace(Vendor)
            && !string.IsNullOrWhiteSpace(ItemDescription)
            && Quantity.HasValue && Quantity > 0
            && UnitRate.HasValue && UnitRate > 0
            && Amount.HasValue && Amount > 0;
    }
}

public class FieldCheckResult
{
    public bool Result { get; set; }
    public decimal? DiffPercent { get; set; }
    public string? Note { get; set; }
}

public class ValidationResponseDto
{
    public int ValidationResultId { get; set; }
    public string InvoiceNumber { get; set; } = string.Empty;
    public string? PoNumber { get; set; }
    public string Vendor { get; set; } = string.Empty;

    public FieldCheckResult? AmountCheck { get; set; }
    public FieldCheckResult? QuantityCheck { get; set; }
    public FieldCheckResult? RateCheck { get; set; }
    public FieldCheckResult? DescriptionCheck { get; set; }

    public string FinalVerdict { get; set; } = string.Empty;
    public string Explanation { get; set; } = string.Empty;
}

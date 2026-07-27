namespace InvoiceValidationApi.Data;

public class PurchaseOrderEntity
{
    public int Id { get; set; }
    public string PoNumber { get; set; } = string.Empty;
    public string Vendor { get; set; } = string.Empty;
    public string ItemDescription { get; set; } = string.Empty;
    public decimal Quantity { get; set; }
    public decimal UnitRate { get; set; }
    public decimal Amount { get; set; }
    public decimal Tax { get; set; }
    public string? SiteLocation { get; set; }
    public string PdfFilePath { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

public class InvoiceEntity
{
    public int Id { get; set; }
    public string InvoiceNumber { get; set; } = string.Empty;
    public string PoNumber { get; set; } = string.Empty;
    public string Vendor { get; set; } = string.Empty;
    public string ItemDescription { get; set; } = string.Empty;
    public decimal Quantity { get; set; }
    public decimal UnitRate { get; set; }
    public decimal Amount { get; set; }
    public decimal Tax { get; set; }
    public string? SiteLocation { get; set; }
    public string PdfFilePath { get; set; } = string.Empty;

    // Set to false if the LLM extraction was incomplete/unreliable
    public bool ExtractionSuccessful { get; set; }
    public string? ExtractionIssue { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

public class ValidationResultEntity
{
    public int Id { get; set; }
    public int InvoiceId { get; set; }
    public int? PurchaseOrderId { get; set; }

    public bool AmountMatch { get; set; }
    public decimal AmountDiffPercent { get; set; }

    public bool QuantityMatch { get; set; }
    public bool RateMatch { get; set; }
    public decimal RateDiffPercent { get; set; }

    public bool DescriptionMatch { get; set; }
    public string DescriptionMatchConfidence { get; set; } = string.Empty;

    // APPROVED / NEEDS_REVIEW / MANUAL_REVIEW_REQUIRED
    public string FinalVerdict { get; set; } = string.Empty;
    public string Explanation { get; set; } = string.Empty;

    public DateTime ProcessedAt { get; set; } = DateTime.UtcNow;
}

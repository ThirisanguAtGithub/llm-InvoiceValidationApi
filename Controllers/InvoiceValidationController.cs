using InvoiceValidationApi.Data;
using InvoiceValidationApi.Models;
using InvoiceValidationApi.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace InvoiceValidationApi.Controllers;

[ApiController]
[Route("api")]
public class InvoiceValidationController : ControllerBase
{
    private readonly IValidationPipelineService _pipeline;
    private readonly AppDbContext _db;
    private readonly IConfiguration _config;
    private readonly ILogger<InvoiceValidationController> _logger;

    public InvoiceValidationController(
        IValidationPipelineService pipeline,
        AppDbContext db,
        IConfiguration config,
        ILogger<InvoiceValidationController> logger)
    {
        _pipeline = pipeline;
        _db = db;
        _config = config;
        _logger = logger;
    }

    /// <summary>
    /// Endpoint 1: Upload a PO PDF + Invoice PDF, runs the full pipeline, returns the verdict.
    /// </summary>
    [HttpPost("validate-invoice")]
    [RequestSizeLimit(20_000_000)] // 20MB cap for the pair of PDFs
    [Consumes("multipart/form-data")]
    public async Task<ActionResult<ValidationResponseDto>> ValidateInvoice(
        [FromForm] InvoiceValidationRequest request)
    {
        var poFile = request.PoFile;
        var invoiceFile = request.InvoiceFile;

        if (poFile == null || poFile.Length == 0)
            return BadRequest("PO file is required.");
        if (invoiceFile == null || invoiceFile.Length == 0)
            return BadRequest("Invoice file is required.");

        var poFolder = _config["Storage:PoFolder"] ?? "uploads/po";
        var invoiceFolder = _config["Storage:InvoiceFolder"] ?? "uploads/invoices";
        Directory.CreateDirectory(poFolder);
        Directory.CreateDirectory(invoiceFolder);

        var poPath = Path.Combine(poFolder, $"{Guid.NewGuid()}_{poFile.FileName}");
        var invoicePath = Path.Combine(invoiceFolder, $"{Guid.NewGuid()}_{invoiceFile.FileName}");

        await using (var stream = System.IO.File.Create(poPath))
            await poFile.CopyToAsync(stream);
        await using (var stream = System.IO.File.Create(invoicePath))
            await invoiceFile.CopyToAsync(stream);

        try
        {
            var result = await _pipeline.ValidateAsync(poPath, invoicePath);
            return Ok(result);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Validation pipeline failed");
            return StatusCode(500, new { error = "Validation pipeline failed. Ensure Ollama is running locally.", detail = ex.Message });
        }
    }

    /// <summary>
    /// Endpoint 2: Retrieve a specific past validation result by ID.
    /// </summary>
    [HttpGet("validation-results/{id:int}")]
    public async Task<ActionResult> GetById(int id)
    {
        var result = await _db.ValidationResults
            .Include(_ => _.InvoiceId)
            .FirstOrDefaultAsync(r => r.Id == id);

        if (result == null) return NotFound();

        var invoice = await _db.Invoices.FindAsync(result.InvoiceId);
        var po = result.PurchaseOrderId.HasValue
            ? await _db.PurchaseOrders.FindAsync(result.PurchaseOrderId.Value)
            : null;

        return Ok(new
        {
            result.Id,
            Invoice = invoice,
            PurchaseOrder = po,
            result.AmountMatch,
            result.AmountDiffPercent,
            result.QuantityMatch,
            result.RateMatch,
            result.RateDiffPercent,
            result.DescriptionMatch,
            result.DescriptionMatchConfidence,
            result.FinalVerdict,
            result.Explanation,
            result.ProcessedAt
        });
    }

    /// <summary>
    /// Endpoint 3: List/filter validation results - the finance team's daily worklist.
    /// e.g. GET /api/validation-results?status=NEEDS_REVIEW
    /// </summary>
    [HttpGet("validation-results")]
    public async Task<ActionResult> List([FromQuery] string? status)
    {
        var query = _db.ValidationResults.AsQueryable();

        if (!string.IsNullOrWhiteSpace(status))
            query = query.Where(r => r.FinalVerdict == status.ToUpper());

        var results = await query
            .OrderByDescending(r => r.ProcessedAt)
            .Select(r => new
            {
                r.Id,
                r.InvoiceId,
                r.FinalVerdict,
                r.Explanation,
                r.ProcessedAt
            })
            .ToListAsync();

        return Ok(results);
    }
}

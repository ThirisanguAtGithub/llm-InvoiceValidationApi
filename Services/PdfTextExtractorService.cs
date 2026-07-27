using UglyToad.PdfPig;

namespace InvoiceValidationApi.Services;

public interface IPdfTextExtractorService
{
    string ExtractText(string filePath);
}

/// <summary>
/// Extracts raw text from digitally-generated PDFs.
/// NOTE: If a PDF is a scanned image with no embedded text layer, this will return
/// little/no text — that case should be caught by the extraction validation checkpoint
/// and routed to manual review (or extended later with Tesseract OCR).
/// </summary>
public class PdfTextExtractorService : IPdfTextExtractorService
{
    public string ExtractText(string filePath)
    {
        using var document = PdfDocument.Open(filePath);
        var text = new System.Text.StringBuilder();

        foreach (var page in document.GetPages())
        {
            text.AppendLine(page.Text);
        }

        return text.ToString();
    }
}

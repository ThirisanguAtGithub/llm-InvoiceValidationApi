using InvoiceValidationApi.Models;

namespace InvoiceValidationApi.Services;

public interface IComparisonService
{
    FieldCheckResult CheckAmount(decimal invoiceAmount, decimal poAmount);
    FieldCheckResult CheckQuantity(decimal invoiceQty, decimal poQty);
    FieldCheckResult CheckRate(decimal invoiceRate, decimal poRate);
}

/// <summary>
/// Deliberately kept as plain, deterministic code (NOT LLM-based).
/// This ensures numeric validation is 100% reproducible and auditable -
/// critical for a finance/money-handling use case.
/// </summary>
public class ComparisonService : IComparisonService
{
    private readonly decimal _amountTolerancePercent;
    private readonly decimal _rateTolerancePercent;

    public ComparisonService(IConfiguration config)
    {
        _amountTolerancePercent = config.GetValue<decimal?>("ValidationSettings:AmountTolerancePercent") ?? 2.0m;
        _rateTolerancePercent = config.GetValue<decimal?>("ValidationSettings:RateTolerancePercent") ?? 2.0m;
    }

    public FieldCheckResult CheckAmount(decimal invoiceAmount, decimal poAmount)
    {
        var diffPercent = poAmount == 0 ? 100 : Math.Abs(invoiceAmount - poAmount) / poAmount * 100;
        return new FieldCheckResult
        {
            Result = diffPercent <= _amountTolerancePercent,
            DiffPercent = Math.Round(diffPercent, 2),
            Note = diffPercent <= _amountTolerancePercent
                ? "Within tolerance"
                : $"Exceeds {_amountTolerancePercent}% tolerance"
        };
    }

    public FieldCheckResult CheckQuantity(decimal invoiceQty, decimal poQty)
    {
        // Business rule: invoice quantity may be <= PO quantity (partial delivery is fine),
        // but billing for MORE than what was ordered is flagged.
        var isOk = invoiceQty <= poQty;
        return new FieldCheckResult
        {
            Result = isOk,
            DiffPercent = null,
            Note = isOk
                ? "Invoice quantity within PO quantity"
                : $"Invoice quantity ({invoiceQty}) exceeds PO quantity ({poQty})"
        };
    }

    public FieldCheckResult CheckRate(decimal invoiceRate, decimal poRate)
    {
        var diffPercent = poRate == 0 ? 100 : Math.Abs(invoiceRate - poRate) / poRate * 100;
        return new FieldCheckResult
        {
            Result = diffPercent <= _rateTolerancePercent,
            DiffPercent = Math.Round(diffPercent, 2),
            Note = diffPercent <= _rateTolerancePercent
                ? "Within tolerance"
                : $"Exceeds {_rateTolerancePercent}% tolerance"
        };
    }
}

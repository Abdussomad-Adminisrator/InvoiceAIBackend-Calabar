using Application.Common.Interfaces;
using Application.Invoices;
using Application.Organizations;

namespace Application.Reports;

public sealed record CashFlowForecastItemDto(
    DateOnly DueDate, string Direction, string Counterparty, string Reference, decimal Amount);

public sealed record RecordedCashHistoryDto(
    DateOnly From, DateOnly Through, int Months,
    decimal CashReceived, decimal CashPaidOut, decimal NetCashFlow,
    decimal AverageMonthlyReceived, decimal AverageMonthlyPaidOut,
    int CustomerPaymentCount, int SupplierPaymentCount);

public sealed record CashFlowForecastDto(
    DateOnly AsOf, DateOnly Through, string CurrencyCode,
    decimal ExpectedIncoming, decimal ExpectedOutgoing, decimal ExpectedNetMovement,
    decimal OverdueIncoming, decimal OverdueOutgoing,
    IReadOnlyList<CashFlowForecastItemDto> ScheduledItems,
    IReadOnlyList<string> Assumptions,
    RecordedCashHistoryDto RecordedHistory);

public static class CashFlowForecastBuilder
{
    public static CashFlowForecastDto Build(
        DateOnly today, string currencyCode,
        IReadOnlyList<OpenInvoiceRow> invoices, IReadOnlyList<OpenBillRow> bills,
        IReadOnlyList<DatedAmount>? collected = null, IReadOnlyList<DatedAmount>? paid = null)
    {
        var through = today.AddDays(30);
        var overdueIncoming = invoices.Where(row => row.DueDate < today).Sum(row => row.BaseBalance);
        var overdueOutgoing = bills.Where(row => row.DueDate < today).Sum(row => row.Balance);

        var items = invoices
            .Where(row => row.DueDate >= today && row.DueDate <= through)
            .Select(row => new CashFlowForecastItemDto(row.DueDate, "Incoming", row.CustomerName,
                row.Number ?? "Invoice", row.BaseBalance))
            .Concat(bills
                .Where(row => row.DueDate >= today && row.DueDate <= through)
                .Select(row => new CashFlowForecastItemDto(row.DueDate, "Outgoing", row.SupplierName,
                    row.Number, row.Balance)))
            .OrderBy(row => row.DueDate)
            .ThenBy(row => row.Direction)
            .ToList();

        var incoming = items.Where(row => row.Direction == "Incoming").Sum(row => row.Amount);
        var outgoing = items.Where(row => row.Direction == "Outgoing").Sum(row => row.Amount);
        var historyThrough = new DateOnly(today.Year, today.Month, 1).AddDays(-1);
        var historyFrom = new DateOnly(historyThrough.Year, historyThrough.Month, 1).AddMonths(-2);
        var customerPayments = collected ?? Array.Empty<DatedAmount>();
        var supplierPayments = paid ?? Array.Empty<DatedAmount>();
        var received = customerPayments.Sum(row => row.Amount);
        var paidOut = supplierPayments.Sum(row => row.Amount);
        var recordedHistory = new RecordedCashHistoryDto(
            historyFrom, historyThrough, 3, received, paidOut, received - paidOut,
            decimal.Round(received / 3m, 2), decimal.Round(paidOut / 3m, 2),
            customerPayments.Count, supplierPayments.Count);

        return new CashFlowForecastDto(today, through, currencyCode, incoming, outgoing, incoming - outgoing,
            overdueIncoming, overdueOutgoing, items,
            [
                "Scheduled amounts come from outstanding invoices and supplier bills due in the next 30 days. They are estimates; customers and suppliers may pay earlier or later.",
                "Overdue balances are shown separately because their payment dates are uncertain.",
                "Recorded payment history covers the previous three complete calendar months. It is context only and is not added to the due-date forecast or used to assume future collections.",
                "This is expected cash movement, not a bank balance or a prediction of available cash. No opening balance, unrecorded costs or recurring expenses are included."
            ], recordedHistory);
    }
}

public sealed class GetCashFlowForecastHandler(
    IReceivablesRepository receivables, IPayablesRepository payables,
    IDashboardRepository dashboard,
    IOrganizationRepository organizations, ICurrentOrganization currentOrganization, TimeProvider clock)
{
    public async Task<CashFlowForecastDto> Handle(CancellationToken cancellationToken)
    {
        var organization = await InvoiceLookups.OrganizationAsync(organizations, currentOrganization, cancellationToken);
        var today = InvoiceLookups.Today(organization, clock);
        var invoices = await receivables.GetOpenInvoicesAsync(null, cancellationToken);
        var bills = await payables.GetOpenBillsAsync(null, cancellationToken);
        var historyThrough = new DateOnly(today.Year, today.Month, 1).AddDays(-1);
        var historyFrom = new DateOnly(historyThrough.Year, historyThrough.Month, 1).AddMonths(-2);
        var collected = await dashboard.GetCollectedAsync(historyFrom, historyThrough, cancellationToken);
        var paid = await payables.GetPaidAsync(historyFrom, historyThrough, cancellationToken);
        return CashFlowForecastBuilder.Build(today, organization.BaseCurrencyCode, invoices, bills, collected, paid);
    }
}

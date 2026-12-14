using System.Globalization;
using Application.Common.Exceptions;
using Application.Common;
using Application.Common.Interfaces;
using Application.Invoices;
using Application.Organizations;
using Application.Payments;
using Domain.Banking;
using Domain.Common;
using Domain.Invoices;
using Domain.Payments;

namespace Application.Banking;

public sealed class ImportBankStatementHandler(
    IBankStatementRepository statements, IUnitOfWork unitOfWork,
    ICurrentOrganization currentOrganization, ICurrentUser currentUser)
{
    public async Task<BankStatementImportResult> Handle(string fileName, string fileHash,
        IReadOnlyList<BankStatementImportRow> rows, CancellationToken cancellationToken)
    {
        if (await statements.FileHashExistsAsync(fileHash, cancellationToken))
            throw new ConflictException("This statement file has already been imported.");

        var userId = currentUser.UserId ?? throw new AuthenticationFailedException("Not signed in.");
        var organizationId = currentOrganization.RequireId();
        var batch = BankStatementBatch.Create(organizationId, userId, fileName, fileHash);
        var errors = new List<BankStatementImportError>();

        foreach (var row in rows)
        {
            if (!DateOnly.TryParseExact(row.TransactionDate?.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture,
                    DateTimeStyles.None, out var date))
            {
                errors.Add(new(row.RowNumber, "TransactionDate must be a valid date."));
                continue;
            }
            if (!decimal.TryParse(row.Amount?.Trim(), NumberStyles.Number | NumberStyles.AllowCurrencySymbol,
                    CultureInfo.InvariantCulture, out var amount))
            {
                errors.Add(new(row.RowNumber, "Amount must be a number using a period as the decimal separator."));
                continue;
            }

            try
            {
                var line = BankStatementLine.Create(organizationId, batch.Id, row.RowNumber,
                    date, row.Description ?? "", amount, row.CurrencyCode ?? "", row.Reference);
                batch.AddLine(line);
            }
            catch (DomainException ex)
            {
                errors.Add(new(row.RowNumber, ex.Message));
            }
        }

        if (batch.ImportedLineCount == 0)
            return new BankStatementImportResult(null, rows.Count, 0, errors.OrderBy(e => e.RowNumber).ToList());

        statements.Add(batch);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return new BankStatementImportResult(batch.Id, rows.Count, batch.ImportedLineCount,
            errors.OrderBy(e => e.RowNumber).ToList());
    }
}

public sealed class GetBankStatementHandler(IBankStatementRepository statements)
{
    public async Task<BankStatementDetailsDto> Handle(Guid batchId, CancellationToken cancellationToken)
    {
        var batch = await statements.GetBatchAsync(batchId, cancellationToken)
            ?? throw new NotFoundException("Bank statement not found.");
        var lines = await statements.GetLinesAsync(batchId, cancellationToken);
        return new BankStatementDetailsDto(
            new BankStatementBatchDto(batch.Id, batch.FileName, batch.ImportedLineCount, batch.CreatedAt),
            lines.Select(ToDto).ToList());
    }

    internal static BankStatementLineDto ToDto(BankStatementLine line) => new(
        line.Id, line.RowNumber, line.TransactionDate, line.Description, line.Amount, line.CurrencyCode,
        line.Reference, line.Status, line.MatchedPaymentId, line.ReconciledAt, line.ResolutionNote);
}

public sealed class GetBankStatementSuggestionsHandler(IBankStatementRepository statements)
{
    public async Task<BankStatementSuggestionsDto> Handle(Guid lineId, CancellationToken cancellationToken)
    {
        var line = await statements.GetLineAsync(lineId, cancellationToken)
            ?? throw new NotFoundException("Bank statement line not found.");
        return await statements.GetSuggestionsAsync(line, cancellationToken);
    }
}

public sealed class MatchBankStatementPaymentHandler(
    IBankStatementRepository statements, ITransactionRunner transactions,
    IUnitOfWork unitOfWork, ICurrentUser currentUser, TimeProvider clock)
{
    public async Task<BankStatementLineDto> Handle(Guid lineId, MatchStatementPaymentCommand command,
        CancellationToken cancellationToken)
    {
        var userId = currentUser.UserId ?? throw new AuthenticationFailedException("Not signed in.");
        BankStatementLine? matchedLine = null;
        await transactions.RunInTransactionAsync(async () =>
        {
            if (!await statements.LockLineAsync(lineId, cancellationToken))
                throw new NotFoundException("Bank statement line not found.");
            var line = await statements.GetLineAsync(lineId, cancellationToken)
                ?? throw new NotFoundException("Bank statement line not found.");
            if (line.Amount <= 0)
                throw new DomainException("Only incoming deposits can be matched to recorded customer payments.");
            if (!await statements.LockPaymentAsync(command.PaymentId, cancellationToken)
                || !await statements.PaymentCanMatchAsync(line, command.PaymentId, cancellationToken))
                throw new ConflictException("The payment does not match this statement line or is already reconciled.");

            line.MatchPayment(command.PaymentId, userId, clock.GetUtcNow());
            await unitOfWork.SaveChangesAsync(cancellationToken);
            matchedLine = line;
        }, cancellationToken);

        return GetBankStatementHandler.ToDto(matchedLine!);
    }
}

public sealed class RecordBankStatementInvoicePaymentHandler(
    IBankStatementRepository statements, IInvoiceRepository invoices, IPaymentRepository payments,
    IOrganizationRepository organizations,
    ITransactionRunner transactions, IUnitOfWork unitOfWork,
    ICurrentOrganization currentOrganization, ICurrentUser currentUser, TimeProvider clock)
{
    public async Task<BankStatementLineDto> Handle(Guid lineId, RecordStatementInvoicePaymentCommand command,
        CancellationToken cancellationToken)
    {
        var userId = currentUser.UserId ?? throw new AuthenticationFailedException("Not signed in.");
        var organization = await InvoiceLookups.OrganizationAsync(organizations, currentOrganization, cancellationToken);
        var today = InvoiceLookups.Today(organization, clock);
        BankStatementLine? recordedLine = null;

        await transactions.RunInTransactionAsync(async () =>
        {
            if (!await statements.LockLineAsync(lineId, cancellationToken))
                throw new NotFoundException("Bank statement line not found.");
            var line = await statements.GetLineAsync(lineId, cancellationToken)
                ?? throw new NotFoundException("Bank statement line not found.");
            if (line.Status != StatementLineStatus.Unmatched)
                throw new ConflictException("This bank statement line has already been resolved.");
            if (line.Amount <= 0)
                throw new DomainException("Only an incoming bank deposit can be recorded as a customer payment.");
            if (line.TransactionDate > today)
                throw new DomainException("The bank statement transaction date cannot be in the future.");

            if (!await invoices.LockAsync(command.InvoiceId, cancellationToken))
                throw new NotFoundException("Invoice not found.");
            var invoice = await invoices.GetByIdAsync(command.InvoiceId, cancellationToken)
                ?? throw new NotFoundException("Invoice not found.");
            if (invoice.Status is not (InvoiceStatus.Issued or InvoiceStatus.PartiallyPaid))
                throw new DomainException("Only an issued invoice with an outstanding balance can receive this payment.");
            if (!string.Equals(invoice.CurrencyCode, line.CurrencyCode, StringComparison.OrdinalIgnoreCase))
                throw new DomainException("The bank deposit and invoice currencies must match.");
            if (line.Amount > invoice.Balance)
                throw new DomainException("The deposit is more than the invoice's outstanding balance.");

            var reference = string.IsNullOrWhiteSpace(line.Reference) ? null : line.Reference.Trim();
            if (reference is not null && await payments.ReferenceInUseAsync(invoice.Id, reference, cancellationToken))
                throw new ConflictException("This bank reference is already recorded for the invoice. Match the existing payment instead.");

            var exchangeRate = invoice.CurrencyCode == invoice.BaseCurrencyCode
                ? 1m
                : command.ExchangeRateToBase ?? throw new DomainException(
                    $"Enter the {invoice.CurrencyCode} to {invoice.BaseCurrencyCode} exchange rate for this payment.");
            invoice.ApplyPayment(line.Amount);
            var payment = Payment.Create(organization.Id, invoice.Id, invoice.CustomerId, invoice.CurrencyCode,
                line.Amount, line.TransactionDate, PaymentMethod.BankTransfer, reference,
                $"Recorded from imported bank statement {line.StatementBatchId:N}, row {line.RowNumber} after review.",
                userId, exchangeRate);
            payments.Add(payment);
            line.MatchPayment(payment.Id, userId, clock.GetUtcNow());
            await unitOfWork.SaveChangesAsync(cancellationToken);
            recordedLine = line;
        }, cancellationToken);

        return GetBankStatementHandler.ToDto(recordedLine!);
    }
}

public sealed class IgnoreBankStatementLineHandler(
    IBankStatementRepository statements, ITransactionRunner transactions,
    IUnitOfWork unitOfWork, ICurrentUser currentUser, TimeProvider clock)
{
    public async Task<BankStatementLineDto> Handle(Guid lineId, IgnoreStatementLineCommand command,
        CancellationToken cancellationToken)
    {
        var userId = currentUser.UserId ?? throw new AuthenticationFailedException("Not signed in.");
        BankStatementLine? line = null;
        await transactions.RunInTransactionAsync(async () =>
        {
            if (!await statements.LockLineAsync(lineId, cancellationToken))
                throw new NotFoundException("Bank statement line not found.");
            line = await statements.GetLineAsync(lineId, cancellationToken)
                ?? throw new NotFoundException("Bank statement line not found.");
            line.Ignore(command.Reason, userId, clock.GetUtcNow());
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }, cancellationToken);
        return GetBankStatementHandler.ToDto(line!);
    }
}

namespace Application.Common.Interfaces;

public interface IWhatsAppMessageSender
{
    bool IsConfigured { get; }
    Task<string?> SendInvoiceReminderAsync(string phone, string customerName, string invoiceNumber,
        string balance, string dueDate, string businessName, CancellationToken cancellationToken);
}

using System.Globalization;
using Application.Common;
using Application.Common.Exceptions;
using Application.Customers;
using Application.Common.Interfaces;
using Application.Organizations;
using Domain.Common;
using Domain.Customers;
using Domain.Invoices;
using Domain.Organizations;

namespace Application.Invoices;

public sealed record SendWhatsAppReminderCommand(bool CustomerOptedIn);
public sealed record SendWhatsAppReminderResult(string Channel, string Message,
    string? ProviderMessageId = null);

public sealed class SendWhatsAppReminderHandler(
    IInvoiceRepository invoices, ICustomerRepository customers, IOrganizationRepository organizations,
    ICurrentOrganization currentOrganization, IWhatsAppMessageSender whatsapp, IEmailSender email,
    AppLinkSettings links, IUnitOfWork unitOfWork)
{
    public async Task<SendWhatsAppReminderResult> Handle(Guid invoiceId,
        SendWhatsAppReminderCommand command, CancellationToken cancellationToken)
    {
        if (!command.CustomerOptedIn)
            throw new DomainException("Confirm that the customer agreed to receive WhatsApp reminders first.");

        var invoice = await invoices.GetByIdAsync(invoiceId, cancellationToken)
            ?? throw new NotFoundException("Invoice not found.");
        invoice.EnsureSendable();
        if (invoice.Balance <= 0m)
            throw new DomainException("This invoice has no balance to remind the customer about.");

        var customer = await customers.GetByIdAsync(invoice.CustomerId, cancellationToken)
            ?? throw new NotFoundException("Customer not found.");
        var phone = NormalizePhone(customer.Phone, customer.CountryCode);
        if (phone is null)
            throw new DomainException("Add a valid customer phone number with a country code before sending.");

        var organization = await InvoiceLookups.OrganizationAsync(organizations, currentOrganization, cancellationToken);
        var dueDate = invoice.DueDate?.ToString("dd MMM yyyy", CultureInfo.InvariantCulture) ?? "not specified";
        var balance = $"{invoice.CurrencyCode} {invoice.Balance.ToString("N2", CultureInfo.InvariantCulture)}";
        if (whatsapp.IsConfigured)
        {
            var id = await whatsapp.SendInvoiceReminderAsync(phone, customer.Name, invoice.Number ?? "Invoice",
                balance, dueDate, organization.Name, cancellationToken);
            if (id is not null)
            {
                if (!string.IsNullOrWhiteSpace(customer.Email) &&
                    await SendEmailAsync(organization, customer, invoice, balance, dueDate, cancellationToken))
                    return new("WhatsApp + email", "Reminder sent by WhatsApp and email.", id);
                return new("WhatsApp", string.IsNullOrWhiteSpace(customer.Email)
                    ? "Reminder sent by WhatsApp. Add an email address if you also want an email copy."
                    : "Reminder sent by WhatsApp. The email copy could not be sent.", id);
            }
        }

        if (string.IsNullOrWhiteSpace(customer.Email))
            throw new DomainException(whatsapp.IsConfigured
                ? "WhatsApp could not send the reminder, and this customer has no email address for fallback."
                : "WhatsApp sending is not configured yet, and this customer has no email address for fallback.");

        if (!await SendEmailAsync(organization, customer, invoice, balance, dueDate, cancellationToken))
            throw new DomainException(whatsapp.IsConfigured
                ? "WhatsApp did not accept the reminder, and the email copy could not be sent. Please try again later."
                : "WhatsApp sending is not set up on the server yet, and the email copy could not be sent. Please try again later.");

        return new("Email", whatsapp.IsConfigured
            ? "WhatsApp did not accept the reminder, so it was sent by email instead."
            : "WhatsApp sending is not set up on the server yet, so the reminder was sent by email instead.");
    }

    private async Task<bool> SendEmailAsync(Organization organization, Customer customer, Invoice invoice,
        string balance, string dueDate, CancellationToken cancellationToken)
    {
        var token = invoice.EnsurePublicPaymentToken();
        var paymentUrl = $"{links.FrontendBaseUrl.TrimEnd('/')}/?pay={Uri.EscapeDataString(token)}";
        await unitOfWork.SaveChangesAsync(cancellationToken);
        var body = $"Hello {customer.Name},\n\nA reminder that invoice {invoice.Number} from {organization.Name} has a balance of {balance}. Payment due: {dueDate}.\n\nPay securely: {paymentUrl}\n\nIf you have already paid, please disregard this reminder.\n{organization.Name}";
        return await email.SendAsync(new(customer.Email!, $"Payment reminder: invoice {invoice.Number}", body,
            ReplyTo: organization.Email,
            HtmlBody: SendInvoiceHandler.HtmlBody(organization, customer, invoice, null, paymentUrl, isReminder: true)),
            cancellationToken);
    }

    private static string? NormalizePhone(string? phone, string? countryCode)
    {
        if (string.IsNullOrWhiteSpace(phone)) return null;
        var trimmed = phone.Trim();
        var digits = new string(trimmed.Where(char.IsDigit).ToArray());
        if (trimmed.StartsWith("00", StringComparison.Ordinal)) digits = digits.Length > 2 ? digits[2..] : "";
        else if (trimmed.StartsWith('+')) { /* international number already includes its country calling code */ }
        else if ((string.IsNullOrWhiteSpace(countryCode) || string.Equals(countryCode, "NG", StringComparison.OrdinalIgnoreCase)) && digits.StartsWith('0'))
            digits = "234" + digits[1..];
        return digits.Length is >= 8 and <= 15 ? digits : null;
    }
}

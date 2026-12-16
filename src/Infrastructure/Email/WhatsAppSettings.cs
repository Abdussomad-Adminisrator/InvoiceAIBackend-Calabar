namespace Infrastructure.Email;

public sealed class WhatsAppSettings
{
    public string AccessToken { get; set; } = "";
    public string PhoneNumberId { get; set; } = "";
    public string ApiVersion { get; set; } = "v27.0";
    public string ReminderTemplate { get; set; } = "invoice_payment_reminder";
    public string LanguageCode { get; set; } = "en";
    public int TimeoutSeconds { get; set; } = 15;
    public bool IsConfigured => !string.IsNullOrWhiteSpace(AccessToken) &&
        !string.IsNullOrWhiteSpace(PhoneNumberId) && !string.IsNullOrWhiteSpace(ReminderTemplate);
}

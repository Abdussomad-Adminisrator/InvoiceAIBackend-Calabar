using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Application.Common.Interfaces;
using Microsoft.Extensions.Logging;

namespace Infrastructure.Email;

public sealed class WhatsAppCloudMessageSender(
    HttpClient http, WhatsAppSettings settings, ILogger<WhatsAppCloudMessageSender> logger) : IWhatsAppMessageSender
{
    public bool IsConfigured => settings.IsConfigured;

    public async Task<string?> SendInvoiceReminderAsync(string phone, string customerName, string invoiceNumber,
        string balance, string dueDate, string businessName, CancellationToken cancellationToken)
    {
        if (!settings.IsConfigured) return null;
        using var request = new HttpRequestMessage(HttpMethod.Post,
            $"{settings.ApiVersion}/{Uri.EscapeDataString(settings.PhoneNumberId)}/messages");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", settings.AccessToken);
        request.Content = JsonContent.Create(new
        {
            messaging_product = "whatsapp",
            recipient_type = "individual",
            to = phone,
            type = "template",
            template = new
            {
                name = settings.ReminderTemplate,
                language = new { code = settings.LanguageCode },
                components = new[]
                {
                    new { type = "body", parameters = new object[]
                    {
                        new { type = "text", text = customerName },
                        new { type = "text", text = invoiceNumber },
                        new { type = "text", text = balance },
                        new { type = "text", text = dueDate },
                        new { type = "text", text = businessName }
                    }}
                }
            }
        });

        try
        {
            using var response = await http.SendAsync(request, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                logger.LogWarning("WhatsApp reminder provider rejected a request with HTTP {StatusCode}.",
                    (int)response.StatusCode);
                return null;
            }
            using var payload = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(cancellationToken),
                cancellationToken: cancellationToken);
            return payload.RootElement.TryGetProperty("messages", out var messages) && messages.GetArrayLength() > 0 &&
                   messages[0].TryGetProperty("id", out var id) ? id.GetString() : null;
        }
        catch (HttpRequestException ex)
        {
            logger.LogWarning("WhatsApp reminder provider is unavailable: {ErrorType}.", ex.GetType().Name);
            return null;
        }
        catch (JsonException)
        {
            logger.LogWarning("WhatsApp reminder provider returned an unreadable response.");
            return null;
        }
        catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning("WhatsApp reminder provider timed out.");
            return null;
        }
    }
}

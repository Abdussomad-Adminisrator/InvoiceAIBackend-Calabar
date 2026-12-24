using Application.Common;
using Application.Common.Interfaces;
using Application.Invoices;
using Domain.Common;
using Infrastructure.Persistence.Repositories;
using Microsoft.EntityFrameworkCore;

namespace Tests;

public class WhatsAppReminderTests
{
    private static readonly FixedTimeProvider Clock = PaymentTestData.Clock;

    private sealed class FakeWhatsApp(bool configured, string? messageId) : IWhatsAppMessageSender
    {
        public bool IsConfigured => configured;
        public List<string> Phones { get; } = [];

        public Task<string?> SendInvoiceReminderAsync(string phone, string customerName, string invoiceNumber,
            string balance, string dueDate, string businessName, CancellationToken cancellationToken)
        {
            Phones.Add(phone);
            return Task.FromResult(messageId);
        }
    }

    private static async Task<(Seed Seed, Guid InvoiceId)> ArrangeAsync()
    {
        var seed = await PaymentTestData.SeedAsync();
        await using (var ctx = TestDatabase.CreateContext(Clock, seed.OrganizationId, seed.UserId))
        {
            var customer = await ctx.Customers.SingleAsync(c => c.Id == seed.CustomerId);
            customer.Update(customer.Name, "billing@zenith.com", "+2348012345678",
                null, null, null, null, null, null, null, null);
            var organization = await ctx.Organizations.SingleAsync(o => o.Id == seed.OrganizationId);
            organization.UpdateProfile(organization.Name, "accounts@acme.com", null, null, null, null, null, null, null);
            await ctx.SaveChangesAsync();
        }

        return (seed, (await PaymentTestData.IssueInvoiceAsync(seed)).Id);
    }

    private static async Task<SendWhatsAppReminderResult> RemindAsync(
        Seed seed, Guid invoiceId, IWhatsAppMessageSender whatsapp, IEmailSender email, bool optedIn = true)
    {
        await using var ctx = TestDatabase.CreateContext(Clock, seed.OrganizationId, seed.UserId);
        return await new SendWhatsAppReminderHandler(
            new InvoiceRepository(ctx), new CustomerRepository(ctx), new OrganizationRepository(ctx),
            new TestCurrentOrganization(seed.OrganizationId), whatsapp, email,
            new AppLinkSettings("https://invoice-ai.example"), ctx)
            .Handle(invoiceId, new SendWhatsAppReminderCommand(optedIn), CancellationToken.None);
    }

    [Fact]
    public async Task WhenWhatsAppIsNotSetUp_ABrandedEmailIsSent_AndTheMessageSaysWhy()
    {
        var (seed, invoiceId) = await ArrangeAsync();
        var email = new CapturingEmailSender();

        var result = await RemindAsync(seed, invoiceId, new FakeWhatsApp(false, null), email);

        Assert.Equal("Email", result.Channel);
        Assert.Contains("not set up", result.Message);
        var sent = Assert.Single(email.Sent);
        Assert.Equal("billing@zenith.com", sent.To);
        Assert.Equal("accounts@acme.com", sent.ReplyTo);
        Assert.NotNull(sent.HtmlBody);
        Assert.Contains("background:#211747", sent.HtmlBody);
        Assert.Contains(">Pay now</a>", sent.HtmlBody);
        Assert.Contains("https://invoice-ai.example/?pay=", sent.HtmlBody);
        Assert.Contains("friendly reminder", sent.HtmlBody);
        Assert.DoesNotContain("attached", sent.HtmlBody);
    }

    [Fact]
    public async Task WhenWhatsAppRefusesTheMessage_TheMessageSaysSo()
    {
        var (seed, invoiceId) = await ArrangeAsync();

        var result = await RemindAsync(seed, invoiceId, new FakeWhatsApp(true, null), new CapturingEmailSender());

        Assert.Equal("Email", result.Channel);
        Assert.Contains("did not accept", result.Message);
    }

    [Fact]
    public async Task WhenWhatsAppAccepts_BothChannelsAreUsed()
    {
        var (seed, invoiceId) = await ArrangeAsync();
        var whatsapp = new FakeWhatsApp(true, "wamid.1");
        var email = new CapturingEmailSender();

        var result = await RemindAsync(seed, invoiceId, whatsapp, email);

        Assert.Equal("wamid.1", result.ProviderMessageId);
        Assert.Equal("2348012345678", Assert.Single(whatsapp.Phones));
        Assert.Single(email.Sent);
    }

    [Fact]
    public async Task WithoutConsent_NothingIsSent()
    {
        var (seed, invoiceId) = await ArrangeAsync();
        var whatsapp = new FakeWhatsApp(true, "wamid.1");
        var email = new CapturingEmailSender();

        await Assert.ThrowsAsync<DomainException>(
            () => RemindAsync(seed, invoiceId, whatsapp, email, optedIn: false));

        Assert.Empty(whatsapp.Phones);
        Assert.Empty(email.Sent);
    }
}

# Invoice AI

The React/Vite frontend is maintained in the [Calabar frontend repository](https://github.com/Abdussomad-Adminisrator/Invoice-AI-Frontend-Calabar). That repository includes a source snapshot of this backend under `backend-source/` for complete-project review. Both Calabar repositories use Apache 2.0.

A backend for invoicing, accounts receivable, accounts payable, AI-assisted supplier invoice capture and financial
reporting for small businesses. Built with ASP.NET Core (.NET 10), EF Core 10 and PostgreSQL.

## TCC Hackathon 2026

**Participant:** Ajibike Abdussomad.

**Local problem addressed:** Nigerian freelancers, traders, and service providers need a practical way to issue Naira invoices, follow up unpaid balances, review supplier bills, and reconcile incoming transfers against their records. Invoice AI brings those bookkeeping steps together and makes the final payment decision depend on a user-reviewed bank or payment-provider record.

**Existing product and sprint work:** Invoice AI existed before this hackathon. The Calabar sprint additions are customer-opt-in WhatsApp invoice reminders with email fallback, invoice-linked transfer-receipt screening for human review, user-confirmed payment recording from an imported bank statement, and clearer recent-payment context in the cash-flow view. The rest of the product features below are pre-existing functionality.

**AI tools used:**
- OpenAI Codex (GPT-6) assisted with implementation, debugging, code review, and documentation.
- Firebase AI Logic with the Gemini Developer API powers the in-app financial assistant, document/receipt analysis, and image generation. These are product services, separate from the coding assistant.
- The browser Prompt API provides the optional on-device general-help mode in supported browsers; it does not access workspace financial records.

## Calabar hackathon update

The Calabar additions include invoice-linked transfer-receipt screening with Firebase AI Logic and user-confirmed payment recording from an imported bank statement. The API also supports on-demand WhatsApp invoice reminders through Meta's WhatsApp Cloud API. When WhatsApp succeeds, the reminder is also emailed when the customer has an email address; when WhatsApp is unavailable, it falls back to email. Each send requires the operator to confirm customer opt-in. The integration requires a Meta sender, access token, and an approved utility template. See the frontend README for limitations and setup.

Invoice AI is Naira-friendly for Nigerian small businesses, with NGN plan defaults, Paystack payment support, customer phone numbers suitable for `+234` WhatsApp links, and manual CSV/Excel bank-statement reconciliation. Bank uploads are not a direct bank connection. The companion README explains the Nigeria-focused use cases and the limits of AI receipt screening and cash-flow estimates.

Live API docs: https://invoiceaibackend-yk9n.onrender.com/swagger
(free tier: the first request after idle takes about a minute)

## What is built

**Accounts and teams**
- Register (creates the user, the organization and an Owner membership in one transaction), login, email
  verification, forgot/reset password, change password, profile and business profile.
- 15-minute access tokens and rotating 30-day refresh tokens. Reusing an old refresh token ends all sessions.
- Roles (Owner, Admin, Accountant, Staff) mapped to permissions, invitations, member management, switching
  organization. Only Owners manage Owners, and the last Owner is protected.

**Receivables**
- Customers (create, edit, archive, restore, search, summary).
- Sales invoices: draft, issue with sequential numbering (`INV-0001`), partially paid, paid, void. Issued invoices are
  read-only. Overdue is calculated, never stored.
- Payments: partial and full, reversals with history, overpayment is refused even under concurrent requests.
- Invoice PDF (QuestPDF) and email with the PDF attached.
- Customer statements with opening and closing balances, dated invoices, payments, voids and reversals; statements can be downloaded as PDF or emailed to the customer.

Customer statement endpoints require `from` and `to` dates in `YYYY-MM-DD` format:
- `GET /api/customers/{customerId}/statement?from=2026-01-01&to=2026-01-31` returns the ledger and running balance.
- `GET /api/customers/{customerId}/statement/pdf?from=2026-01-01&to=2026-01-31` downloads a PDF.
- `POST /api/customers/{customerId}/statement/email` with `{"from":"2026-01-01","to":"2026-01-31"}` emails the PDF. The customer must have an email address.

The opening balance includes issued invoices and payments before the start date. Voids and payment reversals appear on the date they took effect in the organization's time zone. Statement end dates cannot be in the future.

**Payables**
- Suppliers and supplier bills: draft, finalize, open, partially paid, paid, void.
- Duplicate protection: the same supplier and normalized bill number is refused. The same supplier, date and total
  gives a warning that must be confirmed.
- Bill payments with reversals, supplier summary.

**Supplier document pipeline**
- Upload PDF, JPEG or PNG (type checked from the file bytes, 5 MB, 20 pages, per-organization storage cap,
  SHA-256 duplicate refusal).
- Text is read from PDFs with PdfPig. Scanned PDFs are detected and flagged, but not extracted yet.
- Extraction is an explicit action. Nothing is sent to an AI service at upload.
- The browser calls Firebase AI Logic with Gemini Developer API. The API validates the returned bill fields, checks supplier matches and duplicates, and computes confidence from validation checks rather than from the model. Up to 5 attempts are kept per document.
- A person reviews and approves. Approval creates a **draft** bill only. The AI never creates a finalized record.

**AI financial assistant**
- The browser calls Firebase AI Logic with Gemini Developer API. `POST /api/assistant/session` provides the allowed read-only tools, and `POST /api/assistant/tools/{toolName}` executes each selected tool for the signed-in member. Tools include financial summary, year comparison, expense report,
  receivables aging, payables aging, 30-day cash-flow forecast, overdue invoices, bills due, and a clearly labeled profit outlook estimate.
- Tools are filtered by the caller's role and checked again on each request. They are read-only and tenant-scoped; the model cannot write SQL or modify records. The API rate-limits assistant sessions and tool calls.
- Off by default (`Assistant__Enabled=false`). The Gemini Developer API key is not stored in or sent by the Invoice AI backend; Firebase AI Logic and App Check handle the model request path.
- Plain-language financial education and payment-safety rules remind users that unpaid invoices are not cash,
  profit is an estimate, and screenshots or SMS messages alone do not prove funds arrived.

**Reports and audit**
- Dashboard, expense report, financial summary (accrual and cash side by side), year-over-year comparison,
  receivables aging, payables aging.
- `GET /api/reports/cash-flow-forecast` lists outstanding invoices and supplier bills due in the next 30 days,
  with overdue balances shown separately. It also reports customer and supplier payments recorded in the previous
  three complete calendar months as historical context; those past amounts are not added to the forecast or used to
  assume future collections. It reports expected cash movement, not an available bank balance; it excludes an opening
  balance, unrecorded costs, and recurring expenses.
- `GET /api/reports/financial-records` previews period activity plus current unpaid customer/supplier balances;
  `GET /api/reports/financial-records/pdf` downloads the same tenant-scoped report. It explains its limitations,
  avoids credit scores or loan promises. The frontend offers a privacy acknowledgement and an optional native
  device share sheet where supported; the user selects and confirms any destination.
- Append-only audit log written automatically on every save.

The frontend adds a **Financial health** view using those tenant-scoped reports, plus **Learn & stay safe** guidance.
Both are connected to existing APIs and do not add a financial score or claim access to credit.

## Not built yet (roadmap)

Direct report-recipient integrations with persistent consent, saved starting balance and cash-shortage warnings, recurring-expense
forecasting, full offline support, seeded demonstration data, scanned-PDF
OCR, object storage for documents, malware scanning, logo upload, account lockout, and two-factor authentication.
The Paystack payment and subscription integrations, credit notes, recurring invoices and frontend are implemented,
but live provider flows and all client workflows still require deployment-level verification.

## Architecture

    Host (controllers, startup) -> Infrastructure (database, email, PDF, AI) -> Application (use cases) -> Domain (rules)

- No MediatR. Controllers call handlers directly. Every class in the Application project whose name ends in
  `Handler` is registered at startup.
- Business rules live in the Domain layer. Money is `decimal`, rounded in one place (`MoneyMath`, away from zero)
  and stored as `numeric(18,2)`.
- Tenant isolation: every organization-owned entity has a global query filter, and writes to another organization are
  refused. Permissions are loaded from the database on every request.
- Concurrency: payments, bill payments and document approval lock the row (`SELECT ... FOR UPDATE`) inside a
  transaction. Invoice numbers come from an atomic upsert.
- The production AI model path is Firebase AI Logic in the web app. The API handles authenticated, role-checked financial tools and validates document extraction results; it does not call Gemma or Gemini directly.

## Run locally

1. Install the .NET 10 SDK and Docker Desktop.
2. Start PostgreSQL and a test mailbox: `docker compose up -d`
3. Create the tables: in the Package Manager Console (default project: Infrastructure) run `Update-Database`
4. Run the `Host` project, then open `/swagger`.

Locally, emails are written to the console, or to the mailbox at http://localhost:3000 if you set the SMTP options.
`Add-Migration` does not need Docker. `Update-Database` and the tests do.

## Spreadsheet import and export

- `GET /api/customers/export?format=csv|xlsx` exports active customers. The workbook columns can also be used as an import template.
- `POST /api/customers/import` accepts a multipart `file` field containing `.csv` or `.xlsx`. Imports add customers only; existing customers are not overwritten. A `Name` column is required. Other supported headers are `Email`, `Phone`, `TaxIdentificationNumber`, `AddressLine1`, `AddressLine2`, `City`, `Region`, `PostalCode`, `CountryCode`, and `Notes`. Duplicate email addresses are reported as row errors.
- `GET /api/invoices/export?format=csv|xlsx` exports invoice number, customer, currency, status, dates, totals, amount paid, balance, and creation time.
- Exports default to `.xlsx`, include up to 50,000 rows, and set `X-Export-Truncated: true` when there are more. Imports are limited to 5 MB and 1,000 data rows; validation failures return the imported count and row-level errors.

## Bank statement reconciliation

- `POST /api/bank-statements/import` accepts a `.csv` or `.xlsx` multipart `file` with `TransactionDate`, `Description`, `Amount`, and `CurrencyCode` columns; `Reference` is optional. Use `yyyy-MM-dd` dates. Amounts are signed: positive for deposits and negative for withdrawals. Invalid rows are returned with their row numbers while valid rows are stored.
- `GET /api/bank-statements/{batchId}` returns the imported lines and their reconciliation status.
- `GET /api/bank-statements/lines/{lineId}/suggestions` suggests existing payment matches by exact amount, currency, and a three-day date window, and issued invoices whose remaining balance can accept the deposit. Exact-balance suggestions appear first; smaller deposits can be recorded as partial payments.
- `POST /api/bank-statements/lines/{lineId}/match` with `{"paymentId":"..."}` links an incoming statement line to an already recorded payment. It does not create or apply a payment.
- `POST /api/bank-statements/lines/{lineId}/record-invoice-payment` with `{"invoiceId":"...","exchangeRateToBase":null}` creates a BankTransfer payment from an incoming imported statement line, applies it to an issued invoice, and matches the line in one transaction. For foreign-currency invoices, provide the exchange rate to the workspace currency. The endpoint checks tenant permissions, unresolved line status, positive amount, matching currency, transaction date, invoice balance, and duplicate references. The user must confirm the deposit against the bank's official records in the UI first.
- `POST /api/bank-statements/lines/{lineId}/ignore` with `{"reason":"..."}` marks a reviewed line as ignored. Imported file content is tenant-scoped, and the same file hash cannot be imported twice into an organization.
- `POST /api/invoices/{invoiceId}/whatsapp-reminder` with `{"customerOptedIn":true}` sends an on-demand reminder using the configured approved Meta template. On WhatsApp success, the API also emails the reminder when the customer has an email address. If WhatsApp is unconfigured or rejects the request, it attempts email fallback. Scheduled reminders remain email-only. The checkbox in the app is an operator attestation that the customer opted in; it does not collect consent directly from the customer.

Statement uploads are user-provided CSV/XLSX files, not a live connection to a bank. Matching or recording from a statement is an explicit user action; a file can be edited, so confirm important credits through the bank or payment provider. A transfer screenshot or AI extraction is never accepted by this endpoint as proof of payment.

Payment reminders are queued at 7 days before due, on the due date, and 7 and 30 days overdue. The hosted email
outbox retries failed sends with increasing delays (up to 8 attempts by default) and keeps failed messages for
inspection instead of retrying them forever. The unique reminder key prevents the daily scan from queueing duplicates.
Delivery is at-least-once: a process crash after a provider accepts an email but before the database records success
can result in a duplicate. Set `Reminders__Enabled=false` to pause generating new reminders; existing outbox mail
continues to be delivered.

## Configuration

Settings come from `appsettings.json`, `appsettings.Development.json`, User Secrets and environment variables
(double underscore, for example `Jwt__Key`). Never commit real secrets.

| Setting | Purpose |
|---|---|
| `ConnectionStrings__Default` | PostgreSQL connection string |
| `Jwt__Key` | Signing secret, at least 32 characters. The development key is refused outside Development |
| `Jwt__Issuer`, `Jwt__Audience`, `Jwt__ExpiryMinutes`, `Jwt__RefreshTokenDays` | Token settings |
| `Email__Provider` | `Log` (default), `Smtp` or `Brevo` |
| `Email__ApiKey`, `Email__FromAddress`, `Email__FromName` | Brevo API key and verified sender |
| `Email__Host`, `Port`, `Security`, `Username`, `Password` | SMTP settings |
| `WhatsApp__AccessToken`, `WhatsApp__PhoneNumberId` | Server-only Meta WhatsApp Cloud API credentials |
| `WhatsApp__ReminderTemplate`, `WhatsApp__LanguageCode`, `WhatsApp__ApiVersion` | Approved template name/language and Graph API version; template body must contain five text parameters in this order: customer, invoice number, balance, due date, business name |

Create and get approval for a Utility template in WhatsApp Manager before enabling live sends. For the default `invoice_payment_reminder` template, a matching body is: `Hello {{1}}, this is a reminder that invoice {{2}} has a balance of {{3}} and was due {{4}}. Thank you, {{5}}.` Set the Meta access token and phone-number ID only in the backend host's secret environment. The reminder API is not a WhatsApp webhook and does not confirm delivery/read receipts.
| `App__FrontendBaseUrl` | Public frontend base URL used in email links and automatically allowed by the API's CORS policy |
| `Cors__AllowedOrigins__0` | Additional browser origin allowed to call the API (set more indexed entries for additional origins) |
| `Database__MigrateOnStartup` | `true` applies migrations when the app starts |
| `ASPNETCORE_FORWARDEDHEADERS_ENABLED` | `true` when running behind a proxy such as Render |
| `Swagger__Enabled` | `true` shows Swagger outside Development |
| `Assistant__Enabled`, `Assistant__Model` | Enable AI workflows and set the Firebase AI Logic model name recorded in extraction history |
| `Assistant__MaxToolRounds`, `Assistant__MaxQuestionLength`, `Assistant__QuestionsPerHour` | Assistant limits |
| `Documents__MaxStoredMegabytes` | Storage cap per organization |
| `Paystack__Enabled`, `Paystack__SecretKey`, `Paystack__WebhookSecret` | Enable Paystack and provide test/live credentials outside source control |
| `Billing__Plans__1__PaystackPlanCode` through `Billing__Plans__3__PaystackPlanCode` | Map Starter, Growth, and Business to plan codes created in the matching Paystack mode |
| `Reminders__Enabled` | Generate scheduled payment reminders (default `true`) |
| `Reminders__PollIntervalSeconds` | Outbox polling interval (default `60`, bounded to 10–3600) |
| `Reminders__MaxAttempts` | Failed delivery attempts before a message is held for inspection (default `8`) |
| `Reminders__LeaseMinutes` | Worker claim lease before an interrupted delivery can be retried (default `10`) |

### Subscription plans

The starter configuration is NGN, billed monthly: Free (₦0), Starter (₦2,500), Growth (₦7,500), and Business
(₦20,000). Prices are represented in Paystack's minor units (kobo) in `Billing:Plans`. The paid plan caps are
100/500/2,000 invoices, 3/10/50 members, 50/250/1,000 AI extractions, and 1/5/25 GiB of storage, respectively.
Treat these as initial configurable tiers and validate them before launch.

For a local test, create three plans in the **Paystack test dashboard** with the same amount, currency, and monthly
interval. Set the test credentials in the environment before starting the API. Development plan codes are stored in
`appsettings.Development.json`; other environments can provide them as environment variables:

```powershell
$env:Paystack__Enabled = "true"
$env:Paystack__SecretKey = "sk_test_..."
$env:Paystack__WebhookSecret = "whsec_..."
dotnet run --project src\Host\Host.csproj
```

Configure the Paystack test webhook to reach `POST /api/billing/paystack/webhook` over public HTTPS. The API verifies
the signed webhook and independently verifies the transaction before activating the plan. Keep test credentials
separate from live credentials; never commit either set.

## Rate limits

`auth` 10 per minute per IP. `assistant` 30 per hour per user. `upload` 30 per minute per user.
`extract` 20 per hour per user. The assistant limit is held in memory, per user and per server instance.

## Tests

`dotnet test` runs 317 tests. Most use a real PostgreSQL database (`invoiceai_test`), so Docker must be running.
They cover calculations, statuses, permissions, tenant isolation, concurrency (no duplicate invoice numbers, no
overpayment), document upload and parsing, approval, and failure cases. Assistant and extraction tests use a scripted
fake model.

## Deployment

Deployed on Render using the included `Dockerfile`, with a Render PostgreSQL database.

Render free tier caveats:
- The free PostgreSQL database **expires 30 days after creation (4 December 2026)** and is deleted after a grace
  period. It also holds only 1 GB. Documents are stored in this database, so they are lost with it.
- The web service sleeps after about 15 minutes idle. The next request takes about a minute.
- The reminder worker runs inside the web service, so it also pauses while the free service sleeps. Use an always-on
  instance or a separately scheduled worker for time-sensitive reminders; queued reminders are caught up after restart.
- The filesystem is ephemeral and the CPU is slow.
- Outbound SMTP ports (25, 465, 587) are blocked, so use the Brevo provider there.

## Security notes

- Passwords are stored only as hashes. Access tokens last 15 minutes. Refresh tokens rotate, and reuse ends all
  sessions. Password resets end all sessions.
- Email links are single-use, expire, and are stored only as hashes.
- Roles map to permissions, checked against the database on every request.
- Every organization's data is isolated: reads are filtered and writes to another organization are refused.
- Uploads are validated from file bytes, size limited and de-duplicated by hash.
- Sensitive endpoints are rate limited. The audit log is append-only.

## AI and privacy

- The web app sends assistant prompts, authorized financial-tool results, and explicitly selected supplier-document content to Firebase AI Logic with the Gemini Developer API. The backend does not make the production model calls.
- Firebase App Check protects Firebase AI Logic requests. It is separate from the API's JWT authentication, tenant isolation, role checks, and rate limits for financial data.
- Review Google's current [Firebase AI Logic pricing and data-use terms](https://firebase.google.com/docs/ai-logic/pricing?api=dev) before processing real customer data. The Gemini Developer API's free and paid usage tiers have different data-use terms; configure the project for the tier appropriate to the business.
- AI answers and extracted fields can be wrong. Tool results are returned so users can check figures; supplier-bill extraction remains a review step and never finalizes a bill.

## Known limitations

- Profit is an estimate: only recorded invoices and supplier bills count. Other expenses are not included.
- One currency per organization, with 2 decimal places.
- Email "sent" means accepted by the provider. There is no bounce tracking and no automatic retry.
- Email addresses must be verified before sign-in or refresh-token use. Registering reveals whether an email already has an account.
- Refresh tokens are returned in the response body, so a frontend must store them carefully.
- Documents live in PostgreSQL, there is no malware scanning, and scanned PDFs are not supported.
- Assistant usage limits are in memory, per user and per server instance.

## Licences

- PDFs use QuestPDF 2026.9.1 under its Community License: free for individuals and organisations under USD 1M annual
  revenue. Check the current terms before commercial use.
- PdfPig 0.1.16 and MailKit 4.18.2 are used for PDF text and SMTP. Check their licences before commercial release.

using Microsoft.Graph;
using Azure.Identity;
using Microsoft.Graph.Models;
using Microsoft.Graph.Users.Item.SendMail;
using P2PApprovalSystem.Models;
using System.Text.Json;
using MailKit.Net.Smtp;
using MailKit.Security;
using MimeKit;

namespace P2PApprovalSystem.Services
{
    public class EmailService : IEmailService
    {
        private readonly IConfiguration _config;
        private readonly ILogger<EmailService> _logger;
        private readonly string _requestTemplatePath;
        private readonly string _confirmationTemplatePath;
        private readonly string _cardTemplatePath;

        public EmailService(IConfiguration config, ILogger<EmailService> logger)
        {
            _config = config;
            _logger = logger;
            _requestTemplatePath = Path.Combine(AppContext.BaseDirectory, "Templates", "ApprovalEmailTemplate.html");
            _confirmationTemplatePath = Path.Combine(AppContext.BaseDirectory, "Templates", "ApprovalConfirmationEmailTemplate.html");
            _cardTemplatePath = Path.Combine(AppContext.BaseDirectory, "Templates", "ApprovalAdaptiveCardTemplate.json");
        }

        public async Task<(string MessageId, string Subject)> SendApprovalRequestEmailAsync(PurchaseRequest request)
        {
            Console.WriteLine("========== EMAIL SERVICE (GRAPH) ==========");

            var baseUrl = _config["AppSettings:BaseUrl"]!.TrimEnd('/');
            var originatorId = _config["AzureAd:OriginatorId"] ?? string.Empty;

            var html = await File.ReadAllTextAsync(_requestTemplatePath);

            html = html
                .Replace("{{RequestId}}", request.RequestId)
                .Replace("{{VendorName}}", request.VendorName)
                .Replace("{{InvoiceNumber}}", request.InvoiceNumber)
                .Replace("{{PurchaseOrderNumber}}", request.PurchaseOrderNumber)
                .Replace("{{Amount}}", request.Amount.ToString("N2"))
                .Replace("{{Currency}}", request.Currency)
                .Replace("{{Department}}", request.Department)
                .Replace("{{RequesterName}}", request.RequesterName)
                .Replace("{{RequestDate}}", request.RequestDate.ToString("dd-MMM-yyyy HH:mm"))
                .Replace("{{ApproverEmail}}", request.ApproverEmail);

            // Load and build Adaptive Card JSON
            var cardJson = await File.ReadAllTextAsync(_cardTemplatePath);
            cardJson = cardJson
                .Replace("{{OriginatorId}}", originatorId)
                .Replace("{{BaseUrl}}", baseUrl)
                .Replace("{{RequestId}}", request.RequestId)
                .Replace("{{VendorName}}", request.VendorName)
                .Replace("{{InvoiceNumber}}", request.InvoiceNumber)
                .Replace("{{PurchaseOrderNumber}}", request.PurchaseOrderNumber)
                .Replace("{{Amount}}", request.Amount.ToString("N2"))
                .Replace("{{Currency}}", request.Currency)
                .Replace("{{Department}}", request.Department)
                .Replace("{{RequesterName}}", request.RequesterName)
                .Replace("{{RequestDate}}", request.RequestDate.ToString("dd-MMM-yyyy HH:mm"))
                .Replace("{{ApproverEmail}}", request.ApproverEmail);

            // Inject Adaptive Card JSON into HTML Head
            var scriptBlock = $"\n<script type=\"application/adaptivecard+json\">\n{cardJson}\n</script>\n";
            if (html.Contains("</head>"))
            {
                html = html.Replace("</head>", $"{scriptBlock}</head>");
            }
            else
            {
                html = scriptBlock + html;
            }

            var subject = BuildApprovalRequestSubject(request);
            var messageId = $"<{Guid.NewGuid()}@p2papproval-system.local>";

            try
            {
                await SendGraphEmailAsync(subject, html, request.ApproverEmail);
                _logger.LogInformation(
                    "Approval Adaptive Card email sent via Graph for RequestId {RequestId} to {Approver}",
                    request.RequestId,
                    request.ApproverEmail);
            }
            catch (Exception ex)
            {
                _logger.LogWarning("Microsoft Graph API call failed. Falling back to SMTP sending. Error: {Message}", ex.Message);
                await SendSmtpEmailAsync(subject, html, request.ApproverEmail);
                _logger.LogInformation(
                    "Approval Adaptive Card email sent via SMTP (Fallback) for RequestId {RequestId} to {Approver}",
                    request.RequestId,
                    request.ApproverEmail);
            }

            return (messageId, subject);
        }

        public async Task SendApprovalConfirmationEmailAsync(PurchaseRequest request)
        {
            var isApproved = request.Status == RequestStatus.Approved;

            var statusText = isApproved ? "APPROVED" : "REJECTED";
            var statusIcon = isApproved ? "✔" : "✘";
            var statusChipBg = isApproved ? "#e6f7ef" : "#fdecea";
            var statusChipColor = isApproved ? "#1a9e5c" : "#d13438";

            var remarksRow = string.IsNullOrWhiteSpace(request.Remarks)
                ? string.Empty
                : $"""
                <tr>
                  <td style="padding:14px 18px;border-top:1px solid #eef0f4;color:#6b7280;font-size:13px;">Remarks</td>
                  <td style="padding:14px 18px;border-top:1px solid #eef0f4;color:#111827;font-size:13px;font-weight:600;text-align:right;">{System.Net.WebUtility.HtmlEncode(request.Remarks)}</td>
                </tr>
                """;

            var html = await File.ReadAllTextAsync(_confirmationTemplatePath);

            html = html
                .Replace("{{StatusText}}", statusText)
                .Replace("{{StatusIcon}}", statusIcon)
                .Replace("{{StatusChipBg}}", statusChipBg)
                .Replace("{{StatusChipColor}}", statusChipColor)
                .Replace("{{RequestId}}", request.RequestId)
                .Replace("{{VendorName}}", request.VendorName)
                .Replace("{{InvoiceNumber}}", request.InvoiceNumber)
                .Replace("{{PurchaseOrderNumber}}", request.PurchaseOrderNumber)
                .Replace("{{Amount}}", request.Amount.ToString("N2"))
                .Replace("{{Currency}}", request.Currency)
                .Replace("{{Department}}", request.Department)
                .Replace("{{RequesterName}}", request.RequesterName)
                .Replace("{{RequestDate}}", request.RequestDate.ToString("dd-MMM-yyyy HH:mm"))
                .Replace("{{ActionByEmail}}", request.ActionByEmail ?? request.ApproverEmail)
                .Replace("{{ActionDate}}", request.ActionDate?.ToString("dd-MMM-yyyy HH:mm") ?? string.Empty)
                .Replace("{{RemarksRow}}", remarksRow);

            var originalSubject = string.IsNullOrWhiteSpace(request.ApprovalEmailSubject)
                ? BuildApprovalRequestSubject(request)
                : request.ApprovalEmailSubject;

            var subject = BuildReplySubject(originalSubject);

            try
            {
                await SendGraphEmailAsync(subject, html, request.ApproverEmail);
                _logger.LogInformation(
                    "Confirmation email sent via Graph for RequestId {RequestId} to {Approver} ({Status})",
                    request.RequestId,
                    request.ApproverEmail,
                    statusText);
            }
            catch (Exception ex)
            {
                _logger.LogWarning("Microsoft Graph API call failed. Falling back to SMTP sending. Error: {Message}", ex.Message);
                await SendSmtpEmailAsync(subject, html, request.ApproverEmail);
                _logger.LogInformation(
                    "Confirmation email sent via SMTP (Fallback) for RequestId {RequestId} to {Approver} ({Status})",
                    request.RequestId,
                    request.ApproverEmail,
                    statusText);
            }
        }

        private static string BuildApprovalRequestSubject(PurchaseRequest request) =>
            $"Approval Needed: PO {request.PurchaseOrderNumber} — {request.VendorName} ({request.Currency} {request.Amount:N2})";

        private static string BuildReplySubject(string originalSubject)
        {
            var trimmed = originalSubject.Trim();

            return trimmed.StartsWith("Re:", StringComparison.OrdinalIgnoreCase)
                ? trimmed
                : $"Re: {trimmed}";
        }

        private async Task SendGraphEmailAsync(string subject, string htmlContent, string recipientEmail)
        {
            var tenantId = _config["AzureAd:TenantId"];
            var clientId = _config["AzureAd:ClientId"];
            var clientSecret = _config["AzureAd:ClientSecret"];
            var senderEmail = _config["AzureAd:SenderEmail"] ?? _config["Smtp:Username"]!;

            var credential = new ClientSecretCredential(tenantId, clientId, clientSecret);
            var graphClient = new GraphServiceClient(credential);

            var message = new Message
            {
                Subject = subject,
                Body = new ItemBody
                {
                    ContentType = BodyType.Html,
                    Content = htmlContent
                },
                ToRecipients = new List<Recipient>
                {
                    new Recipient
                    {
                        EmailAddress = new EmailAddress
                        {
                            Address = recipientEmail
                        }
                    }
                }
            };

            var requestBody = new SendMailPostRequestBody
            {
                Message = message,
                SaveToSentItems = true
            };

            await graphClient.Users[senderEmail].SendMail.PostAsync(requestBody);
        }

        private async Task SendSmtpEmailAsync(string subject, string htmlContent, string recipientEmail)
        {
            using var client = new SmtpClient();

            var host = _config["Smtp:Host"];
            var port = int.Parse(_config["Smtp:Port"] ?? "587");
            var useSsl = bool.Parse(_config["Smtp:UseStartTls"] ?? "true");

            await client.ConnectAsync(
                host,
                port,
                useSsl ? SecureSocketOptions.StartTls : SecureSocketOptions.Auto);

            await client.AuthenticateAsync(
                _config["Smtp:Username"],
                _config["Smtp:Password"]);

            var message = new MimeMessage();
            message.From.Add(MailboxAddress.Parse(_config["Smtp:FromAddress"]!));
            message.To.Add(MailboxAddress.Parse(recipientEmail));
            message.Subject = subject;
            message.Body = new TextPart(MimeKit.Text.TextFormat.Html) { Text = htmlContent };

            await client.SendAsync(message);
            await client.DisconnectAsync(true);
        }
    }
}

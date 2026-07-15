using MailKit.Net.Smtp;
using MailKit.Security;
using MimeKit;
using MimeKit.Utils;
using P2PApprovalSystem.Models;

namespace P2PApprovalSystem.Services
{
    public class EmailService : IEmailService
    {
        private readonly IConfiguration _config;
        private readonly ILogger<EmailService> _logger;
        private readonly string _requestTemplatePath;
        private readonly string _confirmationTemplatePath;

        public EmailService(IConfiguration config, ILogger<EmailService> logger)
        {
            _config = config;
            _logger = logger;
            _requestTemplatePath = Path.Combine(AppContext.BaseDirectory, "Templates", "ApprovalEmailTemplate.html");
            _confirmationTemplatePath = Path.Combine(AppContext.BaseDirectory, "Templates", "ApprovalConfirmationEmailTemplate.html");
        }

        public async Task<(string MessageId, string Subject)> SendApprovalRequestEmailAsync(PurchaseRequest request)
        {
            Console.WriteLine("========== EMAIL SERVICE ==========");

            var baseUrl = _config["AppSettings:BaseUrl"]!.TrimEnd('/');

            var approveUrl =
                $"{baseUrl}/Approval/Review?requestId={request.RequestId}&decision=Approve";

            var rejectUrl =
                $"{baseUrl}/Approval/Review?requestId={request.RequestId}&decision=Reject";

            Console.WriteLine("Approve URL:");
            Console.WriteLine(approveUrl);

            Console.WriteLine("Reject URL:");
            Console.WriteLine(rejectUrl);

            Console.WriteLine("Template Path:");
            Console.WriteLine(_requestTemplatePath);

            Console.WriteLine("Template Exists:");
            Console.WriteLine(File.Exists(_requestTemplatePath));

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
                .Replace("{{ApproverEmail}}", request.ApproverEmail)
                .Replace("{{ApproveUrl}}", approveUrl)
                .Replace("{{RejectUrl}}", rejectUrl);

            var fromAddress = MailboxAddress.Parse(_config["Smtp:FromAddress"]!);
            var subject = BuildApprovalRequestSubject(request);

            var message = new MimeMessage();

            message.From.Add(fromAddress);
            message.To.Add(MailboxAddress.Parse(request.ApproverEmail));
            message.Subject = subject;
            message.MessageId = MimeUtils.GenerateMessageId("p2papproval-system.local");
            message.Body = new TextPart(MimeKit.Text.TextFormat.Html) { Text = html };

            await SendMessageAsync(message, request.ApproverEmail);

            _logger.LogInformation(
                "Approval email sent for RequestId {RequestId} to {Approver}",
                request.RequestId,
                request.ApproverEmail);

            return (message.MessageId, subject);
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

            var fromAddress = MailboxAddress.Parse(_config["Smtp:FromAddress"]!);
            var originalSubject = string.IsNullOrWhiteSpace(request.ApprovalEmailSubject)
                ? BuildApprovalRequestSubject(request)
                : request.ApprovalEmailSubject;

            var message = new MimeMessage();

            message.From.Add(fromAddress);
            message.To.Add(MailboxAddress.Parse(request.ApproverEmail));
            message.Subject = BuildReplySubject(originalSubject);
            message.MessageId = MimeUtils.GenerateMessageId("p2papproval-system.local");
            message.Body = new TextPart(MimeKit.Text.TextFormat.Html) { Text = html };

            if (!string.IsNullOrWhiteSpace(request.ApprovalEmailMessageId))
            {
                message.InReplyTo = request.ApprovalEmailMessageId;
                message.References.Add(request.ApprovalEmailMessageId);
            }

            await SendMessageAsync(message, request.ApproverEmail);

            _logger.LogInformation(
                "Confirmation email sent in thread for RequestId {RequestId} to {Approver} ({Status})",
                request.RequestId,
                request.ApproverEmail,
                statusText);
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

        private async Task SendMessageAsync(MimeMessage message, string recipientEmail)
        {
            using var client = new SmtpClient();

            var host = _config["Smtp:Host"];
            var port = int.Parse(_config["Smtp:Port"] ?? "587");
            var useSsl = bool.Parse(_config["Smtp:UseStartTls"] ?? "true");

            Console.WriteLine("SMTP HOST : " + host);
            Console.WriteLine("SMTP PORT : " + port);
            Console.WriteLine("SMTP USER : " + _config["Smtp:Username"]);
            Console.WriteLine("MAIL TO   : " + recipientEmail);
            Console.WriteLine("SUBJECT   : " + message.Subject);
            Console.WriteLine("MESSAGE-ID: " + message.MessageId);
            Console.WriteLine("IN-REPLY  : " + message.InReplyTo);

            try
            {
                Console.WriteLine("Connecting SMTP...");
                await client.ConnectAsync(
                    host,
                    port,
                    useSsl
                        ? SecureSocketOptions.StartTls
                        : SecureSocketOptions.Auto);

                Console.WriteLine("Connected.");

                Console.WriteLine("Authenticating...");
                await client.AuthenticateAsync(
                    _config["Smtp:Username"],
                    _config["Smtp:Password"]);

                Console.WriteLine("Authenticated.");

                Console.WriteLine("Sending Email...");
                await client.SendAsync(message);

                Console.WriteLine("Email Sent.");

                await client.DisconnectAsync(true);

                Console.WriteLine("SMTP Disconnected.");
            }
            catch (Exception ex)
            {
                Console.WriteLine("SMTP ERROR");
                Console.WriteLine(ex.ToString());

                throw;
            }
        }
    }
}

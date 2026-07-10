using MailKit.Net.Smtp;
using MailKit.Security;
using MimeKit;
using P2PApprovalSystem.Models;

namespace P2PApprovalSystem.Services
{
    public class EmailService : IEmailService
    {
        private readonly IConfiguration _config;
        private readonly ILogger<EmailService> _logger;
        private readonly string _templatePath;

        public EmailService(IConfiguration config, ILogger<EmailService> logger)
        {
            _config = config;
            _logger = logger;
            _templatePath = Path.Combine(AppContext.BaseDirectory, "Templates", "ApprovalEmailTemplate.html");
        }

        public async Task SendApprovalRequestEmailAsync(PurchaseRequest request)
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
            Console.WriteLine(_templatePath);

            Console.WriteLine("Template Exists:");
            Console.WriteLine(File.Exists(_templatePath));

            var html = await File.ReadAllTextAsync(_templatePath);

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

            var message = new MimeMessage();

            message.From.Add(
                MailboxAddress.Parse(_config["Smtp:FromAddress"]));

            message.To.Add(
                MailboxAddress.Parse(request.ApproverEmail));

            message.Subject =
                $"Approval Needed: PO {request.PurchaseOrderNumber} — {request.VendorName} ({request.Currency} {request.Amount:N2})";

            message.Body =
                new TextPart(MimeKit.Text.TextFormat.Html)
                {
                    Text = html
                };

            using var client = new SmtpClient();

            var host = _config["Smtp:Host"];
            var port = int.Parse(_config["Smtp:Port"] ?? "587");
            var useSsl = bool.Parse(_config["Smtp:UseStartTls"] ?? "true");

            Console.WriteLine("SMTP HOST : " + host);
            Console.WriteLine("SMTP PORT : " + port);
            Console.WriteLine("SMTP USER : " + _config["Smtp:Username"]);
            Console.WriteLine("MAIL TO   : " + request.ApproverEmail);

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

            _logger.LogInformation(
                "Approval email sent for RequestId {RequestId} to {Approver}",
                request.RequestId,
                request.ApproverEmail);
        }
    }
}

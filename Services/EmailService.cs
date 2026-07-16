using Microsoft.Graph;
using Azure.Identity;
using Microsoft.Graph.Models;
using P2PApprovalSystem.Models;

namespace P2PApprovalSystem.Services
{
    public class EmailService : IEmailService
    {
        private readonly IConfiguration _config;
        private readonly ILogger<EmailService> _logger;
        private readonly string _teamsCardTemplatePath;

        public EmailService(IConfiguration config, ILogger<EmailService> logger)
        {
            _config = config;
            _logger = logger;
            _teamsCardTemplatePath = Path.Combine(AppContext.BaseDirectory, "Templates", "TeamsApprovalAdaptiveCardTemplate.json");
        }

        public async Task<(string MessageId, string Subject)> SendApprovalRequestEmailAsync(PurchaseRequest request)
        {
            Console.WriteLine("========== TEAMS DELIVERY (GRAPH) ==========");

            var baseUrl = _config["AppSettings:BaseUrl"]!.TrimEnd('/');

            // Load and build Teams Adaptive Card JSON
            var cardJson = await File.ReadAllTextAsync(_teamsCardTemplatePath);
            cardJson = cardJson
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

            var tenantId = _config["AzureAd:TenantId"];
            var clientId = _config["AzureAd:ClientId"];
            var clientSecret = _config["AzureAd:ClientSecret"];

            var credential = new ClientSecretCredential(tenantId, clientId, clientSecret);
            var graphClient = new GraphServiceClient(credential);

            var chatMessage = new ChatMessage
            {
                Body = new ItemBody
                {
                    ContentType = BodyType.Html,
                    Content = "<attachment id=\"1\"></attachment>"
                },
                Attachments = new List<ChatMessageAttachment>
                {
                    new ChatMessageAttachment
                    {
                        Id = "1",
                        ContentType = "application/vnd.microsoft.card.adaptive",
                        Content = cardJson
                    }
                }
            };

            var teamId = _config["Teams:TeamId"];
            var channelId = _config["Teams:ChannelId"];
            var chatId = _config["Teams:ChatId"];

            string messageId = "";
            if (!string.IsNullOrEmpty(chatId) && chatId != "YOUR_TEAMS_CHAT_ID")
            {
                _logger.LogInformation("Sending Teams Adaptive Card to Chat {ChatId}", chatId);
                var result = await graphClient.Chats[chatId].Messages.PostAsync(chatMessage);
                messageId = result?.Id ?? string.Empty;
            }
            else
            {
                _logger.LogInformation("Sending Teams Adaptive Card to Channel {ChannelId} in Team {TeamId}", channelId, teamId);
                var result = await graphClient.Teams[teamId].Channels[channelId].Messages.PostAsync(chatMessage);
                messageId = result?.Id ?? string.Empty;
            }

            var subject = $"Purchase Request {request.RequestId}";
            return (messageId, subject);
        }

        public Task SendApprovalConfirmationEmailAsync(PurchaseRequest request)
        {
            _logger.LogInformation("Confirmation received for RequestId {RequestId}. Adaptive Card will be refreshed inline.", request.RequestId);
            return Task.CompletedTask;
        }
    }
}

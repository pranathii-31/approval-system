using Microsoft.Bot.Builder;
using Microsoft.Bot.Builder.Teams;
using Microsoft.Bot.Schema;
using Microsoft.EntityFrameworkCore;
using Azure.Identity;
using Microsoft.Graph;
using P2PApprovalSystem.Data;
using P2PApprovalSystem.Helpers;
using P2PApprovalSystem.Models;
using System.Text.Json;
using P2PApprovalSystem.Services;

namespace P2PApprovalSystem.Bots
{
    public class TeamsApprovalBot : TeamsActivityHandler
    {
        private readonly IApprovalService _approvalService;
        private readonly IConfiguration _config;
        private readonly ILogger<TeamsApprovalBot> _logger;

        public TeamsApprovalBot(IApprovalService approvalService, IConfiguration config, ILogger<TeamsApprovalBot> logger)
        {
            _approvalService = approvalService;
            _config = config;
            _logger = logger;
        }

        protected override async Task<AdaptiveCardInvokeResponse> OnAdaptiveCardInvokeAsync(
            ITurnContext<IInvokeActivity> turnContext,
            AdaptiveCardInvokeValue invokeValue,
            CancellationToken cancellationToken)
        {
            _logger.LogInformation("Teams Bot OnAdaptiveCardInvokeAsync called. Verb={Verb}", invokeValue.Action.Verb);

            var decision = invokeValue.Action.Verb;
            var dataJson = JsonSerializer.Serialize(invokeValue.Action.Data);
            _logger.LogInformation("Action Data: {Data}", dataJson);

            // Extract values
            string requestId = string.Empty;
            if (invokeValue.Action.Data is JsonElement jsonElem)
            {
                if (jsonElem.TryGetProperty("requestId", out var reqIdProp))
                {
                    requestId = reqIdProp.GetString() ?? string.Empty;
                }
            }
            else if (invokeValue.Action.Data is Dictionary<string, object> dict)
            {
                if (dict.TryGetValue("requestId", out var reqIdVal))
                {
                    requestId = reqIdVal?.ToString() ?? string.Empty;
                }
            }

            string remarks = string.Empty;
            if (invokeValue.Action.Data is JsonElement jsonElem2)
            {
                if (jsonElem2.TryGetProperty("remarks", out var remProp))
                {
                    remarks = remProp.GetString() ?? string.Empty;
                }
            }
            else if (invokeValue.Action.Data is Dictionary<string, object> dict2)
            {
                if (dict2.TryGetValue("remarks", out var remVal))
                {
                    remarks = remVal?.ToString() ?? string.Empty;
                }
            }

            // Resolve User via Entra ID AadObjectId from Graph Client
            string signedInEmail = string.Empty;
            string signedInName = turnContext.Activity.From.Name;
            var aadObjectId = turnContext.Activity.From.AadObjectId;

            if (!string.IsNullOrEmpty(aadObjectId))
            {
                try
                {
                    var tenantId = _config["AzureAd:TenantId"];
                    var clientId = _config["AzureAd:ClientId"];
                    var clientSecret = _config["AzureAd:ClientSecret"];
                    var credential = new ClientSecretCredential(tenantId, clientId, clientSecret);
                    var graphClient = new GraphServiceClient(credential);

                    var user = await graphClient.Users[aadObjectId].GetAsync(cancellationToken: cancellationToken);
                    signedInEmail = user?.Mail ?? user?.UserPrincipalName ?? string.Empty;
                    signedInName = user?.DisplayName ?? turnContext.Activity.From.Name;
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Failed to resolve Teams user email from AadObjectId={AadObjectId}", aadObjectId);
                }
            }

            if (string.IsNullOrWhiteSpace(signedInEmail))
            {
                return CreateErrorResponse("UNAUTHORIZED", "Attention", "attention", "Unable to identify user profile in Entra ID.");
            }

            var result = await _approvalService.ProcessActionAsync(requestId, decision, remarks, signedInEmail, signedInName, "TeamsBot");

            if (result.PurchaseRequest == null)
            {
                return CreateErrorResponse("ERROR", "Attention", "attention", result.Message);
            }

            var request = result.PurchaseRequest;

            if (result.IsUnauthorized)
            {
                return CreateResponse(request, "UNAUTHORIZED", "Attention", "attention", result.Message);
            }

            if (result.IsAlreadyProcessed)
            {
                var statusStr = request.Status == RequestStatus.Approved ? "APPROVED" : "REJECTED";
                var statusClr = request.Status == RequestStatus.Approved ? "Good" : "Attention";
                var statusStl = request.Status == RequestStatus.Approved ? "good" : "attention";
                return CreateResponse(request, statusStr, statusClr, statusStl, request.Remarks ?? string.Empty);
            }

            if (result.RemarksMandatory)
            {
                return CreateResponse(request, "PENDING", "Warning", "warning", result.Message);
            }

            if (!result.Success)
            {
                return CreateErrorResponse("ERROR", "Attention", "attention", result.Message);
            }

            var finalStatusStr = request.Status == RequestStatus.Approved ? "APPROVED" : "REJECTED";
            var finalStatusClr = request.Status == RequestStatus.Approved ? "Good" : "Attention";
            var finalStatusStl = request.Status == RequestStatus.Approved ? "good" : "attention";

            return CreateResponse(request, finalStatusStr, finalStatusClr, finalStatusStl, remarks);
        }

        private AdaptiveCardInvokeResponse CreateResponse(PurchaseRequest request, string statusText, string statusColor, string statusStyle, string remarks)
        {
            var templatePath = Path.Combine(AppContext.BaseDirectory, "Templates", "TeamsApprovalStatusAdaptiveCardTemplate.json");
            var cardJson = System.IO.File.ReadAllText(templatePath);

            cardJson = cardJson
                .Replace("{{StatusText}}", statusText)
                .Replace("{{StatusColor}}", statusColor)
                .Replace("{{StatusStyle}}", statusStyle)
                .Replace("{{RequestId}}", request.RequestId)
                .Replace("{{VendorName}}", request.VendorName)
                .Replace("{{InvoiceNumber}}", request.InvoiceNumber)
                .Replace("{{PurchaseOrderNumber}}", request.PurchaseOrderNumber)
                .Replace("{{Amount}}", request.Amount.ToString("N2"))
                .Replace("{{Currency}}", request.Currency)
                .Replace("{{Department}}", request.Department)
                .Replace("{{RequesterName}}", request.RequesterName)
                .Replace("{{ActionByEmail}}", request.ActionByEmail ?? "Unknown")
                .Replace("{{ActionDate}}", request.ActionDate?.ToString("dd-MMM-yyyy HH:mm") ?? DateTime.UtcNow.ToString("dd-MMM-yyyy HH:mm"))
                .Replace("{{Remarks}}", remarks);

            var cardObj = JsonSerializer.Deserialize<object>(cardJson);

            return new AdaptiveCardInvokeResponse
            {
                StatusCode = 200,
                Type = "application/vnd.microsoft.card.adaptive",
                Value = new { card = cardObj }
            };
        }

        private AdaptiveCardInvokeResponse CreateErrorResponse(string statusText, string statusColor, string statusStyle, string errorMessage)
        {
            var cardObj = new
            {
                type = "AdaptiveCard",
                version = "1.5",
                body = new[]
                {
                    new
                    {
                        type = "Container",
                        style = statusStyle,
                        bleed = true,
                        items = new[]
                        {
                            new
                            {
                                type = "TextBlock",
                                text = errorMessage,
                                weight = "Bolder",
                                color = statusColor,
                                size = "Medium"
                            }
                        }
                    }
                }
            };

            return new AdaptiveCardInvokeResponse
            {
                StatusCode = 200,
                Type = "application/vnd.microsoft.card.adaptive",
                Value = new { card = cardObj }
            };
        }
    }
}

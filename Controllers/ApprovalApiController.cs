using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using P2PApprovalSystem.Data;
using P2PApprovalSystem.Helpers;
using P2PApprovalSystem.Models;
using P2PApprovalSystem.Services;
using System.Security.Claims;

namespace P2PApprovalSystem.Controllers
{
    [Authorize(AuthenticationSchemes = $"{CookieAuthenticationDefaults.AuthenticationScheme},{JwtBearerDefaults.AuthenticationScheme}")]
    [ApiController]
    [Route("api/approval")]
    public class ApprovalApiController : ControllerBase
    {
        private readonly IApprovalService _approvalService;
        private readonly IConfiguration _config;

        public ApprovalApiController(IApprovalService approvalService, IConfiguration config)
        {
            _approvalService = approvalService;
            _config = config;
        }

        [HttpPost("action")]
        public async Task<IActionResult> Action([FromBody] ApprovalRequestDto dto)
        {
            Console.WriteLine("========== API ==========");
            Console.WriteLine($"Decision : {dto.Decision}");
            Console.WriteLine($"Request  : {dto.RequestId}");

            var signedInEmail = ApproverIdentity.ResolveSignedInEmail(User);
            var signedInName = User.FindFirstValue(ClaimTypes.Name) ?? signedInEmail ?? "Unknown";
            var ip = HttpContext.Connection.RemoteIpAddress?.ToString() ?? "Unknown";

            Console.WriteLine($"Logged In : {signedInEmail}");

            var isOutlook = User.Identity?.AuthenticationType == JwtBearerDefaults.AuthenticationScheme ||
                            (Request.Headers.TryGetValue("Authorization", out var authHeader) &&
                             authHeader.ToString().StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase));

            if (string.IsNullOrWhiteSpace(signedInEmail))
            {
                if (isOutlook)
                {
                    Response.Headers.Append("CARD-ACTION-STATUS", "Unable to identify signed in user.");
                }
                return Unauthorized(new
                {
                    success = false,
                    message = "Unable to identify signed in user."
                });
            }

            var result = await _approvalService.ProcessActionAsync(dto.RequestId, dto.Decision, dto.Remarks, signedInEmail, signedInName, ip);

            if (result.PurchaseRequest == null)
            {
                if (isOutlook)
                {
                    Response.Headers.Append("CARD-ACTION-STATUS", result.Message);
                }
                if (result.IsNotFound)
                {
                    return NotFound(new { success = false, message = result.Message });
                }
                return BadRequest(new { success = false, message = result.Message });
            }

            var request = result.PurchaseRequest;

            if (result.IsUnauthorized)
            {
                if (isOutlook)
                {
                    Response.Headers.Append("CARD-ACTION-STATUS", "You are not authorized to process this request.");
                    return ReturnAdaptiveCard(request, "UNAUTHORIZED", "Attention", "attention", $"Unauthorized user attempted to {dto.Decision} this request.");
                }
                return Ok(new
                {
                    success = false,
                    unauthorized = true,
                    redirect = "/Approval/Denied"
                });
            }

            if (result.IsAlreadyProcessed)
            {
                if (isOutlook)
                {
                    var statusStr = request.Status == RequestStatus.Approved ? "APPROVED" : "REJECTED";
                    var statusClr = request.Status == RequestStatus.Approved ? "Good" : "Attention";
                    var statusStl = request.Status == RequestStatus.Approved ? "good" : "attention";
                    Response.Headers.Append("CARD-ACTION-STATUS", $"Request is already processed ({statusStr.ToLower()}).");
                    return ReturnAdaptiveCard(request, statusStr, statusClr, statusStl, request.Remarks ?? string.Empty);
                }
                return Ok(new
                {
                    success = true,
                    alreadyProcessed = true,
                    redirect = $"/Approval/Confirmation?requestId={request.RequestId}"
                });
            }

            if (result.RemarksMandatory)
            {
                if (isOutlook)
                {
                    Response.Headers.Append("CARD-ACTION-STATUS", "Remarks are mandatory for rejection.");
                }
                return BadRequest(new
                {
                    success = false,
                    message = "Remarks are mandatory for rejection."
                });
            }

            if (!result.Success)
            {
                if (isOutlook)
                {
                    Response.Headers.Append("CARD-ACTION-STATUS", result.Message);
                }
                return BadRequest(new { success = false, message = result.Message });
            }

            Console.WriteLine("SUCCESS");

            if (isOutlook)
            {
                var statusStr = request.Status == RequestStatus.Approved ? "APPROVED" : "REJECTED";
                var statusClr = request.Status == RequestStatus.Approved ? "Good" : "Attention";
                var statusStl = request.Status == RequestStatus.Approved ? "good" : "attention";
                Response.Headers.Append("CARD-ACTION-STATUS", $"Request {statusStr.ToLower()} successfully.");
                return ReturnAdaptiveCard(request, statusStr, statusClr, statusStl, request.Remarks ?? string.Empty);
            }

            return Ok(new
            {
                success = true,
                redirect = $"/Approval/Confirmation?requestId={request.RequestId}"
            });
        }

        private IActionResult ReturnAdaptiveCard(PurchaseRequest request, string statusText, string statusColor, string statusStyle, string remarks)
        {
            var originatorId = _config["AzureAd:OriginatorId"] ?? string.Empty;
            var templatePath = Path.Combine(AppContext.BaseDirectory, "Templates", "ApprovalStatusAdaptiveCardTemplate.json");

            if (!System.IO.File.Exists(templatePath))
            {
                return BadRequest("Adaptive Card template not found.");
            }

            var cardJson = System.IO.File.ReadAllText(templatePath);
            cardJson = cardJson
                .Replace("{{OriginatorId}}", originatorId)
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
                .Replace("{{ActionByEmail}}", request.ActionByEmail ?? ApproverIdentity.ResolveSignedInEmail(User) ?? "Unknown")
                .Replace("{{ActionDate}}", request.ActionDate?.ToString("dd-MMM-yyyy HH:mm") ?? DateTime.UtcNow.ToString("dd-MMM-yyyy HH:mm"))
                .Replace("{{Remarks}}", remarks);

            Response.Headers.Append("CARD-UPDATE-IN-BODY", "true");
            return Content(cardJson, "application/json");
        }
    }
}
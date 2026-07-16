using Microsoft.EntityFrameworkCore;
using P2PApprovalSystem.Data;
using P2PApprovalSystem.Helpers;
using P2PApprovalSystem.Models;

namespace P2PApprovalSystem.Services
{
    public class ApprovalService : IApprovalService
    {
        private readonly AppDbContext _db;
        private readonly IEmailService _emailService;
        private readonly ILogger<ApprovalService> _logger;

        public ApprovalService(AppDbContext db, IEmailService emailService, ILogger<ApprovalService> logger)
        {
            _db = db;
            _emailService = emailService;
            _logger = logger;
        }

        public async Task<ApprovalResult> ProcessActionAsync(string requestId, string decision, string? remarks, string signedInEmail, string signedInName, string ipAddress)
        {
            _logger.LogInformation("Processing approval action for RequestId={RequestId}, Decision={Decision}", requestId, decision);

            if (decision != "Approve" && decision != "Reject")
            {
                return new ApprovalResult { Message = "Invalid action." };
            }

            var request = await _db.PurchaseRequests
                .FirstOrDefaultAsync(x => x.RequestId == requestId);

            if (request == null)
            {
                return new ApprovalResult { IsNotFound = true, Message = "Purchase request not found." };
            }

            // Authorization check
            if (!ApproverIdentity.EmailsMatch(request.ApproverEmail, signedInEmail))
            {
                _db.ApprovalHistories.Add(new ApprovalHistory
                {
                    RequestId = request.RequestId,
                    Action = HistoryAction.InvalidAttempt,
                    ActionByEmail = signedInEmail,
                    ActionByName = signedInName,
                    IpAddress = ipAddress,
                    Remarks = $"Unauthorized user attempted to {decision} this request."
                });
                await _db.SaveChangesAsync();

                return new ApprovalResult
                {
                    IsUnauthorized = true,
                    Message = $"Unauthorized user attempted to {decision} this request.",
                    PurchaseRequest = request
                };
            }

            // Already processed check
            if (request.Status != RequestStatus.Pending)
            {
                return new ApprovalResult
                {
                    Success = true,
                    IsAlreadyProcessed = true,
                    Message = $"Request is already processed ({request.Status.ToString().ToLower()}).",
                    PurchaseRequest = request
                };
            }

            // Mandatory remarks check
            if (decision == "Reject" && string.IsNullOrWhiteSpace(remarks))
            {
                return new ApprovalResult
                {
                    RemarksMandatory = true,
                    Message = "Remarks are mandatory for rejection.",
                    PurchaseRequest = request
                };
            }

            // Update database request state
            request.Status = decision == "Approve" ? RequestStatus.Approved : RequestStatus.Rejected;
            request.ActionDate = DateTime.UtcNow;
            request.ActionByEmail = signedInEmail;
            request.Remarks = remarks;
            request.UpdatedAt = DateTime.UtcNow;

            _db.ApprovalHistories.Add(new ApprovalHistory
            {
                RequestId = request.RequestId,
                Action = decision == "Approve" ? HistoryAction.Approved : HistoryAction.Rejected,
                ActionByEmail = signedInEmail,
                ActionByName = signedInName,
                IpAddress = ipAddress,
                Remarks = string.IsNullOrWhiteSpace(remarks)
                    ? $"Request {decision.ToLower()}d."
                    : remarks
            });

            await _db.SaveChangesAsync();

            // Trigger notification service
            try
            {
                await _emailService.SendApprovalConfirmationEmailAsync(request);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to send confirmation message/notification.");
            }

            return new ApprovalResult
            {
                Success = true,
                Message = $"Request {decision.ToLower()}d successfully.",
                PurchaseRequest = request
            };
        }
    }
}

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
    [Authorize]
    [ApiController]
    [Route("api/approval")]
    public class ApprovalApiController : ControllerBase
    {
        private readonly AppDbContext _db;
        private readonly IEmailService _emailService;

        public ApprovalApiController(AppDbContext db, IEmailService emailService)
        {
            _db = db;
            _emailService = emailService;
        }

        [HttpPost("action")]
        public async Task<IActionResult> Action([FromBody] ApprovalRequestDto dto)
        {
            Console.WriteLine("========== API ==========");
            Console.WriteLine($"Decision : {dto.Decision}");
            Console.WriteLine($"Request  : {dto.RequestId}");

            var signedInEmail = ApproverIdentity.ResolveSignedInEmail(User);

            var signedInName =
                User.FindFirstValue(ClaimTypes.Name) ?? signedInEmail;

            var ip =
                HttpContext.Connection.RemoteIpAddress?.ToString();

            Console.WriteLine($"Logged In : {signedInEmail}");

            if (string.IsNullOrWhiteSpace(signedInEmail))
            {
                return Unauthorized(new
                {
                    success = false,
                    message = "Unable to identify signed in user."
                });
            }

            if (dto.Decision != "Approve" && dto.Decision != "Reject")
            {
                return BadRequest(new
                {
                    success = false,
                    message = "Invalid action."
                });
            }

            var request = await _db.PurchaseRequests
                .FirstOrDefaultAsync(x => x.RequestId == dto.RequestId);

            if (request == null)
            {
                return NotFound(new
                {
                    success = false,
                    message = "Purchase request not found."
                });
            }

            Console.WriteLine($"Approver  : {request.ApproverEmail}");
            Console.WriteLine($"emailMatch: {ApproverIdentity.EmailsMatch(request.ApproverEmail, signedInEmail)}");

            //---------------------------------------------------
            // AUTHORIZATION
            //---------------------------------------------------

            if (!ApproverIdentity.EmailsMatch(request.ApproverEmail, signedInEmail))
            {
                Console.WriteLine("UNAUTHORIZED USER");

                _db.ApprovalHistories.Add(new ApprovalHistory
                {
                    RequestId = request.RequestId,
                    Action = HistoryAction.InvalidAttempt,
                    ActionByEmail = signedInEmail,
                    ActionByName = signedInName,
                    IpAddress = ip,
                    Remarks = $"Unauthorized user attempted to {dto.Decision} this request."
                });

                await _db.SaveChangesAsync();

                return Ok(new
                {
                    success = false,
                    unauthorized = true,
                    redirect = "/Approval/Denied"
                });
            }

            //---------------------------------------------------
            // ALREADY PROCESSED
            //---------------------------------------------------

            if (request.Status != RequestStatus.Pending)
            {
                return Ok(new
                {
                    success = true,
                    alreadyProcessed = true,
                    redirect = $"/Approval/Confirmation?requestId={request.RequestId}"
                });
            }

            //---------------------------------------------------
            // REJECT NEEDS REMARKS
            //---------------------------------------------------

            if (dto.Decision == "Reject" &&
                string.IsNullOrWhiteSpace(dto.Remarks))
            {
                return BadRequest(new
                {
                    success = false,
                    message = "Remarks are mandatory for rejection."
                });
            }

            //---------------------------------------------------
            // UPDATE REQUEST
            //---------------------------------------------------

            request.Status =
                dto.Decision == "Approve"
                ? RequestStatus.Approved
                : RequestStatus.Rejected;

            request.ActionDate = DateTime.UtcNow;
            request.ActionByEmail = signedInEmail;
            request.Remarks = dto.Remarks;
            request.UpdatedAt = DateTime.UtcNow;

            //---------------------------------------------------
            // HISTORY
            //---------------------------------------------------

            _db.ApprovalHistories.Add(new ApprovalHistory
            {
                RequestId = request.RequestId,
                Action = dto.Decision == "Approve"
                    ? HistoryAction.Approved
                    : HistoryAction.Rejected,
                ActionByEmail = signedInEmail,
                ActionByName = signedInName,
                IpAddress = ip,
                Remarks = string.IsNullOrWhiteSpace(dto.Remarks)
                    ? $"Request {dto.Decision.ToLower()}d via email."
                    : dto.Remarks
            });

            await _db.SaveChangesAsync();

            try
            {
                await _emailService.SendApprovalConfirmationEmailAsync(request);
            }
            catch (Exception ex)
            {
                Console.WriteLine("CONFIRMATION EMAIL ERROR");
                Console.WriteLine(ex.ToString());
            }

            Console.WriteLine("SUCCESS");

            return Ok(new
            {
                success = true,
                redirect = $"/Approval/Confirmation?requestId={request.RequestId}"
            });
        }
    }
}
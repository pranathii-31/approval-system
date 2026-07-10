using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using P2PApprovalSystem.Data;
using P2PApprovalSystem.Helpers;
using P2PApprovalSystem.Models;
using System.Security.Claims;

namespace P2PApprovalSystem.Controllers
{
    [Authorize]
    public class ApprovalController : Controller
    {
        private readonly AppDbContext _db;
        private readonly ILogger<ApprovalController> _logger;

        public ApprovalController(AppDbContext db, ILogger<ApprovalController> logger)
        {
            _db = db;
            _logger = logger;
        }

        /// <summary>
        /// Returns every claim and Review() decision input as JSON.
        /// Hit: /Approval/Diagnostics?requestId={id}&amp;decision=Approve
        /// </summary>
        [HttpGet]
        public async Task<IActionResult> Diagnostics(string requestId, string decision)
        {
            var request = string.IsNullOrEmpty(requestId)
                ? null
                : await _db.PurchaseRequests.FirstOrDefaultAsync(r => r.RequestId == requestId);

            var signedInEmail = ResolveSignedInEmail();
            var signedInName = User.FindFirstValue(ClaimTypes.Name) ?? signedInEmail;

            var emailMatch = request != null
                && ApproverIdentity.EmailsMatch(request.ApproverEmail, signedInEmail);

            string predictedOutcome;
            if (decision != "Approve" && decision != "Reject")
                predictedOutcome = "BadRequest — invalid decision parameter";
            else if (request == null)
                predictedOutcome = "NotFound — requestId not in database";
            else if (string.IsNullOrWhiteSpace(signedInEmail))
                predictedOutcome = "Denied — no email/UPN claim on signed-in user";
            else if (!emailMatch)
                predictedOutcome = "Denied — signed-in email does not match ApproverEmail";
            else if (request.Status != RequestStatus.Pending)
                predictedOutcome = $"Confirmation — request already {request.Status}";
            else
                predictedOutcome = "Review — would render Review.cshtml";

            return Json(new
            {
                predictedOutcome,
                queryParams = new { requestId, decision },
                signedInUser = new { email = signedInEmail, name = signedInName },
                request = request == null ? null : new
                {
                    request.RequestId,
                    request.ApproverEmail,
                    request.Status,
                    request.VendorName,
                    request.Amount
                },
                checks = new
                {
                    validDecision = decision == "Approve" || decision == "Reject",
                    requestFound = request != null,
                    hasSignedInEmail = !string.IsNullOrWhiteSpace(signedInEmail),
                    emailMatch,
                    isPending = request?.Status == RequestStatus.Pending
                },
                allClaims = User.Claims
                    .Select(c => new { c.Type, c.Value })
                    .OrderBy(c => c.Type)
                    .ToList()
            });
        }

        private string? ResolveSignedInEmail() =>
            ApproverIdentity.ResolveSignedInEmail(User);

        // =====================================================
        // TEST
        // =====================================================

        [AllowAnonymous]
        [HttpGet]
        public IActionResult Test()
        {
            return Content("Approval Controller is working");
        }

        // =====================================================
        // REVIEW PAGE
        // =====================================================

        [HttpGet]
        public async Task<IActionResult> Review(string requestId, string decision)
        {
            _logger.LogInformation(
                "Review() entered — requestId={RequestId}, decision={Decision}",
                requestId, decision);

            if (decision != "Approve" && decision != "Reject")
            {
                _logger.LogWarning("Review() exit: BadRequest — decision={Decision}", decision);
                return BadRequest("Invalid action.");
            }

            var request = await _db.PurchaseRequests
                .FirstOrDefaultAsync(r => r.RequestId == requestId);

            if (request == null)
            {
                _logger.LogWarning("Review() exit: NotFound — requestId={RequestId}", requestId);
                return NotFound("Purchase request not found.");
            }

            var signedInEmail = ResolveSignedInEmail();
            var signedInName = User.FindFirstValue(ClaimTypes.Name) ?? signedInEmail;

            _logger.LogInformation(
                "Review() identity — signedInEmail={SignedInEmail}, approverEmail={ApproverEmail}, status={Status}",
                signedInEmail ?? "(null)",
                request.ApproverEmail,
                request.Status);

            //----------------------------------------------------
            // AUTHORIZATION
            //----------------------------------------------------

            if (!ApproverIdentity.EmailsMatch(request.ApproverEmail, signedInEmail))
            {
                _logger.LogWarning(
                    "Review() exit: Denied — signedInEmail={SignedInEmail}, approverEmail={ApproverEmail}",
                    signedInEmail ?? "(null)",
                    request.ApproverEmail);

                _db.ApprovalHistories.Add(new ApprovalHistory
                {
                    RequestId = request.RequestId,
                    Action = HistoryAction.InvalidAttempt,
                    ActionByEmail = signedInEmail,
                    ActionByName = signedInName,
                    IpAddress = HttpContext.Connection.RemoteIpAddress?.ToString(),
                    Remarks = $"Unauthorized user attempted to {decision} this request."
                });

                await _db.SaveChangesAsync();

                TempData["SignedInEmail"] = signedInEmail;
                TempData["ApproverEmail"] = request.ApproverEmail;
                return RedirectToAction(nameof(Denied));
            }

            //----------------------------------------------------
            // ALREADY PROCESSED
            //----------------------------------------------------

            if (request.Status != RequestStatus.Pending)
            {
                _logger.LogInformation(
                    "Review() exit: Confirmation — request already {Status}",
                    request.Status);

                return RedirectToAction(nameof(Confirmation), new { requestId = request.RequestId });
            }

            ViewBag.Decision = decision;

            _logger.LogInformation("Review() exit: rendering Review.cshtml");
            return View("Review", request);
        }

        // =====================================================
        // CONFIRMATION PAGE
        // =====================================================

        [HttpGet]
        public async Task<IActionResult> Confirmation(string requestId)
        {
            var request = await _db.PurchaseRequests
                .FirstOrDefaultAsync(x => x.RequestId == requestId);

            if (request == null)
                return NotFound();

            ViewBag.Request = request;
            ViewBag.AlreadyProcessed = request.Status != RequestStatus.Pending;

            return View();
        }

        // =====================================================
        // ACCESS DENIED
        // =====================================================

        [AllowAnonymous]
        public IActionResult Denied()
        {
            return View();
        }
    }
}
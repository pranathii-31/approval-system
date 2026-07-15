using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using P2PApprovalSystem.Data;
using P2PApprovalSystem.Helpers;
using P2PApprovalSystem.Models;
using P2PApprovalSystem.Services;

namespace P2PApprovalSystem.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    public class PurchaseRequestController : ControllerBase
    {
        private readonly AppDbContext _db;
        private readonly IEmailService _emailService;

        public PurchaseRequestController(
            AppDbContext db,
            IEmailService emailService)
        {
            _db = db;
            _emailService = emailService;
        }

        public record CreateRequestDto(
            string VendorName,
            string InvoiceNumber,
            string PurchaseOrderNumber,
            decimal Amount,
            string Currency,
            string Department,
            string RequesterName,
            string RequesterEmail,
            string ApproverEmail);

        [HttpPost]
        public async Task<IActionResult> Create([FromBody] CreateRequestDto dto)
        {
            var request = new PurchaseRequest
            {
                RequestId = Guid.NewGuid().ToString(),
                VendorName = dto.VendorName,
                InvoiceNumber = dto.InvoiceNumber,
                PurchaseOrderNumber = dto.PurchaseOrderNumber,
                Amount = dto.Amount,
                Currency = dto.Currency,
                Department = dto.Department,
                RequesterName = dto.RequesterName,
                RequesterEmail = dto.RequesterEmail,
                ApproverEmail = ApproverIdentity.NormalizeEmail(dto.ApproverEmail),
                RequestDate = DateTime.UtcNow,
                Status = RequestStatus.Pending
            };

            _db.PurchaseRequests.Add(request);
            Console.WriteLine($"Status before save = {request.Status}");
            await _db.SaveChangesAsync();

            Console.WriteLine("==================================");
            Console.WriteLine("Purchase Request Saved");
            Console.WriteLine("Request ID : " + request.RequestId);
            Console.WriteLine("Sending email to : " + request.ApproverEmail);

            try
            {
                var (messageId, subject) = await _emailService.SendApprovalRequestEmailAsync(request);

                request.ApprovalEmailMessageId = messageId;
                request.ApprovalEmailSubject = subject;
                await _db.SaveChangesAsync();

                Console.WriteLine("Email sent successfully.");
            }
            catch (Exception ex)
            {
                Console.WriteLine("EMAIL ERROR");
                Console.WriteLine(ex.ToString());

                throw;
            }

            return Ok(new
            {
                request.RequestId,
                request.Status
            });
        }

        [HttpGet("{requestId}")]
        public async Task<IActionResult> Get(string requestId)
        {
            var req = await _db.PurchaseRequests
                .Include(r => r.History)
                .FirstOrDefaultAsync(r => r.RequestId == requestId);

            return req is null ? NotFound() : Ok(req);
        }
    }
}
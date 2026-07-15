using P2PApprovalSystem.Models;

namespace P2PApprovalSystem.Services
{
    public interface IEmailService
    {
        Task<(string MessageId, string Subject)> SendApprovalRequestEmailAsync(PurchaseRequest request);
        Task SendApprovalConfirmationEmailAsync(PurchaseRequest request);
    }
}

using P2PApprovalSystem.Models;

namespace P2PApprovalSystem.Services
{
    public interface IEmailService
    {
        Task SendApprovalRequestEmailAsync(PurchaseRequest request);
    }
}

using P2PApprovalSystem.Models;

namespace P2PApprovalSystem.Services
{
    public class ApprovalResult
    {
        public bool Success { get; set; }
        public bool IsUnauthorized { get; set; }
        public bool IsNotFound { get; set; }
        public bool IsAlreadyProcessed { get; set; }
        public bool RemarksMandatory { get; set; }
        public string Message { get; set; } = string.Empty;
        public PurchaseRequest? PurchaseRequest { get; set; }
    }

    public interface IApprovalService
    {
        Task<ApprovalResult> ProcessActionAsync(string requestId, string decision, string? remarks, string signedInEmail, string signedInName, string ipAddress);
    }
}

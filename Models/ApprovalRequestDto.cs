namespace P2PApprovalSystem.Models
{
    public class ApprovalRequestDto
    {
        public string RequestId { get; set; } = string.Empty;

        public string Decision { get; set; } = string.Empty;

        public string? Remarks { get; set; }
    }
}
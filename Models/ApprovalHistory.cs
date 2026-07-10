using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace P2PApprovalSystem.Models
{
    public enum HistoryAction
    {
        Approved,
        Rejected,
        LinkClicked,
        InvalidAttempt
    }

    [Table("ApprovalHistory")]
    public class ApprovalHistory
    {
        [Key]
        public long HistoryId { get; set; }

        [Required, MaxLength(36)]
        public string RequestId { get; set; } = string.Empty;

        public HistoryAction Action { get; set; }

        [MaxLength(255)]
        public string? ActionByEmail { get; set; }

        [MaxLength(150)]
        public string? ActionByName { get; set; }

        [MaxLength(64)]
        public string? IpAddress { get; set; }

        [MaxLength(500)]
        public string? Remarks { get; set; }

        public DateTime ActionDate { get; set; } = DateTime.UtcNow;

        [ForeignKey(nameof(RequestId))]
        public PurchaseRequest? PurchaseRequest { get; set; }
    }
}

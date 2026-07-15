using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace P2PApprovalSystem.Models
{
    public enum RequestStatus
    {
        Pending,
        Approved,
        Rejected
    }

    [Table("PurchaseRequests")]
    public class PurchaseRequest
    {
        [Key]
        [Column("RequestId")]
        public string RequestId { get; set; } = Guid.NewGuid().ToString();

        public string? Remarks { get; set; }

        [Required, MaxLength(200)]
        public string VendorName { get; set; } = string.Empty;

        [Required, MaxLength(100)]
        public string InvoiceNumber { get; set; } = string.Empty;

        [Required, MaxLength(100)]
        public string PurchaseOrderNumber { get; set; } = string.Empty;

        [Column(TypeName = "decimal(18,2)")]
        public decimal Amount { get; set; }

        [Required, MaxLength(10)]
        public string Currency { get; set; } = "INR";

        [Required, MaxLength(150)]
        public string Department { get; set; } = string.Empty;

        [Required, MaxLength(150)]
        public string RequesterName { get; set; } = string.Empty;

        [Required, MaxLength(255)]
        public string RequesterEmail { get; set; } = string.Empty;

        // The ONLY identity (Azure AD email/UPN) allowed to action this request
        [Required, MaxLength(255)]
        public string ApproverEmail { get; set; } = string.Empty;

        public DateTime RequestDate { get; set; } = DateTime.UtcNow;

        public RequestStatus Status { get; set; } = RequestStatus.Pending;

        public DateTime? ActionDate { get; set; }

        [MaxLength(255)]
        public string? ActionByEmail { get; set; }

        [MaxLength(255)]
        public string? ApprovalEmailMessageId { get; set; }

        [MaxLength(500)]
        public string? ApprovalEmailSubject { get; set; }

        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
        public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

        public ICollection<ApprovalHistory> History { get; set; } = new List<ApprovalHistory>();
    }
}

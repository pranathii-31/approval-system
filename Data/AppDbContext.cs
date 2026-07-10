using Microsoft.EntityFrameworkCore;
using P2PApprovalSystem.Models;

namespace P2PApprovalSystem.Data
{
    public class AppDbContext : DbContext
    {
        public AppDbContext(DbContextOptions<AppDbContext> options) : base(options) { }

        public DbSet<PurchaseRequest> PurchaseRequests => Set<PurchaseRequest>();
        public DbSet<ApprovalHistory> ApprovalHistories => Set<ApprovalHistory>();

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            modelBuilder.Entity<PurchaseRequest>()
                .Property(p => p.Status)
                .HasConversion<string>();

            modelBuilder.Entity<ApprovalHistory>()
                .Property(h => h.Action)
                .HasConversion<string>();

            modelBuilder.Entity<ApprovalHistory>()
                .HasOne(h => h.PurchaseRequest)
                .WithMany(p => p.History)
                .HasForeignKey(h => h.RequestId);
        }
    }
}

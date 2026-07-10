using System.Security.Claims;

namespace P2PApprovalSystem.Helpers
{
    public static class ApproverIdentity
    {
        public static string NormalizeEmail(string email) =>
            email.Trim().ToLowerInvariant();

        public static string? ResolveSignedInEmail(ClaimsPrincipal user)
        {
            foreach (var claimType in new[]
            {
                ClaimTypes.Upn,
                "preferred_username",
                ClaimTypes.Email,
                "email",
                "unique_name"
            })
            {
                var value = user.FindFirstValue(claimType);
                if (!string.IsNullOrWhiteSpace(value) && value.Contains('@'))
                    return NormalizeEmail(value);
            }

            return null;
        }

        public static bool EmailsMatch(string approverEmail, string? signedInEmail)
        {
            if (string.IsNullOrWhiteSpace(signedInEmail))
                return false;

            return string.Equals(
                NormalizeEmail(approverEmail),
                NormalizeEmail(signedInEmail),
                StringComparison.Ordinal);
        }
    }
}

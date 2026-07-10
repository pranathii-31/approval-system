# Procure-to-Pay (P2P) Email Approval System

C# (.NET 8) + MySQL + SMTP + Azure Entra ID (Azure AD) authentication.

## How it works

1. **`POST /api/PurchaseRequest`** creates a request, saves it with `Status = Pending`,
   and calls `EmailService` to send a card-styled HTML email (`Templates/ApprovalEmailTemplate.html`)
   with the request details and **Approve** / **Reject** buttons.
2. Each button links to `GET /Approval/Action?requestId=..&action=Approve|Reject`.
3. That route is decorated `[Authorize]`, so ASP.NET Core's OpenID Connect middleware
   (`Microsoft.Identity.Web`) forces the approver to **sign in with their Microsoft
   Entra ID work account** if they aren't already. The middleware validates the JWT
   (signature, issuer, audience, expiry) automatically — expired or tampered tokens
   never reach the controller; the user is bounced back to the Microsoft login page.
4. `ApprovalController.Action` reads the signed-in user's email/UPN from the token claims,
   checks it against `PurchaseRequest.ApproverEmail`. Any mismatch is logged to
   `ApprovalHistory` as `InvalidAttempt` and returns 403.
5. On success, `PurchaseRequests.Status` is updated to `Approved`/`Rejected`, and a row is
   inserted into `ApprovalHistory` (who, when, from what IP).
6. The user is shown `Views/Approval/Confirmation.cshtml`, a card-styled confirmation page.
   Re-clicking an already-actioned link shows "already processed" without changing state.

## Setup

### 1. Environment variables (`.env`)

Secrets are **not** stored in `appsettings.json`. Copy the example file and fill in your values:

```bash
cp .env.example .env
```

Edit `.env` with your Azure AD, MySQL, SMTP, and base URL settings. Keys use ASP.NET Core's double-underscore convention (e.g. `AzureAd__ClientId` maps to `AzureAd:ClientId`).

| Variable | Purpose |
|----------|---------|
| `AzureAd__TenantId` | Entra ID tenant ID |
| `AzureAd__ClientId` | App registration client ID |
| `AzureAd__ClientSecret` | App registration client secret |
| `ConnectionStrings__MySql` | MySQL connection string |
| `Smtp__Host` / `Smtp__Port` / `Smtp__UseStartTls` | SMTP server settings |
| `Smtp__Username` / `Smtp__Password` | SMTP credentials |
| `Smtp__FromAddress` | Sender shown on approval emails |
| `AppSettings__BaseUrl` | Public URL embedded in email Approve/Reject links (e.g. `http://localhost:5000`) |

`.env` is listed in `.gitignore` and is loaded automatically at startup via `DotNetEnv`. Environment variables override placeholder values in `appsettings.json`.

You can also set the same keys as real environment variables (CI/CD, Docker, etc.) without a `.env` file.

### 2. Database
```bash
mysql -u root -p < Database/schema.sql
```

### 3. Azure App Registration (Entra ID)
- Register an app in Entra ID → note **Tenant ID**, **Client ID**, create a **Client secret**.
- Redirect URI: `https://<your-domain>/signin-oidc` (type: Web).
- API permissions: `User.Read` (delegated) is enough — we only need the sign-in identity.
- Put **Tenant ID**, **Client ID**, and **Client secret** into your `.env` file.

### 4. SMTP
Fill the `Smtp__*` variables in `.env` — works with Office 365, Gmail (app password), or any SMTP relay.

### 5. Run
```bash
dotnet restore
dotnet ef database update   # if you prefer EF migrations instead of schema.sql
dotnet run
```

### 6. Create a test request
```bash
curl -X POST https://localhost:5001/api/PurchaseRequest \
  -H "Content-Type: application/json" \
  -d '{
        "vendorName": "Acme Supplies Pvt Ltd",
        "invoiceNumber": "INV-2026-0456",
        "purchaseOrderNumber": "PO-88213",
        "amount": 125000.00,
        "currency": "INR",
        "department": "IT Infrastructure",
        "requesterName": "Rahul Mehta",
        "requesterEmail": "rahul.mehta@company.com",
        "approverEmail": "approver@company.com"
      }'
```
The designated approver receives the card email and must sign in with
`approver@company.com` on Entra ID to approve/reject.

## Security notes
- Store secrets in `.env` (local) or environment variables (production). Never commit `.env` or real credentials to source control.
- Only the Entra ID account matching `ApproverEmail` can act — enforced server-side, not by
  a secret token in the URL (URLs can leak/forward; identity can't be forwarded).
- All attempts (valid and invalid) are written to `ApprovalHistory` for audit.
- Requests are idempotent: a second click after a decision is already made is a no-op.
- Put this behind HTTPS only; `UseHsts()`/`UseHttpsRedirection()` are already wired in.
- Consider adding a short expiry policy (e.g., auto-reject/escalate requests older than
  N days) via a background job — not included here since it wasn't specified.

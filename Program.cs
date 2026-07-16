using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using DotNetEnv;
using Microsoft.EntityFrameworkCore;
using Microsoft.Identity.Web;
using Microsoft.Identity.Web.UI;
using P2PApprovalSystem.Data;
using P2PApprovalSystem.Services;

// Load .env into environment variables (if present). ASP.NET Core's
// default configuration picks these up and overrides appsettings.json.
Env.Load();

var builder = WebApplication.CreateBuilder(args);

// ---------------------------------------------------------------
// Azure Entra ID (Azure AD) authentication via OpenID Connect.
// Secrets and connection strings are supplied via .env (see .env.example)
// or standard ASP.NET Core environment variables / appsettings.json.
// ---------------------------------------------------------------
builder.Services.AddAuthentication(OpenIdConnectDefaults.AuthenticationScheme)
    .AddMicrosoftIdentityWebApp(builder.Configuration.GetSection("AzureAd"));

builder.Services.AddAuthentication()
    .AddMicrosoftIdentityWebApi(builder.Configuration.GetSection("AzureAd"), JwtBearerDefaults.AuthenticationScheme);

builder.Services.ConfigureApplicationCookie(options =>
{
    options.AccessDeniedPath = "/Approval/Denied";
});

builder.Services.AddAuthorization();
builder.Services.AddControllersWithViews()
    .AddMicrosoftIdentityUI();

// EF Core + MySQL (Pomelo)
var connectionString = builder.Configuration.GetConnectionString("MySql");
builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseMySql(connectionString, ServerVersion.AutoDetect(connectionString)));

// Email service (SMTP via MailKit)
builder.Services.AddScoped<IEmailService, EmailService>();

// Redirect unauthenticated/forbidden users to a friendly page
builder.Services.ConfigureApplicationCookie(options =>
{
    options.AccessDeniedPath = "/Approval/Denied";
});

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    app.UseDeveloperExceptionPage();
}
else
{
    app.UseExceptionHandler("/Home/Error");
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseStaticFiles();
app.UseRouting();

app.UseAuthentication();
app.UseAuthorization();

app.MapControllers();
app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Approval}/{action=Action}/{id?}");

app.Run();

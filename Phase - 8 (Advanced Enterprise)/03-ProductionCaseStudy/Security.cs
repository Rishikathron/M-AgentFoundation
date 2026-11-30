using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;

namespace ProductionCaseStudy;

// ═══════════════════════════════════════════════════════════════════════════════════════
//  LAYER 1 — WHO IS CALLING?   API key → tenant + plan + permissions (claims)
//  Production: Entra ID / OAuth2 JWT bearer tokens (AddJwtBearer) produce the same claims.
// ═══════════════════════════════════════════════════════════════════════════════════════

/// <summary>A customer of the SaaS. Plan limits drive rate limiting, budgets and tool access.</summary>
public sealed record Tenant(
    string Id,
    string ApiKey,
    string Plan,
    string[] Permissions,
    int RequestsPer10Seconds,
    long MonthlyTokenBudget);

public static class Tenants
{
    // In production: a database / config service, with only HASHES of the keys stored.
    public static readonly Tenant[] All =
    [
        new("contoso",   "ck_contoso_premium", "premium", ["orders.read", "orders.refund"], RequestsPer10Seconds: 30, MonthlyTokenBudget: 100_000),
        new("fabrikam",  "ck_fabrikam_basic",  "basic",   ["orders.read"],                  RequestsPer10Seconds: 10, MonthlyTokenBudget: 50_000),
        new("northwind", "ck_northwind_basic", "basic",   ["orders.read"],                  RequestsPer10Seconds: 3,  MonthlyTokenBudget: 50_000),
        new("tailspin",  "ck_tailspin_trial",  "trial",   ["orders.read"],                  RequestsPer10Seconds: 10, MonthlyTokenBudget: 300),
    ];

    public static Tenant? ByApiKey(string apiKey)
    {
        byte[] given = Encoding.UTF8.GetBytes(apiKey);
        // Constant-time comparison: no timing side channel that leaks how many characters matched.
        return All.FirstOrDefault(t => CryptographicOperations.FixedTimeEquals(given, Encoding.UTF8.GetBytes(t.ApiKey)));
    }

    public static Tenant ById(string id) => All.Single(t => t.Id == id);
}

public static class TenantClaims
{
    public static Tenant? TryGetTenant(this ClaimsPrincipal user) =>
        user.FindFirstValue("tenant") is { } id ? Tenants.ById(id) : null;

    public static Tenant GetTenant(this ClaimsPrincipal user) =>
        user.TryGetTenant() ?? throw new InvalidOperationException("Authenticated user has no tenant claim");

    public static bool Can(this ClaimsPrincipal user, string permission) => user.HasClaim("permission", permission);
}

public sealed class ApiKeyAuthenticationHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    public const string SchemeName = "ApiKey";
    public const string Header = "X-Api-Key";

    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        if (!Request.Headers.TryGetValue(Header, out var apiKey) || string.IsNullOrEmpty(apiKey))
            return Task.FromResult(AuthenticateResult.NoResult());

        if (Tenants.ByApiKey(apiKey!) is not { } tenant)
            return Task.FromResult(AuthenticateResult.Fail("Invalid API key"));

        List<Claim> claims = [new("tenant", tenant.Id), new("plan", tenant.Plan)];
        claims.AddRange(tenant.Permissions.Select(p => new Claim("permission", p)));
        var principal = new ClaimsPrincipal(new ClaimsIdentity(claims, SchemeName));
        return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(principal, SchemeName)));
    }
}

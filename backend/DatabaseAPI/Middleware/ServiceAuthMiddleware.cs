namespace DatabaseAPI.Middleware;

/// <summary>
/// Requires a shared service key on every request to DatabaseAPI.
///
/// Two keys are supported:
/// <list type="bullet">
/// <item><c>SERVICE_AUTH_KEY</c> — the gateway key. HealthcareAPI derives
/// X-Actor-* headers from validated JWT claims, so this key may call every
/// endpoint.</item>
/// <item><c>PUBLIC_SERVICE_KEY</c> — a scoped key for public website backends.
/// It may only call <c>/api/public/*</c>, which never exposes staff or patient
/// data.</item>
/// </list>
/// If the public key is not configured, the gateway key is the only accepted
/// key (backward compatible, but the website would then need the broad key).
/// </summary>
public class ServiceAuthMiddleware
{
    private const string ServiceKeyHeader = "X-Service-Key";
    private const string PublicPathPrefix = "/api/public";

    private static readonly string[] ExemptPaths =
    {
        "/health",
        "/api/health",
        "/api/health/live",
        // Read-only Prometheus scrape endpoint (proxy-only on the private
        // network; carries no patient data)
        "/metrics"
    };

    private readonly RequestDelegate _next;

    public ServiceAuthMiddleware(RequestDelegate next)
    {
        _next = next;
    }

    public async Task InvokeAsync(HttpContext context, IConfiguration configuration)
    {
        var path = context.Request.Path.HasValue ? context.Request.Path.Value! : "/";
        if (ExemptPaths.Any(p => path.Equals(p, StringComparison.OrdinalIgnoreCase)) ||
            path.StartsWith("/swagger", StringComparison.OrdinalIgnoreCase))
        {
            await _next(context);
            return;
        }

        var gatewayKey = configuration["ServiceAuth:Key"]
            ?? Environment.GetEnvironmentVariable("SERVICE_AUTH_KEY");
        var publicKey = configuration["ServiceAuth:PublicKey"]
            ?? Environment.GetEnvironmentVariable("PUBLIC_SERVICE_KEY");

        if (string.IsNullOrWhiteSpace(gatewayKey) && string.IsNullOrWhiteSpace(publicKey))
        {
            // Fail closed: no key configured means nobody can call the API.
            context.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
            await context.Response.WriteAsJsonAsync(new { error = "Service auth is not configured" });
            return;
        }

        var providedKey = context.Request.Headers[ServiceKeyHeader].FirstOrDefault();
        if (string.IsNullOrEmpty(providedKey))
        {
            await UnauthorizedAsync(context);
            return;
        }

        if (!string.IsNullOrWhiteSpace(gatewayKey) &&
            CryptographicFixedTimeEquals(providedKey, gatewayKey))
        {
            await _next(context);
            return;
        }

        if (!string.IsNullOrWhiteSpace(publicKey) &&
            CryptographicFixedTimeEquals(providedKey, publicKey))
        {
            if (IsPublicPath(path))
            {
                await _next(context);
                return;
            }

            // A valid public key outside the public surface is a policy
            // violation, not a bad credential.
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            await context.Response.WriteAsJsonAsync(new { error = "Public key is limited to /api/public" });
            return;
        }

        await UnauthorizedAsync(context);
    }

    private static bool IsPublicPath(string path) =>
        path.Equals(PublicPathPrefix, StringComparison.OrdinalIgnoreCase) ||
        path.StartsWith(PublicPathPrefix + "/", StringComparison.OrdinalIgnoreCase);

    private static async Task UnauthorizedAsync(HttpContext context)
    {
        context.Response.StatusCode = StatusCodes.Status401Unauthorized;
        await context.Response.WriteAsJsonAsync(new { error = "Unauthorized service call" });
    }

    private static bool CryptographicFixedTimeEquals(string a, string b)
    {
        var aBytes = System.Text.Encoding.UTF8.GetBytes(a);
        var bBytes = System.Text.Encoding.UTF8.GetBytes(b);
        return System.Security.Cryptography.CryptographicOperations.FixedTimeEquals(aBytes, bBytes);
    }
}

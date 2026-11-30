using DatabaseAPI.Middleware;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace DatabaseAPI.Tests.Middleware;

public class ServiceAuthMiddlewareTests
{
    private const string GatewayKey = "gateway-key-0123456789";
    private const string PublicKey = "public-key-0123456789";

    private static IConfiguration Configuration(bool includePublic = true) =>
        new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ServiceAuth:Key"] = GatewayKey,
                ["ServiceAuth:PublicKey"] = includePublic ? PublicKey : null
            })
            .Build();

    private static async Task<(int Status, bool NextCalled)> InvokeAsync(
        string path,
        string? providedKey,
        IConfiguration? configuration = null)
    {
        var nextCalled = false;
        var middleware = new ServiceAuthMiddleware(_ =>
        {
            nextCalled = true;
            return Task.CompletedTask;
        });

        var context = new DefaultHttpContext();
        context.Request.Path = path;
        context.Response.Body = new MemoryStream();
        if (providedKey != null)
        {
            context.Request.Headers["X-Service-Key"] = providedKey;
        }

        await middleware.InvokeAsync(context, configuration ?? Configuration());
        return (context.Response.StatusCode, nextCalled);
    }

    [Theory]
    [InlineData("/api/public/hospitals")]
    [InlineData("/api/public/hospitals/7/slots")]
    [InlineData("/api/public")]
    public async Task PublicKey_AllowsPublicPaths(string path)
    {
        var (status, nextCalled) = await InvokeAsync(path, PublicKey);

        Assert.Equal(StatusCodes.Status200OK, status);
        Assert.True(nextCalled);
    }

    [Theory]
    [InlineData("/api/patients/search")]
    [InlineData("/api/reservations/slots/hospital/7")]
    [InlineData("/api/auth/logout/1")]
    public async Task PublicKey_RejectsStaffPaths(string path)
    {
        var (status, nextCalled) = await InvokeAsync(path, PublicKey);

        Assert.Equal(StatusCodes.Status403Forbidden, status);
        Assert.False(nextCalled);
    }

    [Fact]
    public async Task GatewayKey_AllowsStaffPaths()
    {
        var (status, nextCalled) = await InvokeAsync("/api/patients/search", GatewayKey);

        Assert.Equal(StatusCodes.Status200OK, status);
        Assert.True(nextCalled);
    }

    [Fact]
    public async Task UnknownKey_ReturnsUnauthorized()
    {
        var (status, nextCalled) = await InvokeAsync("/api/public/hospitals", "wrong");

        Assert.Equal(StatusCodes.Status401Unauthorized, status);
        Assert.False(nextCalled);
    }

    [Fact]
    public async Task MissingKey_ReturnsUnauthorized()
    {
        var (status, nextCalled) = await InvokeAsync("/api/public/hospitals", null);

        Assert.Equal(StatusCodes.Status401Unauthorized, status);
        Assert.False(nextCalled);
    }

    [Fact]
    public async Task ExemptPath_DoesNotRequireKey()
    {
        var (status, nextCalled) = await InvokeAsync(
            "/api/health",
            null,
            Configuration(includePublic: false));

        Assert.Equal(StatusCodes.Status200OK, status);
        Assert.True(nextCalled);
    }

    [Fact]
    public async Task WithoutAnyConfiguredKey_FailsClosed()
    {
        // Explicit empty values (not null) prevent the environment-variable
        // fallback from making this test order-dependent.
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ServiceAuth:Key"] = "",
                ["ServiceAuth:PublicKey"] = ""
            })
            .Build();

        var (status, nextCalled) = await InvokeAsync(
            "/api/public/hospitals",
            PublicKey,
            configuration);

        Assert.Equal(StatusCodes.Status503ServiceUnavailable, status);
        Assert.False(nextCalled);
    }
}

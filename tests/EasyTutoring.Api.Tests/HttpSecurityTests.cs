using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;

namespace EasyTutoring.Api.Tests;

/// <summary>HTTP-level guards that need no database (the host starts without connecting).</summary>
public class HttpSecurityTests : IClassFixture<WebApplicationFactory<Program>>
{
    private readonly HttpClient _client;

    public HttpSecurityTests(WebApplicationFactory<Program> factory)
        => _client = factory.WithWebHostBuilder(b => b.UseSetting("Waitlist:ExpiryJobEnabled", "false"))
            .CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

    [Fact]
    public async Task Tenant_endpoints_require_sign_in()
    {
        var res = await _client.GetAsync("/api/centre/sunrise-tutoring/classes");
        Assert.Equal(HttpStatusCode.Unauthorized, res.StatusCode);
    }

    [Fact]
    public async Task Me_requires_sign_in()
    {
        var res = await _client.GetAsync("/api/me");
        Assert.Equal(HttpStatusCode.Unauthorized, res.StatusCode);
    }

    [Fact]
    public async Task State_changing_calls_without_the_csrf_header_are_rejected()
    {
        var res = await _client.PostAsJsonAsync("/api/auth/logout", new { });
        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
    }

    [Fact]
    public async Task Unknown_api_routes_return_404_not_the_spa()
    {
        var res = await _client.GetAsync("/api/does-not-exist");
        Assert.Equal(HttpStatusCode.NotFound, res.StatusCode);
    }
}

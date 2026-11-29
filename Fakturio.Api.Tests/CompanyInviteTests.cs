using System.Net;
using System.Net.Http.Json;
using Fakturio.Api.Dtos;
using Fakturio.Api.Tests.TestHelpers;

namespace Fakturio.Api.Tests;

[Collection(ApiFactoryCollection.Name)]
public class CompanyInviteTests
{
    private readonly FakturioApiFactory _factory;

    public CompanyInviteTests(FakturioApiFactory factory) => _factory = factory;

    [Fact]
    public async Task Owner_can_create_and_accept_invite()
    {
        var ownerClient = _factory.CreateClient();
        await DemoAuth.LoginAsDemoAsync(ownerClient);

        var email = $"invite-{Guid.NewGuid():N}@example.com";
        var create = await ownerClient.PostAsJsonAsync(
            "/api/company/invites",
            new CreateCompanyInviteRequest(email, "Member"));
        Assert.Equal(HttpStatusCode.Created, create.StatusCode);

        var invite = await create.Content.ReadFromJsonAsync<CompanyInviteResponse>(TestJson.Options);
        Assert.NotNull(invite);
        Assert.False(string.IsNullOrWhiteSpace(invite.AcceptPath));

        var token = invite.AcceptPath!.Split('/').Last();

        var anon = _factory.CreateClient();
        var preview = await anon.GetFromJsonAsync<CompanyInvitePreviewResponse>(
            $"/api/invites/{token}",
            TestJson.Options);
        Assert.NotNull(preview);
        Assert.Equal(email, preview.Email);
        Assert.False(preview.Expired);

        var accept = await anon.PostAsJsonAsync(
            $"/api/invites/{token}/accept",
            new AcceptCompanyInviteRequest(token, "Test1234!", "Invite", "User"));
        Assert.Equal(HttpStatusCode.OK, accept.StatusCode);

        var auth = await accept.Content.ReadFromJsonAsync<AuthResponse>(TestJson.Options);
        Assert.NotNull(auth);
        Assert.NotNull(auth.ActiveCompanyId);

        // New user should now have at least one company membership.
        var userClient = _factory.CreateClient();
        var login = await userClient.PostAsJsonAsync("/api/auth/login", new LoginRequest(email, "Test1234!"));
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
    }
}

using System.Net;
using System.Net.Http.Json;
using Fakturio.Api.Data;
using Fakturio.Api.Dtos;
using Fakturio.Api.Models;
using Fakturio.Api.Tests.TestHelpers;
using Microsoft.Extensions.DependencyInjection;

namespace Fakturio.Api.Tests;

[Collection(ApiFactoryCollection.Name)]
public class MembershipTests
{
    private readonly FakturioApiFactory _factory;

    public MembershipTests(FakturioApiFactory factory) => _factory = factory;

    [Fact]
    public async Task List_companies_and_switch_company_updates_token_company()
    {
        var client = _factory.CreateClient();
        var auth = await DemoAuth.LoginAsDemoAsync(client);
        Assert.NotNull(auth.ActiveCompanyId);

        var secondCompanyId = Guid.Parse("b2222222-2222-2222-2222-222222222222");
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            if (!db.CompanySettings.Any(c => c.Id == secondCompanyId))
            {
                var userId = Guid.Parse("a1111111-1111-1111-1111-111111111111");
                db.CompanySettings.Add(new CompanySettings
                {
                    Id = secondCompanyId,
                    UserId = userId,
                    Name = "Second Demo Co",
                    Country = "SK",
                    DefaultCurrency = "EUR",
                    DefaultVatRate = 23m,
                    DefaultDueDays = 14,
                });
                db.CompanyMemberships.Add(new CompanyMembership
                {
                    UserId = userId,
                    CompanyId = secondCompanyId,
                    Role = CompanyRoles.Member,
                });
                await db.SaveChangesAsync();
            }
            else if (!db.CompanyMemberships.Any(m =>
                         m.UserId == Guid.Parse("a1111111-1111-1111-1111-111111111111")
                         && m.CompanyId == secondCompanyId))
            {
                db.CompanyMemberships.Add(new CompanyMembership
                {
                    UserId = Guid.Parse("a1111111-1111-1111-1111-111111111111"),
                    CompanyId = secondCompanyId,
                    Role = CompanyRoles.Member,
                });
                await db.SaveChangesAsync();
            }
        }

        var list = await client.GetFromJsonAsync<List<CompanyMembershipResponse>>(
            "/api/auth/companies",
            TestJson.Options);
        Assert.NotNull(list);
        Assert.True(list.Count >= 2);
        Assert.Contains(list, c => c.CompanyId == secondCompanyId);

        var switched = await client.PostAsJsonAsync(
            "/api/auth/switch-company",
            new SwitchCompanyRequest(secondCompanyId));
        Assert.True(switched.IsSuccessStatusCode, await switched.Content.ReadAsStringAsync());
        var body = await switched.Content.ReadFromJsonAsync<AuthResponse>(TestJson.Options);
        Assert.NotNull(body);
        Assert.Equal(secondCompanyId, body.ActiveCompanyId);

        var forbidden = await client.PostAsJsonAsync(
            "/api/auth/switch-company",
            new SwitchCompanyRequest(Guid.Parse("ffffffff-ffff-ffff-ffff-ffffffffffff")));
        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
    }
}

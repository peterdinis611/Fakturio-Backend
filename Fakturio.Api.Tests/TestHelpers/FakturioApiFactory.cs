using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace Fakturio.Api.Tests.TestHelpers;

public sealed class FakturioApiFactory : WebApplicationFactory<Program>
{
    private readonly string _dbPath =
        Path.Combine(Path.GetTempPath(), $"fakturio-test-{Guid.NewGuid():N}.db");

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");
        builder.UseSetting("ConnectionStrings:Default", $"Data Source={_dbPath}");
        builder.UseSetting("Cache:UseRedis", "false");
        builder.UseSetting("Cache:Enabled", "true");
        builder.UseSetting("BullMQ:Enabled", "false");
        builder.UseSetting("OverdueSync:Enabled", "false");
        builder.UseSetting("ReminderJob:Enabled", "false");
        builder.UseSetting("RecurringInvoices:Enabled", "false");
        builder.UseSetting("DisableHttpsRedirection", "true");
        // Shared test host IP would trip auth rate limits across the suite.
        builder.UseSetting("RateLimiting:Enabled", "false");
        // Match Development: virtual delivery so invoice email + audit can be exercised.
        builder.UseSetting("Email:Provider", "Virtual");
        builder.UseSetting("Email:FromAddress", "noreply@localhost");
        builder.UseSetting("Email:FromName", "Fakturio Test");
        // Keep resilience on in tests (same as Production path); retries stay short via appsettings defaults.
        builder.UseSetting("HttpResilience:Enabled", "true");
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        try
        {
            if (File.Exists(_dbPath))
                File.Delete(_dbPath);
        }
        catch
        {
            // best-effort cleanup
        }
    }
}

using System.Net.Http.Headers;
using Fakturio.Api.Caching;
using Fakturio.Api.Configuration;
using Fakturio.Api.Interfaces;
using Fakturio.Api.Models;
using Fakturio.Api.Services.Admin;
using Fakturio.Api.Services.Audit;
using Fakturio.Api.Services.Auth;
using Fakturio.Api.Services.Company;
using Microsoft.AspNetCore.Identity;
using Fakturio.Api.Services.Customers;
using Fakturio.Api.Services.Expenses;
using Fakturio.Api.Services.Exports;
using Fakturio.Api.Services.Invoices;
using Fakturio.Api.Services.Jobs;
using Fakturio.Api.Services.Notes;
using Fakturio.Api.Services.Address;
using Fakturio.Api.Services.Calendar;
using Fakturio.Api.Services.Payments;
using Fakturio.Api.Services.Fx;
using Fakturio.Api.Services.Iban;
using Fakturio.Api.Services.Registry;
using Fakturio.Api.Services.Reminders;
using Fakturio.Api.Services.BullMq;
using Fakturio.Api.Services.Notifications;
using Fakturio.Api.Services.Reports;
using Fakturio.Api.Services.Search;
using Fakturio.Api.Services.ServiceCatalog;
using Fakturio.Api.Services.Tenancy;
using Fakturio.Api.Services.Users;
using Fakturio.Api.Services.Gdpr;
using Fakturio.Api.Services.Recurring;
using Fakturio.Api.Services.Security;
using Fakturio.Api.Services.Compliance;
using Fakturio.Api.Services.Email;
using Fakturio.Api.Services.Integrations;
using Fakturio.Api.Services.Banks;
using Fakturio.Api.Extensions;

namespace Fakturio.Api.Services;

public static class DependencyInjection
{
    public static IServiceCollection AddApplicationServices(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        services.AddSingleton<IFioTokenProtector, FioTokenProtector>();
        services.AddSingleton<IIntegrationSecretProtector, IntegrationSecretProtector>();
        services.Configure<OverdueSyncOptions>(configuration.GetSection(OverdueSyncOptions.SectionName));
        services.Configure<ReminderJobOptions>(configuration.GetSection(ReminderJobOptions.SectionName));
        services.Configure<RecurringJobOptions>(configuration.GetSection(RecurringJobOptions.SectionName));
        services.Configure<RegistryOptions>(configuration.GetSection(RegistryOptions.SectionName));
        services.Configure<FxOptions>(configuration.GetSection(FxOptions.SectionName));
        services.Configure<TurnstileOptions>(configuration.GetSection(TurnstileOptions.SectionName));
        services.Configure<BankingOptions>(configuration.GetSection(BankingOptions.SectionName));
        services.Configure<PeppolOptions>(configuration.GetSection(PeppolOptions.SectionName));
        services.Configure<EInvoiceOptions>(configuration.GetSection(EInvoiceOptions.SectionName));
        services.Configure<OcrOptions>(configuration.GetSection(OcrOptions.SectionName));
        services.Configure<LogoStorageOptions>(configuration.GetSection(LogoStorageOptions.SectionName));
        services.Configure<AttachmentStorageOptions>(configuration.GetSection(AttachmentStorageOptions.SectionName));
        services.Configure<AdminOptions>(configuration.GetSection(AdminOptions.SectionName));
        services.Configure<EmailOptions>(configuration.GetSection(EmailOptions.SectionName));
        services.AddSingleton<IAdminAccess, AdminAccess>();
        services.AddSingleton<IJobSettingsStore, JobSettingsStore>();
        services.AddSingleton<ILogoStorageService, LogoStorageService>();
        services.AddScoped<IAdminService, AdminService>();
        services.AddScoped<IAdminRaService, AdminRaService>();

        var registry = configuration.GetSection(RegistryOptions.SectionName).Get<RegistryOptions>()
            ?? new RegistryOptions();
        // Outer HttpClient cap — Polly TotalRequestTimeout owns the real budget (see HttpResilience).
        var timeout = TimeSpan.FromSeconds(Math.Clamp(registry.TimeoutSeconds * 3, 30, 120));
        var fx = configuration.GetSection(FxOptions.SectionName).Get<FxOptions>() ?? new FxOptions();
        var fxTimeout = TimeSpan.FromSeconds(Math.Clamp(fx.TimeoutSeconds * 3, 30, 90));

        services.AddHttpClient("ares", client =>
        {
            client.BaseAddress = new Uri(EnsureTrailingSlash(registry.AresBaseUrl));
            client.Timeout = timeout;
            client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        });
        services.AddHttpClient("rpo", client =>
        {
            client.BaseAddress = new Uri(EnsureTrailingSlash(registry.RpoBaseUrl));
            client.Timeout = timeout;
            client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        });
        services.AddHttpClient("subjekt", client =>
        {
            client.BaseAddress = new Uri(EnsureTrailingSlash(registry.SubjektBaseUrl));
            client.Timeout = timeout;
            client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        });
        services.AddHttpClient("orsf", client =>
        {
            client.BaseAddress = new Uri(EnsureTrailingSlash(registry.OrsfBaseUrl));
            client.Timeout = timeout;
            client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
            client.DefaultRequestHeaders.UserAgent.ParseAdd("Fakturio/1.0");
        });
        services.AddHttpClient("vies", client =>
        {
            client.BaseAddress = new Uri(EnsureTrailingSlash(registry.ViesBaseUrl));
            client.Timeout = timeout;
            client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        });
        services.AddHttpClient("frankfurter", client =>
        {
            client.BaseAddress = new Uri(EnsureTrailingSlash(fx.FrankfurterBaseUrl));
            client.Timeout = fxTimeout;
            client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        });
        services.AddHttpClient("cnb", client =>
        {
            client.BaseAddress = new Uri(EnsureTrailingSlash(fx.CnbBaseUrl));
            client.Timeout = fxTimeout;
        });
        services.AddHttpClient("nbs", client =>
        {
            client.BaseAddress = new Uri(EnsureTrailingSlash(fx.NbsBaseUrl));
            client.Timeout = fxTimeout;
            client.DefaultRequestHeaders.UserAgent.ParseAdd("Fakturio/1.0");
        });
        services.AddHttpClient("openiban", client =>
        {
            client.BaseAddress = new Uri(EnsureTrailingSlash(registry.OpenIbanBaseUrl));
            client.Timeout = timeout;
            client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        });
        services.AddHttpClient("nominatim", client =>
        {
            client.BaseAddress = new Uri(EnsureTrailingSlash(registry.NominatimBaseUrl));
            client.Timeout = timeout;
            client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
            client.DefaultRequestHeaders.UserAgent.ParseAdd("Fakturio/1.0 (invoice-app; contact@fakturio.local)");
        });
        services.AddHttpClient("orsr", client =>
        {
            client.BaseAddress = new Uri(EnsureTrailingSlash(registry.OrsrBaseUrl));
            client.Timeout = timeout;
            client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
            client.DefaultRequestHeaders.UserAgent.ParseAdd("Fakturio/1.0");
        });
        services.AddHttpClient("adisreg", client =>
        {
            // Full SOAP endpoint — keep exact path (no trailing slash).
            client.BaseAddress = new Uri(registry.AdisregBaseUrl.TrimEnd('/'));
            client.Timeout = timeout;
            client.DefaultRequestHeaders.UserAgent.ParseAdd("Fakturio/1.0");
        });
        services.AddHttpClient("isir", client =>
        {
            client.BaseAddress = new Uri(registry.IsirBaseUrl.TrimEnd('/'));
            client.Timeout = timeout;
            client.DefaultRequestHeaders.UserAgent.ParseAdd("Fakturio/1.0");
        });
        services.AddHttpClient("registeruz", client =>
        {
            client.BaseAddress = new Uri(EnsureTrailingSlash(registry.RegisterUzBaseUrl));
            client.Timeout = timeout;
            client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
            client.DefaultRequestHeaders.UserAgent.ParseAdd("Fakturio/1.0");
        });
        services.AddHttpClient("rpvs", client =>
        {
            client.BaseAddress = new Uri(EnsureTrailingSlash(registry.RpvsBaseUrl));
            client.Timeout = timeout;
            client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
            client.DefaultRequestHeaders.UserAgent.ParseAdd("Fakturio/1.0");
        });
        services.AddHttpClient("registrsmluv", client =>
        {
            client.BaseAddress = new Uri(EnsureTrailingSlash(registry.RegistrSmluvBaseUrl));
            client.Timeout = timeout;
            client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("text/html"));
            client.DefaultRequestHeaders.UserAgent.ParseAdd("Fakturio/1.0 (invoice-app; contact@fakturio.local)");
        });
        services.AddHttpClient("fio", client =>
        {
            client.Timeout = timeout;
            client.DefaultRequestHeaders.Accept.ParseAdd("application/json");
        });

        services.AddHttpClient("gleif", client =>
        {
            client.BaseAddress = new Uri(EnsureTrailingSlash(registry.GleifBaseUrl));
            client.Timeout = timeout;
            client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.api+json"));
            client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
            client.DefaultRequestHeaders.UserAgent.ParseAdd("Fakturio/1.0");
        });
        services.AddHttpClient("ruian", client =>
        {
            client.BaseAddress = new Uri(EnsureTrailingSlash(registry.RuianBaseUrl));
            client.Timeout = timeout;
            client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
            client.DefaultRequestHeaders.UserAgent.ParseAdd("Fakturio/1.0");
        });
        services.AddHttpClient("opensanctions", client =>
        {
            client.BaseAddress = new Uri(EnsureTrailingSlash(registry.OpenSanctionsBaseUrl));
            client.Timeout = timeout;
            client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
            client.DefaultRequestHeaders.UserAgent.ParseAdd("Fakturio/1.0");
        });
        services.AddHttpClient("restcountries", client =>
        {
            client.BaseAddress = new Uri(EnsureTrailingSlash(registry.RestCountriesBaseUrl));
            client.Timeout = timeout;
            client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        });
        services.AddHttpClient("obchodnyvestnik", client =>
        {
            client.BaseAddress = new Uri("https://obchodnyvestnik.justice.gov.sk/");
            client.Timeout = timeout;
            client.DefaultRequestHeaders.UserAgent.ParseAdd("Fakturio/1.0");
        });
        services.AddHttpClient("peppol", client =>
        {
            client.BaseAddress = new Uri("https://directory.peppol.eu/");
            client.Timeout = timeout;
            client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
            client.DefaultRequestHeaders.UserAgent.ParseAdd("Fakturio/1.0");
        });
        var peppolOpts = configuration.GetSection(PeppolOptions.SectionName).Get<PeppolOptions>() ?? new PeppolOptions();
        services.AddHttpClient("peppol-ap", client =>
        {
            if (!string.IsNullOrWhiteSpace(peppolOpts.AccessPointBaseUrl))
                client.BaseAddress = new Uri(EnsureTrailingSlash(peppolOpts.AccessPointBaseUrl));
            client.Timeout = TimeSpan.FromSeconds(Math.Clamp(peppolOpts.TimeoutSeconds, 10, 180));
            client.DefaultRequestHeaders.UserAgent.ParseAdd("Fakturio/1.0");
            if (!string.IsNullOrWhiteSpace(peppolOpts.ApiKey))
                client.DefaultRequestHeaders.Authorization =
                    new AuthenticationHeaderValue("Bearer", peppolOpts.ApiKey);
        });
        var bankingOpts = configuration.GetSection(BankingOptions.SectionName).Get<BankingOptions>() ?? new BankingOptions();
        services.AddHttpClient("psd2-ais", client =>
        {
            if (!string.IsNullOrWhiteSpace(bankingOpts.Psd2Ais.BaseUrl))
                client.BaseAddress = new Uri(EnsureTrailingSlash(bankingOpts.Psd2Ais.BaseUrl));
            client.Timeout = TimeSpan.FromSeconds(Math.Clamp(bankingOpts.Psd2Ais.TimeoutSeconds, 10, 120));
            client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
            client.DefaultRequestHeaders.UserAgent.ParseAdd("Fakturio/1.0");
            if (!string.IsNullOrWhiteSpace(bankingOpts.Psd2Ais.ApiKey))
                client.DefaultRequestHeaders.Authorization =
                    new AuthenticationHeaderValue("Bearer", bankingOpts.Psd2Ais.ApiKey);
        });
        var ocrOpts = configuration.GetSection(OcrOptions.SectionName).Get<OcrOptions>() ?? new OcrOptions();
        services.AddHttpClient("expense-ocr", client =>
        {
            if (!string.IsNullOrWhiteSpace(ocrOpts.VisionApiBaseUrl))
                client.BaseAddress = new Uri(EnsureTrailingSlash(ocrOpts.VisionApiBaseUrl));
            client.Timeout = TimeSpan.FromSeconds(Math.Clamp(ocrOpts.TimeoutSeconds, 10, 180));
            client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
            client.DefaultRequestHeaders.UserAgent.ParseAdd("Fakturio/1.0");
            if (!string.IsNullOrWhiteSpace(ocrOpts.VisionApiKey))
                client.DefaultRequestHeaders.Authorization =
                    new AuthenticationHeaderValue("Bearer", ocrOpts.VisionApiKey);
        });
        services.AddHttpClient("vatcomply", client =>
        {
            client.BaseAddress = new Uri(EnsureTrailingSlash(registry.VatComplyBaseUrl));
            client.Timeout = timeout;
            client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
            client.DefaultRequestHeaders.UserAgent.ParseAdd("Fakturio/1.0");
        });
        services.AddHttpClient("mfeinvoice", client =>
        {
            client.BaseAddress = new Uri(EnsureTrailingSlash(registry.MfEinvoiceBaseUrl));
            client.Timeout = timeout;
            client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
            client.DefaultRequestHeaders.UserAgent.ParseAdd("Fakturio/1.0");
        });
        services.AddHttpClient("mfeinvoice-dev", client =>
        {
            client.BaseAddress = new Uri(EnsureTrailingSlash(registry.MfEinvoiceDevBaseUrl));
            client.Timeout = timeout;
            client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
            client.DefaultRequestHeaders.UserAgent.ParseAdd("Fakturio/1.0");
        });
        services.AddHttpClient("datagovsk", client =>
        {
            client.BaseAddress = new Uri(EnsureTrailingSlash(registry.DataGovSkBaseUrl));
            client.Timeout = timeout;
            client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
            client.DefaultRequestHeaders.UserAgent.ParseAdd("Fakturio/1.0");
        });
        services.AddHttpClient("datagovcz", client =>
        {
            client.BaseAddress = new Uri(EnsureTrailingSlash(registry.DataGovCzBaseUrl));
            client.Timeout = timeout;
            client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
            client.DefaultRequestHeaders.UserAgent.ParseAdd("Fakturio/1.0");
        });
        services.AddHttpClient("dataeuropa", client =>
        {
            client.BaseAddress = new Uri(EnsureTrailingSlash(registry.DataEuropaBaseUrl));
            client.Timeout = timeout;
            client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
            client.DefaultRequestHeaders.UserAgent.ParseAdd("Fakturio/1.0");
        });
        services.AddHttpClient("hibp", client =>
        {
            client.BaseAddress = new Uri(EnsureTrailingSlash(registry.HibpBaseUrl));
            client.Timeout = TimeSpan.FromSeconds(30);
            client.DefaultRequestHeaders.UserAgent.ParseAdd("Fakturio/1.0");
        });
        services.AddHttpClient("exchangerate", client =>
        {
            client.BaseAddress = new Uri(EnsureTrailingSlash(fx.ExchangeRateBaseUrl));
            client.Timeout = fxTimeout;
            client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        });
        services.AddHttpClient("ecb", client =>
        {
            var fxConfig = configuration.GetSection(FxOptions.SectionName).Get<FxOptions>() ?? new FxOptions();
            var ecbUri = fxConfig.EcbDailyFxUrl;
            var baseUri = ecbUri.Contains("/stats/", StringComparison.Ordinal)
                ? ecbUri[..ecbUri.IndexOf("/stats/", StringComparison.Ordinal)]
                : "https://www.ecb.europa.eu";
            client.BaseAddress = new Uri(EnsureTrailingSlash(baseUri));
            client.Timeout = fxTimeout;
        });
        services.AddHttpClient("turnstile", client =>
        {
            client.BaseAddress = new Uri("https://challenges.cloudflare.com/turnstile/v0/");
            client.Timeout = TimeSpan.FromSeconds(30);
        });
        var emailOpts = configuration.GetSection(EmailOptions.SectionName).Get<EmailOptions>()
            ?? new EmailOptions();
        services.AddHttpClient("resend", client =>
        {
            client.BaseAddress = new Uri(EnsureTrailingSlash(
                string.IsNullOrWhiteSpace(emailOpts.Resend.BaseUrl)
                    ? "https://api.resend.com/"
                    : emailOpts.Resend.BaseUrl));
            client.Timeout = TimeSpan.FromSeconds(60);
            client.DefaultRequestHeaders.Accept.Add(
                new MediaTypeWithQualityHeaderValue("application/json"));
            client.DefaultRequestHeaders.UserAgent.ParseAdd("Fakturio/1.0");
        });

        // Polly via Microsoft.Extensions.Http.Resilience (retry / timeout / circuit breaker).
        services.AddOutboundHttpResilience(configuration);

        services.AddSingleton<NullEmailSender>();
        services.AddSingleton<VirtualEmailSender>();
        services.AddSingleton<SmtpEmailSender>();
        services.AddSingleton<ResendEmailSender>();
        services.AddSingleton<IEmailSender>(sp =>
        {
            var opts = sp.GetRequiredService<Microsoft.Extensions.Options.IOptions<EmailOptions>>().Value;
            var env = sp.GetRequiredService<IHostEnvironment>();
            var provider = opts.Provider.Trim().ToLowerInvariant();

            // Virtual/Log must never look like real delivery in production.
            if (env.IsProduction() && provider is "virtual" or "log")
            {
                sp.GetRequiredService<ILoggerFactory>()
                    .CreateLogger("Email")
                    .LogError(
                        "Email:Provider={Provider} is not allowed in Production — falling back to None.",
                        opts.Provider);
                return sp.GetRequiredService<NullEmailSender>();
            }

            return provider switch
            {
                "smtp" => sp.GetRequiredService<SmtpEmailSender>(),
                "resend" => sp.GetRequiredService<ResendEmailSender>(),
                "virtual" or "log" => sp.GetRequiredService<VirtualEmailSender>(),
                _ => sp.GetRequiredService<NullEmailSender>(),
            };
        });
        services.AddScoped<IInvoiceEmailService, InvoiceEmailService>();

        services.AddScoped<ICompanyRegistryService, CompanyRegistryService>();
        services.AddScoped<IVatVerificationService, VatVerificationService>();
        services.AddScoped<IFsVatPayerService, FsVatPayerService>();
        services.AddScoped<IOrsrService, OrsrService>();
        services.AddScoped<IAdisregService, AdisregService>();
        services.AddScoped<IIsirService, IsirService>();
        services.AddScoped<IRegisterUzService, RegisterUzService>();
        services.AddScoped<IAresVrService, AresVrService>();
        services.AddScoped<IRpvsService, RpvsService>();
        services.AddScoped<IRegistrSmluvService, RegistrSmluvService>();
        services.AddScoped<ILeiLookupService, LeiLookupService>();
        services.AddScoped<IBankDirectoryService, BankDirectoryService>();
        services.AddScoped<IIbanLookupService, IbanLookupService>();
        services.AddScoped<IVatComplyService, VatComplyService>();
        services.AddScoped<IMfEinvoiceService, MfEinvoiceService>();
        services.AddScoped<ICzJusticePdfService, CzJusticePdfService>();
        services.AddScoped<IOpenDataSearchService, OpenDataSearchService>();
        services.AddSingleton<IAvatarLookupService, AvatarLookupService>();
        services.AddScoped<IHibpPasswordService, HibpPasswordService>();
        services.AddSingleton<NominatimAddressService>();
        services.AddSingleton<RuianAddressService>();
        services.AddSingleton<SkAddressService>();
        services.AddSingleton<CzAddressService>();
        services.AddSingleton<IAddressNormalizeService, CompositeAddressNormalizeService>();
        services.AddSingleton<ISkAddressService>(sp => sp.GetRequiredService<SkAddressService>());
        services.AddSingleton<ICzAddressService>(sp => sp.GetRequiredService<CzAddressService>());
        services.AddSingleton<IPostalValidateService, PostalValidateService>();
        services.AddSingleton<IBusinessDayService, BusinessDayService>();
        services.AddSingleton<FrankfurterFxRateService>();
        services.AddSingleton<CnbFxRateService>();
        services.AddSingleton<NbsFxRateService>();
        services.AddSingleton<EcbFxRateService>();
        services.AddSingleton<OpenErApiFxRateService>();
        services.AddSingleton<IFxRateService, CompositeFxRateService>();
        services.AddScoped<ISanctionsLookupService, OpenSanctionsService>();
        services.AddScoped<ISkObchodnyVestnikService, SkObchodnyVestnikService>();
        services.AddSingleton<IRestCountriesService, RestCountriesService>();
        services.AddSingleton<IEmailTypoHintService, EmailTypoHintService>();
        services.AddSingleton<ITurnstileVerifier, TurnstileVerifier>();
        services.AddScoped<IPeppolDirectoryService, PeppolDirectoryService>();
        services.AddScoped<IPeppolSendService, PeppolSendService>();
        services.AddScoped<IEDeliveryService, EDeliveryService>();

        services.AddHostedService<OverdueSyncBackgroundService>();
        services.AddScoped<INotificationService, NotificationService>();
        services.AddScoped<IReminderNotifier, SignalHubReminderNotifier>();
        services.AddFakturioBullMq(configuration);

        services.AddHttpContextAccessor();
        services.AddScoped<ICurrentActorAccessor, CurrentActorAccessor>();
        services.AddScoped<ITenantContext, TenantContext>();
        services.AddScoped<IAuditLogService, AuditLogService>();

        services.AddScoped<IInvoiceNumberService, InvoiceNumberService>();
        services.AddScoped<ICompanyAccess, CompanyAccess>();
        services.AddScoped<IPaymentLedgerService, PaymentLedgerService>();
        services.AddScoped<IInvoiceService, InvoiceService>();
        services.AddScoped<IInvoicePdfService, InvoicePdfService>();
        services.AddScoped<IInvoiceIsdocService, InvoiceIsdocService>();
        services.AddScoped<IInvoiceUblService, InvoiceUblService>();
        services.AddScoped<IInvoicePublicLinkService, InvoicePublicLinkService>();
        services.AddScoped<IPublicInvoiceService, PublicInvoiceService>();
        services.AddScoped<IInvoiceAttachmentService, InvoiceAttachmentService>();
        services.AddScoped<ICompanyInviteService, CompanyInviteService>();
        var attachmentProvider = configuration.GetSection(AttachmentStorageOptions.SectionName)
            .GetValue<string>("Provider") ?? "Local";
        if (string.Equals(attachmentProvider, "S3", StringComparison.OrdinalIgnoreCase))
            services.AddSingleton<IAttachmentBlobStore, S3AttachmentBlobStore>();
        else
            services.AddSingleton<IAttachmentBlobStore, LocalAttachmentBlobStore>();
        services.AddScoped<ICustomerService, CustomerService>();
        services.AddScoped<ISearchService, SearchService>();

        services.AddScoped<CompanyService>();
        services.AddScoped<ICompanyService, CachingCompanyService>();

        services.AddScoped<ReportService>();
        services.AddScoped<IReportService, CachingReportService>();

        services.AddScoped<ICacheInvalidator, CacheInvalidator>();
        services.AddScoped<IExportService, CsvExportService>();
        services.AddScoped<IServiceCatalogService, ServiceCatalogService>();
        services.AddScoped<FioBankService>();
        services.AddScoped<IFioBankService>(sp => sp.GetRequiredService<FioBankService>());
        services.AddScoped<IBankPaymentImport>(sp => sp.GetRequiredService<FioBankService>());
        services.AddScoped<Psd2SandboxPaymentImport>();
        services.AddScoped<Psd2AisPaymentImport>();
        services.AddScoped<Psd2PaymentImportRouter>();
        services.AddScoped<IPaymentImportService, PaymentImportService>();
        services.AddScoped<IExpenseOcrService, HeuristicExpenseOcrService>();
        services.AddScoped<INoteService, NoteService>();
        services.AddScoped<IUserService, UserService>();
        services.AddScoped<IGdprService, GdprService>();
        services.AddScoped<IRecurringInvoiceService, RecurringInvoiceService>();
        services.AddHostedService<RecurringInvoiceBackgroundService>();
        services.AddScoped<IPasswordHasher<AppUser>, PasswordHasher<AppUser>>();
        services.AddSingleton<JwtTokenService>();
        services.AddScoped<IAuthService, AuthService>();

        return services;
    }

    public static IServiceCollection AddApplicationCaching(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        services.Configure<CacheOptions>(configuration.GetSection(CacheOptions.SectionName));
        var cache = configuration.GetSection(CacheOptions.SectionName).Get<CacheOptions>()
            ?? new CacheOptions();

        var redisConnection =
            cache.RedisConnection
            ?? configuration.GetConnectionString("Redis");

        if (cache.UseRedis && !string.IsNullOrWhiteSpace(redisConnection))
        {
            services.AddStackExchangeRedisCache(options =>
            {
                options.Configuration = redisConnection;
                options.InstanceName = string.IsNullOrWhiteSpace(cache.RedisInstanceName)
                    ? "fakturio:"
                    : cache.RedisInstanceName;
            });
        }

        // HybridCache uses IDistributedCache as L2 when Redis is registered.
        services.AddHybridCache();
        return services;
    }

    private static string EnsureTrailingSlash(string url) =>
        url.EndsWith('/') ? url : url + "/";
}

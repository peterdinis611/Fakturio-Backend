using System.Globalization;
using System.IO.Compression;
using System.Text;
using Fakturio.Api.Common;
using Fakturio.Api.Data;
using Fakturio.Api.Interfaces;
using Fakturio.Api.Models;
using Fakturio.Api.Services.Common;
using Fakturio.Api.Services.Invoices;
using Microsoft.EntityFrameworkCore;

namespace Fakturio.Api.Services.Exports;

public class CsvExportService(
    AppDbContext db,
    ITenantContext tenant,
    IAuditLogService audit) : IExportService
{
    private static readonly CultureInfo Sk = CultureInfo.GetCultureInfo("sk-SK");
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    public async Task<ServiceResult<ExportFile>> ExportInvoicesCsvAsync(
        DateOnly? from,
        DateOnly? to,
        InvoiceStatus? status,
        CancellationToken ct = default)
    {
        if (ServiceGuards.ValidateDateRange(from, to) is { } rangeError)
            return Fail(rangeError);

        var invoices = await (await QueryInvoicesAsync(from, to, status, ct))
            .Include(i => i.Items)
            .OrderBy(i => i.IssueDate)
            .ThenBy(i => i.Number)
            .ToListAsync(ct);

        await WriteExportAsync("invoices-csv", from, to, invoices.Count, ct);

        var sb = new StringBuilder();
        sb.AppendLine(string.Join(';',
            "Cislo", "Typ_dokladu", "Stav", "Rezim_DPH", "Preneseni_DPH",
            "Datum_vystavenia", "Datum_dodania", "Datum_splatnosti", "Datum_uhrady",
            "Dodavatel", "ICO_dodavatel", "DIC_dodavatel", "ICDPH_dodavatel",
            "Odberatel", "ICO_odberatel", "DIC_odberatel", "ICDPH_odberatel", "Krajina_odberatel",
            "VS", "KS", "SS", "Mena", "Zaklad", "DPH", "Celkom", "IBAN", "Poznamka"));

        foreach (var i in invoices)
        {
            sb.AppendLine(string.Join(';',
                Csv(i.Number),
                Csv(InvoiceLegalTexts.DocumentTypeCode(i.DocumentType)),
                Csv(i.Status.ToString()),
                Csv(InvoiceLegalTexts.VatRegimeLabel(i)),
                Csv(InvoiceLegalTexts.IsReverseCharge(i) ? "1" : "0"),
                Csv(i.IssueDate.ToString("yyyy-MM-dd", Inv)),
                Csv((i.DeliveryDate ?? i.IssueDate).ToString("yyyy-MM-dd", Inv)),
                Csv(i.DueDate.ToString("yyyy-MM-dd", Inv)),
                Csv(i.PaidAt?.ToString("yyyy-MM-dd", Inv) ?? ""),
                Csv(i.SellerName ?? ""),
                Csv(i.SellerIco ?? ""),
                Csv(i.SellerDic ?? ""),
                Csv(i.SellerIcDph ?? ""),
                Csv(i.CustomerName),
                Csv(i.CustomerIco ?? ""),
                Csv(i.CustomerDic ?? ""),
                Csv(i.CustomerIcDph ?? ""),
                Csv(i.CustomerCountry),
                Csv(i.VariableSymbol ?? ""),
                Csv(i.ConstantSymbol ?? ""),
                Csv(i.SpecificSymbol ?? ""),
                Csv(i.Currency),
                Decimal(i.Subtotal),
                Decimal(i.VatTotal),
                Decimal(i.Total),
                Csv(i.BankIban ?? ""),
                Csv(i.Notes ?? "")));
        }

        var stamp = DateTime.UtcNow.ToString("yyyyMMdd", Inv);
        return OkCsv(sb.ToString(), $"faktury-{stamp}.csv");
    }

    public async Task<ServiceResult<ExportFile>> ExportVatCsvAsync(
        DateOnly? from,
        DateOnly? to,
        CancellationToken ct = default)
    {
        if (ServiceGuards.ValidateDateRange(from, to) is { } rangeError)
            return Fail(rangeError);

        var invoices = await (await QueryPostedAsync(from, to, ct))
            .Include(i => i.Items)
            .OrderBy(i => i.IssueDate)
            .ThenBy(i => i.Number)
            .ToListAsync(ct);

        var sb = new StringBuilder();
        sb.AppendLine(string.Join(';',
            "Cislo", "Typ_dokladu", "Rezim_DPH", "Preneseni_DPH",
            "Datum_vystavenia", "Datum_dodania",
            "Odberatel", "ICO", "DIC", "ICDPH", "Krajina",
            "Popis", "Sadzba_DPH", "Referencna_sadzba", "Zaklad", "DPH", "Celkom", "Mena"));

        var companyId = await tenant.GetCompanyIdAsync(ct);
        var referenceRate = await db.CompanySettings.AsNoTracking()
            .Where(c => c.Id == companyId)
            .Select(c => c.DefaultVatRate)
            .FirstOrDefaultAsync(ct);
        if (referenceRate <= 0)
            referenceRate = 23m;

        foreach (var inv in invoices)
        {
            foreach (var item in inv.Items.OrderBy(x => x.SortOrder))
            {
                sb.AppendLine(string.Join(';',
                    Csv(inv.Number),
                    Csv(InvoiceLegalTexts.DocumentTypeCode(inv.DocumentType)),
                    Csv(InvoiceLegalTexts.VatRegimeLabel(inv)),
                    Csv(InvoiceLegalTexts.IsReverseCharge(inv) ? "1" : "0"),
                    Csv(inv.IssueDate.ToString("yyyy-MM-dd", Inv)),
                    Csv((inv.DeliveryDate ?? inv.IssueDate).ToString("yyyy-MM-dd", Inv)),
                    Csv(inv.CustomerName),
                    Csv(inv.CustomerIco ?? ""),
                    Csv(inv.CustomerDic ?? ""),
                    Csv(inv.CustomerIcDph ?? ""),
                    Csv(inv.CustomerCountry),
                    Csv(item.Description),
                    Decimal(item.VatRate),
                    Decimal(InvoiceLegalTexts.IsReverseCharge(inv) ? referenceRate : item.VatRate),
                    Decimal(item.Subtotal),
                    Decimal(item.VatAmount),
                    Decimal(item.Total),
                    Csv(inv.Currency)));
            }
        }

        await WriteExportAsync("vat-csv", from, to, invoices.Count, ct);

        var stamp = DateTime.UtcNow.ToString("yyyyMMdd", Inv);
        return OkCsv(sb.ToString(), $"dph-{stamp}.csv");
    }

    public async Task<ServiceResult<ExportFile>> ExportKontrolnyVykazAsync(
        int year,
        int month,
        CancellationToken ct = default)
    {
        if (ServiceGuards.ValidateYear(year) is { } yearError)
            return Fail(yearError);
        if (month is < 1 or > 12)
            return ServiceResult<ExportFile>.BadRequest("Month must be 1–12.", ErrorCodes.InvalidDateRange);

        var (company, documents) = await LoadTaxPeriodAsync(year, month, ct);
        if (company is null)
            return ServiceResult<ExportFile>.NotFound("Company not found.", ErrorCodes.NotFound);

        await WriteExportAsync("kontrolny-vykaz", new DateOnly(year, month, 1), PeriodEnd(year, month), documents.Count, ct);
        var bytes = SkVatXml.KontrolnyVykaz(company, documents, year, month);
        return ServiceResult<ExportFile>.Ok(new ExportFile(
            bytes,
            $"kv-dph-{year}{month:00}.xml",
            "application/xml; charset=utf-8"));
    }

    public async Task<ServiceResult<ExportFile>> ExportSuhrnnyVykazAsync(
        int year,
        int month,
        CancellationToken ct = default)
    {
        if (ServiceGuards.ValidateYear(year) is { } yearError)
            return Fail(yearError);
        if (month is < 1 or > 12)
            return ServiceResult<ExportFile>.BadRequest("Month must be 1–12.", ErrorCodes.InvalidDateRange);

        var (company, documents) = await LoadTaxPeriodAsync(year, month, ct);
        if (company is null)
            return ServiceResult<ExportFile>.NotFound("Company not found.", ErrorCodes.NotFound);

        await WriteExportAsync("suhrnny-vykaz", new DateOnly(year, month, 1), PeriodEnd(year, month), documents.Count, ct);
        var rate = company.DefaultVatRate > 0 ? company.DefaultVatRate : 23m;
        var bytes = SkVatXml.SuhrnnyVykaz(company, documents, year, month, rate);
        return ServiceResult<ExportFile>.Ok(new ExportFile(
            bytes,
            $"sv-dph-{year}{month:00}.xml",
            "application/xml; charset=utf-8"));
    }

    private async Task<(CompanySettings? Company, List<Invoice> Documents)> LoadTaxPeriodAsync(
        int year,
        int month,
        CancellationToken ct)
    {
        var companyId = await tenant.GetCompanyIdAsync(ct);
        var company = await db.CompanySettings.AsNoTracking().FirstOrDefaultAsync(c => c.Id == companyId, ct);
        var start = new DateOnly(year, month, 1);
        var end = PeriodEnd(year, month);
        var documents = await db.Invoices.AsNoTracking()
            .Include(i => i.Items)
            .Where(i => i.CompanyId == companyId)
            .Where(i => i.Status == InvoiceStatus.Issued
                || i.Status == InvoiceStatus.Paid
                || i.Status == InvoiceStatus.Overdue)
            .Where(i =>
                (i.DeliveryDate != null && i.DeliveryDate >= start && i.DeliveryDate <= end)
                || (i.DeliveryDate == null && i.IssueDate >= start && i.IssueDate <= end))
            .ToListAsync(ct);
        return (company, documents);
    }

    private static DateOnly PeriodEnd(int year, int month) =>
        new(year, month, DateTime.DaysInMonth(year, month));

    public async Task<ServiceResult<ExportFile>> ExportMoneyS3XmlAsync(
        DateOnly? from,
        DateOnly? to,
        CancellationToken ct = default)
    {
        if (ServiceGuards.ValidateDateRange(from, to) is { } rangeError)
            return Fail(rangeError);

        var companyId = await tenant.GetCompanyIdAsync(ct);
        var company = await db.CompanySettings.AsNoTracking().FirstOrDefaultAsync(c => c.Id == companyId, ct);
        var invoices = await (await QueryPostedAsync(from, to, ct))
            .Include(i => i.Items)
            .OrderBy(i => i.IssueDate)
            .ThenBy(i => i.Number)
            .ToListAsync(ct);

        await WriteExportAsync("money-s3-xml", from, to, invoices.Count, ct);

        var bytes = MoneyS3XmlExport.Build(invoices, company?.Ico);
        var stamp = DateTime.UtcNow.ToString("yyyyMMdd", Inv);
        return ServiceResult<ExportFile>.Ok(new ExportFile(
            bytes,
            $"money-s3-faktury-{stamp}.xml",
            "application/xml; charset=utf-8"));
    }

    public async Task<ServiceResult<ExportFile>> ExportPohodaXmlAsync(
        DateOnly? from,
        DateOnly? to,
        CancellationToken ct = default)
    {
        if (ServiceGuards.ValidateDateRange(from, to) is { } rangeError)
            return Fail(rangeError);

        var companyId = await tenant.GetCompanyIdAsync(ct);
        var company = await db.CompanySettings.AsNoTracking().FirstOrDefaultAsync(c => c.Id == companyId, ct);
        var invoices = await (await QueryPostedAsync(from, to, ct))
            .Include(i => i.Items)
            .OrderBy(i => i.IssueDate)
            .ThenBy(i => i.Number)
            .ToListAsync(ct);

        await WriteExportAsync("pohoda-xml", from, to, invoices.Count, ct);
        var bytes = PohodaXmlExport.Build(invoices, company?.Ico);
        var stamp = DateTime.UtcNow.ToString("yyyyMMdd", Inv);
        return ServiceResult<ExportFile>.Ok(new ExportFile(
            bytes,
            $"pohoda-faktury-{stamp}.xml",
            "application/xml; charset=utf-8"));
    }

    public async Task<ServiceResult<ExportFile>> ExportOmegaXmlAsync(
        DateOnly? from,
        DateOnly? to,
        CancellationToken ct = default)
    {
        if (ServiceGuards.ValidateDateRange(from, to) is { } rangeError)
            return Fail(rangeError);

        var companyId = await tenant.GetCompanyIdAsync(ct);
        var company = await db.CompanySettings.AsNoTracking().FirstOrDefaultAsync(c => c.Id == companyId, ct);
        var invoices = await (await QueryPostedAsync(from, to, ct))
            .Include(i => i.Items)
            .OrderBy(i => i.IssueDate)
            .ThenBy(i => i.Number)
            .ToListAsync(ct);

        await WriteExportAsync("omega-xml", from, to, invoices.Count, ct);
        var bytes = OmegaXmlExport.Build(invoices, company?.Ico);
        var stamp = DateTime.UtcNow.ToString("yyyyMMdd", Inv);
        return ServiceResult<ExportFile>.Ok(new ExportFile(
            bytes,
            $"omega-faktury-{stamp}.xml",
            "application/xml; charset=utf-8"));
    }

    public async Task<ServiceResult<ExportFile>> ExportEdaneKontrolnyVykazAsync(
        int year,
        int month,
        CancellationToken ct = default)
    {
        if (ServiceGuards.ValidateYear(year) is { } yearError)
            return Fail(yearError);
        if (month is < 1 or > 12)
            return ServiceResult<ExportFile>.BadRequest("Month must be 1–12.", ErrorCodes.InvalidDateRange);
        if (year < 2025)
            return ServiceResult<ExportFile>.BadRequest(
                "eDane KVDPHv25 is available from 2025.",
                ErrorCodes.InvalidDateRange);

        var (company, documents) = await LoadTaxPeriodAsync(year, month, ct);
        if (company is null)
            return ServiceResult<ExportFile>.NotFound("Company not found.", ErrorCodes.NotFound);

        if (string.IsNullOrWhiteSpace(EdaneKvXml.NormalizeSkIcDph(company.IcDph)))
            return ServiceResult<ExportFile>.BadRequest(
                "Company IČ DPH (SK##########) is required for eDane KV export.",
                ErrorCodes.BadRequest);

        await WriteExportAsync("edane-kontrolny-vykaz", new DateOnly(year, month, 1), PeriodEnd(year, month), documents.Count, ct);
        try
        {
            var bytes = EdaneKvXml.KontrolnyVykaz(company, documents, year, month);
            return ServiceResult<ExportFile>.Ok(new ExportFile(
                bytes,
                $"edane-kvdph-{year}{month:00}.xml",
                "application/xml; charset=utf-8"));
        }
        catch (InvalidOperationException ex)
        {
            return ServiceResult<ExportFile>.BadRequest(ex.Message, ErrorCodes.BadRequest);
        }
    }

    public async Task<ServiceResult<ExportFile>> ExportExpensesCsvAsync(
        DateOnly? from,
        DateOnly? to,
        InvoiceStatus? status,
        CancellationToken ct = default)
    {
        if (ServiceGuards.ValidateDateRange(from, to) is { } rangeError)
            return Fail(rangeError);

        var invoices = await (await QueryInvoicesAsync(from, to, status, ct, DocumentFlow.Received))
            .Include(i => i.Items)
            .OrderBy(i => i.IssueDate)
            .ThenBy(i => i.Number)
            .ToListAsync(ct);

        await WriteExportAsync("expenses-csv", from, to, invoices.Count, ct);

        var sb = new StringBuilder();
        sb.AppendLine(string.Join(';',
            "Cislo", "Typ_dokladu", "Stav", "Rezim_DPH",
            "Datum_vystavenia", "Datum_dodania", "Datum_splatnosti", "Datum_uhrady",
            "Dodavatel", "ICO_dodavatel", "DIC_dodavatel", "ICDPH_dodavatel",
            "Odberatel", "ICO_odberatel", "VS", "Mena", "Zaklad", "DPH", "Celkom", "Poznamka"));

        foreach (var i in invoices)
        {
            sb.AppendLine(string.Join(';',
                Csv(i.Number),
                Csv(InvoiceLegalTexts.DocumentTypeCode(i.DocumentType)),
                Csv(i.Status.ToString()),
                Csv(InvoiceLegalTexts.VatRegimeLabel(i)),
                Csv(i.IssueDate.ToString("yyyy-MM-dd", Inv)),
                Csv((i.DeliveryDate ?? i.IssueDate).ToString("yyyy-MM-dd", Inv)),
                Csv(i.DueDate.ToString("yyyy-MM-dd", Inv)),
                Csv(i.PaidAt?.ToString("yyyy-MM-dd", Inv) ?? ""),
                Csv(i.SellerName ?? ""),
                Csv(i.SellerIco ?? ""),
                Csv(i.SellerDic ?? ""),
                Csv(i.SellerIcDph ?? ""),
                Csv(i.CustomerName),
                Csv(i.CustomerIco ?? ""),
                Csv(i.VariableSymbol ?? ""),
                Csv(i.Currency),
                Decimal(i.Subtotal),
                Decimal(i.VatTotal),
                Decimal(i.Total),
                Csv(i.Notes ?? "")));
        }

        var stamp = DateTime.UtcNow.ToString("yyyyMMdd", Inv);
        return OkCsv(sb.ToString(), $"naklady-{stamp}.csv");
    }

    public async Task<ServiceResult<ExportFile>> ExportCustomersCsvAsync(
        CancellationToken ct = default)
    {
        var companyId = await tenant.GetCompanyIdAsync(ct);
        var customers = await db.Customers.AsNoTracking()
            .Where(c => c.CompanyId == companyId)
            .OrderBy(c => c.Name)
            .Select(c => new
            {
                c.Name,
                c.Ico,
                c.Dic,
                c.IcDph,
                c.Email,
                c.Phone,
                c.Street,
                c.City,
                c.PostalCode,
                c.Country,
                c.PeppolParticipantId,
                c.IsPublicSector,
                InvoiceCount = c.Invoices.Count,
                c.CreatedAt,
            })
            .ToListAsync(ct);

        await WriteExportAsync("customers-csv", null, null, customers.Count, ct);

        var sb = new StringBuilder();
        sb.AppendLine(string.Join(';',
            "Nazov", "ICO", "DIC", "ICDPH", "Email", "Telefon",
            "Ulica", "Mesto", "PSC", "Krajina",
            "Peppol_Participant", "Verejny_sektor", "Pocet_faktur", "Vytvorene"));

        foreach (var c in customers)
        {
            sb.AppendLine(string.Join(';',
                Csv(c.Name),
                Csv(c.Ico ?? ""),
                Csv(c.Dic ?? ""),
                Csv(c.IcDph ?? ""),
                Csv(c.Email ?? ""),
                Csv(c.Phone ?? ""),
                Csv(c.Street ?? ""),
                Csv(c.City ?? ""),
                Csv(c.PostalCode ?? ""),
                Csv(c.Country),
                Csv(c.PeppolParticipantId ?? ""),
                Csv(c.IsPublicSector ? "1" : "0"),
                c.InvoiceCount.ToString(Inv),
                Csv(c.CreatedAt.ToString("yyyy-MM-dd", Inv))));
        }

        var stamp = DateTime.UtcNow.ToString("yyyyMMdd", Inv);
        return OkCsv(sb.ToString(), $"zakaznici-{stamp}.csv");
    }

    public async Task<ServiceResult<ExportFile>> ExportAccountantPackAsync(
        DateOnly? from,
        DateOnly? to,
        CancellationToken ct = default)
    {
        if (ServiceGuards.ValidateDateRange(from, to) is { } rangeError)
            return Fail(rangeError);

        var invoicesCsv = await ExportInvoicesCsvAsync(from, to, status: null, ct);
        if (!invoicesCsv.Success || invoicesCsv.Data is null)
            return Fail(invoicesCsv);

        var vatCsv = await ExportVatCsvAsync(from, to, ct);
        if (!vatCsv.Success || vatCsv.Data is null)
            return Fail(vatCsv);

        var xml = await ExportMoneyS3XmlAsync(from, to, ct);
        if (!xml.Success || xml.Data is null)
            return Fail(xml);

        var readme = Encoding.UTF8.GetBytes(
            """
            Fakturio — balík pre účtovníctvo
            ================================

            Obsah:
            - faktury-*.csv     … zoznam dokladov (Excel, ;, UTF-8 BOM)
            - dph-*.csv         … riadky DPH podľa sadzieb
            - money-s3-*.xml    … XML orientované na Money S3 (SeznamFaktVyd)

            Tip: CSV otváraj v Exceli / LibreOffice s oddeľovačom bodkočiarka.
            XML je UTF-8; pri importe do Money over kódovanie podľa verzie.
            """);

        using var ms = new MemoryStream();
        using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
        {
            WriteEntry(zip, invoicesCsv.Data.FileName, invoicesCsv.Data.Content);
            WriteEntry(zip, vatCsv.Data.FileName, vatCsv.Data.Content);
            WriteEntry(zip, xml.Data.FileName, xml.Data.Content);
            WriteEntry(zip, "README.txt", readme);
        }

        var stamp = DateTime.UtcNow.ToString("yyyyMMdd", Inv);
        return ServiceResult<ExportFile>.Ok(new ExportFile(
            ms.ToArray(),
            $"fakturio-uctovnictvo-{stamp}.zip",
            "application/zip"));
    }

    private async Task<IQueryable<Invoice>> QueryInvoicesAsync(
        DateOnly? from,
        DateOnly? to,
        InvoiceStatus? status,
        CancellationToken ct,
        DocumentFlow flow = DocumentFlow.Issued)
    {
        var companyId = await tenant.GetCompanyIdAsync(ct);
        var query = db.Invoices.AsNoTracking()
            .Where(i => i.CompanyId == companyId && i.Flow == flow);
        if (from.HasValue)
            query = query.Where(i => i.IssueDate >= from.Value);
        if (to.HasValue)
            query = query.Where(i => i.IssueDate <= to.Value);
        if (status.HasValue)
            query = query.Where(i => i.Status == status.Value);
        return query;
    }

    private async Task<IQueryable<Invoice>> QueryPostedAsync(
        DateOnly? from,
        DateOnly? to,
        CancellationToken ct,
        DocumentFlow flow = DocumentFlow.Issued)
    {
        var query = await QueryInvoicesAsync(from, to, null, ct, flow);
        return query.Where(i => i.Status == InvoiceStatus.Issued
            || i.Status == InvoiceStatus.Paid
            || i.Status == InvoiceStatus.Overdue
            || i.Status == InvoiceStatus.Cancelled);
    }

    private static void WriteEntry(ZipArchive zip, string name, byte[] content)
    {
        var entry = zip.CreateEntry(name, CompressionLevel.Optimal);
        using var stream = entry.Open();
        stream.Write(content);
    }

    private static ServiceResult<ExportFile> OkCsv(string csv, string fileName)
    {
        var preamble = Encoding.UTF8.GetPreamble();
        var body = Encoding.UTF8.GetBytes(csv);
        var bytes = new byte[preamble.Length + body.Length];
        Buffer.BlockCopy(preamble, 0, bytes, 0, preamble.Length);
        Buffer.BlockCopy(body, 0, bytes, preamble.Length, body.Length);
        return ServiceResult<ExportFile>.Ok(new ExportFile(bytes, fileName));
    }

    private static ServiceResult<ExportFile> Fail(ServiceResult error) =>
        ServiceResult<ExportFile>.Fail(error.Error!, error.StatusCode, error.ErrorCode);

    private async Task WriteExportAsync(
        string format,
        DateOnly? from,
        DateOnly? to,
        int rowCount,
        CancellationToken ct)
    {
        var companyId = await tenant.GetCompanyIdAsync(ct);
        await audit.WriteAsync(
            AuditAction.ExportRequested,
            "Export",
            null,
            format,
            $"Export {format} ({rowCount} dokladov).",
            companyId,
            new
            {
                format,
                from = from?.ToString("yyyy-MM-dd", Inv),
                to = to?.ToString("yyyy-MM-dd", Inv),
                rowCount
            },
            ct);
    }

    private static string Csv(string value)
    {
        if (value.Contains('"') || value.Contains(';') || value.Contains('\n') || value.Contains('\r'))
            return $"\"{value.Replace("\"", "\"\"")}\"";
        return value;
    }

    private static string Decimal(decimal value) =>
        value.ToString("0.00", Sk);
}

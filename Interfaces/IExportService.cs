using Fakturio.Api.Models;
using Fakturio.Api.Services.Common;

namespace Fakturio.Api.Interfaces;

public interface IExportService
{
    Task<ServiceResult<ExportFile>> ExportInvoicesCsvAsync(
        DateOnly? from,
        DateOnly? to,
        InvoiceStatus? status,
        CancellationToken ct = default);

    Task<ServiceResult<ExportFile>> ExportVatCsvAsync(
        DateOnly? from,
        DateOnly? to,
        CancellationToken ct = default);

    Task<ServiceResult<ExportFile>> ExportMoneyS3XmlAsync(
        DateOnly? from,
        DateOnly? to,
        CancellationToken ct = default);

    Task<ServiceResult<ExportFile>> ExportPohodaXmlAsync(
        DateOnly? from,
        DateOnly? to,
        CancellationToken ct = default);

    Task<ServiceResult<ExportFile>> ExportOmegaXmlAsync(
        DateOnly? from,
        DateOnly? to,
        CancellationToken ct = default);

    /// <summary>ZIP: faktury.csv + dph.csv + money-s3.xml for accountants.</summary>
    Task<ServiceResult<ExportFile>> ExportAccountantPackAsync(
        DateOnly? from,
        DateOnly? to,
        CancellationToken ct = default);

    /// <summary>Received-flow (expense) documents CSV for the period.</summary>
    Task<ServiceResult<ExportFile>> ExportExpensesCsvAsync(
        DateOnly? from,
        DateOnly? to,
        InvoiceStatus? status,
        CancellationToken ct = default);

    /// <summary>CSV export of customers (Excel-friendly ; separator).</summary>
    Task<ServiceResult<ExportFile>> ExportCustomersCsvAsync(
        CancellationToken ct = default);

    Task<ServiceResult<ExportFile>> ExportKontrolnyVykazAsync(
        int year,
        int month,
        CancellationToken ct = default);

    Task<ServiceResult<ExportFile>> ExportSuhrnnyVykazAsync(
        int year,
        int month,
        CancellationToken ct = default);

    /// <summary>Official FS eDane KVDPHv25 XML for import into eDane / portál FS.</summary>
    Task<ServiceResult<ExportFile>> ExportEdaneKontrolnyVykazAsync(
        int year,
        int month,
        CancellationToken ct = default);
}

public record ExportFile(
    byte[] Content,
    string FileName,
    string ContentType = "text/csv; charset=utf-8");

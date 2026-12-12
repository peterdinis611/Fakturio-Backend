using Fakturio.Api.Extensions;
using Fakturio.Api.Interfaces;
using Fakturio.Api.Models;
using Microsoft.AspNetCore.Mvc;

namespace Fakturio.Api.Controllers;

[Route("api/exports")]
public sealed class ExportsController(IExportService exports) : ApiControllerBase
{
    /// <summary>CSV export of invoices for accountants (Excel-friendly ; separator).</summary>
    [HttpGet("invoices.csv")]
    [Produces("text/csv")]
    [ProducesResponseType(typeof(FileContentResult), StatusCodes.Status200OK)]
    public async Task<ActionResult> Invoices(
        [FromQuery] DateOnly? from = null,
        [FromQuery] DateOnly? to = null,
        [FromQuery] InvoiceStatus? status = null,
        CancellationToken ct = default)
        => (await exports.ExportInvoicesCsvAsync(from, to, status, ct)).ToFileResult(this);

    /// <summary>CSV export of VAT lines (per invoice item / rate).</summary>
    [HttpGet("vat.csv")]
    [Produces("text/csv")]
    [ProducesResponseType(typeof(FileContentResult), StatusCodes.Status200OK)]
    public async Task<ActionResult> Vat(
        [FromQuery] DateOnly? from = null,
        [FromQuery] DateOnly? to = null,
        CancellationToken ct = default)
        => (await exports.ExportVatCsvAsync(from, to, ct)).ToFileResult(this);

    /// <summary>Money S3–oriented XML of posted invoices.</summary>
    [HttpGet("money-s3.xml")]
    [Produces("application/xml")]
    [ProducesResponseType(typeof(FileContentResult), StatusCodes.Status200OK)]
    public async Task<ActionResult> MoneyS3(
        [FromQuery] DateOnly? from = null,
        [FromQuery] DateOnly? to = null,
        CancellationToken ct = default)
        => (await exports.ExportMoneyS3XmlAsync(from, to, ct)).ToFileResult(this);

    /// <summary>Stormware Pohoda dataPack XML of posted invoices.</summary>
    [HttpGet("pohoda.xml")]
    [Produces("application/xml")]
    [ProducesResponseType(typeof(FileContentResult), StatusCodes.Status200OK)]
    public async Task<ActionResult> Pohoda(
        [FromQuery] DateOnly? from = null,
        [FromQuery] DateOnly? to = null,
        CancellationToken ct = default)
        => (await exports.ExportPohodaXmlAsync(from, to, ct)).ToFileResult(this);

    /// <summary>KROS Omega–oriented XML of posted invoices.</summary>
    [HttpGet("omega.xml")]
    [Produces("application/xml")]
    [ProducesResponseType(typeof(FileContentResult), StatusCodes.Status200OK)]
    public async Task<ActionResult> Omega(
        [FromQuery] DateOnly? from = null,
        [FromQuery] DateOnly? to = null,
        CancellationToken ct = default)
        => (await exports.ExportOmegaXmlAsync(from, to, ct)).ToFileResult(this);

    /// <summary>ZIP pack: CSV invoices + VAT + Money S3 XML + README.</summary>
    [HttpGet("accountant-pack.zip")]
    [Produces("application/zip")]
    [ProducesResponseType(typeof(FileContentResult), StatusCodes.Status200OK)]
    public async Task<ActionResult> AccountantPack(
        [FromQuery] DateOnly? from = null,
        [FromQuery] DateOnly? to = null,
        CancellationToken ct = default)
        => (await exports.ExportAccountantPackAsync(from, to, ct)).ToFileResult(this);

    /// <summary>CSV export of received (expense) documents.</summary>
    [HttpGet("expenses.csv")]
    [Produces("text/csv")]
    [ProducesResponseType(typeof(FileContentResult), StatusCodes.Status200OK)]
    public async Task<ActionResult> Expenses(
        [FromQuery] DateOnly? from = null,
        [FromQuery] DateOnly? to = null,
        [FromQuery] InvoiceStatus? status = null,
        CancellationToken ct = default)
        => (await exports.ExportExpensesCsvAsync(from, to, status, ct)).ToFileResult(this);

    /// <summary>CSV export of customers for Excel (semicolon separator, UTF-8 BOM).</summary>
    [HttpGet("customers.csv")]
    [Produces("text/csv")]
    [ProducesResponseType(typeof(FileContentResult), StatusCodes.Status200OK)]
    public async Task<ActionResult> Customers(CancellationToken ct = default)
        => (await exports.ExportCustomersCsvAsync(ct)).ToFileResult(this);

    /// <summary>Kontrolný výkaz DPH (KV) for one calendar month.</summary>
    [HttpGet("kontrolny-vykaz.xml")]
    [Produces("application/xml")]
    [ProducesResponseType(typeof(FileContentResult), StatusCodes.Status200OK)]
    public async Task<ActionResult> KontrolnyVykaz(
        [FromQuery] int year,
        [FromQuery] int month,
        CancellationToken ct = default)
        => (await exports.ExportKontrolnyVykazAsync(year, month, ct)).ToFileResult(this);

    /// <summary>Súhrnný výkaz (EC sales list) for one calendar month.</summary>
    [HttpGet("suhrnny-vykaz.xml")]
    [Produces("application/xml")]
    [ProducesResponseType(typeof(FileContentResult), StatusCodes.Status200OK)]
    public async Task<ActionResult> SuhrnnyVykaz(
        [FromQuery] int year,
        [FromQuery] int month,
        CancellationToken ct = default)
        => (await exports.ExportSuhrnnyVykazAsync(year, month, ct)).ToFileResult(this);

    /// <summary>Official eDane KVDPHv25 XML (import into eDane / portál FS).</summary>
    [HttpGet("edane/kontrolny-vykaz.xml")]
    [Produces("application/xml")]
    [ProducesResponseType(typeof(FileContentResult), StatusCodes.Status200OK)]
    public async Task<ActionResult> EdaneKontrolnyVykaz(
        [FromQuery] int year,
        [FromQuery] int month,
        CancellationToken ct = default)
        => (await exports.ExportEdaneKontrolnyVykazAsync(year, month, ct)).ToFileResult(this);
}

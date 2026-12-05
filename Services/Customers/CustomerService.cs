using Fakturio.Api.Caching;
using Fakturio.Api.Common;
using Fakturio.Api.Data;
using Fakturio.Api.Dtos;
using Fakturio.Api.Interfaces;
using Fakturio.Api.Mapping;
using Fakturio.Api.Models;
using Fakturio.Api.Services.Common;
using Fakturio.Api.Services.Search;
using Fakturio.Api.Validation;
using Microsoft.EntityFrameworkCore;

namespace Fakturio.Api.Services.Customers;

public class CustomerService(
    AppDbContext db,
    ICacheInvalidator cache,
    ITenantContext tenant,
    IAuditLogService audit) : ICustomerService
{
    public async Task<PagedResponse<CustomerResponse>> ListAsync(
        int page,
        int pageSize,
        string? search,
        CancellationToken ct = default)
    {
        (page, pageSize) = ServiceGuards.NormalizePaging(page, pageSize);
        var term = ServiceGuards.NormalizeOptionalSearch(search);

        var companyId = await tenant.GetCompanyIdAsync(ct);
        var query = db.Customers.AsNoTracking().Where(c => c.CompanyId == companyId);

        if (term is not null)
        {
            var ids = await FullTextIdQuery.CustomerIdsAsync(db, companyId, term, 500, ct);
            query = ids.Count > 0
                ? query.Where(c => ids.Contains(c.Id))
                : query.Where(_ => false);
        }

        var totalCount = await query.CountAsync(ct);
        var customers = await query
            .OrderBy(c => c.Name)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(c => new
            {
                Customer = c,
                InvoiceCount = c.Invoices.Count
            })
            .ToListAsync(ct);

        return new PagedResponse<CustomerResponse>(
            customers.Select(x => CustomerMapper.ToResponse(x.Customer, x.InvoiceCount)).ToList(),
            page,
            pageSize,
            totalCount,
            (int)Math.Ceiling(totalCount / (double)pageSize));
    }

    public async Task<IReadOnlyList<CustomerLookupItem>> LookupAsync(
        string? search,
        int limit = 20,
        CancellationToken ct = default)
    {
        limit = Math.Clamp(limit, 1, 100);
        var term = ServiceGuards.NormalizeOptionalSearch(search);

        var companyId = await tenant.GetCompanyIdAsync(ct);
        var query = db.Customers.AsNoTracking().Where(c => c.CompanyId == companyId);
        if (term is not null)
        {
            var ids = await FullTextIdQuery.CustomerIdsAsync(db, companyId, term, limit, ct);
            query = ids.Count > 0
                ? query.Where(c => ids.Contains(c.Id))
                : query.Where(_ => false);
        }

        var items = await query
            .OrderBy(c => c.Name)
            .Take(limit)
            .ToListAsync(ct);

        return items.Select(CustomerMapper.ToLookupItem).ToList();
    }

    public async Task<CustomerResponse?> GetAsync(Guid id, CancellationToken ct = default)
    {
        if (id == Guid.Empty)
            return null;

        var customer = await db.Customers
            .AsNoTracking()
            .Where(c => c.Id == id)
            .Select(c => new { Customer = c, InvoiceCount = c.Invoices.Count })
            .FirstOrDefaultAsync(ct);

        return customer is null
            ? null
            : CustomerMapper.ToResponse(customer.Customer, customer.InvoiceCount);
    }

    public async Task<CustomerResponse?> GetByIcoAsync(string ico, CancellationToken ct = default)
    {
        var normalized = SlovakValidators.NormalizeIco(ico);
        if (normalized is null)
            return null;

        var customer = await db.Customers
            .AsNoTracking()
            .Where(c => c.Ico == normalized)
            .Select(c => new { Customer = c, InvoiceCount = c.Invoices.Count })
            .FirstOrDefaultAsync(ct);

        return customer is null
            ? null
            : CustomerMapper.ToResponse(customer.Customer, customer.InvoiceCount);
    }

    public async Task<CustomerSummaryResponse?> GetSummaryAsync(Guid id, CancellationToken ct = default)
    {
        if (id == Guid.Empty)
            return null;

        var companyId = await tenant.GetCompanyIdAsync(ct);
        var customer = await db.Customers.AsNoTracking().FirstOrDefaultAsync(c => c.Id == id && c.CompanyId == companyId, ct);
        if (customer is null)
            return null;

        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var invoices = await db.Invoices
            .AsNoTracking()
            .Where(i => i.CustomerId == id && InvoiceMapper.RevenueDocumentTypes.Contains(i.DocumentType))
            .ToListAsync(ct);

        decimal SumSigned(IEnumerable<Invoice> list) =>
            list.Sum(InvoiceMapper.SignedTotal);

        var draft = invoices.Count(i => i.Status == InvoiceStatus.Draft);
        var issued = invoices.Count(i => i.Status == InvoiceStatus.Issued);
        var paid = invoices.Count(i => i.Status == InvoiceStatus.Paid);
        var cancelled = invoices.Count(i => i.Status == InvoiceStatus.Cancelled);
        var overdue = invoices.Count(i => InvoiceMapper.IsOverdue(i, today) || i.Status == InvoiceStatus.Overdue);

        return new CustomerSummaryResponse(
            customer.Id,
            customer.Name,
            customer.Ico,
            invoices.Count,
            draft,
            issued,
            paid,
            overdue,
            cancelled,
            SumSigned(invoices.Where(i => i.Status != InvoiceStatus.Cancelled)),
            invoices.Where(i => i.Status != InvoiceStatus.Cancelled).Sum(InvoiceMapper.SignedSettled),
            invoices.Where(i => i.Status is InvoiceStatus.Issued or InvoiceStatus.Overdue).Sum(InvoiceMapper.SignedOpen),
            invoices.Where(i => InvoiceMapper.IsOverdue(i, today) || i.Status == InvoiceStatus.Overdue).Sum(InvoiceMapper.SignedOpen),
            invoices.FirstOrDefault()?.Currency ?? "EUR",
            invoices.Count == 0 ? null : invoices.Max(i => i.IssueDate));
    }

    public async Task<ServiceResult<CustomerResponse>> CreateAsync(
        CreateCustomerRequest request,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(request.Name))
            return ServiceResult<CustomerResponse>.BadRequest("Name is required.", ErrorCodes.BadRequest);

        var companyId = await tenant.GetCompanyIdAsync(ct);
        var createIco = SlovakValidators.NormalizeIco(request.Ico);
        if (createIco is not null)
        {
            var exists = await db.Customers.AnyAsync(c => c.CompanyId == companyId && c.Ico == createIco, ct);
            if (exists)
                return ServiceResult<CustomerResponse>.Conflict(
                    "A customer with this IČO already exists.",
                    ErrorCodes.DuplicateIco);
        }

        if (!string.IsNullOrWhiteSpace(request.Email))
        {
            var email = request.Email.Trim().ToLowerInvariant();
            var emailExists = await db.Customers.AnyAsync(
                c => c.CompanyId == companyId && c.Email != null && c.Email.ToLower() == email, ct);
            if (emailExists)
                return ServiceResult<CustomerResponse>.Conflict(
                    "A customer with this email already exists.",
                    ErrorCodes.DuplicateEmail);
        }

        var customer = new Customer { CompanyId = companyId };
        CustomerMapper.Apply(customer, request);
        db.Customers.Add(customer);
        await SaveAndInvalidateAsync(ct);

        await audit.WriteAsync(
            AuditAction.CustomerCreated,
            "Customer",
            customer.Id,
            customer.Ico,
            $"Odberateľ „{customer.Name}“ vytvorený.",
            companyId,
            new { name = customer.Name, ico = customer.Ico },
            ct);

        return ServiceResult<CustomerResponse>.Created(CustomerMapper.ToResponse(customer));
    }

    public async Task<ServiceResult<CustomerResponse>> UpdateAsync(
        Guid id,
        UpdateCustomerRequest request,
        CancellationToken ct = default)
    {
        if (ServiceGuards.ValidateGuid(id, "Customer", ErrorCodes.EmptyGuid) is { } guidError)
            return Fail<CustomerResponse>(guidError);

        if (string.IsNullOrWhiteSpace(request.Name))
            return ServiceResult<CustomerResponse>.BadRequest("Name is required.", ErrorCodes.BadRequest);

        var companyId = await tenant.GetCompanyIdAsync(ct);
        var customer = await db.Customers.FirstOrDefaultAsync(c => c.Id == id && c.CompanyId == companyId, ct);
        if (customer is null)
            return ServiceResult<CustomerResponse>.NotFound("Customer not found.", ErrorCodes.NotFound);

        var updateIco = SlovakValidators.NormalizeIco(request.Ico);
        if (updateIco is not null)
        {
            var exists = await db.Customers.AnyAsync(c => c.CompanyId == companyId && c.Id != id && c.Ico == updateIco, ct);
            if (exists)
                return ServiceResult<CustomerResponse>.Conflict(
                    "A customer with this IČO already exists.",
                    ErrorCodes.DuplicateIco);
        }

        if (!string.IsNullOrWhiteSpace(request.Email))
        {
            var email = request.Email.Trim().ToLowerInvariant();
            var emailExists = await db.Customers.AnyAsync(
                c => c.CompanyId == companyId && c.Id != id && c.Email != null && c.Email.ToLower() == email, ct);
            if (emailExists)
                return ServiceResult<CustomerResponse>.Conflict(
                    "A customer with this email already exists.",
                    ErrorCodes.DuplicateEmail);
        }

        CustomerMapper.Apply(customer, request);
        await SaveAndInvalidateAsync(ct);

        await audit.WriteAsync(
            AuditAction.CustomerUpdated,
            "Customer",
            customer.Id,
            customer.Ico,
            $"Odberateľ „{customer.Name}“ upravený.",
            companyId,
            new { name = customer.Name, ico = customer.Ico },
            ct);

        var invoiceCount = await db.Invoices.CountAsync(i => i.CustomerId == id, ct);
        return ServiceResult<CustomerResponse>.Ok(CustomerMapper.ToResponse(customer, invoiceCount));
    }

    public async Task<ServiceResult> DeleteAsync(Guid id, CancellationToken ct = default)
    {
        if (ServiceGuards.ValidateGuid(id, "Customer", ErrorCodes.EmptyGuid) is { } guidError)
            return guidError;

        var companyId = await tenant.GetCompanyIdAsync(ct);
        var customer = await db.Customers.FirstOrDefaultAsync(c => c.Id == id && c.CompanyId == companyId, ct);
        if (customer is null)
            return ServiceResult.NotFound("Customer not found.", ErrorCodes.NotFound);

        var hasInvoices = await db.Invoices.AnyAsync(i => i.CustomerId == id, ct);
        if (hasInvoices)
            return ServiceResult.Conflict(
                "Customer has invoices and cannot be deleted.",
                ErrorCodes.HasInvoices);

        var name = customer.Name;
        var ico = customer.Ico;
        db.Customers.Remove(customer);
        await SaveAndInvalidateAsync(ct);

        await audit.WriteAsync(
            AuditAction.CustomerDeleted,
            "Customer",
            id,
            ico,
            $"Odberateľ „{name}“ zmazaný.",
            companyId,
            new { name, ico },
            ct);

        return ServiceResult.Ok(StatusCodes.Status204NoContent);
    }

    private async Task SaveAndInvalidateAsync(CancellationToken ct)
    {
        await db.SaveChangesAsync(ct);
        var companyId = await tenant.GetCompanyIdAsync(ct);
        await cache.InvalidateReportsAsync(companyId, ct);
    }

    private static ServiceResult<T> Fail<T>(ServiceResult error) =>
        ServiceResult<T>.Fail(error.Error!, error.StatusCode, error.ErrorCode);
}

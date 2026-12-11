using Fakturio.Api.Models;
using Microsoft.EntityFrameworkCore;

namespace Fakturio.Api.Data;

public class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    public DbSet<Customer> Customers => Set<Customer>();
    public DbSet<Invoice> Invoices => Set<Invoice>();
    public DbSet<InvoiceItem> InvoiceItems => Set<InvoiceItem>();
    public DbSet<InvoicePayment> InvoicePayments => Set<InvoicePayment>();
    public DbSet<InvoiceAttachment> InvoiceAttachments => Set<InvoiceAttachment>();
    public DbSet<CompanySettings> CompanySettings => Set<CompanySettings>();
    public DbSet<CompanyMembership> CompanyMemberships => Set<CompanyMembership>();
    public DbSet<CompanyInvite> CompanyInvites => Set<CompanyInvite>();
    public DbSet<ServiceCatalogItem> ServiceCatalogItems => Set<ServiceCatalogItem>();
    public DbSet<AppUser> Users => Set<AppUser>();
    public DbSet<AuditLogEntry> AuditLogs => Set<AuditLogEntry>();
    public DbSet<Note> Notes => Set<Note>();
    public DbSet<RecurringInvoice> RecurringInvoices => Set<RecurringInvoice>();
    public DbSet<RecurringInvoiceItem> RecurringInvoiceItems => Set<RecurringInvoiceItem>();
    public DbSet<AppNotification> Notifications => Set<AppNotification>();
    public DbSet<NotificationPreferences> NotificationPreferences => Set<NotificationPreferences>();
    public DbSet<BankCode> BankCodes => Set<BankCode>();
    public DbSet<InvoiceEDelivery> InvoiceEDeliveries => Set<InvoiceEDelivery>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Customer>(entity =>
        {
            entity.HasKey(c => c.Id);
            entity.Property(c => c.CompanyId).IsRequired();
            entity.HasIndex(c => c.CompanyId);
            entity.HasIndex(c => new { c.CompanyId, c.Ico });
            entity.Property(c => c.Name).HasMaxLength(200).IsRequired();
            entity.Property(c => c.Ico).HasMaxLength(20);
            entity.Property(c => c.Dic).HasMaxLength(20);
            entity.Property(c => c.IcDph).HasMaxLength(30);
            entity.Property(c => c.Email).HasMaxLength(200);
            entity.Property(c => c.Phone).HasMaxLength(50);
            entity.Property(c => c.Street).HasMaxLength(200);
            entity.Property(c => c.City).HasMaxLength(100);
            entity.Property(c => c.PostalCode).HasMaxLength(20);
            entity.Property(c => c.Country).HasMaxLength(2).HasDefaultValue("SK");
            entity.Property(c => c.PeppolParticipantId).HasMaxLength(64);
            entity.Property(c => c.IsPublicSector).HasDefaultValue(false);
            entity.HasIndex(c => c.Ico);
        });

        modelBuilder.Entity<CompanySettings>(entity =>
        {
            entity.HasKey(c => c.Id);
            entity.Property(c => c.UserId).IsRequired();
            // Non-unique: billing owner; access is via CompanyMemberships.
            entity.HasIndex(c => c.UserId);
            entity.HasOne(c => c.User)
                .WithMany()
                .HasForeignKey(c => c.UserId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.Property(c => c.Name).HasMaxLength(200).IsRequired();
            entity.Property(c => c.LegalForm).HasMaxLength(50);
            entity.Property(c => c.Ico).HasMaxLength(20);
            entity.Property(c => c.Dic).HasMaxLength(20);
            entity.Property(c => c.IcDph).HasMaxLength(30);
            entity.Property(c => c.CommercialRegister).HasMaxLength(500);
            entity.Property(c => c.Email).HasMaxLength(200);
            entity.Property(c => c.InvoiceEmail).HasMaxLength(200);
            entity.Property(c => c.Phone).HasMaxLength(50);
            entity.Property(c => c.Website).HasMaxLength(300);
            entity.Property(c => c.ContactPerson).HasMaxLength(200);
            entity.Property(c => c.Street).HasMaxLength(200);
            entity.Property(c => c.City).HasMaxLength(100);
            entity.Property(c => c.PostalCode).HasMaxLength(20);
            entity.Property(c => c.Country).HasMaxLength(2).HasDefaultValue("SK");
            entity.Property(c => c.BankIban).HasMaxLength(34);
            entity.Property(c => c.BankBic).HasMaxLength(11);
            entity.Property(c => c.BankName).HasMaxLength(100);
            entity.Property(c => c.FioBankToken).HasMaxLength(1024);
            entity.Property(c => c.MfEinvoicePrivateKeyPem).HasMaxLength(16384);
            entity.Property(c => c.PeppolParticipantId).HasMaxLength(64);
            entity.Property(c => c.PeppolClientId).HasMaxLength(200);
            entity.Property(c => c.PeppolClientSecret).HasMaxLength(2048);
            entity.Property(c => c.DefaultVatRate).HasPrecision(5, 2);
            entity.Property(c => c.DefaultCurrency).HasMaxLength(3).HasDefaultValue("EUR");
            entity.Property(c => c.InvoicePrefix).HasMaxLength(20);
            entity.Property(c => c.ProformaPrefix).HasMaxLength(20);
            entity.Property(c => c.CreditNotePrefix).HasMaxLength(20);
            entity.Property(c => c.DefaultPaymentMethod).HasMaxLength(50).HasDefaultValue("bank_transfer");
            entity.Property(c => c.DefaultConstantSymbol).HasMaxLength(10);
            entity.Property(c => c.DefaultInvoiceNotes).HasMaxLength(2000);
            entity.Property(c => c.InvoiceFooter).HasMaxLength(2000);
            entity.Property(c => c.InvoicePdfTemplate)
                .HasMaxLength(20)
                .HasDefaultValue(InvoicePdfTemplates.Classic);
            entity.Property(c => c.LogoUrl).HasMaxLength(500);
            entity.Property(c => c.Notes).HasMaxLength(2000);
        });

        modelBuilder.Entity<Invoice>(entity =>
        {
            entity.HasKey(i => i.Id);
            entity.Property(i => i.CompanyId).IsRequired();
            entity.HasIndex(i => i.CompanyId);
            entity.Property(i => i.Number).HasMaxLength(50).IsRequired();
            entity.HasIndex(i => new { i.CompanyId, i.Number }).IsUnique();
            entity.Property(i => i.DocumentType).HasDefaultValue(InvoiceDocumentType.Invoice);
            entity.HasIndex(i => i.DocumentType);
            entity.Property(i => i.Flow).HasDefaultValue(DocumentFlow.Issued);
            entity.HasIndex(i => i.Flow);
            entity.HasIndex(i => new { i.CompanyId, i.Flow, i.DocumentType });
            entity.Property(i => i.RelatedInvoiceNumber).HasMaxLength(50);
            entity.HasIndex(i => i.RelatedInvoiceId);
            entity.HasOne(i => i.RelatedInvoice)
                .WithMany()
                .HasForeignKey(i => i.RelatedInvoiceId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.Property(i => i.CustomerName).HasMaxLength(200).IsRequired();
            entity.Property(i => i.CustomerIco).HasMaxLength(20);
            entity.Property(i => i.CustomerDic).HasMaxLength(20);
            entity.Property(i => i.CustomerIcDph).HasMaxLength(30);
            entity.Property(i => i.CustomerEmail).HasMaxLength(200);
            entity.Property(i => i.CustomerStreet).HasMaxLength(200);
            entity.Property(i => i.CustomerCity).HasMaxLength(100);
            entity.Property(i => i.CustomerPostalCode).HasMaxLength(20);
            entity.Property(i => i.CustomerCountry).HasMaxLength(2).HasDefaultValue("SK");
            entity.Property(i => i.SellerName).HasMaxLength(200);
            entity.Property(i => i.SellerIco).HasMaxLength(20);
            entity.Property(i => i.SellerDic).HasMaxLength(20);
            entity.Property(i => i.SellerIcDph).HasMaxLength(30);
            entity.Property(i => i.SellerIsVatPayer).HasDefaultValue(true);
            entity.Property(i => i.SellerStreet).HasMaxLength(200);
            entity.Property(i => i.SellerCity).HasMaxLength(100);
            entity.Property(i => i.SellerPostalCode).HasMaxLength(20);
            entity.Property(i => i.SellerCountry).HasMaxLength(2);
            entity.Property(i => i.Currency).HasMaxLength(3).HasDefaultValue("EUR");
            entity.Property(i => i.VariableSymbol).HasMaxLength(20);
            entity.Property(i => i.ConstantSymbol).HasMaxLength(10);
            entity.Property(i => i.SpecificSymbol).HasMaxLength(20);
            entity.Property(i => i.PaymentMethod).HasMaxLength(50);
            entity.Property(i => i.BankIban).HasMaxLength(34);
            entity.Property(i => i.BankBic).HasMaxLength(11);
            entity.Property(i => i.Notes).HasMaxLength(2000);
            entity.Property(i => i.CancelReason).HasMaxLength(500);
            entity.Property(i => i.PublicAccessToken).HasMaxLength(64);
            entity.HasIndex(i => i.PublicAccessToken).IsUnique();
            entity.HasIndex(i => i.PublicLinkExpiresAt);
            entity.Property(i => i.Subtotal).HasPrecision(18, 2);
            entity.Property(i => i.VatTotal).HasPrecision(18, 2);
            entity.Property(i => i.Total).HasPrecision(18, 2);
            entity.Property(i => i.AmountPaid).HasPrecision(18, 2);
            entity.Property(i => i.IssueFxRate).HasPrecision(18, 6);
            entity.Property(i => i.FxDifferenceEur).HasPrecision(18, 2);
            entity.HasIndex(i => i.Status);
            entity.HasIndex(i => i.IssueDate);
            entity.HasIndex(i => i.DueDate);
            entity.HasIndex(i => i.VariableSymbol);
            entity.HasOne(i => i.Customer)
                .WithMany(c => c.Invoices)
                .HasForeignKey(i => i.CustomerId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<InvoiceEDelivery>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.CompanyId).IsRequired();
            entity.HasIndex(e => e.CompanyId);
            entity.HasIndex(e => e.InvoiceId);
            entity.HasIndex(e => new { e.CompanyId, e.Channel, e.Status });
            entity.HasIndex(e => e.MessageId);
            entity.HasIndex(e => e.ExternalId);
            entity.Property(e => e.ExternalId).HasMaxLength(120);
            entity.Property(e => e.ParticipantId).HasMaxLength(64);
            entity.Property(e => e.Mode).HasMaxLength(40);
            entity.Property(e => e.Detail).HasMaxLength(500);
            entity.Property(e => e.ErrorMessage).HasMaxLength(2000);
            entity.Property(e => e.ProviderResponse).HasMaxLength(4000);
            entity.HasOne(e => e.Invoice)
                .WithMany(i => i.EDeliveries)
                .HasForeignKey(e => e.InvoiceId)
                .OnDelete(DeleteBehavior.SetNull);
        });

        modelBuilder.Entity<InvoicePayment>(entity =>
        {
            entity.HasKey(p => p.Id);
            entity.Property(p => p.CompanyId).IsRequired();
            entity.Property(p => p.Amount).HasPrecision(18, 2);
            entity.Property(p => p.Currency).HasMaxLength(3).IsRequired();
            entity.Property(p => p.VariableSymbol).HasMaxLength(20);
            entity.Property(p => p.Counterparty).HasMaxLength(200);
            entity.Property(p => p.Note).HasMaxLength(500);
            entity.Property(p => p.Source).HasMaxLength(32).IsRequired();
            entity.Property(p => p.ExternalRef).HasMaxLength(120);
            entity.Property(p => p.UnitsPerEur).HasPrecision(18, 6);
            entity.Property(p => p.IssueUnitsPerEur).HasPrecision(18, 6);
            entity.Property(p => p.FxDifferenceEur).HasPrecision(18, 2);
            entity.HasIndex(p => p.CompanyId);
            entity.HasIndex(p => p.InvoiceId);
            entity.HasIndex(p => new { p.CompanyId, p.ExternalRef });
            entity.HasOne(p => p.Invoice)
                .WithMany()
                .HasForeignKey(p => p.InvoiceId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<InvoiceAttachment>(entity =>
        {
            entity.HasKey(a => a.Id);
            entity.Property(a => a.CompanyId).IsRequired();
            entity.HasIndex(a => a.CompanyId);
            entity.HasIndex(a => a.InvoiceId);
            entity.Property(a => a.FileName).HasMaxLength(260).IsRequired();
            entity.Property(a => a.ContentType).HasMaxLength(120).IsRequired();
            entity.Property(a => a.StoragePath).HasMaxLength(500).IsRequired();
            entity.HasOne(a => a.Invoice)
                .WithMany(i => i.Attachments)
                .HasForeignKey(a => a.InvoiceId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<InvoiceItem>(entity =>
        {
            entity.HasKey(ii => ii.Id);
            entity.Property(ii => ii.Description).HasMaxLength(500).IsRequired();
            entity.Property(ii => ii.Unit).HasMaxLength(20).HasDefaultValue("ks");
            entity.Property(ii => ii.Quantity).HasPrecision(18, 4);
            entity.Property(ii => ii.UnitPrice).HasPrecision(18, 4);
            entity.Property(ii => ii.VatRate).HasPrecision(5, 2);
            entity.Ignore(ii => ii.Subtotal);
            entity.Ignore(ii => ii.VatAmount);
            entity.Ignore(ii => ii.Total);
            entity.HasOne(ii => ii.Invoice)
                .WithMany(i => i.Items)
                .HasForeignKey(ii => ii.InvoiceId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<ServiceCatalogItem>(entity =>
        {
            entity.HasKey(s => s.Id);
            entity.Property(s => s.CompanyId).IsRequired();
            entity.HasIndex(s => s.CompanyId);
            entity.Property(s => s.Description).HasMaxLength(500).IsRequired();
            entity.Property(s => s.Unit).HasMaxLength(20).HasDefaultValue("ks");
            entity.Property(s => s.UnitPrice).HasPrecision(18, 4);
            entity.Property(s => s.VatRate).HasPrecision(5, 2);
            entity.HasIndex(s => s.IsActive);
            entity.HasIndex(s => s.SortOrder);
        });

        modelBuilder.Entity<AppUser>(entity =>
        {
            entity.HasKey(u => u.Id);
            entity.Property(u => u.Email).HasMaxLength(200).IsRequired();
            entity.Property(u => u.PasswordHash).HasMaxLength(500).IsRequired();
            entity.Property(u => u.SecurityStamp).IsRequired();
            entity.Property(u => u.FirstName).HasMaxLength(100);
            entity.Property(u => u.LastName).HasMaxLength(100);
            entity.Property(u => u.ImageUrl).HasMaxLength(500);
            entity.HasIndex(u => u.Email).IsUnique();
        });

        modelBuilder.Entity<AuditLogEntry>(entity =>
        {
            entity.HasKey(a => a.Id);
            entity.Property(a => a.CompanyId);
            entity.Property(a => a.EntityType).HasMaxLength(40).IsRequired();
            entity.Property(a => a.EntityNumber).HasMaxLength(50);
            entity.Property(a => a.ActorClerkUserId).HasMaxLength(128);
            entity.Property(a => a.ActorDisplayName).HasMaxLength(200);
            entity.Property(a => a.ActorEmail).HasMaxLength(200);
            entity.Property(a => a.Summary).HasMaxLength(500).IsRequired();
            entity.Property(a => a.DetailsJson).HasMaxLength(4000);
            entity.HasIndex(a => a.OccurredAt);
            entity.HasIndex(a => a.Action);
            entity.HasIndex(a => a.EntityId);
            entity.HasIndex(a => a.CompanyId);
            entity.HasIndex(a => new { a.CompanyId, a.OccurredAt });
        });

        modelBuilder.Entity<Note>(entity =>
        {
            entity.HasKey(n => n.Id);
            entity.Property(n => n.CompanyId).IsRequired();
            entity.HasIndex(n => n.CompanyId);
            entity.Property(n => n.Title).HasMaxLength(200).IsRequired();
            entity.Property(n => n.Body).HasMaxLength(16000);
            entity.Property(n => n.BodyFormat)
                .HasMaxLength(16)
                .HasDefaultValue(NoteBodyFormats.Html)
                .IsRequired();
            entity.HasIndex(n => n.IsPinned);
            entity.HasIndex(n => n.UpdatedAt);
        });

        modelBuilder.Entity<RecurringInvoice>(entity =>
        {
            entity.HasKey(r => r.Id);
            entity.Property(r => r.CompanyId).IsRequired();
            entity.HasIndex(r => r.CompanyId);
            entity.HasIndex(r => new { r.CompanyId, r.IsActive, r.NextRunOn });
            entity.Property(r => r.Name).HasMaxLength(200).IsRequired();
            entity.Property(r => r.Notes).HasMaxLength(2000);
            entity.HasOne(r => r.Customer)
                .WithMany()
                .HasForeignKey(r => r.CustomerId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<RecurringInvoiceItem>(entity =>
        {
            entity.HasKey(i => i.Id);
            entity.Property(i => i.Description).HasMaxLength(500).IsRequired();
            entity.Property(i => i.Unit).HasMaxLength(20).HasDefaultValue("ks");
            entity.Property(i => i.Quantity).HasPrecision(18, 4);
            entity.Property(i => i.UnitPrice).HasPrecision(18, 4);
            entity.Property(i => i.VatRate).HasPrecision(5, 2);
            entity.HasOne(i => i.RecurringInvoice)
                .WithMany(r => r.Items)
                .HasForeignKey(i => i.RecurringInvoiceId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<AppNotification>(entity =>
        {
            entity.HasKey(n => n.Id);
            entity.Property(n => n.UserId).IsRequired();
            entity.Property(n => n.CompanyId).IsRequired();
            entity.Property(n => n.Title).HasMaxLength(200).IsRequired();
            entity.Property(n => n.Body).HasMaxLength(1000).IsRequired();
            entity.Property(n => n.Href).HasMaxLength(300);
            entity.Property(n => n.InvoiceNumber).HasMaxLength(50);
            entity.HasIndex(n => n.UserId);
            entity.HasIndex(n => new { n.UserId, n.IsRead, n.CreatedAt });
        });

        modelBuilder.Entity<NotificationPreferences>(entity =>
        {
            entity.HasKey(p => p.Id);
            entity.Property(p => p.UserId).IsRequired();
            entity.HasIndex(p => p.UserId).IsUnique();
        });

        modelBuilder.Entity<CompanyMembership>(entity =>
        {
            entity.HasKey(m => m.Id);
            entity.Property(m => m.UserId).IsRequired();
            entity.Property(m => m.CompanyId).IsRequired();
            entity.Property(m => m.Role).HasMaxLength(32).IsRequired();
            entity.HasIndex(m => m.CompanyId);
            entity.HasIndex(m => new { m.UserId, m.CompanyId }).IsUnique();
            entity.HasOne(m => m.User)
                .WithMany()
                .HasForeignKey(m => m.UserId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(m => m.Company)
                .WithMany()
                .HasForeignKey(m => m.CompanyId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<CompanyInvite>(entity =>
        {
            entity.HasKey(i => i.Id);
            entity.Property(i => i.CompanyId).IsRequired();
            entity.Property(i => i.InvitedByUserId).IsRequired();
            entity.Property(i => i.Email).HasMaxLength(200).IsRequired();
            entity.Property(i => i.Role).HasMaxLength(32).IsRequired();
            entity.Property(i => i.Token).HasMaxLength(64).IsRequired();
            entity.HasIndex(i => i.Token).IsUnique();
            entity.HasIndex(i => new { i.CompanyId, i.Email });
            entity.HasOne(i => i.Company)
                .WithMany()
                .HasForeignKey(i => i.CompanyId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(i => i.InvitedByUser)
                .WithMany()
                .HasForeignKey(i => i.InvitedByUserId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<BankCode>(entity =>
        {
            entity.HasKey(b => b.Id);
            entity.Property(b => b.Country).HasMaxLength(2).IsRequired();
            entity.Property(b => b.Code).HasMaxLength(4).IsRequired();
            entity.Property(b => b.Name).HasMaxLength(300).IsRequired();
            entity.Property(b => b.Bic).HasMaxLength(11);
            entity.HasIndex(b => b.Country);
            entity.HasIndex(b => new { b.Country, b.Code }).IsUnique();
        });
    }
}

using System.Data;
using System.Data.Common;
using Microsoft.EntityFrameworkCore;

namespace Fakturio.Api.Services.Search;

/// <summary>
/// Creates SQLite FTS5 indexes + triggers mirroring Customers / Invoices / Notes / Services.
/// No-op on Postgres (tsvector queries run inline).
/// </summary>
public static class SqliteFtsBootstrap
{
    public const int SchemaVersion = 1;

    public static async Task EnsureAsync(DbContext db, CancellationToken ct = default)
    {
        if (!FullText.IsSqlite(db))
            return;

        var connection = db.Database.GetDbConnection();
        if (connection.State != ConnectionState.Open)
            await connection.OpenAsync(ct);

        await using var tx = await connection.BeginTransactionAsync(ct);
        try
        {
            await ExecAsync(connection, tx, """
                CREATE TABLE IF NOT EXISTS "__FtsMeta" (
                    "Key" TEXT NOT NULL PRIMARY KEY,
                    "Value" TEXT NOT NULL
                );
                """, ct);

            var version = await ScalarAsync(connection, tx, """
                SELECT "Value" FROM "__FtsMeta" WHERE "Key" = 'version';
                """, ct);

            if (version == SchemaVersion.ToString())
            {
                // Rebuild if index was created before seed data (empty FTS, non-empty source).
                if (!await IsStaleEmptyAsync(connection, tx, ct))
                {
                    await tx.CommitAsync(ct);
                    return;
                }
            }

            await DropLegacyAsync(connection, tx, ct);
            await CreateCustomersFtsAsync(connection, tx, ct);
            await CreateInvoicesFtsAsync(connection, tx, ct);
            await CreateNotesFtsAsync(connection, tx, ct);
            await CreateServicesFtsAsync(connection, tx, ct);
            await BackfillAsync(connection, tx, ct);

            await ExecAsync(connection, tx, $"""
                INSERT INTO "__FtsMeta" ("Key", "Value") VALUES ('version', '{SchemaVersion}')
                ON CONFLICT("Key") DO UPDATE SET "Value" = excluded."Value";
                """, ct);

            await tx.CommitAsync(ct);
        }
        catch
        {
            await tx.RollbackAsync(ct);
            throw;
        }
    }

    private static async Task<bool> IsStaleEmptyAsync(
        DbConnection connection,
        DbTransaction tx,
        CancellationToken ct)
    {
        try
        {
            var ftsCount = Convert.ToInt64(
                await ScalarAsync(connection, tx, "SELECT COUNT(*) FROM customers_fts;", ct) ?? "0");
            if (ftsCount > 0)
                return false;
            var srcCount = Convert.ToInt64(
                await ScalarAsync(connection, tx, "SELECT COUNT(*) FROM Customers;", ct) ?? "0");
            return srcCount > 0;
        }
        catch
        {
            return true;
        }
    }

    private static async Task DropLegacyAsync(DbConnection connection, DbTransaction tx, CancellationToken ct)
    {
        string[] triggers =
        [
            "customers_ai", "customers_au", "customers_ad",
            "invoices_ai", "invoices_au", "invoices_ad",
            "notes_ai", "notes_au", "notes_ad",
            "services_ai", "services_au", "services_ad",
        ];
        string[] tables = ["customers_fts", "invoices_fts", "notes_fts", "services_fts"];

        foreach (var name in triggers)
            await ExecAsync(connection, tx, $"DROP TRIGGER IF EXISTS \"{name}\";", ct);
        foreach (var name in tables)
            await ExecAsync(connection, tx, $"DROP TABLE IF EXISTS \"{name}\";", ct);
    }

    private static async Task CreateCustomersFtsAsync(DbConnection connection, DbTransaction tx, CancellationToken ct)
    {
        await ExecAsync(connection, tx, """
            CREATE VIRTUAL TABLE customers_fts USING fts5(
              name, ico, email, city, dic,
              id UNINDEXED,
              company_id UNINDEXED,
              tokenize = 'unicode61'
            );
            """, ct);
        await ExecAsync(connection, tx, """
            CREATE TRIGGER customers_ai AFTER INSERT ON Customers BEGIN
              INSERT INTO customers_fts(name, ico, email, city, dic, id, company_id)
              VALUES (new.Name, new.Ico, new.Email, new.City, new.Dic, new.Id, new.CompanyId);
            END;
            """, ct);
        await ExecAsync(connection, tx, """
            CREATE TRIGGER customers_ad AFTER DELETE ON Customers BEGIN
              DELETE FROM customers_fts WHERE id = old.Id;
            END;
            """, ct);
        await ExecAsync(connection, tx, """
            CREATE TRIGGER customers_au AFTER UPDATE ON Customers BEGIN
              DELETE FROM customers_fts WHERE id = old.Id;
              INSERT INTO customers_fts(name, ico, email, city, dic, id, company_id)
              VALUES (new.Name, new.Ico, new.Email, new.City, new.Dic, new.Id, new.CompanyId);
            END;
            """, ct);
    }

    private static async Task CreateInvoicesFtsAsync(DbConnection connection, DbTransaction tx, CancellationToken ct)
    {
        await ExecAsync(connection, tx, """
            CREATE VIRTUAL TABLE invoices_fts USING fts5(
              number, customer_name, variable_symbol, customer_ico, notes, bank_iban,
              id UNINDEXED,
              company_id UNINDEXED,
              tokenize = 'unicode61'
            );
            """, ct);
        await ExecAsync(connection, tx, """
            CREATE TRIGGER invoices_ai AFTER INSERT ON Invoices BEGIN
              INSERT INTO invoices_fts(number, customer_name, variable_symbol, customer_ico, notes, bank_iban, id, company_id)
              VALUES (new.Number, new.CustomerName, new.VariableSymbol, new.CustomerIco, new.Notes, new.BankIban, new.Id, new.CompanyId);
            END;
            """, ct);
        await ExecAsync(connection, tx, """
            CREATE TRIGGER invoices_ad AFTER DELETE ON Invoices BEGIN
              DELETE FROM invoices_fts WHERE id = old.Id;
            END;
            """, ct);
        await ExecAsync(connection, tx, """
            CREATE TRIGGER invoices_au AFTER UPDATE ON Invoices BEGIN
              DELETE FROM invoices_fts WHERE id = old.Id;
              INSERT INTO invoices_fts(number, customer_name, variable_symbol, customer_ico, notes, bank_iban, id, company_id)
              VALUES (new.Number, new.CustomerName, new.VariableSymbol, new.CustomerIco, new.Notes, new.BankIban, new.Id, new.CompanyId);
            END;
            """, ct);
    }

    private static async Task CreateNotesFtsAsync(DbConnection connection, DbTransaction tx, CancellationToken ct)
    {
        await ExecAsync(connection, tx, """
            CREATE VIRTUAL TABLE notes_fts USING fts5(
              title, body,
              id UNINDEXED,
              company_id UNINDEXED,
              tokenize = 'unicode61'
            );
            """, ct);
        await ExecAsync(connection, tx, """
            CREATE TRIGGER notes_ai AFTER INSERT ON Notes BEGIN
              INSERT INTO notes_fts(title, body, id, company_id)
              VALUES (new.Title, new.Body, new.Id, new.CompanyId);
            END;
            """, ct);
        await ExecAsync(connection, tx, """
            CREATE TRIGGER notes_ad AFTER DELETE ON Notes BEGIN
              DELETE FROM notes_fts WHERE id = old.Id;
            END;
            """, ct);
        await ExecAsync(connection, tx, """
            CREATE TRIGGER notes_au AFTER UPDATE ON Notes BEGIN
              DELETE FROM notes_fts WHERE id = old.Id;
              INSERT INTO notes_fts(title, body, id, company_id)
              VALUES (new.Title, new.Body, new.Id, new.CompanyId);
            END;
            """, ct);
    }

    private static async Task CreateServicesFtsAsync(DbConnection connection, DbTransaction tx, CancellationToken ct)
    {
        await ExecAsync(connection, tx, """
            CREATE VIRTUAL TABLE services_fts USING fts5(
              description,
              id UNINDEXED,
              company_id UNINDEXED,
              tokenize = 'unicode61'
            );
            """, ct);
        await ExecAsync(connection, tx, """
            CREATE TRIGGER services_ai AFTER INSERT ON "ServiceCatalogItems" BEGIN
              INSERT INTO services_fts(description, id, company_id)
              VALUES (new.Description, new.Id, new.CompanyId);
            END;
            """, ct);
        await ExecAsync(connection, tx, """
            CREATE TRIGGER services_ad AFTER DELETE ON "ServiceCatalogItems" BEGIN
              DELETE FROM services_fts WHERE id = old.Id;
            END;
            """, ct);
        await ExecAsync(connection, tx, """
            CREATE TRIGGER services_au AFTER UPDATE ON "ServiceCatalogItems" BEGIN
              DELETE FROM services_fts WHERE id = old.Id;
              INSERT INTO services_fts(description, id, company_id)
              VALUES (new.Description, new.Id, new.CompanyId);
            END;
            """, ct);
    }

    private static async Task BackfillAsync(DbConnection connection, DbTransaction tx, CancellationToken ct)
    {
        await ExecAsync(connection, tx, """
            INSERT INTO customers_fts(name, ico, email, city, dic, id, company_id)
            SELECT Name, Ico, Email, City, Dic, Id, CompanyId FROM Customers;
            """, ct);
        await ExecAsync(connection, tx, """
            INSERT INTO invoices_fts(number, customer_name, variable_symbol, customer_ico, notes, bank_iban, id, company_id)
            SELECT Number, CustomerName, VariableSymbol, CustomerIco, Notes, BankIban, Id, CompanyId FROM Invoices;
            """, ct);
        await ExecAsync(connection, tx, """
            INSERT INTO notes_fts(title, body, id, company_id)
            SELECT Title, Body, Id, CompanyId FROM Notes;
            """, ct);
        await ExecAsync(connection, tx, """
            INSERT INTO services_fts(description, id, company_id)
            SELECT Description, Id, CompanyId FROM "ServiceCatalogItems";
            """, ct);
    }

    private static async Task ExecAsync(
        DbConnection connection,
        DbTransaction tx,
        string sql,
        CancellationToken ct)
    {
        await using var cmd = connection.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = sql;
        await cmd.ExecuteNonQueryAsync(ct);
    }

    private static async Task<string?> ScalarAsync(
        DbConnection connection,
        DbTransaction tx,
        string sql,
        CancellationToken ct)
    {
        await using var cmd = connection.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = sql;
        var result = await cmd.ExecuteScalarAsync(ct);
        return result?.ToString();
    }
}

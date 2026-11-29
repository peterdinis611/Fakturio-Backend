namespace Fakturio.Api.Configuration;

public sealed class DatabaseOptions
{
    public const string SectionName = "Database";

    /// <summary>Sqlite (default) | Postgres</summary>
    public string Provider { get; set; } = "Sqlite";
}

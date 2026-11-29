using Fakturio.Api.Services.Search;

namespace Fakturio.Api.Tests;

public class FullTextTests
{
    [Fact]
    public void ToSqliteMatch_builds_prefix_and_query()
    {
        var match = FullText.ToSqliteMatch("Atelier Studio");
        Assert.Equal("Atelier* AND Studio*", match);
    }

    [Fact]
    public void ToPostgresTsQuery_builds_prefix_and_query()
    {
        var ts = FullText.ToPostgresTsQuery("FA2026002 cafe");
        Assert.Equal("fa2026002:* & cafe:*", ts);
    }

    [Fact]
    public void Tokenize_strips_unsafe_chars_and_dedupes()
    {
        var tokens = FullText.Tokenize("  Foo! Foo  bar@x.com ");
        Assert.Equal(2, tokens.Count);
        Assert.Contains(tokens, t => t.Equals("Foo", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(tokens, t => t.Contains("bar", StringComparison.OrdinalIgnoreCase));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("!!!")]
    public void Empty_terms_yield_null_match(string term)
    {
        Assert.Null(FullText.ToSqliteMatch(term));
        Assert.Null(FullText.ToPostgresTsQuery(term));
    }
}

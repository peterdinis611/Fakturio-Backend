using Fakturio.Api.Dtos;
using Fakturio.Api.Mapping;
using Fakturio.Api.Models;
using Fakturio.Api.Services.Notes;
using Fakturio.Api.Validation;

namespace Fakturio.Api.Tests;

public class NoteValidationTests
{
    private readonly CreateNoteRequestValidator _create = new();
    private readonly UpdateNoteRequestValidator _update = new();

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Create_rejects_blank_title(string? title)
    {
        var result = _create.Validate(new CreateNoteRequest(title!, null, null, null));
        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.PropertyName == "Title");
    }

    [Fact]
    public void Create_accepts_html_and_markdown_format()
    {
        Assert.True(_create.Validate(new CreateNoteRequest("A", "x", "html", false)).IsValid);
        Assert.True(_create.Validate(new CreateNoteRequest("A", "x", "markdown", false)).IsValid);
        Assert.False(_create.Validate(new CreateNoteRequest("A", "x", "rtf", false)).IsValid);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Update_rejects_blank_title_when_provided(string title)
    {
        var result = _update.Validate(new UpdateNoteRequest(title, null, null, null));
        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.PropertyName == "Title");
    }

    [Fact]
    public void Update_allows_omitted_title()
    {
        Assert.True(_update.Validate(new UpdateNoteRequest(null, "body", "markdown", true)).IsValid);
    }

    [Fact]
    public void Html_sanitizer_strips_script_and_unsafe_css()
    {
        var dirty =
            "<p style=\"color:red;position:fixed;background-image:url(javascript:alert(1))\">ok</p>"
            + "<script>alert(1)</script>";
        var clean = NoteHtmlSanitizer.Sanitize(dirty);
        Assert.DoesNotContain("<script", clean, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("position", clean, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("javascript", clean, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("ok", clean, StringComparison.Ordinal);
        Assert.Contains("color", clean, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Markdown_sanitizer_strips_nuls_and_normalizes_newlines()
    {
        var clean = NoteMarkdownSanitizer.Sanitize("# Hi\r\n\0**x**\r");
        Assert.Equal("# Hi\n**x**", clean);
        Assert.DoesNotContain('\0', clean);
    }

    [Fact]
    public void Mapper_re_sanitizes_body_when_format_changes_without_new_body()
    {
        var note = NoteMapper.FromCreate(
            new CreateNoteRequest("T", "<script>x</script><p>hi</p>", "html", false));
        Assert.DoesNotContain("<script", note.Body, StringComparison.OrdinalIgnoreCase);

        // Store raw markdown-looking HTML payload then switch format alone.
        note.Body = "<script>evil</script># Hello";
        note.BodyFormat = NoteBodyFormats.Html;

        NoteMapper.ApplyUpdate(note, new UpdateNoteRequest(null, null, "markdown", null));
        Assert.Equal(NoteBodyFormats.Markdown, note.BodyFormat);
        Assert.DoesNotContain('\0', note.Body);
        // Markdown path does not HTML-strip tags; script text remains as source text (render escapes).
        Assert.Contains("# Hello", note.Body, StringComparison.Ordinal);

        NoteMapper.ApplyUpdate(note, new UpdateNoteRequest(null, null, "html", null));
        Assert.Equal(NoteBodyFormats.Html, note.BodyFormat);
        Assert.DoesNotContain("<script", note.Body, StringComparison.OrdinalIgnoreCase);
    }
}

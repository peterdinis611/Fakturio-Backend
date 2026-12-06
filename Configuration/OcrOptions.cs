namespace Fakturio.Api.Configuration;

public sealed class OcrOptions
{
    public const string SectionName = "Ocr";

    /// <summary>When false, OCR endpoints return 501.</summary>
    public bool Enabled { get; set; }

    /// <summary>
    /// Optional OpenAI-compatible vision endpoint for receipt parsing.
    /// When empty, heuristic text/PDF extraction is used.
    /// </summary>
    public string? VisionApiBaseUrl { get; set; }

    public string? VisionApiKey { get; set; }

    public string VisionModel { get; set; } = "gpt-4o-mini";

    public int TimeoutSeconds { get; set; } = 60;
}

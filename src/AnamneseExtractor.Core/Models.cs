namespace AnamneseExtractor.Core;

/// <summary>One extracted value. <see cref="Label"/> is the human-readable field name used as the Excel row label.</summary>
public sealed record FieldValue(string Label, string Value, int Page, double Top, double Left);

/// <summary>A rectangle in PDF user space (points, origin bottom-left).</summary>
public readonly record struct PdfBox(double Left, double Bottom, double Right, double Top)
{
    public double Width => Right - Left;
    public double Height => Top - Bottom;

    public PdfBox Union(PdfBox o) =>
        new(Math.Min(Left, o.Left), Math.Min(Bottom, o.Bottom), Math.Max(Right, o.Right), Math.Max(Top, o.Top));

    public PdfBox Inflate(double d) => new(Left - d, Bottom - d, Right + d, Top + d);

    public bool Intersects(PdfBox o) => Left < o.Right && o.Left < Right && Bottom < o.Top && o.Bottom < Top;
}

/// <summary>
/// Images found on one page, plus markings (annotations) that overlap them.
/// <paramref name="CropBox"/> is the visible page area, needed to map the region onto the rendered bitmap.
/// </summary>
public sealed record PageImageRegion(int Page, PdfBox Region, PdfBox CropBox);

public enum ExtractionErrorKind
{
    NotPdf,
    Damaged,
    Encrypted,
    Locked,
    NoFormFields,
    Unexpected,
}

/// <summary>Everything read from one PDF file.</summary>
public sealed class ExtractedForm
{
    public required string FilePath { get; init; }
    public string FileName => Path.GetFileName(FilePath);

    public IReadOnlyList<FieldValue> Fields { get; init; } = [];
    public IReadOnlyList<PageImageRegion> ImageRegions { get; init; } = [];

    public ExtractionErrorKind? Error { get; init; }

    public bool Succeeded => Error is null;
    public bool HasImages => ImageRegions.Count > 0;

    public string? GetValue(string label) =>
        Fields.FirstOrDefault(f => string.Equals(f.Label, label, StringComparison.OrdinalIgnoreCase))?.Value;
}

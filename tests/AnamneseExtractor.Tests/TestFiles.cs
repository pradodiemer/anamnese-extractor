using AnamneseExtractor.Core;
using PdfSharp.Pdf;
using PdfSharp.Pdf.Advanced;
using PdfSharp.Pdf.IO;

namespace AnamneseExtractor.Tests;

/// <summary>Locates the blank sample forms and creates filled copies with fake data, like a PDF reader would.</summary>
public static class TestFiles
{
    public const string G20 = "Anamnesebogen G 20+.pdf";
    public const string G24 = "Anamnesebogen G 24.pdf";
    public const string G25 = "Anamnesebogen G 25.pdf";
    public const string G35 = "G 35.pdf";
    public const string G37 = "Anamnesebogen G 37.pdf";
    public const string Freien = "Anamnese_Arbeitsmedizinische Vorsorge_Arbeiten im Freien 2025.pdf";

    public static readonly string[] AllBlank = [G20, G24, G25, G35, G37, Freien];

    public static string BlankFolder { get; } = FindBlankFolder();

    public static string Blank(string name) => Path.Combine(BlankFolder, name);

    public static string NewTempFolder()
    {
        string dir = Path.Combine(Path.GetTempPath(), "anamnese-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        return dir;
    }

    /// <summary>Copies a blank form to <paramref name="target"/> and fills it.</summary>
    public static string Fill(string blankName, string target, Action<FormFiller> fill)
    {
        using var doc = PdfReader.Open(Blank(blankName), PdfDocumentOpenMode.Modify);
        var filler = new FormFiller(doc);
        fill(filler);
        doc.Save(target);
        return target;
    }

    /// <summary>
    /// Walks up from the output folder; if the build output lives elsewhere (e.g. --artifacts-path), falls back to
    /// ANAMNESE_SAMPLES_DIR and then to the repository this source file was compiled from.
    /// </summary>
    private static string FindBlankFolder()
    {
        if (FindUpwards(AppContext.BaseDirectory) is { } fromOutput)
        {
            return fromOutput;
        }

        if (Environment.GetEnvironmentVariable("ANAMNESE_SAMPLES_DIR") is { Length: > 0 } env && Directory.Exists(env))
        {
            return env;
        }

        if (FindUpwards(SourceDirectory()) is { } fromSource)
        {
            return fromSource;
        }

        throw new DirectoryNotFoundException("samples/blank nicht gefunden.");
    }

    private static string? FindUpwards(string? start)
    {
        var dir = string.IsNullOrEmpty(start) ? null : new DirectoryInfo(start);
        while (dir is not null)
        {
            string candidate = Path.Combine(dir.FullName, "samples", "blank");
            if (Directory.Exists(candidate))
            {
                return candidate;
            }

            dir = dir.Parent;
        }

        return null;
    }

    private static string? SourceDirectory([System.Runtime.CompilerServices.CallerFilePath] string sourceFile = "") =>
        Path.GetDirectoryName(sourceFile);
}

public sealed class FormFiller
{
    private readonly PdfDocument doc;
    private readonly Dictionary<string, PdfDictionary> fields = new(StringComparer.Ordinal);

    public FormFiller(PdfDocument doc)
    {
        this.doc = doc;
        var acro = Resolve(doc.Internals.Catalog.Elements["/AcroForm"])!;
        acro.Elements.SetBoolean("/NeedAppearances", true);
        foreach (var item in acro.Elements.GetArray("/Fields")!.Elements)
        {
            Collect(Resolve(item)!, null);
        }
    }

    public FormFiller Text(string name, string value)
    {
        Field(name).Elements.SetString("/V", value);
        return this;
    }

    public FormFiller Check(string name)
    {
        var f = Field(name);
        string on = OnState(f) ?? "Yes";
        f.Elements.SetName("/V", "/" + on);
        f.Elements.SetName("/AS", "/" + on);
        return this;
    }

    /// <summary>Selects the radio button with index <paramref name="widgetIndex"/> in the group's Kids array.</summary>
    public FormFiller Radio(string name, int widgetIndex)
    {
        var group = Field(name);
        var kids = group.Elements.GetArray("/Kids")!.Elements.Select(k => Resolve(k)!).ToList();
        string on = OnState(kids[widgetIndex])!;
        group.Elements.SetName("/V", "/" + on);
        for (int i = 0; i < kids.Count; i++)
        {
            kids[i].Elements.SetName("/AS", i == widgetIndex ? "/" + on : "/Off");
        }

        return this;
    }

    public FormFiller Rename(string name, string newName)
    {
        Field(name).Elements.SetString("/T", newName);
        return this;
    }

    /// <summary>Adds a red square markup annotation (as drawn with a reader's shape tool).</summary>
    public FormFiller Square(int pageNumber, double left, double bottom, double right, double top)
    {
        var page = doc.Pages[pageNumber - 1];
        var annot = new PdfDictionary(doc);
        annot.Elements.SetName("/Type", "/Annot");
        annot.Elements.SetName("/Subtype", "/Square");
        annot.Elements["/Rect"] = new PdfArray(doc, new PdfReal(left), new PdfReal(bottom), new PdfReal(right), new PdfReal(top));
        annot.Elements["/C"] = new PdfArray(doc, new PdfReal(1), new PdfReal(0), new PdfReal(0));
        annot.Elements["/IC"] = new PdfArray(doc, new PdfReal(1), new PdfReal(0), new PdfReal(0));
        var border = new PdfDictionary(doc);
        border.Elements.SetInteger("/W", 3);
        annot.Elements["/BS"] = border;
        annot.Elements.SetInteger("/F", 4);

        // Readers always save an appearance stream with their drawings; renderers draw that stream.
        double w = right - left, h = top - bottom;
        AttachAppearance(annot, w, h, FormattableString.Invariant($"1 0 0 rg 0 0 {w} {h} re f"));
        AddAnnotation(page, annot);
        return this;
    }

    /// <summary>Adds a blue freehand circle (Ink annotation, as drawn with a reader's pen tool).</summary>
    public FormFiller InkCircle(int pageNumber, double centerX, double centerY, double radius)
    {
        var page = doc.Pages[pageNumber - 1];
        var points = Enumerable.Range(0, 25)
            .Select(i => 2 * Math.PI * i / 24)
            .Select(a => (X: centerX + radius * Math.Cos(a), Y: centerY + radius * 0.85 * Math.Sin(a)))
            .ToList();
        double left = centerX - radius - 3, bottom = centerY - radius - 3, right = centerX + radius + 3, top = centerY + radius + 3;

        var annot = new PdfDictionary(doc);
        annot.Elements.SetName("/Type", "/Annot");
        annot.Elements.SetName("/Subtype", "/Ink");
        annot.Elements["/Rect"] = new PdfArray(doc, new PdfReal(left), new PdfReal(bottom), new PdfReal(right), new PdfReal(top));
        annot.Elements["/C"] = new PdfArray(doc, new PdfReal(0), new PdfReal(0), new PdfReal(1));
        var inkList = new PdfArray(doc, points.SelectMany(p => new PdfItem[] { new PdfReal(p.X), new PdfReal(p.Y) }).ToArray());
        annot.Elements["/InkList"] = new PdfArray(doc, inkList);
        var border = new PdfDictionary(doc);
        border.Elements.SetInteger("/W", 2);
        annot.Elements["/BS"] = border;
        annot.Elements.SetInteger("/F", 4);

        // Appearance stream in coordinates relative to the annotation's lower-left corner.
        var path = new System.Text.StringBuilder("0 0 1 RG 2 w ");
        for (int i = 0; i < points.Count; i++)
        {
            path.Append(FormattableString.Invariant($"{points[i].X - left:0.##} {points[i].Y - bottom:0.##} {(i == 0 ? "m" : "l")} "));
        }

        path.Append('S');
        AttachAppearance(annot, right - left, top - bottom, path.ToString());
        AddAnnotation(page, annot);
        return this;
    }

    private void AttachAppearance(PdfDictionary annot, double width, double height, string content)
    {
        var appearance = new PdfDictionary(doc);
        appearance.Elements.SetName("/Type", "/XObject");
        appearance.Elements.SetName("/Subtype", "/Form");
        appearance.Elements["/BBox"] = new PdfArray(doc, new PdfReal(0), new PdfReal(0), new PdfReal(width), new PdfReal(height));
        appearance.CreateStream(System.Text.Encoding.ASCII.GetBytes(content));
        doc.Internals.AddObject(appearance);
        var ap = new PdfDictionary(doc);
        ap.Elements["/N"] = appearance.Reference;
        annot.Elements["/AP"] = ap;
    }

    private void AddAnnotation(PdfPage page, PdfDictionary annot)
    {
        doc.Internals.AddObject(annot);
        var annots = page.Elements.GetArray("/Annots");
        if (annots is null)
        {
            annots = new PdfArray(doc);
            page.Elements["/Annots"] = annots;
        }

        annots.Elements.Add(annot.Reference!);
    }

    private PdfDictionary Field(string name) =>
        fields.TryGetValue(name, out var f) ? f : throw new KeyNotFoundException($"Feld '{name}' nicht gefunden. Vorhanden: {string.Join(" | ", fields.Keys)}");

    private void Collect(PdfDictionary field, string? parent)
    {
        string? raw = field.Elements.GetString("/T");
        string part = PdfNameDecoder.Decode(raw);
        string name = string.IsNullOrEmpty(parent) ? part : string.IsNullOrEmpty(part) ? parent : $"{parent}.{part}";

        var kids = field.Elements.GetArray("/Kids");
        bool hasNamedKids = kids is not null && kids.Elements.Select(Resolve).Any(k => k!.Elements.ContainsKey("/T"));
        if (hasNamedKids)
        {
            foreach (var k in kids!.Elements)
            {
                Collect(Resolve(k)!, name);
            }
        }
        else if (!string.IsNullOrEmpty(raw) || !fields.ContainsKey(name.Trim()))
        {
            fields[name.Trim()] = field;
        }
    }

    private static string? OnState(PdfDictionary widget)
    {
        var ap = Resolve(widget.Elements["/AP"]);
        var n = ap is null ? null : Resolve(ap.Elements["/N"]);
        return n?.Elements.Keys.Select(k => k.TrimStart('/')).FirstOrDefault(k => k != "Off");
    }

    private static PdfDictionary? Resolve(PdfItem? item) => item switch
    {
        PdfReference r => r.Value as PdfDictionary,
        PdfDictionary d => d,
        _ => null,
    };
}

using System.Text.RegularExpressions;
using UglyToad.PdfPig;
using UglyToad.PdfPig.AcroForms.Fields;
using UglyToad.PdfPig.Content;
using UglyToad.PdfPig.Core;
using UglyToad.PdfPig.Exceptions;
using UglyToad.PdfPig.Tokens;

namespace AnamneseExtractor.Core;

/// <summary>Reads all form fields of a filled PDF in reading order, plus where its images are.</summary>
public static class FieldExtractor
{
    public const string Checked = "X";

    /// <summary>Images smaller than this (points, both sides) are ignored, e.g. logos or icons.</summary>
    private const double MinImageSide = 30;
    private const double ImageMargin = 10;
    private const double LineTolerance = 4;
    private const int MaxFieldDepth = 64;

    private static readonly Regex GenericOnState = new(
        @"^(\d+|yes|on|off|auswahl\s*\d+|choice\s*\d+|option\s*\d+|optionsfeld\s*\d+|markierfeld\s*\d+)$",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public static ExtractedForm Extract(string filePath)
    {
        byte[] bytes;
        try
        {
            bytes = File.ReadAllBytes(filePath);
        }
        catch (IOException)
        {
            return Failed(filePath, ExtractionErrorKind.Locked);
        }
        catch (UnauthorizedAccessException)
        {
            return Failed(filePath, ExtractionErrorKind.Locked);
        }
        catch (Exception)
        {
            // Empty or invalid path ("", "a\0b.pdf", …): report it, never throw.
            return Failed(filePath, ExtractionErrorKind.Unexpected);
        }

        if (!LooksLikePdf(bytes))
        {
            return Failed(filePath, ExtractionErrorKind.NotPdf);
        }

        try
        {
            using var doc = PdfDocument.Open(bytes);
            return Extract(filePath, doc);
        }
        catch (PdfDocumentEncryptedException)
        {
            return Failed(filePath, ExtractionErrorKind.Encrypted);
        }
        catch (Exception ex) when (ex.Message.Contains("password", StringComparison.OrdinalIgnoreCase)
                                   || ex.Message.Contains("encrypt", StringComparison.OrdinalIgnoreCase))
        {
            return Failed(filePath, ExtractionErrorKind.Encrypted);
        }
        catch (Exception)
        {
            return Failed(filePath, ExtractionErrorKind.Damaged);
        }
    }

    private static ExtractedForm Extract(string filePath, PdfDocument doc)
    {
        if (!doc.TryGetForm(out var form) || form.Fields.Count == 0)
        {
            return Failed(filePath, ExtractionErrorKind.NoFormFields);
        }

        var ctx = new Context(doc);
        var raw = new List<FieldValue>();
        foreach (var field in form.Fields)
        {
            Walk(field, parentName: null, ctx, raw);
        }

        if (raw.Count == 0)
        {
            return Failed(filePath, ExtractionErrorKind.NoFormFields);
        }

        return new ExtractedForm
        {
            FilePath = filePath,
            Fields = MakeLabelsUnique(SortReadingOrder(raw)),
            ImageRegions = FindImageRegions(doc),
        };
    }

    private static ExtractedForm Failed(string filePath, ExtractionErrorKind kind) =>
        new() { FilePath = filePath, Error = kind };

    private static bool LooksLikePdf(byte[] bytes)
    {
        // The header may be preceded by a few junk bytes; readers accept it within the first 1 KB.
        int n = Math.Min(bytes.Length, 1024) - 3;
        for (int i = 0; i < n; i++)
        {
            if (bytes[i] == '%' && bytes[i + 1] == 'P' && bytes[i + 2] == 'D' && bytes[i + 3] == 'F')
            {
                return true;
            }
        }

        return false;
    }

    // ---------------------------------------------------------------- fields

    private static void Walk(AcroFieldBase field, string? parentName, Context ctx, List<FieldValue> output, int depth = 0)
    {
        // A crafted file can nest fields endlessly (or in a cycle); real forms are a few levels deep.
        if (depth > MaxFieldDepth)
        {
            return;
        }

        // Parts are not trimmed: "Hauterkrankungen i" + "d" + " Familie?" must give "Hauterkrankungen i.d. Familie?".
        string part = PdfNameDecoder.Decode(field.Information.PartialName);
        string name = string.IsNullOrEmpty(parentName) ? part : string.IsNullOrEmpty(part) ? parentName : $"{parentName}.{part}";

        switch (field)
        {
            case AcroTextField text:
                Add(output, name, NormalizeText(text.Value), field);
                break;

            case AcroCheckboxField:
                Add(output, name, IsOn(field.Dictionary, ctx) ? Checked : string.Empty, field);
                break;

            case AcroCheckboxesField boxes:
                var kids = boxes.Children.ToList();
                bool anyOn = kids.Any(k => IsOn(k.Dictionary, ctx)) || IsOn(boxes.Dictionary, ctx, valueOnly: true);
                Add(output, name, anyOn ? Checked : string.Empty, FirstPositioned(kids) ?? field);
                break;

            case AcroRadioButtonsField radios:
                var widgets = radios.Children.ToList();
                Add(output, name, RadioValue(radios, widgets, ctx), FirstPositioned(widgets) ?? field);
                break;

            case AcroComboBoxField combo:
                Add(output, name, string.Join(", ", combo.SelectedOptions ?? []), field);
                break;

            case AcroListBoxField list:
                Add(output, name, string.Join(", ", list.SelectedOptions ?? []), field);
                break;

            case AcroNonTerminalField group:
                foreach (var child in group.Children)
                {
                    Walk(child, name, ctx, output, depth + 1);
                }

                break;

            // Push buttons, signatures and unknown types hold no data.
        }
    }

    private static void Add(List<FieldValue> output, string label, string value, AcroFieldBase positioned)
    {
        label = label.Trim();
        if (string.IsNullOrWhiteSpace(label))
        {
            label = "(ohne Namen)";
        }

        int page = positioned.PageNumber ?? int.MaxValue;
        var b = positioned.Bounds;
        output.Add(new FieldValue(label, value, page, b?.Top ?? 0, b?.Left ?? 0));
    }

    private static AcroFieldBase? FirstPositioned(IEnumerable<AcroFieldBase> widgets) =>
        widgets.Where(w => w.PageNumber is not null && w.Bounds is not null)
               .OrderBy(w => w.PageNumber)
               .ThenByDescending(w => w.Bounds!.Value.Top)
               .ThenBy(w => w.Bounds!.Value.Left)
               .FirstOrDefault();

    private static string NormalizeText(string? s) =>
        (s ?? string.Empty).Replace("\r\n", "\n").Replace('\r', '\n').Trim();

    /// <summary>A check box or radio widget is "on" when its appearance state (or value) is anything but Off.</summary>
    private static bool IsOn(DictionaryToken dict, Context ctx, bool valueOnly = false)
    {
        if (!valueOnly && ctx.GetName(dict, NameToken.As) is { } state)
        {
            return !IsOff(state);
        }

        return ctx.GetName(dict, NameToken.V) is { } v && !IsOff(v);
    }

    private static bool IsOff(string name) => name.Length == 0 || name.Equals("Off", StringComparison.OrdinalIgnoreCase);

    // ---------------------------------------------------------------- radio buttons

    private static string RadioValue(AcroRadioButtonsField group, List<AcroFieldBase> widgets, Context ctx)
    {
        if (widgets.Count == 0)
        {
            return string.Empty;
        }

        string? groupValue = ctx.GetName(group.Dictionary, NameToken.V);
        var onStates = widgets.Select(w => ctx.OnState(w.Dictionary)).ToList();

        var selected = new List<int>();
        for (int i = 0; i < widgets.Count; i++)
        {
            string? asState = ctx.GetName(widgets[i].Dictionary, NameToken.As);
            bool on = asState is not null
                ? !IsOff(asState)
                : groupValue is not null && !IsOff(groupValue) && groupValue == onStates[i];
            if (on)
            {
                selected.Add(i);
            }
        }

        if (selected.Count == 0)
        {
            return string.Empty;
        }

        var labels = OptionLabels(widgets, onStates, ctx);
        return string.Join(", ", selected.Select(i => labels[i]).Distinct());
    }

    /// <summary>
    /// Readable label for each option of a radio group. The export names in these forms are generic ("1", "2", "Yes"),
    /// so the label printed next to each button is used: either right of it ("◯ Ja") or left of it ("Ja ◯"),
    /// whichever side gives every button its own label.
    /// </summary>
    private static string[] OptionLabels(List<AcroFieldBase> widgets, List<string?> onStates, Context ctx)
    {
        var decoded = onStates.Select(s => s is null ? null : PdfNameDecoder.Decode(s)).ToList();
        if (decoded.All(s => s is not null && !GenericOnState.IsMatch(s)) && decoded.Distinct().Count() == decoded.Count)
        {
            return decoded.Select(s => s!).ToArray();
        }

        var boxes = widgets.Select(w => w.Bounds).ToList();
        var right = new (string Text, double Gap)?[widgets.Count];
        var left = new (string Text, double Gap)?[widgets.Count];
        for (int i = 0; i < widgets.Count; i++)
        {
            if (widgets[i].PageNumber is int page && boxes[i] is PdfRectangle box)
            {
                var others = boxes.Where((b, j) => j != i && b is not null).Select(b => b!.Value).ToList();
                right[i] = ctx.PhraseBeside(page, box, toRight: true, others);
                left[i] = ctx.PhraseBeside(page, box, toRight: false, others);
            }
        }

        bool rightOk = SideUsable(right);
        bool leftOk = SideUsable(left);
        (string Text, double Gap)?[] chosen;
        if (rightOk && leftOk)
        {
            // Prefer the right side on a near-tie: "◯ Ja" is the more common layout.
            chosen = right.Max(x => x!.Value.Gap) <= left.Max(x => x!.Value.Gap) + 1 ? right : left;
        }
        else if (rightOk || leftOk)
        {
            chosen = rightOk ? right : left;
        }
        else
        {
            chosen = right.Count(x => x is not null) >= left.Count(x => x is not null) ? right : left;
        }

        var result = new string[widgets.Count];
        for (int i = 0; i < widgets.Count; i++)
        {
            result[i] = chosen[i]?.Text
                ?? (decoded[i] is { } d && !GenericOnState.IsMatch(d) ? d : $"Option {i + 1}");
        }

        return result;
    }

    private static bool SideUsable((string Text, double Gap)?[] side)
    {
        if (side.Any(x => x is null))
        {
            return false;
        }

        // A single button can't be checked for distinct labels; with several, the labels must differ.
        return side.Length == 1 || side.Select(x => x!.Value.Text).Distinct(StringComparer.OrdinalIgnoreCase).Count() == side.Length;
    }

    // ---------------------------------------------------------------- order

    /// <summary>Page, then top to bottom (items within a few points count as one line), then left to right.</summary>
    internal static List<FieldValue> SortReadingOrder(IEnumerable<FieldValue> fields)
    {
        var sorted = fields.OrderBy(f => f.Page).ThenByDescending(f => f.Top).ToList();
        var result = new List<FieldValue>(sorted.Count);
        int i = 0;
        while (i < sorted.Count)
        {
            var first = sorted[i];
            var line = new List<FieldValue>();
            while (i < sorted.Count && sorted[i].Page == first.Page && first.Top - sorted[i].Top <= LineTolerance)
            {
                line.Add(sorted[i]);
                i++;
            }

            result.AddRange(line.OrderBy(f => f.Left));
        }

        return result;
    }

    /// <summary>
    /// Repeated labels get " (2)", " (3)", …; a suffixed label never takes the name of another field
    /// (e.g. a real field "Name (2)"), because Excel rows are looked up by label.
    /// </summary>
    private static List<FieldValue> MakeLabelsUnique(List<FieldValue> fields)
    {
        var original = new HashSet<string>(fields.Select(f => f.Label), StringComparer.OrdinalIgnoreCase);
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var nextSuffix = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var result = new List<FieldValue>(fields.Count);
        foreach (var f in fields)
        {
            if (used.Add(f.Label))
            {
                result.Add(f);
                continue;
            }

            int n = nextSuffix.GetValueOrDefault(f.Label, 2);
            string label;
            do
            {
                label = $"{f.Label} ({n++})";
            }
            while (used.Contains(label) || original.Contains(label));

            nextSuffix[f.Label] = n;
            used.Add(label);
            result.Add(f with { Label = label });
        }

        return result;
    }

    // ---------------------------------------------------------------- images

    private static List<PageImageRegion> FindImageRegions(PdfDocument doc)
    {
        var regions = new List<PageImageRegion>();
        for (int p = 1; p <= doc.NumberOfPages; p++)
        {
            var page = doc.GetPage(p);
            var imageBoxes = page.GetImages()
                .Select(img => ToBox(img.BoundingBox))
                .Where(b => b.Width >= MinImageSide && b.Height >= MinImageSide)
                .ToList();
            if (imageBoxes.Count == 0)
            {
                continue;
            }

            var crop = ToBox(page.CropBox.Bounds);
            var region = imageBoxes.Aggregate((a, b) => a.Union(b)).Inflate(ImageMargin);

            // Include markings that touch the drawings, so nothing drawn on the edge is cut off.
            foreach (var annot in page.GetAnnotations())
            {
                string type = annot.Type.ToString();
                if (type is "Widget" or "Link" or "Popup")
                {
                    continue;
                }

                var box = ToBox(annot.Rectangle);
                if (box.Intersects(region))
                {
                    region = region.Union(box.Inflate(2));
                }
            }

            region = new PdfBox(
                Math.Max(region.Left, crop.Left),
                Math.Max(region.Bottom, crop.Bottom),
                Math.Min(region.Right, crop.Right),
                Math.Min(region.Top, crop.Top));
            regions.Add(new PageImageRegion(p, region, crop));
        }

        return regions;
    }

    private static PdfBox ToBox(PdfRectangle r) =>
        new(Math.Min(r.Left, r.Right), Math.Min(r.Bottom, r.Top), Math.Max(r.Left, r.Right), Math.Max(r.Bottom, r.Top));

    // ---------------------------------------------------------------- helpers bound to one document

    private sealed class Context(PdfDocument doc)
    {
        private const double MaxLabelGap = 25;
        private const double MaxWordGap = 5;
        // "85 – 89 dB ( A )" is 7 words; the gap rule (MaxWordGap) keeps phrases from running into the next label.
        private const int MaxPhraseWords = 10;

        private readonly Dictionary<int, IReadOnlyList<Word>> wordsByPage = [];

        public IToken? Resolve(IToken? token)
        {
            int guard = 0;
            while (token is IndirectReferenceToken r && guard++ < 10)
            {
                token = doc.Structure.GetObject(r.Data)?.Data;
            }

            return token;
        }

        public string? GetName(DictionaryToken dict, NameToken key)
        {
            if (!dict.TryGet(key, out var token))
            {
                return null;
            }

            return Resolve(token) switch
            {
                NameToken n => n.Data,
                StringToken s => s.Data,
                _ => null,
            };
        }

        /// <summary>The non-Off appearance name of a widget, i.e. the value it stands for when selected.</summary>
        public string? OnState(DictionaryToken widget)
        {
            if (!widget.TryGet(NameToken.Ap, out var apToken) || Resolve(apToken) is not DictionaryToken ap)
            {
                return null;
            }

            foreach (var key in new[] { NameToken.N, NameToken.D })
            {
                if (ap.TryGet(key, out var stateToken) && Resolve(stateToken) is DictionaryToken states)
                {
                    var on = states.Data.Keys.FirstOrDefault(k => !IsOff(k));
                    if (on is not null)
                    {
                        return on;
                    }
                }
            }

            return null;
        }

        /// <summary>The printed phrase directly right or left of a widget on the same line, if close enough.</summary>
        public (string Text, double Gap)? PhraseBeside(int page, PdfRectangle widget, bool toRight, List<PdfRectangle> otherWidgets)
        {
            var words = Words(page);
            double cy = (widget.Bottom + widget.Top) / 2;
            double h = Math.Abs(widget.Top - widget.Bottom);

            var sameLine = words.Where(w =>
            {
                var b = w.BoundingBox;
                double wcy = (b.Bottom + b.Top) / 2;
                return Math.Abs(wcy - cy) <= Math.Max(h, b.Height) * 0.6
                       && !otherWidgets.Any(o => b.Left < o.Right && o.Left < b.Right && b.Bottom < o.Top && o.Bottom < b.Top);
            });

            List<Word> ordered = toRight
                ? sameLine.Where(w => w.BoundingBox.Left >= widget.Right - 1).OrderBy(w => w.BoundingBox.Left).ToList()
                : sameLine.Where(w => w.BoundingBox.Right <= widget.Left + 1).OrderByDescending(w => w.BoundingBox.Right).ToList();
            if (ordered.Count == 0)
            {
                return null;
            }

            double gap = toRight ? ordered[0].BoundingBox.Left - widget.Right : widget.Left - ordered[0].BoundingBox.Right;
            if (gap > MaxLabelGap)
            {
                return null;
            }

            // A radio button of the same group between this widget and the word means the word belongs to that one.
            double from = toRight ? widget.Right : ordered[0].BoundingBox.Right;
            double to = toRight ? ordered[0].BoundingBox.Left : widget.Left;
            if (otherWidgets.Any(o => o.Left >= from - 1 && o.Right <= to + 1 && Math.Abs((o.Bottom + o.Top) / 2 - cy) <= h))
            {
                return null;
            }

            var phrase = new List<Word> { ordered[0] };
            for (int i = 1; i < ordered.Count && phrase.Count < MaxPhraseWords; i++)
            {
                var prev = phrase[^1].BoundingBox;
                var next = ordered[i].BoundingBox;
                double wordGap = toRight ? next.Left - prev.Right : prev.Left - next.Right;
                if (wordGap > MaxWordGap)
                {
                    break;
                }

                phrase.Add(ordered[i]);
            }

            if (!toRight)
            {
                phrase.Reverse();
            }

            string text = string.Join(" ", phrase.Select(w => w.Text)).Trim();
            return text.Length == 0 ? null : (text, Math.Max(0, gap));
        }

        private IReadOnlyList<Word> Words(int page)
        {
            if (!wordsByPage.TryGetValue(page, out var words))
            {
                words = doc.GetPage(page).GetWords().Where(w => !string.IsNullOrWhiteSpace(w.Text)).ToList();
                wordsByPage[page] = words;
            }

            return words;
        }
    }
}

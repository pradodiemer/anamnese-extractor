using AnamneseExtractor.Core;

namespace AnamneseExtractor.Tests;

public class NamingTests
{
    [Theory]
    [InlineData("15.12.2026", 2026, 12, 15)]
    [InlineData("1.2.26", 2026, 2, 1)]
    [InlineData("am 03.04.2025 untersucht", 2025, 4, 3)]
    [InlineData("2026-12-15", 2026, 12, 15)]
    [InlineData("15122026", 2026, 12, 15)]
    public void Parses_german_dates(string text, int y, int m, int d)
    {
        Assert.True(FileNaming.TryParseDate(text, out var date));
        Assert.Equal(new DateOnly(y, m, d), date);
    }

    [Theory]
    [InlineData("")]
    [InlineData("gestern")]
    [InlineData("32.13.2026")]
    public void Rejects_non_dates(string text) => Assert.False(FileNaming.TryParseDate(text, out _));

    [Fact]
    public void Sanitizes_illegal_characters() =>
        Assert.Equal("a_b_c", FileNaming.Sanitize("a/b:c"));

    [Fact]
    public void Never_overwrites_and_numbers_with_two_digits()
    {
        string dir = TestFiles.NewTempFolder();
        string first = FileNaming.UniquePath(dir, "Ergebnis", ".xlsx");
        Assert.Equal(Path.Combine(dir, "Ergebnis.xlsx"), first);

        File.WriteAllText(first, "x");
        string second = FileNaming.UniquePath(dir, "Ergebnis", ".xlsx");
        Assert.Equal(Path.Combine(dir, "Ergebnis (01).xlsx"), second);

        File.WriteAllText(second, "x");
        Assert.Equal(Path.Combine(dir, "Ergebnis (02).xlsx"), FileNaming.UniquePath(dir, "Ergebnis", ".xlsx"));
    }

    [Fact]
    public void List_values_are_read_from_the_forms_own_field_names()
    {
        var registry = FormRegistry.LoadEmbedded();
        ExtractedForm Form(params (string Label, string Value)[] fields) => new()
        {
            FilePath = "x.pdf",
            Fields = fields.Select(f => new FieldValue(f.Label, f.Value, 1, 0, 0)).ToList(),
        };

        var g24 = PatientRecord.From(
            Form(("Name", " Muster "), ("Vorname", "Erika\nMaria"), ("Geburtsdatum", "1.2.80"), ("Ausgeübte Tätigkeit", "Pflege"), ("Datum der Untersuchung", "10.12.2026")),
            "G 24",
            registry);
        var freien = PatientRecord.From(
            Form(("Name", "Becker"), ("Ausgeübte Tätigkeiten früher (Uv-Exposition)", "Maurer"), ("Ausgeübte Tätigkeit aktuell", "Dachdecker"), ("Datum", "11.12.2026")),
            "Arbeiten im Freien",
            registry);

        Assert.Equal(("Muster", "Erika Maria", "Pflege"), (g24.Name, g24.Vorname, g24.Taetigkeit));
        Assert.Equal(new DateOnly(1980, 2, 1), g24.BirthDate);
        Assert.Equal(new DateOnly(2026, 12, 10), g24.ExamDate);
        Assert.Equal("Dachdecker", freien.Taetigkeit);
        Assert.Equal(new DateOnly(2026, 12, 11), freien.ExamDate);
        Assert.Equal("G20", registry.ListMatchFor("G 20"));
        Assert.Equal("Arbeiten im Freien", registry.ListMatchFor("Arbeiten im Freien"));
    }

    [Fact]
    public void List_values_never_contain_characters_excel_cannot_store()
    {
        string pasted = "Zeile 1\vZeile 2\u0001Ende\uD800" + new string('x', 40_000) + "😀";

        string s = PatientRecord.OneLine(pasted);

        Assert.StartsWith("Zeile 1 Zeile 2 Ende", s);
        Assert.True(s.Length <= PatientRecord.MaxCellLength);
        Assert.DoesNotContain(s, char.IsControl);

        // No half surrogate pairs: they would show up as replacement characters.
        Assert.DoesNotContain(s.EnumerateRunes(), r => r == System.Text.Rune.ReplacementChar);
    }

    [Fact]
    public void Patient_name_falls_back_to_file_name()
    {
        var both = new ExtractedForm { FilePath = "a.pdf", Fields = [new("Name", "Muster", 1, 0, 0), new("Vorname", "Erika", 1, 0, 0)] };
        var none = new ExtractedForm { FilePath = @"C:\x\Scan 7.pdf", Fields = [new("Name", "", 1, 0, 0)] };

        Assert.Equal("Muster, Erika", FileNaming.PatientName(both));
        Assert.Equal("Scan 7", FileNaming.PatientName(none));
    }
}

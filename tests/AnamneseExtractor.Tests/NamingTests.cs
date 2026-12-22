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
    public void Default_name_follows_the_convention() =>
        Assert.Equal("20261215 - Ergebnisse Anamnesebogen G 20", FileNaming.DefaultExcelBaseName("G 20", new DateOnly(2026, 12, 15)));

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
    public void Group_date_is_the_latest_exam_date_or_today()
    {
        var today = new DateOnly(2026, 12, 22);
        string[] dateFields = ["Datum der Untersuchung"];
        ExtractedForm Form(string date) => new()
        {
            FilePath = "x.pdf",
            Fields = [new FieldValue("Datum der Untersuchung", date, 1, 0, 0)],
        };

        Assert.Equal(new DateOnly(2026, 12, 18), FileNaming.GroupDate([Form("10.12.2026"), Form("18.12.2026"), Form("")], dateFields, today));
        Assert.Equal(today, FileNaming.GroupDate([Form(""), Form("unbekannt")], dateFields, today));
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

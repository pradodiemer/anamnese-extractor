using AnamneseExtractor.Core;

namespace AnamneseExtractor.Tests;

public class ExtractionTests
{
    private readonly FormRegistry registry = FormRegistry.LoadEmbedded();

    [Theory]
    [InlineData("T#C3#A4tigkeit", "Tätigkeit")]
    [InlineData("Au#C3#9Fenohr", "Außenohr")]
    [InlineData("Name", "Name")]
    [InlineData("Puls #1", "Puls #1")]
    public void Decodes_escaped_field_names(string raw, string expected) =>
        Assert.Equal(expected, PdfNameDecoder.Decode(raw));

    [Theory]
    [InlineData(TestFiles.G20, "G 20")]
    [InlineData(TestFiles.G24, "G 24")]
    [InlineData(TestFiles.G25, "G 25")]
    [InlineData(TestFiles.G35, "G 35")]
    [InlineData(TestFiles.G37, "G 37")]
    [InlineData(TestFiles.Freien, "Arbeiten im Freien")]
    public void Identifies_every_form_by_filename_and_by_its_fields(string blank, string formId)
    {
        var form = FieldExtractor.Extract(TestFiles.Blank(blank));
        Assert.True(form.Succeeded);

        var identifier = new FormIdentifier(registry);
        var byName = identifier.Identify(blank, form.Fields.Select(f => f.Label));
        Assert.Equal(formId, byName.FormId);
        Assert.Equal(IdentificationMethod.Filename, byName.Method);

        var byFields = identifier.Identify("Mustermann_Erika.pdf", form.Fields.Select(f => f.Label));
        Assert.Equal(formId, byFields.FormId);
        Assert.Equal(IdentificationMethod.FieldSignature, byFields.Method);
    }

    [Fact]
    public void Unknown_g_number_in_filename_is_still_used()
    {
        var id = new FormIdentifier(registry).Identify("Anamnesebogen G 41.pdf", ["Foo"]);
        Assert.Equal("G 41", id.FormId);
    }

    [Fact]
    public void Unrecognisable_file_is_unknown()
    {
        var id = new FormIdentifier(registry).Identify("scan_0001.pdf", ["Foo", "Bar"]);
        Assert.False(id.IsKnown);
        Assert.Equal(IdentificationMethod.Unknown, id.Method);
    }

    [Theory]
    [InlineData(TestFiles.G24, true)]
    [InlineData(TestFiles.Freien, true)]
    [InlineData(TestFiles.G20, false)]
    [InlineData(TestFiles.G25, false)]
    [InlineData(TestFiles.G35, false)]
    [InlineData(TestFiles.G37, false)]
    public void Detects_forms_with_drawings(string blank, bool hasImages)
    {
        var form = FieldExtractor.Extract(TestFiles.Blank(blank));
        Assert.Equal(hasImages, form.HasImages);
        if (hasImages)
        {
            Assert.All(form.ImageRegions, r => Assert.Equal(2, r.Page));
        }
    }

    [Fact]
    public void Reads_text_checkboxes_and_radio_labels_on_G20()
    {
        string dir = TestFiles.NewTempFolder();
        string pdf = TestFiles.Fill(TestFiles.G20, Path.Combine(dir, "g20.pdf"), f => f
            .Text("Name", "Mustermann")
            .Text("Vorname", "Erika")
            .Text("Untersuchungsdatum", "15.12.2026")
            .Text("Bermerkungen Erläuternungen", "Zeile 1\r\nZeile 2")
            .Radio("Erstuntersuchung", 1)
            .Radio("Ohroperationen_ja", 0)
            .Radio("Hörsturz", 1)
            .Radio("Aufenthalt_Lärmbereich_überwiegend", 1)
            .Radio("Optionsfeld 18", 1)
            .Check("Knall"));

        var form = FieldExtractor.Extract(pdf);

        Assert.True(form.Succeeded);
        Assert.Equal("Mustermann", form.GetValue("Name"));
        Assert.Equal("Erika", form.GetValue("Vorname"));
        Assert.Equal("Zeile 1\nZeile 2", form.GetValue("Bermerkungen Erläuternungen"));
        Assert.Equal("Nachuntersuchung", form.GetValue("Erstuntersuchung"));
        Assert.Equal("Ja", form.GetValue("Ohroperationen_ja"));
        Assert.Equal("Nein", form.GetValue("Hörsturz"));
        Assert.Equal("gelegentlich", form.GetValue("Aufenthalt_Lärmbereich_überwiegend"));
        Assert.Equal("85 – 89 dB ( A )", form.GetValue("Optionsfeld 18"));
        Assert.Equal(FieldExtractor.Checked, form.GetValue("Knall"));
        Assert.Equal(string.Empty, form.GetValue("Explosion"));
        Assert.Equal(string.Empty, form.GetValue("Menierverdacht ( plötzlicher Drehschwindel )"));
    }

    [Fact]
    public void Reads_radio_labels_printed_left_of_the_button_on_G25()
    {
        string dir = TestFiles.NewTempFolder();
        string pdf = TestFiles.Fill(TestFiles.G25, Path.Combine(dir, "g25.pdf"), f => f
            .Radio("ja", 0)
            .Radio("ja_2", 1));

        var form = FieldExtractor.Extract(pdf);

        Assert.Equal("Ja", form.GetValue("ja"));
        Assert.Equal("Nein", form.GetValue("ja_2"));
    }

    [Fact]
    public void Fields_come_in_reading_order()
    {
        var form = FieldExtractor.Extract(TestFiles.Blank(TestFiles.G20));
        var labels = form.Fields.Select(f => f.Label).ToList();

        int Index(string l) => labels.IndexOf(l);
        Assert.True(Index("Name") < Index("Erlernter_Beruf"));
        Assert.True(Index("Erlernter_Beruf") < Index("Vorname"));
        Assert.True(Index("Vorname") < Index("Geburtsdatum"));
        Assert.True(Index("Spitzenschalldruckpegel") < Index("Stunden"));
        Assert.True(Index("Stunden") < Index("Minuten"));
        Assert.True(Index("Keine gesundheitlichen Bedenken") < Index("RR"));
        Assert.Equal("Bermerkungen Erläuternungen", labels[^1]);
    }

    [Fact]
    public void Joins_names_that_contain_dots()
    {
        var form = FieldExtractor.Extract(TestFiles.Blank(TestFiles.Freien));
        Assert.Contains(form.Fields, f => f.Label == "Hauterkrankungen i.d. Familie?");
    }
}

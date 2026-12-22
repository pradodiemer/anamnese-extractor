using AnamneseExtractor.Core;
using PdfSharp.Drawing;
using PdfSharp.Pdf;
using PdfSharp.Pdf.IO;
using SkiaSharp;

namespace AnamneseExtractor.Tests;

/// <summary>
/// Creates the files in tests/ManualTestFiles for testing the app by hand. All names and data are invented.
/// Runs only when the environment variable GENERATE_MANUAL_TEST_FILES=1 is set, so a normal "dotnet test"
/// leaves the committed files alone:
///   PowerShell:  $env:GENERATE_MANUAL_TEST_FILES = "1"; dotnet test --filter ManualTestFileGenerator
/// </summary>
public class ManualTestFileGenerator
{
    private static readonly string[] FirstNames = ["Erika", "Max", "Anna", "Jonas", "Lena", "Paul", "Sophie", "Felix", "Marie", "Leon", "Mia", "Noah", "Emma", "Elias", "Hannah"];
    private static readonly string[] LastNames = ["Mustermann", "Beispiel", "Musterfrau", "Test", "Probe", "Sommer", "Winter", "Frühling", "Herbst", "Muster", "Demo", "Fiktiv", "Platzhalter", "Erfunden", "Vorlage"];

    [Fact]
    public void Generate()
    {
        if (Environment.GetEnvironmentVariable("GENERATE_MANUAL_TEST_FILES") != "1")
        {
            return;
        }

        string root = Path.Combine(Directory.GetParent(TestFiles.BlankFolder)!.Parent!.FullName, "tests", "ManualTestFiles");
        if (Directory.Exists(root))
        {
            foreach (var dir in Directory.GetDirectories(root))
            {
                Directory.Delete(dir, recursive: true);
            }
        }

        string single = Dir(root, "01 Einzelne Formulare");
        G20(Path.Combine(single, "Anamnesebogen G 20 - Mustermann Erika.pdf"), "Mustermann", "Erika", "15.12.2026");
        G24(Path.Combine(single, "Anamnesebogen G 24 - Musterfrau Anna.pdf"), "Musterfrau", "Anna", "16.12.2026", withMarkings: true);
        G25(Path.Combine(single, "Anamnesebogen G 25 - Beispiel Max.pdf"), "Beispiel", "Max", "17.12.2026");
        G35(Path.Combine(single, "Anamnesebogen G 35 - Test Jonas.pdf"), "Test", "Jonas", "18.12.2026");
        G37(Path.Combine(single, "Anamnesebogen G 37 - Probe Lena.pdf"), "Probe", "Lena", "19.12.2026");
        Freien(Path.Combine(single, "Anamnesebogen Arbeiten im Freien - Sommer Paul.pdf"), "Sommer", "Paul", "20.12.2026");

        string renamed = Dir(root, "02 Umbenannte Dateien");
        G37(Path.Combine(renamed, "Scan_0815.pdf"), "Winter", "Sophie", "10.12.2026");
        Freien(Path.Combine(renamed, "Mueller_Hans.pdf"), "Herbst", "Felix", "11.12.2026");

        string mixed = Dir(root, "03 Gemischter Stapel");
        G20(Path.Combine(mixed, "Anamnesebogen G 20 - Muster Marie.pdf"), "Muster", "Marie", "01.12.2026");
        G20(Path.Combine(mixed, "Anamnesebogen G 20 - Demo Leon.pdf"), "Demo", "Leon", "03.12.2026");
        G24(Path.Combine(mixed, "Anamnesebogen G 24 - Fiktiv Mia.pdf"), "Fiktiv", "Mia", "02.12.2026", withMarkings: true);
        G37(Path.Combine(mixed, "Anamnesebogen G 37 - Platzhalter Noah.pdf"), "Platzhalter", "Noah", "04.12.2026");

        string unknown = Dir(root, "04 Unbekanntes Formular");
        TestFiles.Fill(TestFiles.G20, Path.Combine(unknown, "Formular_ohne_Nummer.pdf"), f =>
        {
            HeaderG20(f, "Erfunden", "Emma", "05.12.2026");
            f.Rename("Spitzenschalldruckpegel", "Feld A");
            f.Rename("Ohroperationen_ja", "Feld B");
            f.Rename("Tonaudiometrie in Luftleitung", "Feld C");
            f.Rename("Beratung zum Gehörschutz", "Feld D");
        });

        string errors = Dir(root, "05 Fehlerfälle");
        string source = G25(Path.Combine(Path.GetTempPath(), $"g25-{Guid.NewGuid():N}.pdf"), "Vorlage", "Elias", "06.12.2026");
        byte[] jpeg = RenderJpeg(source);
        File.WriteAllBytes(Path.Combine(errors, "Foto vom Formular.jpg"), jpeg);
        File.WriteAllBytes(Path.Combine(errors, "Foto als PDF umbenannt.pdf"), jpeg);
        ImageOnlyPdf(jpeg, Path.Combine(errors, "Eingescannt - ohne Formularfelder.pdf"));
        Encrypt(source, Path.Combine(errors, "Passwortgeschuetzt (Kennwort test).pdf"));
        byte[] all = File.ReadAllBytes(source);
        File.WriteAllBytes(Path.Combine(errors, "Beschaedigt - abgeschnitten.pdf"), all[..(all.Length * 2 / 5)]);
        File.WriteAllText(Path.Combine(errors, "Notiz.txt"), "Dies ist keine PDF-Datei.\n");
        File.Delete(source);

        string special = Dir(root, "06 Sonderfälle");
        G24(Path.Combine(special, "Anamnesebogen G 24 - ohne Namen.pdf"), "", "", "07.12.2026", withMarkings: true);
        G20(Path.Combine(special, "Anamnesebogen G 20 - ohne Untersuchungsdatum.pdf"), "Herbst", "Hannah", "");
        G20(Path.Combine(special, "Anamnesebogen G 20 - Datum im Kurzformat.pdf"), "Winter", "Noah", "8.12.26");
        G24(Path.Combine(special, "Anamnesebogen G 24 - Sonderzeichen im Namen.pdf"), "O'Neill / Müller: Test?", "Zoë", "09.12.2026", withMarkings: true);
        G24(Path.Combine(special, "Anamnesebogen G 24 - ohne Markierungen.pdf"), "Frühling", "Emma", "09.12.2026", withMarkings: false);

        string batch = Dir(root, "07 Großer Stapel G 20");
        for (int i = 0; i < 15; i++)
        {
            string date = $"{1 + i:00}.11.2026";
            G20(Path.Combine(batch, $"Anamnesebogen G 20 - {i + 1:00} {LastNames[i]} {FirstNames[i]}.pdf"), LastNames[i], FirstNames[i], date, variant: i);
        }
    }

    // ------------------------------------------------------------------ forms

    private static void HeaderG20(FormFiller f, string name, string vorname, string date) => f
        .Text("Name", name).Text("Vorname", vorname).Text("Geburtsdatum", "14.03.1985")
        .Text("Untersuchungsdatum", date).Text("Erlernter_Beruf", "Industriemechaniker/in")
        .Text("Tätigkeit", "Maschinenbediener/in").Text("Arbeitgeber", "Beispiel GmbH");

    private static string G20(string path, string name, string vorname, string date, int variant = 0) =>
        TestFiles.Fill(TestFiles.G20, path, f =>
        {
            HeaderG20(f, name, vorname, date);
            f.Radio("Erstuntersuchung", variant % 2)
             .Radio("Aufenthalt_Lärmbereich_überwiegend", variant % 3)
             .Radio("Optionsfeld 18", (variant + 1) % 3)
             .Text("Spitzenschalldruckpegel", (130 + variant).ToString())
             .Radio("Mittel bis hochfrequent", 0)
             .Radio("Ganzkörpervibrationen", 2)
             .Text("Typ / Fabrikat", "Kapselgehörschutz, Beispielmarke X1")
             .Text("Stunden", "14").Text("Minuten", "30").Text("Jahre", (5 + variant).ToString())
             .Radio("Ohroperationen_ja", 1)
             .Radio("Menierverdacht ( plötzlicher Drehschwindel )", 1)
             .Radio("Einseitige Hörminderung", variant % 4 == 0 ? 0 : 1)
             .Radio("Wiederholte Entzündungen am Außenohr", 1)
             .Radio("Hörsturz", 1)
             .Radio("Ohrgeräusche Tinnitus", variant % 2)
             .Check("Knall")
             .Check("Besichtigung des Außenohres").Check("Tonaudiometrie in Luftleitung").Check("Beratung zum Gehörschutz")
             .Check("Keine gesundheitlichen Bedenken")
             .Text("RR", "125/80").Text("Puls", "72").Text("SPO2", "98 %")
             .Text("Bermerkungen Erläuternungen", "Gelegentlich Ohrgeräusche nach Schichtende.\r\nGehörschutz wird regelmäßig getragen.");
        });

    private static string G24(string path, string name, string vorname, string date, bool withMarkings) =>
        TestFiles.Fill(TestFiles.G24, path, f =>
        {
            f.Text("Name", name).Text("Vorname", vorname).Text("Geburtsdatum", "02.07.1990")
             .Text("Datum der Untersuchung", date).Text("Erlernter Beruf", "Friseur/in")
             .Text("Ausgeübte Tätigkeit", "Friseur/in").Text("Arbeitgeber", "Salon Beispiel")
             .Radio("Erstuntersuchung", 1)
             .Text("Beschwerden / Anamnese:", "Trockene, rissige Haut an beiden Händen seit ca. 6 Monaten.\r\nVerschlechterung nach Arbeit mit Färbemitteln.")
             .Check("Allergien").Check("Handekzeme").Check("Kontaktallergien")
             .Radio("atopisches Ekzem der Hände_ja", 1)
             .Radio("schwere Schuppenflechte der Hände_ja", 1)
             .Radio("berufsbedingte Hauterkrankung_ja", 0)
             .Radio("Trockene Haut_ja", 0)
             .Radio("Normale Haut_ja", 1)
             .Radio("Fettige Haut_ja", 1)
             .Radio("Starke Schweißsekretion der Haut_ja", 1)
             .Radio("Juckreiz beim Schwitzen_Nein", 1)
             .Radio("Allergische Rhinitis_Nein", 0)
             .Check("Hautschutzplan vorhanden").Check("Vorstellung beim Hautarzt")
             .Check("Befristete gesundheitlichen Bedenken")
             .Text("Nächste Untersuchung", "06/2027")
             .Text("Bemerkungen Erläuterungen", "Hautschutzplan besprochen, Baumwoll-Unterziehhandschuhe empfohlen.");
            if (withMarkings)
            {
                // Hands at the top of page 2, bodies below (see the PNG in 01 Einzelne Formulare).
                f.InkCircle(2, 130, 470, 18)       // right-hand diagram (from the patient's view): back of the hand
                 .InkCircle(2, 520, 440, 15)       // left palm
                 .Square(2, 478, 235, 500, 255);   // back of the body, lower back
            }
        });

    private static string G25(string path, string name, string vorname, string date) =>
        TestFiles.Fill(TestFiles.G25, path, f => f
            .Text("Name", name).Text("Vorname", vorname).Text("Geburtsdatum", "21.01.1978")
            .Text("Datum der Untersuchung", date).Text("Erlernter Beruf", "Berufskraftfahrer/in")
            .Text("Ausgeübte Tätigkeit", "Gabelstaplerfahrer/in").Text("Arbeitgeber", "Logistik Beispiel AG")
            .Radio("Erstuntersuchung", 0)
            .Text("Beschwerden / Anamnese", "Keine Beschwerden.")
            .Text("Medikamente", "Ramipril 5 mg (Blutdruck)")
            .Radio("ja", 2)       // row 1: Nein (see documentation: rows 1 and 2 share this group)
            .Radio("Nein", 0)     // row 2: Nein
            .Radio("ja_2", 1).Radio("ja_3", 1).Radio("Nein_2", 0)
            .Radio("ja_4", 0)     // Herz/Kreislauf: Ja (Bluthochdruck)
            .Radio("ja_5", 1).Radio("ja_6", 1).Radio("ja_7", 1)
            .Check("Sehtest Nähe und Ferne").Check("Perimetrie").Check("Räumliches Sehen").Check("Farbsehen")
            .Check("Stehversuch nach Romberg").Check("Hörtest Flüstersprache 5 m")
            .Check("Alkohol selten").Check("Bier")
            .Check("Keine gesundheitlichen Bedenken")
            .Text("Nächste Untersuchung", "12/2029")
            .Text("Puls", "68").Text("SPO2", "97 %").Text("RR", "138/88"));

    private static string G35(string path, string name, string vorname, string date) =>
        TestFiles.Fill(TestFiles.G35, path, f => f
            .Text("Name", name).Text("Vorname", vorname).Text("Geburtsdatum", "30.09.1988")
            .Text("Datum der Untersuchung", date).Text("Erlernet Beruf", "Bauingenieur/in")
            .Text("Ausgeübte Tätigkeit", "Bauleiter/in Ausland").Text("Arbeitgeber", "Bau Beispiel KG")
            .Radio("Erstuntersuchung", 0)
            .Radio("Ja", 1)
            .Text("Beschwerden / Anamnese", "Geplanter Einsatz: 6 Monate, Südostasien.")
            .Check("der Haut ( Allergien, Urtikaria, sonstige Hautkrankheiten )")
            .Check("Alkohol selten").Check("Wein")
            .Text("Zigaretten Anzahl", "0")
            .Check("Urin, Urinsediment").Check("BSG").Check("großes Blutbild").Check("BZ").Check("GPT, GGT").Check("EKG")
            .Check("Hepatitis A").Check("Anti-HAV-IgG_2").Check("Tuberkulose").Check("Tine-Test")
            .Check("Keine gesundheitlichen Bedenken"));

    private static string G37(string path, string name, string vorname, string date) =>
        TestFiles.Fill(TestFiles.G37, path, f => f
            .Text("Name", name).Text("Vorname", vorname).Text("Geburtsdatum", "11.11.1995")
            .Text("Datum der Untersuchung", date).Text("Erlernter Beruf", "Kauffrau/Kaufmann für Büromanagement")
            .Text("Ausgeübte Tätigkeit", "Sachbearbeitung").Text("Arbeitgeber", "Verwaltung Beispiel e.V.")
            .Radio("Erstuntersuchung", 1)
            .Check("Unschärfe").Check("Brennen").Check("Bei der Arbeit")
            .Check("Ferne").Check("Nähe")
            .Check("Muskelverspannungen").Check("Unschärfe_2").Check("Kopfschmerz").Check("Arbeitsplatz")
            .Text("Textfeld 1", "keine")
            .Check("Sehtest ( Nr 1 )").Check("Phorie ( Nr 2 )").Check("Stereosehen ( Nr 3 )").Check("Farbsinn")
            .Check("Keine gesundheitlichen Bedenken").Check("in 3 Jahren")
            .Text("RR", "118/76").Text("Puls", "64").Text("SPO2", "99 %")
            .Text("Bemerkungen Erläuterungen:", "Bildschirmarbeitsplatzbrille empfohlen."));

    private static string Freien(string path, string name, string vorname, string date) =>
        TestFiles.Fill(TestFiles.Freien, path, f => f
            .Text("Name", name).Text("Vorname", vorname).Text("Geburtsdatum", "05.05.1980")
            .Text("Datum", date).Text("Beschäftigungsbeginn", "01.04.2010").Text("Betrieb", "Garten- und Landschaftsbau Beispiel")
            .Text("Ausgeübte Tätigkeit aktuell", "Landschaftsgärtner/in")
            .Text("Ausgeübte Tätigkeiten früher (Uv-Exposition)", "Dachdecker/in (2000–2010)")
            .Radio("VorerkrankungenWenn ja, welche:", 0)
            .Radio("Hauterkrankungen i.d. Familie?", 1)
            .Radio("Auffällige Hautveränderungen?", 0)
            .Radio("Handekzem", 1)
            .Radio("Haben Sie schon häufiger Sonnenbrände bekommen?", 0)
            .Radio("Allergisches Asthma", 1)
            .Radio("Rauchen (sonst. Drogen)?", 1)
            .Radio("Medikamenteneinnahme", 1)
            .Radio("Tätigkeiten im Freien im Zeitraum April bis September", 0)
            .Radio("Tätigkeiten im Freien zwischen 10 Uhr und 15 Uhr MEZ", 0)
            .Radio("Tätigkeiten im Freien in der Sonne von insgesamt mindestens 1 Stunde pro Arbeitstag", 0)
            .Radio("Tätigkeiten im Freien an mindestens 50 Arbeitstagen.RadioGroup42", 0)
            .Radio("Tätigkeiten im Schatten von mindestens 2 Stunden pro Arbeitstag", 1)
            .Text("Tägliche Stunden", "6")
            .Text("Tätigkeiten im Freien, Anzahl der Jahre:", "25")
            .Text("Arbeitsplatzbeurteilung", "Überwiegend Arbeit im Freien, Sonnenschutz teilweise vorhanden.")
            .Radio("berufsbedingt", 0).Radio("fraglich berufsbedingt", 1).Radio("nicht berufsbedingt", 1)
            .InkCircle(2, 200, 470, 16)       // right hand, back
            .Square(2, 380, 240, 400, 260));

    // ------------------------------------------------------------------ error files

    private static byte[] RenderJpeg(string pdf)
    {
        using var page = PDFtoImage.Conversion.ToImage(File.ReadAllBytes(pdf), page: 0,
            options: new PDFtoImage.RenderOptions(Dpi: 110, WithAnnotations: true, WithFormFill: true, BackgroundColor: SKColors.White));
        using var image = SKImage.FromBitmap(page);
        using var data = image.Encode(SKEncodedImageFormat.Jpeg, 80);
        return data.ToArray();
    }

    /// <summary>A PDF that only contains a picture of the form, like a scan or "print to PDF" of a photo.</summary>
    private static void ImageOnlyPdf(byte[] jpeg, string path)
    {
        using var doc = new PdfDocument();
        var page = doc.AddPage();
        using var stream = new MemoryStream(jpeg);
        using var image = XImage.FromStream(stream);
        using (var gfx = XGraphics.FromPdfPage(page))
        {
            gfx.DrawImage(image, 0, 0, page.Width.Point, page.Height.Point);
        }

        doc.Save(path);
    }

    private static void Encrypt(string source, string path)
    {
        using var doc = PdfReader.Open(source, PdfDocumentOpenMode.Modify);
        doc.SecuritySettings.UserPassword = "test";
        doc.SecuritySettings.OwnerPassword = "test-owner";
        doc.Save(path);
    }

    private static string Dir(string root, string name)
    {
        string dir = Path.Combine(root, name);
        Directory.CreateDirectory(dir);
        return dir;
    }
}

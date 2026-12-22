# Anamnese-Auswertung

Windows tool that reads filled-in occupational-medicine history forms (fillable PDFs: G 20, G 24, G 25, G 35, G 37, "Arbeiten im Freien") and writes their values to Excel: field labels in column A, one column per patient. For forms with body/hand diagrams it also saves a PNG of the diagrams, including the markings drawn with the PDF reader's tools.

Everything runs locally. The tool makes no network calls and logs no field values.

## Using it

1. Start `Anamnese-Auswertung.exe` (nothing needs to be installed).
2. **Zielordner**: choose where the results go (remembered for next time).
3. Drag the filled PDFs (or a folder) into the list, or use **Dateien hinzufügen…**. The list shows which form each file is, and marks files that can't be read.
4. Check the suggested file name(s). If a form wasn't recognised, a name must be typed.
5. **Auswerten**. If several form types are in the list, the tool asks before creating one Excel file per form.
6. The summary lists the saved files and every file that couldn't be processed, with the reason.

Output names:

- Excel: `YYYYMMDD - Ergebnisse Anamnesebogen G XX.xlsx`. The date is the most recent Untersuchungsdatum in the batch, or today if none is filled in.
- Drawings: `YYYYMMDD - Ergebnisse Anamnesebogen G XX - Nachname, Vorname.png`, with that patient's Untersuchungsdatum.
- Existing files are never overwritten: ` (01)`, ` (02)`, … is appended.

## How it works

| File | Purpose |
|---|---|
| `src/AnamneseExtractor.Core/FieldExtractor.cs` | Reads form fields (PdfPig) in reading order. Radio buttons get the label printed next to the selected button ("Ja", "Nein", "Nachuntersuchung"). Finds image areas and overlapping markings. |
| `src/AnamneseExtractor.Core/FormIdentifier.cs` | Identifies the form: `G <number>` in the file name, otherwise the form's characteristic fields from `forms.json`. |
| `src/AnamneseExtractor.Core/forms.json` | Registry of known forms. Add a new form here. |
| `src/AnamneseExtractor.Core/ExcelWriter.cs` | Workbook layout (ClosedXML), capped column widths. |
| `src/AnamneseExtractor.Core/ImageSnapshot.cs` | Renders the diagram area with annotations (PDFium via PDFtoImage) to PNG. |
| `src/AnamneseExtractor.Core/FileNaming.cs` | Names, dates, ` (01)` suffixes. |
| `src/AnamneseExtractor.Core/ErrorMessages.cs` | German texts for colleagues. |
| `src/AnamneseExtractor/` | WinForms window and summary dialog. |

Excel labels are the PDF field names. Correcting the field names in the forms improves the labels without any code change.

### Adding or changing a form

Add an entry to `forms.json`:

- `formId`
- `filenamePatterns` (regex)
- `signatureFields`: 3–4 field names that only this form has. 75 % of them must be present.
- optionally `dateFields`, if the date field isn't called "Datum der Untersuchung", "Untersuchungsdatum" or "Datum".

Then copy the blank form to `samples/blank/` and add it to the `[Theory]` in `ExtractionTests.cs`.

## Development

Requires the .NET 10 SDK.

```
dotnet test
dotnet publish src/AnamneseExtractor -c Release -o publish
```

The publish step produces a single self-contained `publish/Anamnese-Auswertung.exe` (~66 MB). CI (`.github/workflows/build.yml`) runs the tests and uploads the `.exe` as a build artefact.

Tests fill the blank forms in `samples/blank/` with **fake** data (PDFsharp, test project only). The same code generates the manual test files in `tests/ManualTestFiles/`.

**Never commit real patient PDFs or results.** `.gitignore` blocks `*.pdf`, `*.xlsx` and `*.png` everywhere except `samples/`, `tests/ManualTestFiles/` and `documentation/`.

## Documentation

| Document | For |
|---|---|
| [documentation/How the program works - a guide for C# learners.md](documentation/How%20the%20program%20works%20-%20a%20guide%20for%20C%23%20learners.md) | Understanding and changing the code; explains the C# used along the way |
| [documentation/Issues in the original PDF forms.md](documentation/Issues%20in%20the%20original%20PDF%20forms.md) | Reworking the fillable PDFs (wrong radio groups, names, missing fields) |
| [tests/ManualTestFiles/README.md](tests/ManualTestFiles/README.md) | Testing the app by hand with fake-data PDFs, with expected results |

## Known limitations (MVP)

- Only fillable PDFs. Printed, scanned, photographed or "flattened" forms are reported as unreadable and must be typed in by hand. OCR is on the roadmap.
- Radio-button labels come from the text printed beside the button. Some radio groups in the current forms are wired oddly (e.g. G 24, where "Ja" and "Nein" of one question sit in different groups), so a few rows may look odd until the field names and groups in the forms are corrected.
- The `.exe` is unsigned, so Windows SmartScreen warns on first start.

## Licence

[MIT](LICENSE).

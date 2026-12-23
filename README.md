# Anamnese-Auswertung

Windows tool that reads filled-in occupational-medicine history forms (fillable PDFs: G 20, G 24, G 25, G 35, G 37, "Arbeiten im Freien") and enters them into the customer's **Untersuchungsliste** (the `.xlsm` Excel list with white and grey rows). One row per form: Name, Vorname, Geschlecht, Geburtsdatum, ausgeübte Tätigkeit, Untersuchungsdatum, Teilnahme ("teilgenommen") and the durchgeführte Untersuchung.

Everything runs locally. The tool makes no network calls and logs no field values.

> **Version 1** (all form fields into a new Excel file per form type, plus PNGs of the drawings) is available as release [v0.1.0](https://github.com/pradodiemer/anamnese-extractor/releases/tag/v0.1.0).

## Using it

1. Start `Anamnese-Auswertung.exe` (nothing needs to be installed).
2. **Untersuchungsliste**: choose the Excel file to fill (or drag it into the window). It is remembered for next time. The list must be closed in Excel.
3. Drag the filled PDFs (or a folder) into the list, or use **Dateien hinzufügen…**. The list shows which form each file is, and marks files that can't be read.
4. **Eintragen**. The tool shows what it will enter (new people, further examinations) and asks before writing.
5. The summary lists what was entered, every form that was not entered (with the reason) and what to check.
6. In Excel, use the list's own button "Sortieren und Daten übernehmen" as usual.

### How the list is filled

- **New person** → the first free white row: all values, Teilnahme "teilgenommen", and the examination.
- **Further form of the same person** (same Name, Vorname and Geburtsdatum, ignoring case and spaces; also people already in the list) → the next free grey row of that person, examination only. The grey rows copy the person's data by formula.
- **All three grey rows taken** → a new white row for the person.
- **Examination**: taken from the list's own dropdown ("Lärm (G20)", "Haut (G24)", …). A form missing from the dropdown (G 35 today) is written as text ("G 35") with a warning. As soon as the list's dropdown has an entry, it is used. For an unrecognised form the examination stays empty and the summary names the row to complete.
- **Dates** are real Excel dates in the cell's format. An unreadable date is written as text, with a warning.
- **Geschlecht**: männlich/weiblich/divers (any spelling) become m/w/d; anything else is written as it is, with a warning.
- **Already entered** (same person, same examination, same date) → skipped, so running a batch twice is harmless. A grey row can't show its form's own date, so there the same person and examination are enough.
- **List full** → the remaining forms are reported, nothing is overwritten.

### Safety of the list

- Before writing, a backup is saved next to the list: `<Name> - Backup JJJJMMTT-HHMMSS.xlsm`.
- The list is written as a temporary copy that then replaces the original, so a crash can't leave a half-written list.
- Only the filled cells change, plus Excel's "recalculate when opened" flag so the grey rows show the copied values. VBA, buttons, logo, header, other sheets and styles stay byte-for-byte as they were (checked by a test).
- If the list is open in Excel or read-only, nothing is written and the tool says so.

## How it works

| File | Purpose |
|---|---|
| `src/AnamneseExtractor.Core/FieldExtractor.cs` | Reads form fields (PdfPig) in reading order. Radio buttons get the label printed next to the selected button. Finds image areas and overlapping markings. |
| `src/AnamneseExtractor.Core/FormIdentifier.cs` | Identifies the form: `G <number>` in the file name, otherwise the form's characteristic fields from `forms.json`. |
| `src/AnamneseExtractor.Core/forms.json` | Registry of known forms: detection, and the dropdown text per form (`listMatch`). |
| `src/AnamneseExtractor.Core/PatientRecord.cs` | The list values of one form (which field names are read: `FormRegistry.ListFieldsFor`). |
| `src/AnamneseExtractor.Core/ListLayout.cs` | Reads the list: header row and columns by header text, white and grey rows, people already entered, dropdown entries. Works with every version of the list (they differ only in header and logo). |
| `src/AnamneseExtractor.Core/ListWriter.cs` | `ListPlanner` decides where each form goes (no file access); `ListWriter` writes the cells with DocumentFormat.OpenXml, after a backup. |
| `src/AnamneseExtractor.Core/BatchProcessor.cs` | Ties it together: `Analyze` per file, `Prepare` (preview), `Run`. |
| `src/AnamneseExtractor.Core/ImageSnapshot.cs` | PNG of the drawings with the markings. Not used by version 2 (still tested, can be switched back on). |
| `src/AnamneseExtractor.Core/FileNaming.cs` | Date parsing, safe file names, ` (01)` suffixes. |
| `src/AnamneseExtractor.Core/ErrorMessages.cs` | German texts for colleagues. They never contain form contents, only file names. |
| `src/AnamneseExtractor/` | WinForms window and summary dialog. |

### Adding or changing a form

Add an entry to `forms.json`:

- `formId`
- `listMatch`: text that identifies the examination in the list's dropdown, e.g. `"G20"` (compared without spaces and case).
- `filenamePatterns` (regex)
- `signatureFields`: 3–4 field names that only this form has. 75 % of them must be present.
- optionally `dateFields`, if the date field isn't called "Datum der Untersuchung", "Untersuchungsdatum" or "Datum".
- optionally `listFields`, if a list value has a field name the defaults don't cover, e.g. `"listFields": { "Taetigkeit": ["Beruf"] }`. Defaults: Name/Nachname/Familienname, Vorname, Geschlecht, Geburtsdatum, Ausgeübte Tätigkeit/Tätigkeit/Ausgeübte Tätigkeit aktuell.

Then copy the blank form to `samples/blank/` and add it to the `[Theory]` in `ExtractionTests.cs`.

## Development

Requires the .NET 10 SDK.

```
dotnet test
dotnet publish src/AnamneseExtractor -c Release -o publish
```

The publish step produces a single self-contained `publish/Anamnese-Auswertung.exe` (~66 MB). CI (`.github/workflows/build.yml`) runs the tests and uploads the `.exe` as a build artefact.

Tests fill the blank forms in `samples/blank/` with **fake** data (PDFsharp, test project only) and write into `tests/AnamneseExtractor.Tests/Templates/Untersuchungsliste_Vorlage.xlsm`, a copy of a real list without customer data or author names. The same code generates the manual test files in `tests/ManualTestFiles/`.

**Never commit real patient PDFs, filled lists or results.** `.gitignore` blocks `*.pdf`, `*.xlsx` and `*.png` everywhere except `samples/`, `tests/ManualTestFiles/` and `documentation/`. `.xlsm` files are not blocked: only commit empty templates.

## Documentation

| Document | For |
|---|---|
| [documentation/How the program works - a guide for C# learners.md](documentation/How%20the%20program%20works%20-%20a%20guide%20for%20C%23%20learners.md) | Understanding and changing the code; explains the C# used along the way |
| [documentation/Issues in the original PDF forms.md](documentation/Issues%20in%20the%20original%20PDF%20forms.md) | Reworking the fillable PDFs (wrong radio groups, names, missing fields) |
| [tests/ManualTestFiles/README.md](tests/ManualTestFiles/README.md) | Testing the app by hand with fake-data PDFs, with expected results |

## Known limitations

- Only fillable PDFs. Printed, scanned, photographed or "flattened" forms are reported as unreadable and must be typed in by hand. OCR is on the roadmap.
- G 35 has no entry in the list's dropdown yet; it is entered as text with a warning.
- The forms don't have a "Geschlecht" field yet; the column stays empty until it is added.
- A grey row always shows the white row's Untersuchungsdatum (formula). A different date of a later form is only reported, and on later runs a further form of the same examination for that person counts as already entered (enter a genuine second one by hand).
- The `.exe` is unsigned, so Windows SmartScreen warns on first start.

## Licence

[MIT](LICENSE).

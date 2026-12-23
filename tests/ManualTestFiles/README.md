# Manual test files

Files for testing `Anamnese-Auswertung.exe` by hand, e.g. before a release or after the PDF forms or the Untersuchungsliste were changed.

**All names and data are invented.** Never put real patient forms or a filled list in this folder: it is committed to Git.

- The PDFs are generated from the blank forms in `samples/blank/` by `tests/AnamneseExtractor.Tests/ManualTestFileGenerator.cs`.
- `Untersuchungsliste_Vorlage.xlsm` is an **empty** Untersuchungsliste without customer data (the same file as `tests/AnamneseExtractor.Tests/Templates/`).

To regenerate the PDFs, for example after the blank forms changed:

```powershell
$env:GENERATE_MANUAL_TEST_FILES = "1"; dotnet test --filter ManualTestFileGenerator; Remove-Item Env:GENERATE_MANUAL_TEST_FILES
```

> If field names in the reworked forms change, the generator's `Text(...)`, `Check(...)` and `Radio(...)` calls must be updated first. The error message lists the field names that exist.

The expected results below were observed with version 0.2.0 on the original forms and the template.

## How to test (version 2)

**Before each scenario, copy `Untersuchungsliste_Vorlage.xlsm` to a test folder outside the repository** (e.g. the Desktop) and choose that copy as "Untersuchungsliste". The tool writes into the list and puts a backup next to it, so never test with the template itself.

Rows: each person has a block of 4 rows, starting at row 10: white rows 10, 14, 18, …; grey rows below each white row.

| # | Files / action | Expected result |
|---|---|---|
| 01 | Drop all files of **`01 Einzelne Formulare`**, then **Eintragen** | The confirmation says 6 forms in white rows. Rows 10–30, one person each, sorted as the files were added: name, first name, birth date, job, Untersuchungsdatum (e.g. Mustermann Erika: 14.03.1985, 15.12.2026), "teilgenommen", and in "durchgeführte Untersuchung" the dropdown entry: Lärm (G20), Haut (G24), Fahr-, Steuer-, Überwachungstätigkeit (G25), Bildschirmarbeitsplätze (G37), Arbeiten im Freien.<br>**G 35** (Test Jonas): "G 35" is written as text; the summary warns that it is not in the dropdown. Geschlecht stays empty (no form has the field yet). |
| 01b | Same, but choose **Abbrechen** in the confirmation | Nothing is written, no backup appears. |
| 02 | **`02 Umbenannte Dateien`** | `Scan_0815.pdf` → G 37 and `Mueller_Hans.pdf` → Arbeiten im Freien, both "erkannt an den Formularfeldern", both entered. |
| 03 | **`03 Gemischter Stapel`** | 4 people in white rows 10–22: two G 20, one G 24, one G 37. |
| 04 | **`04 Unbekanntes Formular`** | Status "Formular unbekannt". It is still entered in row 10, with "durchgeführte Untersuchung" empty; the summary asks to choose it by hand in row 10. |
| 05 | **`05 Fehlerfälle`** (all 6 files) | All rows red "⚠ nicht lesbar"; hover shows the reason (damaged, no form fields, not a PDF, password). "Eintragen" → no confirmation; the summary appears straight away with all 6 files under "Nicht eingetragen" and their reasons. The list and its folder stay unchanged (no backup). |
| 05b | Mix one file of `05` into scenario 01 | The 6 good files are entered; the summary lists the bad one with its reason. |
| 06 | **`06 Sonderfälle`** | 4 entered, 1 not entered:<br>• **Kurzformat** `8.12.26` → Untersuchungsdatum 08.12.2026.<br>• **ohne Untersuchungsdatum** → that cell stays empty.<br>• **ohne Namen** → not entered, "bitte von Hand eintragen".<br>• **Sonderzeichen** → `O'Neill / Müller: Test?`, `Zoë` exactly as in the form.<br>• **ohne Markierungen** → entered normally. |
| 07 | **`07 Großer Stapel G 20`** (15 files) | Progress bar counts up to 15; 15 people in white rows 10–66, dates 01.11.–15.11.2026. |
| 08 | **Grey row:** drop `01` and `07` together | 21 entered, 20 people. Mustermann Erika is in both folders (same birth date): her second G 20 goes into the **grey row** below her white row, with only "durchgeführte Untersuchung" filled; A–G show her white row's values. The summary warns that the dates differ (the grey row shows the white row's date). |
| 09 | Run scenario 08 **again** on the same list | No confirmation; the summary lists all 21 as "bereits eingetragen", without the G 35 hint (nothing is entered). The list is not changed and no new backup is made. |
| 10 | Run scenario 01 on the list from 07 | The 6 people from `01` go into the next free white rows after row 66; Mustermann Erika, already in the list, gets a grey row. |
| 11 | **List open in Excel**, then "Eintragen" | Message "… ist gerade geöffnet …"; nothing written. Close Excel and try again: works. |
| 12 | Choose a **different Excel file** (e.g. any `.xlsx` without the sheet "Untersuchungsliste") | Message that this is not an Untersuchungsliste; nothing written. |
| 13 | No list chosen | "Eintragen" stays disabled. |
| 14 | Drop the `.xlsm` copy onto the window | It is taken as the Untersuchungsliste, not as a form. |
| 15 | Drop the **folder** `07 Großer Stapel G 20` itself | All 15 PDFs are added. |
| 16 | Drop the same file twice; select rows and press **Entfernen** / Delete; **Liste leeren** | Same file appears once; rows disappear. |
| 17 | Summary → **Liste öffnen** | Excel opens the list. |
| 18 | Restart the app | The last list is filled in. |

## What to check in Excel after a run

Open the filled copy with macros enabled:

- **No repair prompt** when opening.
- Dates in "Geburtsdatum" and "Untersuchungsdatum" are real dates (right-aligned, `TT.MM.JJJJ`), not text.
- The **grey rows** show the copied name, date etc. (formulas recalculated on open).
- The **dropdowns** in "Geschlecht", "Teilnahme", "Untersuchungsart" and "durchgeführte Untersuchung" still work.
- Header, logo, the other sheets and the **button "Sortieren und Daten übernehmen"** are unchanged. Press the button once on a test copy: it must work as before. *(Not tested automatically.)*
- Next to the list: `<Name> - Backup JJJJMMTT-HHMMSS.xlsm`, identical to the list before the run.

## Known limitations seen in these tests

- "Geschlecht" stays empty until the forms get that field (see `documentation/Issues in the original PDF forms.md`, A12).
- G 35 is written as text until the list's dropdown gets a G 35 entry (same document, L1).
- A grey row can't show a date of its own: its "Untersuchungsdatum" is a formula copying the white row. A second form of the same examination with another date is therefore treated as already entered on later runs.
- These files were filled by a program, not by a PDF reader. Also test with forms filled by hand in the readers the patient guide supports.

## Version 1

Version 1 (separate Excel files per form type and a PNG of the drawings) is available as release `v0.1.0`. Its manual test table is in this file's Git history.

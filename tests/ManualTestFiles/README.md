# Manual test files

Files for testing `Anamnese-Auswertung.exe` by hand, e.g. before a release or after the PDF forms were reworked.

**All names and data are invented.** Never put real patient forms in this folder: it is committed to Git.

The files are generated from the blank forms in `samples/blank/` by `tests/AnamneseExtractor.Tests/ManualTestFileGenerator.cs`. To regenerate them, for example after the blank forms changed:

```powershell
$env:GENERATE_MANUAL_TEST_FILES = "1"; dotnet test --filter ManualTestFileGenerator; Remove-Item Env:GENERATE_MANUAL_TEST_FILES
```

> If field names in the reworked forms change, the generator's `Text(...)`, `Check(...)` and `Radio(...)` calls must be updated first. The error message lists the field names that exist.

The expected results below were observed with version 0.1.0 on the original forms. Dates in file names come from the Untersuchungsdatum in the forms; only "ohne Untersuchungsdatum" depends on the day of the test.

## How to test

Use an empty target folder for each scenario, or check the " (01)" behaviour on purpose (scenario 08).

| # | Folder / action | Expected result |
|---|---|---|
| 01 | Drop all files of **`01 Einzelne Formulare`** | List shows G 20, G 24, G 25, G 35, G 37 and Arbeiten im Freien, each "erkannt am Dateinamen". G 24 and Arbeiten im Freien say "mit Zeichnungen".<br>After "Auswerten": the "verschiedene Formulare" dialog appears; choose **Fortfahren**. The run produces:<br>• 6 Excel files `2026121x - Ergebnisse Anamnesebogen G XX.xlsx`<br>• 2 PNGs: `20261216 - … G 24 - Musterfrau, Anna.png` (two blue circles on the hands, red square on the back) and `20261220 - … Arbeiten im Freien - Sommer, Paul.png` (blue circle, red square). |
| 01b | Same, but choose **Abbrechen** | Nothing is written. |
| 02 | **`02 Umbenannte Dateien`** | `Scan_0815.pdf` → G 37 and `Mueller_Hans.pdf` → Arbeiten im Freien, both "erkannt an den Formularfeldern". |
| 03 | **`03 Gemischter Stapel`** | Dialog lists G 20 (2 Dateien), G 24 (1 Datei), G 37 (1 Datei). The G 20 workbook is named `20261203 - …`, the most recent of the two dates, and has two patient columns. |
| 04 | **`04 Unbekanntes Formular`** | Status "Formular unbekannt – Dateiname nötig". The name box is empty and yellow, and **Auswerten stays disabled** until a name is typed. The workbook gets exactly the typed name. |
| 05 | **`05 Fehlerfälle`** (all 6 files) | All rows red "⚠ nicht lesbar". Hover shows the reason:<br>• `Beschaedigt - abgeschnitten.pdf`: damaged<br>• `Eingescannt - ohne Formularfelder.pdf`: no form fields (printed/scanned/flattened)<br>• `Foto als PDF umbenannt.pdf`, `Foto vom Formular.jpg`, `Notiz.txt`: not a PDF<br>• `Passwortgeschuetzt (Kennwort test).pdf`: password-protected<br>"Auswerten" → summary "0 von 6 Dateien … 6 Dateien brauchen Aufmerksamkeit" with the same reasons. No files are written. |
| 05b | Mix one file of `05` into scenario 01 | The good files are processed; the summary lists the bad one. |
| 06 | **`06 Sonderfälle`** | G 20 (2) and G 24 (3), each in one workbook.<br>• **Kurzformat** `8.12.26` is read as 08.12.2026, so the G 20 workbook is `20261208 - …`.<br>• **ohne Untersuchungsdatum**: that column's date is ignored for the name.<br>• **ohne Namen**: PNG named after the file: `20261207 - … G 24 - Anamnesebogen G 24 - ohne Namen.png`.<br>• **Sonderzeichen**: `O'Neill / Müller: Test?` becomes `… - O'Neill _ Müller_ Test_, Zoë.png`.<br>• **ohne Markierungen**: PNG of the empty diagrams. |
| 07 | **`07 Großer Stapel G 20`** (15 files) | Progress bar counts "Datei 1 von 15" … One workbook `20261115 - … G 20.xlsx` with 15 patient columns. |
| 08 | Run scenario 01 **twice** into the same folder | Second run writes `… (01).xlsx` / `… (01).png`; nothing is overwritten. |
| 09 | Leave **Zielordner** empty, then "Auswerten" | Error "Bitte zuerst einen Zielordner auswählen …". |
| 10 | Type a **non-existent folder**, then "Auswerten" | Error "Der angegebene Zielordner existiert nicht …". |
| 11 | Drop the **folder** `07 Großer Stapel G 20` itself | All 15 PDFs are added. |
| 12 | Drop the same file twice | It appears only once. |
| 13 | Select rows, press **Entfernen** or the Delete key; **Liste leeren** | Rows disappear; names update. |
| 14 | Edit a suggested name, then add another file of the same form | The edited name is kept. |
| 15 | Summary → **Ordner öffnen** | Explorer opens the target folder. |
| 16 | Restart the app | The last target folder is filled in. |

## What to check in the Excel files

- Row 1 "Datei" and column A are frozen; column A is at most ~45 characters wide, data columns ~30; long text wraps.
- G 24 and Arbeiten im Freien have a row "Bild der Zeichnungen" with the PNG name.
- Values match the PDF. Spot checks for `01`:
  - **G 20:** "Optionsfeld 18" = `85 – 89 dB ( A )`, "Ohrgeräusche Tinnitus" = `Ja`, "Knall" = `X`, "Bermerkungen …" has two lines.
  - **G 25:** "ja_4" = `Ja` (Herz/Kreislauf); all other Ja/Nein rows = `Nein`.
  - **G 37:** "Unschärfe_2" = `X`. That field is really "Wirbelsäulenerkrankungen"; see `documentation/Issues in the original PDF forms.md`, F1.
- Dates like `15.12.2026` and values like `125/80` are text, not converted to numbers or dates.

## Known limitations seen in these tests

- The labels in column A are the forms' field names, including their mistakes (`Optionsfeld 18`, `ja_2`, `Unschärfe_2`). They will improve when the forms are reworked.
- The PNG of "Arbeiten im Freien" includes a sliver of the next text line below the drawings, because of the 10 pt margin around the images.
- These files were filled by a program, not by a PDF reader. Also test with forms filled by hand in the readers the patient guide supports.

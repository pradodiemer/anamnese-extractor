# Issues in the original PDF forms

This list is for whoever reworks the fillable PDFs in `samples/blank/`. It covers the forms G 20, G 24, G 25, G 35, G 37 and "Arbeiten im Freien". The originals are in `G:\#Projekte\Mitarbeiter\Innendienst\Prado\20250730 - Anamnesebögen als editierbare PDF\_Endversionen`.

The findings come from reading every form field with the extraction tool: names, types, groups, positions and the printed text next to each button.

**How to read the field names below:** names are shown as the tool reads them, with umlauts already decoded. A dot (`.`) means Acrobat has split the name into a hierarchy (see A4).

## Priority

| | Meaning | Count |
|---|---|---|
| 🔴 | **Wrong or lost data.** Ticking one answer silently clears another, or a contradictory answer is possible. Fix before going live. | 7 |
| 🟠 | **Wrong control type or missing field.** Something on the paper can't be filled in, or a choice that should be exclusive isn't. | 22 |
| 🟡 | **Naming.** The tool finds the values for the Untersuchungsliste by field name (and version 1 used the names as Excel labels), so names must be clear, unique and the same in every form. | 36 |
| ⚪ | **Printed text.** Spelling or content on the page itself. | 10 |

---

## Issues in all forms

| # | Prio | Issue | Fix |
|---|---|---|---|
| A1 | 🟡 | **Umlauts stored as codes.** Field names contain `#C3#A4` instead of `ä` (e.g. `T#C3#A4tigkeit`). The tool decodes them, but other programs show the codes. | Rename the fields with real umlauts. In Acrobat: *Prepare Form → field → Properties → Name*. |
| A2 | 🟡 | **Header fields are named differently in every form:**<br>• `Datum der Untersuchung` / `Untersuchungsdatum` (G 20) / `Datum` (Freien)<br>• `Erlernter Beruf` / `Erlernter_Beruf` (G 20) / `Erlernet Beruf` (G 35)<br>• `Ausgeübte Tätigkeit` / `Tätigkeit` (G 20)<br>• `Arbeitgeber` / `Betrieb` (Freien) | Use the same names in every form:<br>`Name`, `Vorname`, `Geburtsdatum`, `Untersuchungsdatum`, `Erlernter Beruf`, `Ausgeübte Tätigkeit`, `Arbeitgeber`, `Untersuchungsart`. The tool reads `Name`, `Vorname`, `Geburtsdatum`, `Ausgeübte Tätigkeit` and the date field into the Untersuchungsliste. It knows today's variants; a new name must be added to `forms.json` (`listFields`). |
| A3 | 🟡 | **Radio buttons have meaningless export values.** Every option's internal value is `1`, `2`, `3` or `Yes`. The tool therefore has to guess the answer from the text printed next to the button. | In each radio button's properties set *Radio Button Choice* to the visible text: `Ja`, `Nein`, `Erstuntersuchung`, `Nachuntersuchung`, `überwiegend` … The tool prefers these values when they are meaningful. |
| A4 | 🟡 | **Dots in names.** Acrobat treats `.` as a separator and splits the field into parent and child, which breaks names apart. Examples:<br>• `Subtoxisch-kummulat.` + ` Ekzem der Hände_Nein` (G 24)<br>• `Bel.` + ` EKG` and `Nach Hep.` + `-A Impfung` (G 35)<br>• `Hauterkrankungen i` + `d` + ` Familie?` (Freien) | Never use `.` in a field name. Write `Bel EKG`, `Hauterkrankungen in der Familie`. |
| A5 | 🟡 | **"Erst-/Nachuntersuchung" group is named after its first option** (`Erstuntersuchung`), although it also holds "Nachuntersuchung". Affects G 20, G 24, G 25, G 35, G 37. | Rename the group to `Untersuchungsart`. |
| A6 | 🟠 | **"Beurteilung" is four independent checkboxes:** *Keine / Dauernde / Befristete / Keine … unter Voraussetzungen*. Several can be ticked at once, which is a contradictory assessment. Affects G 20, G 24, G 25, G 35, G 37. | Make it one radio group `Beurteilung` with four options. |
| A7 | 🟠 | **No field for the conditions.** "Keine gesundheitlichen Bedenken unter folgenden Voraussetzungen" has nowhere to write the conditions, and "Befristete …" has nowhere for the time limit. | Add text fields `Voraussetzungen` and `Befristet bis`. |
| A8 | ⚪ | **Grammar:** "Dauernde **gesundheitlichen** Bedenken" and "Befristete **gesundheitlichen** Bedenken". | "Dauernde **gesundheitliche** Bedenken", "Befristete **gesundheitliche** Bedenken". ("Keine gesundheitlichen Bedenken" is correct.) |
| A9 | 🟡 | **No form version inside the PDF.** Once the forms are reworked, old and new versions will circulate, and the tool can't tell them apart. | Add a hidden, read-only text field `Formularversion` with a value like `G20-2027-01`. |
| A10 | 🟠 | **Nothing records who filled in the form** (patient, doctor or staff). | Add a radio group `Ausgefüllt von` with `Patient/in`, `Arzt/Ärztin` and `Personal`, if management wants this. |
| A11 | 🟡 | **Inconsistent file names:** `Anamnesebogen G 20+.pdf`, `G 35.pdf`, `Anamnese_Arbeitsmedizinische Vorsorge_Arbeiten im Freien 2025.pdf`. | Use one scheme, e.g. `Anamnesebogen G 35 Arbeitsaufenthalt im Ausland.pdf` and `Anamnesebogen Arbeiten im Freien.pdf`. The tool reads the form from the file name first. |
| A12 | 🟠 | **No field for Geschlecht.** The Untersuchungsliste has a column "Geschlecht" (m/w/d), but no form asks for it, so the column stays empty. | Add a field `Geschlecht`, ideally a radio group with `m`, `w`, `d` (or `männlich`, `weiblich`, `divers`; the tool turns those into m/w/d). |

---

## G 20 Lärm

| # | Prio | Field / area | Issue | Fix |
|---|---|---|---|---|
| B1 | 🟠 | Gleichzeitige Exposition: radio group `Ganzkörpervibrationen` with 3 options | Gehörschädigende Substanzen, Ganzkörpervibrationen and Hand-Arm-Vibrationen are **one radio group**, so only one can be chosen. A person can be exposed to several at once. | Three separate checkboxes. |
| B2 | 🟠 | "Nächste Untersuchung" | The row exists on the page but has **no field**. | Add a text field `Nächste Untersuchung`. |
| B3 | ⚪ | Tageslärmexpositionspegel | Options are 80–84, 85–89 and > 100 dB(A). **90–100 dB(A) is missing.** | Check the content with the occupational physician, e.g. add "90 – 100 dB (A)". |
| B4 | 🟡 | `Optionsfeld 18` | Generic name for the Tageslärmexpositionspegel group. | `Tageslärmexpositionspegel` |
| B5 | 🟡 | `Markierfeld 6` | Generic name for the "Operation" checkbox. | `Ursache Operation` |
| B6 | 🟡 | `Aufenthalt_Lärmbereich_überwiegend` | Named after one option. | `Aufenthalt im Lärmbereich` |
| B7 | 🟡 | `Mittel bis hochfrequent` | Named after one option. | `Frequenz des Lärms` |
| B8 | 🟡 | `Ohroperationen_ja` | Contains Ja and Nein. | `Ohroperationen` |
| B9 | 🟡 | `Bermerkungen Erläuternungen` | Typo. | `Bemerkungen Erläuterungen` |
| B10 | 🟡 | `Knall`, `Explosion`, `Schießlärm`, `Schädeltrauma`, `Entzündung` | Without context these are unclear in Excel. | Prefix them: `Ursache Hörstörung: Knall` etc. |
| B11 | ⚪ | Printed text | "**Gehöhr**schädigende Substanzen" | "**Gehör**schädigende Substanzen" |
| B12 | ⚪ | Printed text | "**Menier**verdacht" | "Verdacht auf Morbus **Menière**" |
| B13 | ⚪ | Printed text | "Tageslärm**expositions-pegel**" (stray hyphen) | "Tageslärmexpositionspegel" |

## G 24 Hauterkrankungen

| # | Prio | Field / area | Issue | Fix |
|---|---|---|---|---|
| C1 | 🔴 | "Subtoxisch-kumulatives Ekzem der Hände": fields `Subtoxisch-kummulat Ekzem der Hände_ja` and `Subtoxisch-kummulat. Ekzem der Hände_Nein` | **Ja and Nein are two separate one-button radio groups.** Both can be ticked at the same time, and once ticked neither can be unticked. | One group with two buttons, `Ja` / `Nein`. |
| C2 | 🔴 | Group `Lichtempfindlichkeit der Haut_Nein` (3 buttons) | The **"Ja" of "Urin"** (bottom row) belongs to this group. Ticking Urin = Ja clears the Lichtempfindlichkeit answer, and the other way round. | Remove that button from the group and put it into the Urin group. |
| C3 | 🔴 | Group `Urin_Nein` (1 button) | Only the "Nein" button; the "Ja" is in C2. | One group `Urin` with `Ja` / `Nein`. |
| C4 | 🟠 | Page 1, vital signs row (Größe, Gewicht, RR, Puls) | **No fields.** | Add 4 text fields. |
| C5 | 🟠 | Page 1, examination table (Haut, Turgor, Bewegungen, Ödeme, Lymphknoten …) | **No fields** for any cell. | Add checkboxes per finding, or a text field per row, depending on how the doctors use it. |
| C6 | 🟠 | Page 2, examination table (Kopf Hals … Rhythmus) | **No fields.** | As C5. |
| C7 | 🟠 | Page 2, "Befund" lines next to the diagrams | **No text field.** | Add a multi-line text field `Befund`. |
| C8 | 🟡 | Left column groups end in `_ja`, right column groups in `_Nein` | Each group contains both answers. The suffix is misleading. | Drop the suffix: `Trockene Haut`, `Asthma bronchiale` … |
| C9 | 🟡 | "Zusätzlich" / "Urin" | Unclear in Excel. | `Zusätzlich: Urin` |
| C10 | ⚪ | Printed text | "Subtoxisch-**kummulat.**" | "Subtoxisch-**kumulatives**" |
| C11 | ⚪ | Printed text, page 2 | "**venrtikulär**", "resp.**Arrythmie**", "abs.**Arrythmie**" | "**ventrikulär**", "resp. **Arrhythmie**", "abs. **Arrhythmie**" |

## G 25 Fahr-, Steuer-, Überwachungstätigkeit

The nine Ja/Nein questions are wired as follows (row = position on the page, top to bottom):

| Group | Contains |
|---|---|
| `ja` | Row 1 **Ja**, Row 2 **Ja**, Row 1 **Nein** |
| `Nein` | Row 2 **Nein** (only button) |
| `ja_2` … `ja_7` | Rows 3, 4, 6, 7, 8, 9 (Ja + Nein each) |
| `Nein_2` | Row 5 (Ja + Nein) |

| # | Prio | Field / area | Issue | Fix |
|---|---|---|---|---|
| D1 | 🔴 | Row 1 "Bewusstseins- oder Gleichgewichtsstörungen" and row 2 "Anfallsleiden" | **Row 1 and row 2 share one radio group.** Answering "Anfallsleiden: Ja" erases the answer to row 1. "Anfallsleiden: Nein" is a separate one-button group, so "Ja" and "Nein" can both be ticked for row 2. | One group per question, each with `Ja` / `Nein`. |
| D2 | 🟡 | `ja`, `ja_2` … `ja_7`, `Nein`, `Nein_2` | Names say nothing about the question. | Name each group after its question, e.g. `Anfallsleiden`, `Schlaf-Apnoe-Syndrom`, `Diabetes mellitus` … |
| D3 | 🟠 | "Stehversuch" table (Schwankung nach rechts/links/vorn/hinten) | **No fields.** | Add 4 text fields (cm). |
| D4 | 🟠 | "Tremor" table (minimal/leicht/stark) | **No fields.** | One radio group `Tremor`. |
| D5 | 🟠 | Alkohol regelmäßig / selten / nie | Three checkboxes, but the answers exclude each other. | One radio group `Alkohol`. Bier/Wein/Hochprozentig can stay checkboxes. |
| D6 | 🟡 | `Perimetrie ` | Trailing space. | `Perimetrie` |

## G 35 Arbeitsaufenthalt im Ausland

| # | Prio | Field / area | Issue | Fix |
|---|---|---|---|---|
| E1 | 🟡 | Radio group `Ja` | This is the "Medikamente Ja/Nein" question. | `Medikamente` |
| E2 | 🟠 | Medikamente | Only Ja/Nein; **no field for which medicines**. | Add a text field `Medikamente welche`. |
| E3 | 🟡 | `Erlernet Beruf` | Typo. | `Erlernter Beruf` |
| E4 | 🟡 | `Anti-HAV-IgG` and `Anti-HAV-IgG_2` | Two different rows: `_2` belongs to "Hepatitis A", the one without suffix to "Nach Hep-A Impfung". The names don't say which is which. | `Hepatitis A Anti-HAV-IgG`, `Nach Hep-A Impfung Anti-HAV-IgG`. Same for the Hepatitis B pair. |
| E5 | 🟡 | `Hepatitis A    `, `Hepatitis B   `, `Nach Hep.-A Impfung `, `ungeklärtes Fieber, starker Gewichtsverlust, ` | Trailing spaces; dots (A4). | Trim; no dots. |
| E6 | 🟡 | `des Verdauungstraktes ( Durchfälle )`, `der Nieren …` and similar | The names continue the sentence "Erkrankungen …", so in Excel they lack context. | `Erkrankungen des Verdauungstraktes (Durchfälle)` etc. |
| E7 | ⚪ | "ungeklärtes Fieber, starker Gewichtsverlust," / "generalisierte Lymphknotenschwellungen" | One sentence over two lines, but **two checkboxes**. | Check whether these are one item or two; adjust the text or the checkboxes. |
| E8 | 🟠 | Alkohol regelmäßig / selten / nie | As D5. | One radio group. |
| E9 | 🟠 | Page bottom | **No "Nächste Untersuchung", no RR/Puls/SPO2, no "Bemerkungen"**, unlike the other forms. | Add them if they are needed. |
| E10 | ⚪ | Printed text "Bel EKG" | Abbreviation. | "Belastungs-EKG" |

## G 37 Bildschirmarbeitsplatz

| # | Prio | Field / area | Issue | Fix |
|---|---|---|---|---|
| F1 | 🟡 | `Unschärfe_2` | This is the checkbox for **"Wirbelsäulenerkrankungen"**. | `Wirbelsäulenerkrankungen` |
| F2 | 🟡 | `Textfeld 1` | This is the **"Medikamente"** text field. | `Medikamente` |
| F3 | 🟡 | `Juckrei` | Typo. | `Juckreiz` |
| F4 | 🟡 | `Arbeitsanweisung` | The printed text says "Arbeits**ein**weisung". | `Arbeitseinweisung` |
| F5 | 🟡 | `Blendungsempfindlichkeit` | Printed: "Blendempfindlichkeit". | Use the same word in both places. |
| F6 | 🟠 | `Letzte Brillenverordnung` | A **checkbox**. The row asks for the date of the last prescription. | Text field (date). |
| F7 | 🟠 | Nächste Untersuchung: in 1 / 3 / 5 Jahren | Three checkboxes, but only one can apply. | One radio group `Nächste Untersuchung`. |
| F8 | 🟠 | Nachuntersuchung durch Augenarzt: zu Lasten des Arbeitgebers / der Krankenkasse | Two checkboxes; only one can apply. | One radio group `Kosten Augenarzt`. |
| F9 | 🟡 | `Vorname` | Set to **multi-line**. | Single line. |
| F10 | 🟡 | `Sehtest ( Nr 1 )` … `Fusion ( Nr 5 )` | Printed "Nr.1" with a dot. Fine as is; just don't add dots when renaming (A4). | – |
| F11 | ⚪ | Printed text "Irridationstest" | Probably "**Irradiation**stest". | Check with the occupational physician. |

## Arbeiten im Freien

| # | Prio | Field / area | Issue | Fix |
|---|---|---|---|---|
| G1 | 🔴 | Groups `frühere Hauterkrankungen` (3 buttons) and `Jetzige Hauterkrankungen` (1 button) | The **"Nein" of "Jetzige Hauterkrankungen"** sits in the "frühere" group. Answering one question erases the other; "Jetzige: Ja" can't be unticked. | One group per question, each with `Ja` / `Nein`. |
| G2 | 🔴 | Group `Hautschutzplan angewandt` (4 buttons) | Also contains **Ja/Nein of "Hautschutzplan vorhanden"**, so only one of the four answers can be given. | Two groups. |
| G3 | 🔴 | Page 2: `berufsbedingt`, `fraglich berufsbedingt`, `nicht berufsbedingt` | Three separate Ja/Nein groups. "berufsbedingt: Ja" and "nicht berufsbedingt: Ja" can be ticked together. | One radio group `Einschätzung` with three options. |
| G4 | 🟠 | "Vorerkrankungen – Wenn ja, welche:" | **No text field** for "welche". | Add `Vorerkrankungen welche`. |
| G5 | 🟠 | "Medikamenteneinnahme" | No field for which medicines. | Add `Medikamente welche`. |
| G6 | 🟡 | `VorerkrankungenWenn ja, welche:` | The question and the follow-up text are merged into one name. | `Vorerkrankungen` |
| G7 | 🟡 | `Tätigkeiten im Freien an mindestens 50 Arbeitstagen.RadioGroup42` | Dot plus a generic name. | `Tätigkeiten im Freien an mindestens 50 Arbeitstagen` |
| G8 | 🟡 | `Technischen und organisatorischen Schutzmaßnahmen, … z.B. Sonnenschirm`<br>`Sonstiges (z.B. künstliche UV-Strahlung … Solarienbesuche)` | Very long names, split at "z.B." (A4). In Excel the label is almost a paragraph. | `Schutzmaßnahmen vorhanden`, `Sonstige UV-Exposition`. |
| G9 | 🟡 | `Rauchen (sonst. Drogen)?`, `Hauterkrankungen i.d. Familie?`, `Allergische Nasenschleimhaut -entzündung` | Dots (A4) and a stray hyphen. | `Rauchen oder sonstige Drogen`, `Hauterkrankungen in der Familie`, `Allergische Nasenschleimhautentzündung` |
| G10 | 🟡 | `Ausgeübte Tätigkeiten früher (Uv-Exposition)` | "Uv". | `… (UV-Exposition)` |
| G11 | 🟡 | `Datum`, `Betrieb` | Different from the other forms (A2). | `Untersuchungsdatum`, `Arbeitgeber` |
| G12 | 🟠 | Header | **No Erst-/Nachuntersuchung**, unlike the G forms. | Add if needed. |

---

## Related: the Untersuchungsliste (Excel)

Not a PDF issue, but found while connecting the forms to the list:

| # | Prio | Issue | Fix |
|---|---|---|---|
| L1 | 🟠 | **G 35 is missing from the dropdown** "durchgeführte Untersuchung" (sheet `Untersuchungsart`, column B: Lärm (G20), Haut (G24), Fahr-, Steuer-, Überwachungstätigkeit (G25), Bildschirmarbeitsplätze (G37), Arbeiten im Freien, Grippeschutzimpfungen). The tool writes "G 35" as text and warns. | Add an entry containing "G35", e.g. `Arbeitsaufenthalt im Ausland (G35)`, to the dropdown range of every list version. The tool then uses it automatically. Check that the "Auswertung" sheets count the new entry. |

---

## Suggested order of work

1. **🔴 items:** C1–C3, D1, G1–G3. These cause wrong data today, even without the tool.
2. **Naming scheme for all forms:** A1–A5, then the 🟡 items per form. This is the most effective improvement for the Excel output.
3. **Control types and missing fields:** A6, A7, the 🟠 items. Agree with the occupational physicians which fields are really needed.
4. **Printed text (⚪)** and the version field (A9).

### After reworking a form

- Replace the file in `samples/blank/` and run `dotnet test`. If the identifying field names changed, update `signatureFields` in `src/AnamneseExtractor.Core/forms.json`; if Name, Vorname, Geburtsdatum, Tätigkeit or the date got a name the tool doesn't know yet, add it under `listFields`.
- Fill in one copy by hand in Acrobat Reader and enter it into a copy of a list with the tool: the row should show the right person, date and examination.

# How the program works: a guide for C# learners

This guide explains **Anamnese-Auswertung** from the ground up. It is for someone who knows basic programming (variables, `if`, loops, functions) and is learning C#. You'll get the most out of it with the code open next to it.

Each chapter explains the program, and the C# features are explained where the program uses them. If a concept is new, read its box; otherwise skip it.

**Contents**

1. [What the program does](#1-what-the-program-does)
2. [Tools and first steps](#2-tools-and-first-steps)
3. [How the solution is organised](#3-how-the-solution-is-organised)
4. [PDF forms in ten minutes](#4-pdf-forms-in-ten-minutes)
5. [The data model: Models.cs](#5-the-data-model-modelscs)
6. [Small helpers: PdfNameDecoder, ErrorMessages](#6-small-helpers-pdfnamedecoder-errormessages)
7. [Which form is it? FormRegistry, forms.json, FormIdentifier](#7-which-form-is-it-formregistry-formsjson-formidentifier)
8. [Reading the fields: FieldExtractor](#8-reading-the-fields-fieldextractor)
9. [Dates, names and the list values: FileNaming, PatientRecord](#9-dates-names-and-the-list-values-filenaming-patientrecord)
10. [Filling the Untersuchungsliste: ListLayout, ListPlanner, ListWriter](#10-filling-the-untersuchungsliste-listlayout-listplanner-listwriter)
11. [The picture of the drawings: ImageSnapshot](#11-the-picture-of-the-drawings-imagesnapshot)
12. [Putting it together: BatchProcessor](#12-putting-it-together-batchprocessor)
13. [The window: WinForms](#13-the-window-winforms)
14. [Tests](#14-tests)
15. [Building, publishing, CI](#15-building-publishing-ci)
16. [Debugging tips](#16-debugging-tips)
17. [Exercises](#17-exercises)
18. [Glossary](#18-glossary)

---

## What the program does

Doctors, staff or patients fill in occupational-medicine forms (G 20, G 24, …) as **fillable PDFs**. A colleague drops these PDFs onto the program's window. The program:

1. **Reads every form field** (text, checkboxes, radio buttons) of each PDF.
2. **Works out which form** each file is, e.g. G 20.
3. **Picks the few values the customer's list needs:** Name, Vorname, Geschlecht, Geburtsdatum, Tätigkeit, Untersuchungsdatum.
4. **Enters them into the customer's Untersuchungsliste** (an existing `.xlsm` Excel file): a new person in a white row, further forms of the same person in the grey rows below it.
5. Shows a **summary**, including forms it could not enter and why.

The data flows like this:

```
 PDF files ──► FieldExtractor ──► ExtractedForm (all fields)
                                        │
                                        ▼
                                  FormIdentifier ──► "G 20", "G 24", …
                                        │
                                        ▼
                                  PatientRecord  ──► the list values of one form
                                        │
 Untersuchungsliste.xlsm ──► ListLayout (columns, white/grey rows, people already there)
                                        │
                                        ▼
                                  ListPlanner    ──► which form goes into which row
                                        │
                                        ▼
                                  ListWriter     ──► backup, then the cells are written
```

Version 1 wrote a new Excel file per form type and a PNG of the drawings. That version is kept as release `v0.1.0`; the PNG code (`ImageSnapshot`) is still in the library.

Everything except the window lives in a separate library, `AnamneseExtractor.Core`, so it can be tested without clicking anything.

---

## Tools and first steps

You need:

- **.NET SDK 10** (or newer): the compiler and the `dotnet` command. Check with `dotnet --version`.
- An editor: **Visual Studio 2026** (Community is free) or **VS Code** with the *C# Dev Kit* extension.
- **Git**, to get and save the code.

Try these in a terminal, in the repository folder:

```powershell
dotnet build                                  # compile everything
dotnet test                                   # run the automated tests
dotnet run --project src/AnamneseExtractor    # start the app
```

> **What is .NET?** .NET is the platform C# runs on. Your C# code is compiled into *IL* (intermediate language), stored in `.dll` or `.exe` files. When the program starts, the .NET *runtime* turns the IL into machine code. The *SDK* contains the compiler and tools; the *runtime* is enough to run programs. Our published `.exe` contains the runtime, so colleagues don't need to install anything.

---

## How the solution is organised

```
anamnese-extractor/
├─ AnamneseExtractor.slnx          ← the "solution": a list of the projects below
├─ src/
│  ├─ AnamneseExtractor.Core/      ← library: all the logic (no window)
│  │  ├─ AnamneseExtractor.Core.csproj
│  │  ├─ forms.json                ← the known forms
│  │  ├─ Models.cs, FieldExtractor.cs, …
│  └─ AnamneseExtractor/           ← the Windows app (WinForms)
│     ├─ AnamneseExtractor.csproj
│     ├─ Program.cs, MainForm.cs, SummaryForm.cs, AppSettings.cs
├─ tests/
│  ├─ AnamneseExtractor.Tests/     ← automated tests (xUnit)
│  └─ ManualTestFiles/             ← PDFs with fake data for testing by hand
├─ samples/blank/                  ← the blank forms
├─ documentation/                  ← this guide and others
└─ .github/workflows/build.yml     ← automatic build on GitHub
```

### Projects and `.csproj` files

A **project** compiles into one file: a `.dll` (library) or an `.exe` (program). It is described by a `.csproj` file in XML. Here is the Core library's:

```xml
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>net10.0</TargetFramework>   <!-- which .NET version -->
    <ImplicitUsings>enable</ImplicitUsings>      <!-- common "using"s added automatically -->
    <Nullable>enable</Nullable>                  <!-- null-safety checks, see chapter 5 -->
  </PropertyGroup>
  <ItemGroup>
    <EmbeddedResource Include="forms.json" LogicalName="forms.json" />  <!-- file baked into the .dll -->
    <InternalsVisibleTo Include="AnamneseExtractor.Tests" />            <!-- tests may use "internal" members -->
  </ItemGroup>
  <ItemGroup>
    <PackageReference Include="DocumentFormat.OpenXml" Version="3.5.1" /> <!-- libraries from NuGet -->
    <PackageReference Include="PdfPig" Version="0.1.16" />
    <PackageReference Include="PDFtoImage" Version="6.1.0" />
  </ItemGroup>
</Project>
```

The app's `.csproj` has `<OutputType>WinExe</OutputType>` (a Windows program without a console window), `net10.0-windows` (it needs Windows), `<UseWindowsForms>true</UseWindowsForms>` and a `<ProjectReference>` to Core. That reference is what lets the app use Core's classes.

### NuGet packages

**NuGet** is .NET's package manager. `dotnet add package DocumentFormat.OpenXml` downloads a library and adds the `<PackageReference>` line. The program uses:

| Package | What for | Licence |
|---|---|---|
| **PdfPig** (`UglyToad.PdfPig`) | Read PDFs: form fields, words, images, annotations | Apache 2.0 |
| **PDFtoImage** | Render a PDF page to a bitmap, using Google's **PDFium** engine and **SkiaSharp** for images | MIT |
| **DocumentFormat.OpenXml** | Read and change single cells of an existing `.xlsm`, leaving everything else as it is | MIT |
| **ClosedXML** | Read the filled list back in tests (test project only) | MIT |
| **xUnit** | Tests (test project only) | Apache 2.0 |
| **PDFsharp** 6.2.2 | Write filled test PDFs (test project only). Newer versions need a licence key. | MIT |

---

## PDF forms in ten minutes

You can't follow `FieldExtractor` without knowing a little about how fillable PDFs work.

### Fields and widgets

A fillable PDF has an **AcroForm**: a list of **fields**. Each field has a **name** (`/T`), a **type** and a **value** (`/V`).

What you see on the page is a **widget**: a rectangle where the field is drawn. Usually one field has one widget. A **radio group** is one field with several widgets, one per button.

```
Field "Hörsturz"  (radio group, value = "2")
 ├─ Widget 1: rectangle at x=295, y=403, appearance states { Off, 1 }
 └─ Widget 2: rectangle at x=401, y=403, appearance states { Off, 2 }   ← selected
```

Each button has an **"on" state name** (here `1` or `2`) and `Off`. Two things tell you which button is selected:

- The widget's current appearance state `/AS`: `2` means on, `Off` means off.
- The group's value `/V`: the on-name of the selected button.

In our forms the on-names are meaningless (`1`, `2`, `Yes`), so the program reads the **text printed next to the button** to say "Ja" or "Nein". That's the trickiest part of the program (chapter 8.4).

### Names can be hierarchical

A field name containing a dot is split into a tree. `Bel. EKG` becomes a parent `Bel` with a child ` EKG`. The program joins the parts again with `.`.

### Names with `#C3#A4`

The form editor stored umlauts as byte codes: `T#C3#A4tigkeit`. `C3 A4` is the UTF-8 encoding of `ä`. `PdfNameDecoder` turns this back into `Tätigkeit`.

### Coordinates

PDF positions are in **points** (1 pt = 1/72 inch), with the **origin at the bottom-left** of the page. So `y` grows **upwards**, unlike screen pixels. An A4 page is about 595 × 842 pt. "Further up the page" means "larger y".

### Images and annotations

- **Images**: the drawings of hands and bodies are embedded images with a position on the page.
- **Annotations**: things added on top of the page: comments, highlights, freehand drawings (*Ink*), shapes (*Square*). Form widgets are technically annotations too. When a patient circles a spot with the reader's pen tool, the reader adds an annotation with an **appearance stream**, a small drawing program telling renderers what to draw.

---

## The data model: `Models.cs`

`src/AnamneseExtractor.Core/Models.cs` defines the shapes of data that everything else passes around.

```csharp
namespace AnamneseExtractor.Core;

public sealed record FieldValue(string Label, string Value, int Page, double Top, double Left);
```

> **Namespaces.** `namespace AnamneseExtractor.Core;` (with a semicolon, the *file-scoped* form) puts everything in the file into that namespace. Other files use it with `using AnamneseExtractor.Core;`. Namespaces prevent name clashes. With `ImplicitUsings` enabled, common ones like `System`, `System.IO` and `System.Linq` are imported automatically.

> **Records.** `record` is a class meant for data. This one line creates a class with five read-only properties, a constructor, value-based equality (two `FieldValue`s with equal contents are `==`), a readable `ToString()`, and the `with` expression:
> ```csharp
> var f = new FieldValue("Name", "Muster", 1, 700, 50);
> var g = f with { Label = "Name (2)" };   // copy with one property changed
> ```
> `sealed` means no other class may inherit from it. It's good practice for classes that aren't designed for inheritance.

```csharp
public readonly record struct PdfBox(double Left, double Bottom, double Right, double Top)
{
    public double Width => Right - Left;
    public PdfBox Union(PdfBox o) => new(Math.Min(Left, o.Left), …);
    public bool Intersects(PdfBox o) => Left < o.Right && o.Left < Right && …;
}
```

> **`struct` vs `class`.** A `class` instance lives on the *heap* and variables hold a *reference* to it. A `struct` is a *value*: assigning it copies it. Small, immutable values like a rectangle are good structs. `readonly` guarantees it never changes after creation.
>
> **Expression-bodied members.** `public double Width => Right - Left;` is a property computed on each read. `=>` replaces `{ get { return …; } }`.
>
> **Target-typed `new`.** In `new(Math.Min(…), …)` the type is known from the return type, so you don't need to write `new PdfBox(…)`.

```csharp
public enum ExtractionErrorKind { NotPdf, Damaged, Encrypted, Locked, NoFormFields, Unexpected }
```

> **Enums** are named constants. They make code read like the domain: `ExtractionErrorKind.Encrypted` instead of a magic number `3`.

```csharp
public sealed class ExtractedForm
{
    public required string FilePath { get; init; }
    public string FileName => Path.GetFileName(FilePath);
    public IReadOnlyList<FieldValue> Fields { get; init; } = [];
    public ExtractionErrorKind? Error { get; init; }
    public bool Succeeded => Error is null;

    public string? GetValue(string label) =>
        Fields.FirstOrDefault(f => string.Equals(f.Label, label, StringComparison.OrdinalIgnoreCase))?.Value;
}
```

> **`init` and `required`.** `{ get; init; }` can be set only while the object is being created, then never again:
> ```csharp
> var form = new ExtractedForm { FilePath = "a.pdf", Error = ExtractionErrorKind.NotPdf };
> ```
> `required` makes the compiler reject object creation that forgets `FilePath`.
>
> **Nullable types.** With `<Nullable>enable</Nullable>`, a plain `string` must never be `null`, but `string?` may be. The compiler warns when you might use a `null`. `ExtractionErrorKind?` is an enum that can also be `null`, meaning "no error".
>
> **Null operators.**
> - `x?.Value`: "if `x` is null, the result is null; otherwise `x.Value`".
> - `a ?? b`: "`a`, unless it is null, then `b`".
> - `x!`: "I know this isn't null, stop warning". Use it sparingly.
>
> **`IReadOnlyList<T>`** is an *interface*: "something you can index and count, but not change". Returning interfaces instead of concrete `List<T>` hides details and prevents callers from modifying our data.
>
> **Collection expressions.** `[]` is an empty collection of whatever type is needed. `[a, b]` creates one with two items.
>
> **LINQ.** `Fields.FirstOrDefault(f => …)` returns the first field matching the condition, or `null`. `f => …` is a **lambda**, a small inline function. See the LINQ box in chapter 7.

---

## Small helpers: `PdfNameDecoder`, `ErrorMessages`

### `PdfNameDecoder.Decode`

It turns `T#C3#A4tigkeit` into `Tätigkeit`:

```csharp
public static class PdfNameDecoder
{
    public static string Decode(string? raw)
    {
        if (string.IsNullOrEmpty(raw) || !raw.Contains('#')) return raw ?? string.Empty;

        var bytes = new List<byte>(raw.Length);
        for (int i = 0; i < raw.Length; i++)
        {
            char c = raw[i];
            if (c == '#' && i + 2 < raw.Length && IsHex(raw[i + 1]) && IsHex(raw[i + 2]))
            {
                bytes.Add(Convert.ToByte(raw.Substring(i + 1, 2), 16));   // "C3" → 0xC3
                i += 2;
            }
            else bytes.AddRange(Encoding.UTF8.GetBytes(c.ToString()));
        }
        try   { return new UTF8Encoding(false, throwOnInvalidBytes: true).GetString(bytes.ToArray()); }
        catch (DecoderFallbackException) { return Encoding.Latin1.GetString(bytes.ToArray()); }
    }
}
```

> **Static classes** hold only static members and can't be instantiated. They are fine for pure functions that need no state.
>
> **Text vs bytes.** A `string` is text (UTF-16 characters). Files and PDFs store **bytes**, and an *encoding* maps between them. In UTF-8, `ä` is two bytes, `C3 A4`. The method collects bytes, then decodes them as UTF-8. If that fails, it falls back to Latin-1, an older one-byte encoding.
>
> **Named arguments.** `throwOnInvalidBytes: true` names the parameter, which makes a lone `true` readable.

### `ErrorMessages`

All German texts for colleagues are in one place, so wording can be changed without touching logic:

```csharp
public static string For(ExtractionErrorKind kind) => kind switch
{
    ExtractionErrorKind.NoFormFields => "Diese Datei enthält keine ausfüllbaren Formularfelder (mehr). …",
    ExtractionErrorKind.NotPdf       => "Diese Datei ist keine PDF-Datei …",
    …
    _ => "Bei dieser Datei ist ein unerwarteter Fehler aufgetreten. …",
};
```

> **Switch expressions.** `value switch { pattern => result, … }` picks a result. `_` is the "anything else" case. Unlike the old `switch` statement, it's an *expression*: it produces a value.

---

## Which form is it? `FormRegistry`, `forms.json`, `FormIdentifier`

### `forms.json`

Known forms are data, not code. Adding a form means editing JSON:

```json
{
  "formId": "G 20",
  "displayName": "Lärm",
  "filenamePatterns": [ "(?<![A-Za-z])G\\s*20(?!\\d)" ],
  "signatureFields": [ "Spitzenschalldruckpegel", "Ohroperationen_ja", "Tonaudiometrie in Luftleitung", "Beratung zum Gehörschutz" ]
}
```

- **`filenamePatterns`**: regular expressions. `(?<![A-Za-z])G\s*20(?!\d)` means:
  - a `G` not preceded by a letter, so "Gonzalez20" doesn't match,
  - optional spaces,
  - `20` not followed by another digit, so "G 201" doesn't match.

  In JSON the backslash is doubled (`\\s`).
- **`signatureFields`**: field names typical for this form. They are used when the file name doesn't help.

### `FormRegistry`: loading the JSON

```csharp
public static FormRegistry LoadEmbedded()
{
    using var stream = typeof(FormRegistry).Assembly.GetManifestResourceStream("forms.json")
        ?? throw new InvalidOperationException("forms.json fehlt in der Anwendung.");
    return Load(stream);
}

public static FormRegistry Load(Stream json)
{
    var forms = JsonSerializer.Deserialize<List<FormDefinition>>(json, JsonOptions) ?? throw …;
    return new FormRegistry(forms);
}
```

> **Embedded resources.** The `.csproj` line `<EmbeddedResource Include="forms.json" …/>` copies the file *into* the `.dll`. `GetManifestResourceStream` reads it back. No loose file can go missing next to the `.exe`.
>
> **`using var`.** A `Stream` holds an operating-system resource, an open file handle. Types like that implement `IDisposable`. `using var stream = …;` guarantees `stream.Dispose()` runs when the method ends, even if an exception is thrown.
>
> **`?? throw`.** "Use the value, or if it's null, throw this exception." It makes a compact guard.
>
> **JSON deserialisation.** `JsonSerializer.Deserialize<List<FormDefinition>>` creates objects from JSON, matching JSON keys to C# properties. `PropertyNameCaseInsensitive = true` lets `formId` match `FormId`.
>
> **Generics.** `List<FormDefinition>`, `Deserialize<T>`: the type in angle brackets fills in a placeholder. One `List<T>` class works for any element type and stays type-safe.

### `FormIdentifier`: the decision

```csharp
public sealed class FormIdentifier(FormRegistry registry)
{
    public FormIdentification Identify(string filePath, IEnumerable<string> fieldLabels)
    {
        // 1. A known form named in the filename.
        // 2. Any "G <number>" in the filename.
        // 3. Field signature: ≥ 75 % of a form's signatureFields present.
        // 4. Unknown: grouped by the exact set of field names.
    }
}
```

> **Primary constructors.** `class FormIdentifier(FormRegistry registry)` declares a constructor parameter right in the class header. `registry` is then usable in every method. It is a short form for a private field plus a constructor that sets it.

Step 3 is a nice LINQ example:

```csharp
var present = new HashSet<string>(labels.Select(Normalize));
var best = registry.Forms
    .Where(d => d.SignatureFields.Count > 0)
    .Select(d => (def: d, score: d.SignatureFields.Count(s => present.Contains(Normalize(s))) / (double)d.SignatureFields.Count))
    .OrderByDescending(x => x.score)
    .FirstOrDefault();
if (best.def is not null && best.score >= SignatureThreshold) return Known(best.def.FormId, IdentificationMethod.FieldSignature);
```

> **LINQ (Language Integrated Query)** is a set of methods for working with sequences:
>
> | Method | Does |
> |---|---|
> | `Where(x => cond)` | keep items matching a condition |
> | `Select(x => expr)` | transform each item |
> | `OrderBy` / `OrderByDescending` | sort |
> | `First` / `FirstOrDefault` | first item, or default (null/0) if none |
> | `Any` / `All` / `Count` | ask questions about the items |
> | `GroupBy(x => key)` | bucket items by key |
> | `ToList()` | run the query and store the results |
>
> LINQ is **lazy**: nothing runs until you enumerate the result (`foreach`, `ToList`, `First` …).
>
> **Tuples.** `(def: d, score: …)` creates an anonymous pair with named parts, without declaring a class. `best.def` and `best.score` read them.
>
> **`HashSet<T>`** answers "is X in the set?" fast, regardless of size. `List<T>.Contains` has to look at every item.
>
> **`(double)` cast.** `3 / 4` with two `int`s is `0` (integer division). Casting one side to `double` gives `0.75`.

The result is a **record** with a computed property:

```csharp
public sealed record FormIdentification(string? FormId, IdentificationMethod Method, string GroupKey)
{
    public bool IsKnown => FormId is not null;
}
```

`GroupKey` decides which files share an Excel file: `"G 20"` for all G 20 files, a hash of the field names for unknown ones.

---

## Reading the fields: `FieldExtractor`

This is the heart of the program: `src/AnamneseExtractor.Core/FieldExtractor.cs`.

###  `Extract(filePath)`: opening the file safely

```csharp
public static ExtractedForm Extract(string filePath)
{
    byte[] bytes;
    try { bytes = File.ReadAllBytes(filePath); }
    catch (IOException) { return Failed(filePath, ExtractionErrorKind.Locked); }
    catch (UnauthorizedAccessException) { return Failed(filePath, ExtractionErrorKind.Locked); }

    if (!LooksLikePdf(bytes)) return Failed(filePath, ExtractionErrorKind.NotPdf);

    try
    {
        using var doc = PdfDocument.Open(bytes);
        return Extract(filePath, doc);
    }
    catch (PdfDocumentEncryptedException) { return Failed(filePath, ExtractionErrorKind.Encrypted); }
    catch (Exception ex) when (ex.Message.Contains("password", StringComparison.OrdinalIgnoreCase) …)
    { return Failed(filePath, ExtractionErrorKind.Encrypted); }
    catch (Exception) { return Failed(filePath, ExtractionErrorKind.Damaged); }
}
```

> **Exceptions.** When something goes wrong, .NET *throws* an exception object. It travels up the call stack until a matching `catch` handles it.
> - Several `catch` blocks are checked **in order**, so put specific types first and `Exception` (catch-all) last.
> - `catch (Exception ex) when (condition)` is an **exception filter**: it only catches if the condition is true.
>
> **Design choice:** `Extract` never throws for a bad file. It returns an `ExtractedForm` with `Error` set. A bad file is an *expected* situation (patients send photos), not a programming error, and the caller can treat all files uniformly.

`LooksLikePdf` checks for the text `%PDF` in the first 1 KB. This is how a JPEG renamed to `.pdf` is recognised immediately.

**Overloads:** there are two methods called `Extract`, one taking `(string)` and a private one taking `(string, PdfDocument)`. C# picks the right one by the arguments.

###  `Walk`: visiting every field

Fields form a tree (chapter 4), so `Walk` is **recursive**: it calls itself for children.

```csharp
private static void Walk(AcroFieldBase field, string? parentName, Context ctx, List<FieldValue> output)
{
    string part = PdfNameDecoder.Decode(field.Information.PartialName);
    string name = string.IsNullOrEmpty(parentName) ? part
                : string.IsNullOrEmpty(part) ? parentName
                : $"{parentName}.{part}";

    switch (field)
    {
        case AcroTextField text:
            Add(output, name, NormalizeText(text.Value), field);
            break;
        case AcroCheckboxField:
            Add(output, name, IsOn(field.Dictionary, ctx) ? Checked : string.Empty, field);
            break;
        case AcroRadioButtonsField radios:
            var widgets = radios.Children.ToList();
            Add(output, name, RadioValue(radios, widgets, ctx), FirstPositioned(widgets) ?? field);
            break;
        …
        case AcroNonTerminalField group:                 // a parent: go deeper
            foreach (var child in group.Children) Walk(child, name, ctx, output);
            break;
    }
}
```

> **Type patterns.** `case AcroTextField text:` matches if `field` *is* an `AcroTextField`, and gives you a variable `text` of that type. Before pattern matching, you'd have written `if (field is AcroTextField) { var text = (AcroTextField)field; … }`.
>
> **Order matters with inheritance.** `AcroRadioButtonsField` *inherits from* `AcroNonTerminalField`, because a radio group is a kind of parent. If the `AcroNonTerminalField` case came first, it would also catch radio groups. The compiler even reports "case already handled" (error CS8120) if you get it wrong.
>
> **The conditional operator** `cond ? a : b` can be chained, as in the `name` computation above. Keep chains short, or they become hard to read.
>
> **String interpolation.** `$"{parentName}.{part}"` inserts values into a string.

###  Checkboxes: on or off?

```csharp
private static bool IsOn(DictionaryToken dict, Context ctx, bool valueOnly = false)
{
    if (!valueOnly && ctx.GetName(dict, NameToken.As) is { } state) return !IsOff(state);
    return ctx.GetName(dict, NameToken.V) is { } v && !IsOff(v);
}
```

`DictionaryToken` is PdfPig's view of a raw PDF dictionary. The checkbox is "on" if its appearance state `/AS` (or else its value `/V`) is anything but `Off`.

> **Optional parameters.** `bool valueOnly = false` has a default value, so callers may leave it out.
>
> **Property pattern `is { } state`.** "Is the value not null? If so, call it `state`." It is a compact null check plus variable.

**Why not use PdfPig's own `IsChecked` / `IsSelected`?** While building the program we found that PdfPig reported *every* radio button as selected in these forms. So the program reads the raw `/AS` and `/V` entries itself. Lesson: **verify library output against reality**. We dumped all fields of the blank forms first, which is why this was caught early.

###  Radio buttons: turning "2" into "Nein"

`RadioValue` finds the selected widget(s). `OptionLabels` then decides what to call each option:

1. If the on-state names are meaningful (not `1`, `2`, `Yes`, `Auswahl3` …) and unique, use them.
2. Otherwise read the **printed text next to each button**:
   - `PhraseBeside` collects the words on the same line, directly right of the widget (`◯ Ja`) or directly left of it (`Ja ◯`), at most 25 pt away, joining neighbouring words into a phrase.
   - For each group, take the side where **every button gets its own, distinct label**. If both sides qualify, take the side with smaller gaps, preferring the right.

Why both sides? G 20 prints "◯ Ja ◯ Nein" (label right), G 25 prints "Ja ◯ Nein ◯" (label left). Looking only right would give "Nein" for the G 25 "Ja" button.

```csharp
bool rightOk = SideUsable(right);
bool leftOk = SideUsable(left);
if (rightOk && leftOk)
    chosen = right.Max(x => x!.Value.Gap) <= left.Max(x => x!.Value.Gap) + 1 ? right : left;
else if (rightOk || leftOk)
    chosen = rightOk ? right : left;
else
    chosen = right.Count(x => x is not null) >= left.Count(x => x is not null) ? right : left;
```

The words come from PdfPig's `page.GetWords()`. Each word has a `BoundingBox`. The `Context` class caches the words per page (`Dictionary<int, IReadOnlyList<Word>>`), so a page is analysed once even if it has 30 radio groups.

> **Nested private classes.** `Context` is declared *inside* `FieldExtractor` as `private sealed class`. Only `FieldExtractor` can use it, and it keeps the per-document helpers (the cache, `Resolve`, `GetName`, `OnState`, `PhraseBeside`) together.
>
> **Nullable value tuples.** `(string Text, double Gap)?[]` is an array of "maybe a (text, gap) pair". `x!.Value.Gap` unwraps one.

###  Reading order

The PDF stores fields in creation order, which is random from the user's point of view. `SortReadingOrder` sorts them the way a person reads:

1. by page,
2. top to bottom (higher `Top` first, since y grows upwards),
3. items whose tops are within 4 pt count as **one line**, sorted left to right.

```csharp
var sorted = fields.OrderBy(f => f.Page).ThenByDescending(f => f.Top).ToList();
… group consecutive items whose Top is within LineTolerance of the line's first item …
result.AddRange(line.OrderBy(f => f.Left));
```

> **Why not one `OrderBy` with a "fuzzy" comparison?** Sorting needs a consistent rule. "A and B are equal if within 4 pt" isn't consistent: A≈B and B≈C don't imply A≈C. So we sort strictly first, then group lines in a second pass.

A consequence you'll notice in Excel: forms with two columns (e.g. Name | Erlernter Beruf) give alternating rows, because that's left-to-right reading order.

###  Images and markings

`FindImageRegions` works page by page:

1. Find the images with `page.GetImages()`, ignoring tiny ones like logos (< 30 pt).
2. Take the rectangle covering all of them (`Aggregate((a, b) => a.Union(b))`), plus 10 pt margin.
3. Grow it to include every annotation that **touches** it (`Intersects`), so a circle drawn over the edge isn't cut off. Widgets, links and popups are skipped.
4. Clamp the rectangle to the page.

> **`Aggregate`** folds a sequence into one value: `[a, b, c]` → `a.Union(b).Union(c)`.

---

## Dates, names and the list values: `FileNaming`, `PatientRecord`

`FileNaming` holds the small text helpers. The program needs one file name of its own: the **backup** of the list, `<Name> - Backup JJJJMMTT-HHMMSS.xlsm`. **It never overwrites a file:** `UniquePath` appends ` (01)`, ` (02)`, …

```csharp
public static string UniquePath(string folder, string baseName, string extension, ISet<string>? reserved = null)
{
    bool Taken(string p) => File.Exists(p) || Directory.Exists(p) || (reserved?.Contains(p) ?? false);

    string candidate = Path.Combine(folder, baseName + extension);
    for (int n = 1; Taken(candidate); n++)
        candidate = Path.Combine(folder, $"{baseName} ({n:00}){extension}");

    reserved?.Add(candidate);
    return candidate;
}
```

> **Local functions.** `bool Taken(string p) => …` is a function declared inside a method. It can use the method's variables (`reserved`).
>
> **Format strings.** In `{n:00}`, the part after `:` formats the value: `00` means "at least two digits", so 1 becomes `01`. `{date:yyyyMMdd}` formats a date as `20261215`.
>
> **`Path.Combine`** joins folder and file name with the right separator. Never glue paths with `+ "\\" +`.
>
> **Why `reserved`?** When several files are named in one run, the first isn't written yet when the second name is chosen. `reserved` remembers names already handed out. (Version 1 needed this for the PNGs; the backup uses it without `reserved`.)

**Dates**: `TryParseDate` finds the first date-like text with a regular expression and parses it with German formats:

```csharp
private static readonly Regex DatePattern = new(
    @"(?<dmy>\d{1,2}[./-]\d{1,2}[./-]\d{2,4})|(?<iso>\d{4}-\d{1,2}-\d{1,2})|(?<compact>(?<!\d)\d{8}(?!\d))",
    RegexOptions.Compiled);
```

- `(?<dmy>…)` is a **named group**, checked later with `m.Groups["dmy"].Success`.
- `@"…"` is a **verbatim string**: backslashes are literal, which is handy for regexes.
- The final check `date.Year is >= 1900 and <= 2200` uses **relational patterns** combined with `and`.

> **The `Try…` pattern.** `bool TryParseDate(string text, out DateOnly date)` returns success *and* a value through the `out` parameter. Callers write `if (TryParseDate(t, out var d)) { … }`. It's .NET's usual way to say "this can fail, and failing is normal".

`Sanitize` replaces characters Windows forbids in file names (`\ / : * ? " < > |`) with `_`. That is how "O'Neill / Müller: Test?" becomes "O'Neill _ Müller_ Test_".

### `PatientRecord`: the values of one form

A form has 40–60 fields; the list needs six. `PatientRecord.From` reads them:

```csharp
string Read(ListField field) =>
    registry.ListFieldsFor(formId, field)              // e.g. ["Ausgeübte Tätigkeit", "Tätigkeit", …]
        .Select(label => OneLine(form.GetValue(label)))
        .FirstOrDefault(v => v.Length > 0) ?? string.Empty;
```

The forms don't agree on field names: G 20 says "Tätigkeit", G 24 "Ausgeübte Tätigkeit", "Arbeiten im Freien" "Ausgeübte Tätigkeit aktuell". `FormRegistry.ListFieldsFor` returns the candidates in order: first the extra names a form lists in `forms.json` (`listFields`), then the defaults. The first one with a value wins.

> **`enum`.** `ListField` (`Name`, `Vorname`, `Geschlecht`, …) is a fixed set of named values. A `switch` over an enum lets the compiler warn when a case is missing, which strings can't do.
>
> **`record` with `init` properties.** `PatientRecord` is created once and never changed: `{ get; init; }` allows setting a property only in the object initializer (`new PatientRecord { Name = … }`). Values that can't change can't be changed by mistake.

`OneLine` cleans each value: line breaks become spaces, and characters Excel's file format cannot store (control characters pasted from Word, half emoji) are dropped. One such character would otherwise make the whole list impossible to save.

---

## Filling the Untersuchungsliste: `ListLayout`, `ListPlanner`, `ListWriter`

The list is the customer's own Excel file, with VBA macros, a button, a logo and five more sheets. The program must change **only the cells it fills**. That decides the library: **ClosedXML** (used by version 1) loads the whole workbook into its own objects and writes a new file. Buttons and drawings it doesn't understand can be lost. **DocumentFormat.OpenXml** works one level lower, on the XML inside the file: parts the program doesn't touch are copied byte for byte.

> **An `.xlsx`/`.xlsm` is a ZIP file** of XML "parts": `xl/workbook.xml` (sheet list, defined names), `xl/worksheets/sheet1.xml` (the cells), `xl/vbaProject.bin` (the macros), `xl/drawings/…` (buttons, logo), and more. Rename a copy to `.zip` and look inside.

### `ListLayout`: reading the list

Versions of the list differ in header and logo, so nothing is hard-coded to a cell address:

1. **The sheet** "Untersuchungsliste" is found by name.
2. **The header row** is the first of the top 60 rows that has "Name", "Vorname" and "durchgeführte Untersuchung". Each header is compared without spaces, hyphens and case, so "Untersuchungs-datum" matches "untersuchungsdatum". The result is a `Dictionary<ListColumn, string>` such as `Name → "A"`, `Untersuchung → "I"`.
3. **The blocks:** a white row is a row whose Name cell is *not* a formula and that is followed by rows whose Name cell *is* a formula (`=A10`). Those are its grey rows.
4. **People already in the list** are read from the white rows: a key of Name, Vorname and Geburtsdatum (`ListKeys.Person`), and the examinations already entered.
5. **The dropdown entries** of the examination column come from the cell's data validation, e.g. `Untersuchungsart!$B$1:$B$13`. The range is then read from that sheet.

```csharp
var rows = sheetData.Elements<Row>().Where(r => r.RowIndex?.Value > headerRow).ToList();
…
if (FindCell(white, nameCol) is { CellFormula: not null }) continue;   // a grey row, not a white one
```

> **Property patterns.** `x is { CellFormula: not null }` means "x is not null and its `CellFormula` is not null". `is not WorksheetPart { Worksheet: { } worksheet }` checks the type, checks a property and names it, all in one expression.
>
> **Shared strings.** Excel stores most texts once, in `xl/sharedStrings.xml`, and a cell holds only the index (`<c t="s"><v>17</v></c>`). `CellText` looks the index up. The program itself writes **inline** strings (`t="inlineStr"`), so the shared table stays untouched.

### `ListPlanner`: where does each form go?

`ListPlanner.Plan` is a **pure function**: it gets the layout and the records and returns a `ListPlan` (placements, skipped forms, warnings) without opening any file. That makes the rules easy to test, and the window can show a preview before anything is written.

The rules, in the order the code checks them:

1. No name → skipped ("bitte von Hand eintragen").
2. Same person, same examination, same date already in the list (or earlier in this batch) → skipped as "bereits eingetragen". A grey row read from the file has no date of its own (its date cell is a formula), so its `ListExam.DateKey` is `null` and matches any date. Without that, running a batch twice entered such a form again. The test `A_grey_row_with_a_different_date_is_not_entered_again_on_a_second_run` keeps it fixed.
3. The person has a block with a free grey row → that grey row, examination only.
4. Otherwise the first free white row → all values.
5. No free white row → skipped as "Liste voll".

The planner works on **copies** of the blocks (`Clone()`), so planning never changes the layout it was given.

### `ListWriter`: writing safely

```csharp
File.Copy(list, backup);                        // 1. backup
File.Copy(list, temp);                          // 2. work on a copy
using (var doc = SpreadsheetDocument.Open(temp, isEditable: true))
{
    Apply(doc, plan);                           // 3. set the planned cells
}
File.Move(temp, list, overwrite: true);         // 4. replace the original in one step
```

If anything fails in step 3, the original is still untouched. `Apply` keeps each cell's **style** (the white/grey colour and the date format), writes dates as **serial numbers** (`DateTime.ToOADate()`: days since 30.12.1899) so that Excel shows them as dates, and never writes into a formula cell. Finally it sets `fullCalcOnLoad` so that Excel recalculates the grey rows' formulas when the list is opened.

`EnsureNotLocked` opens the list with `FileShare.None` first: Excel keeps an open file locked, so this fails exactly when the user still has the list open, and the program says so instead of failing halfway.

> **`using (…) { … }` with a block** disposes the document at the closing brace, which is where the SDK saves the changes. It has to be closed *before* `File.Move`, which is why the block form is used here instead of `using var`.

---

## The picture of the drawings: `ImageSnapshot`

*Version 2 doesn't save the picture (not decided yet), but the code is kept and tested, so it can be switched back on in `BatchProcessor.Run`.*

```csharp
var options = new RenderOptions(Dpi: 200, WithAnnotations: true, WithFormFill: true, BackgroundColor: SKColors.White);
using var page = Conversion.ToImage(pdf, page: region.Page - 1, options: options);
crops.Add(Crop(page, region));
```

PDFium renders the whole page, including annotations (the markings), at 200 DPI. Then the program cuts out the region from chapter 8.6.

**Points to pixels**, the one bit of maths in the program (simplified; the real code also rounds and clamps to the bitmap):

```csharp
double sx = page.Width  / region.CropBox.Width;    // pixels per point, horizontally
double sy = page.Height / region.CropBox.Height;   // pixels per point, vertically

int left = (region.Region.Left - region.CropBox.Left) * sx;
int top  = (region.CropBox.Top - region.Region.Top) * sy;   // flip: PDF y grows up, pixel y grows down
```

The scale is measured from the actual bitmap, not computed from 200/72, so rounding inside the renderer can't shift the crop.

> **`page: region.Page - 1`.** PdfPig counts pages from 1, PDFtoImage from 0. Off-by-one errors live exactly at such borders, so it is worth a comment.
>
> **`try … finally`.** The cropped bitmaps hold native memory. `finally` disposes them whether saving succeeded or not.

If the images are on several pages, `Stack` draws the crops below each other into one bitmap.

---

## Putting it together: `BatchProcessor`

`BatchProcessor` is the only class the window talks to. It has three steps:

| Method | When | Does |
|---|---|---|
| `Analyze(path)` | when a file is added | `FieldExtractor.Extract` + `FormIdentifier.Identify`. Never throws. |
| `Prepare(items, listPath)` | on "Eintragen", before asking | reads the list and plans every form; changes nothing. The window shows the counts and asks. |
| `Run(items, listPath)` | after the user confirms | plans again (the list may have changed meanwhile) and writes; returns a `RunResult` |

```csharp
public sealed class BatchProcessor(FormRegistry registry, Func<DateTime>? now = null)
{
    private readonly Func<DateTime> now = now ?? (() => DateTime.Now);
```

> **`Func<DateTime>`** is the type "a function with no parameters returning a `DateTime`". The app passes nothing, so the real time is used. Tests pass `() => new DateTime(2026, 12, 23, 10, 30, 0)` and get a predictable backup name. This technique is called **dependency injection**: hand the class what it depends on instead of letting it fetch it itself.

**Error handling:**
- A file that can't be read, or a form that can't be entered (no name, already entered, list full), is listed in `RunResult.Problems` with its reason. The rest is entered.
- A problem with the **list itself** (not chosen, missing, open in Excel, not a list, can't be saved) throws a `ListException`. Its message is a fixed German text, so the window may show it as is. Any other exception gets a generic message, because its text could be technical or quote file contents.

---

## The window: WinForms

**WinForms** is .NET's classic Windows UI library. You create controls (`Button`, `TextBox`, `ListView` …), set their properties, add them to containers, and react to **events**.

###  Start-up: `Program.cs`

```csharp
[STAThread]
private static void Main()
{
    ApplicationConfiguration.Initialize();     // DPI awareness, visual styles, default font
    Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
    Application.ThreadException += (_, e) => ShowCrash(e.Exception);
    Application.Run(new MainForm());           // show the window and process events until it closes
}
```

> **`[STAThread]`** is an *attribute* (metadata on code). Windows UI requires the main thread to be a "single-threaded apartment". Just keep it.
>
> **Events.** `Application.ThreadException += handler` subscribes a function. When an unhandled error happens in the UI, every subscriber is called. `(_, e) => …` is a lambda with two parameters; `_` means "I don't use this one" (the sender).

`ShowCrash` shows a friendly message with only the exception *type*, never its message, because a message could contain patient data.

###  Layout without a designer: `MainForm`

Visual Studio has a drag-and-drop designer, but this window is built in code, which is easier to review in Git. The main tool is `TableLayoutPanel`, a grid whose rows can be `AutoSize` (as tall as the content) or `Percent` (share the rest):

```csharp
var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, Padding = new Padding(12) };
root.RowStyles.Add(new RowStyle(SizeType.AutoSize));       // target folder
root.RowStyles.Add(new RowStyle(SizeType.AutoSize));       // caption
root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));   // file list takes the remaining height
…
root.Controls.Add(folderRow, 0, 0);                        // column 0, row 0
```

> **Object initialisers.** `new TableLayoutPanel { Dock = …, ColumnCount = 1 }` sets properties right after construction.
>
> **`Dock` and `Anchor`.** `Dock = DockStyle.Fill` makes a control fill its cell; `Anchor = AnchorStyles.Right` keeps it at the right edge when the window resizes.

Controls that are needed later are **fields** of the form, e.g. `private readonly ListView fileList = new() { … };`. `readonly` means the field always points to the same control.

###  Events and drag & drop

```csharp
runButton.Click += async (_, _) => await RunAsync();
fileList.KeyDown += (_, e) => { if (e.KeyCode == Keys.Delete) RemoveSelected(); };

foreach (Control target in new Control[] { this, fileList, dropHint })
{
    target.DragEnter += OnDragEnter;   // a method, not a lambda: same handler for three controls
    target.DragDrop += OnDragDrop;
}
```

For drag & drop, `AllowDrop = true` must be set on the control. Then:

- **`DragEnter`**: decide whether to accept. We accept file drops (`DataFormats.FileDrop`) when not running.
- **`DragDrop`**: receive them. `e.Data.GetData(DataFormats.FileDrop)` is a `string[]` of paths.

###  Staying responsive: `async`/`await`

Reading a PDF takes a moment. If the UI thread did it, the window would freeze. The rule in WinForms: **only the UI thread may touch controls, and it must never be blocked.**

```csharp
private async Task AnalyzeAsync(string path)
{
    var item = await Task.Run(() => processor.Analyze(path));   // runs on a background thread
    int index = files.FindIndex(f => string.Equals(f.Path, path, StringComparison.OrdinalIgnoreCase));
    if (index >= 0) { files[index] = (path, item); RefreshAll(); }   // back on the UI thread
}
```

> **How `await` works here.** `Task.Run` starts the work on a background thread and returns a `Task`, a promise of a future result. `await` pauses `AnalyzeAsync` *without blocking the thread*: the UI keeps handling clicks and repaints. When the task finishes, the method continues **on the UI thread**, so touching `fileList` afterwards is safe.
>
> **Fire and forget.** `_ = AnalyzeAsync(file);` starts it without waiting. `_ =` says "I'm deliberately ignoring the returned task". Several files are analysed in parallel.
>
> **Progress across threads.** `new Progress<ProcessingProgress>(p => { progressBar.Value = …; })` captures the UI thread when it is created. `Report(...)` from the background thread is *posted back* to the UI thread. That's why `BatchProcessor` can report progress without knowing about WinForms.

While a file is being read, its entry in `files` is `(path, null)` and the list shows "wird gelesen …". "Eintragen" stays disabled until all are read.

###  State and refresh

The window keeps a few pieces of state:

```csharp
private readonly List<(string Path, BatchItem? Item)> files = [];   // the PDFs, in order
private bool running;
```

The chosen list lives in the text box `listBox`. After any change, `RefreshAll()` rebuilds the file list and the button states from that state. It's simpler and less error-prone than updating each control separately.

An Excel file (`.xlsm`/`.xlsx`) dropped anywhere on the window is taken as the list, not as a form: `AddPaths` checks the extension first.

**`UpdateButtons`** enables "Eintragen" only when a list is chosen, there are files, and none is still being read.

###  The run and the dialogs

`RunAsync`:
1. Disables the UI (`running = true`) and calls `processor.Prepare` with `Task.Run`: the list is read and every form planned, nothing is written.
2. Shows the plan with a `TaskDialog` ("3 Bögen werden eingetragen: 2 in weißen Zeilen, 1 in grauen Zeilen …") with the custom buttons "Eintragen" and "Abbrechen". (A plain `MessageBox` only has Yes/No/OK.)
3. On "Eintragen", runs `processor.Run` with `Task.Run` and shows `SummaryForm`.
4. A `ListException` (list open in Excel, not a list, …) shows its German message in a `MessageBox`.
5. `finally` re-enables the UI, even after an error.

> **A bug we hit:** the first version did `var cancel = TaskDialogButton.Cancel; cancel.Text = "Abbrechen";`. The built-in buttons' text can't be changed, which throws `InvalidOperationException`. The fix: `new TaskDialogButton("Abbrechen")`. Read the docs of UI classes carefully; some objects are shared or "standard".

###  Settings: `AppSettings`

The last list is stored as JSON in `%APPDATA%\AnamneseExtractor\settings.json`. Every error is swallowed on purpose: failing to remember a file is no reason to bother the user. That's one of the few places where an empty `catch` is right, and the comment says why.

---

## Tests

Tests are code that checks code. Run them with `dotnet test`. The project uses **xUnit**.

```csharp
public class NamingTests
{
    [Fact]
    public void Sanitizes_illegal_characters() =>
        Assert.Equal("a_b_c", FileNaming.Sanitize("a/b:c"));

    [Theory]
    [InlineData("15.12.2026", 2026, 12, 15)]
    [InlineData("1.2.26", 2026, 2, 1)]
    public void Parses_german_dates(string text, int y, int m, int d)
    {
        Assert.True(FileNaming.TryParseDate(text, out var date));
        Assert.Equal(new DateOnly(y, m, d), date);
    }
}
```

> **`[Fact]`** is a test without parameters. **`[Theory]`** plus **`[InlineData(…)]`** runs the same test once per data row. `Assert.Equal(expected, actual)` fails the test if they differ.
>
> **Test names** describe behaviour (`Never_overwrites_and_numbers_with_two_digits`). When one fails, the name tells you what broke.

The test project has these groups of tests:

| File | What it checks |
|---|---|
| `ExtractionTests`, `NamingTests`, `BatchTests` | The basic behaviour: reading fields, dates and file names, the list values of a form, the picture of the drawings. |
| `ListTests` | Filling the Untersuchungsliste: the layout of the real list and of other versions, every placement rule (white/grey rows, already entered, list full, G 35, unknown forms), dates and m/w/d, the backup, a list open in Excel, and that **nothing outside the filled cells changes** (every part of the file is compared before and after). |
| `FixtureTests` + `Fixtures/fixtures.json` | 16 realistic made-up patients, with messy spacing, missing names, unusual dates, Turkish/Polish/Cyrillic/Arabic text, emoji and renamed files, each entered into a copy of the list. Each case in the JSON file lists the values to fill in and the expected results. To add a case, add an entry to the JSON file; there's no new code to write. |
| `FailureModeTests` | What goes wrong: damaged, locked or password-protected files; names Windows refuses, such as `CON`; a read-only list. It also checks that no error message ever contains patient data. |

`ListTestHelpers.CreateList` builds small synthetic lists (header elsewhere, columns in another order, only one block) for the cases the real template can't show. The real template is `Templates/Untersuchungsliste_Vorlage.xlsm`.

### Filled PDFs for tests: `TestFiles` and `FormFiller`

Tests need *filled* forms, but we must not use real ones. `FormFiller` (in the test project) uses **PDFsharp** to set values the way a PDF reader does:

```csharp
TestFiles.Fill(TestFiles.G20, path, f => f
    .Text("Name", "Mustermann")
    .Radio("Hörsturz", 1)            // select the 2nd button (index 1) of the group
    .Check("Knall")
    .Square(2, 300, 530, 340, 600)); // add a red square annotation on page 2
```

> **Fluent interfaces.** Each method returns `this`, so calls can be chained.
>
> **`Action<FormFiller>`.** `Fill`'s last parameter is "a function that takes a `FormFiller` and returns nothing". The lambda `f => f.Text(…)…` is that function.

The most valuable test is `ListTests.Everything_outside_the_filled_cells_stays_exactly_as_it_was`. It fills a copy of the real list and then compares:
- every part of the file except the sheet and `workbook.xml`, byte for byte (macros, buttons, logo, other sheets, styles),
- every cell of the sheet that wasn't planned,
- the sheet outside its cells (columns, dropdowns, page setup), as XML,
- `workbook.xml`, which may differ only in the "recalculate on open" flag.

### Manual test files

`ManualTestFileGenerator` creates `tests/ManualTestFiles/` (see the README there). It is a `[Fact]` that returns immediately unless the environment variable `GENERATE_MANUAL_TEST_FILES=1` is set, so normal test runs don't rewrite committed files.

---

## Building, publishing, CI

```powershell
dotnet build                                               # Debug build, for development
dotnet test
dotnet publish src/AnamneseExtractor -c Release -o publish # the single .exe for colleagues
```

The Release settings in `AnamneseExtractor.csproj`:

```xml
<RuntimeIdentifier>win-x64</RuntimeIdentifier>         <!-- 64-bit Windows -->
<SelfContained>true</SelfContained>                     <!-- include the .NET runtime -->
<PublishSingleFile>true</PublishSingleFile>             <!-- one .exe -->
<IncludeNativeLibrariesForSelfExtract>true</IncludeNativeLibrariesForSelfExtract>  <!-- PDFium/Skia inside too -->
```

PDFium and SkiaSharp are **native** libraries (C/C++), not .NET. The last setting packs them into the `.exe`; they are unpacked to a temporary folder on first start.

**CI** (`.github/workflows/build.yml`): on every push to `main` and every pull request, GitHub builds on Windows, runs the tests and attaches the `.exe` to the run as an *artifact*. Download it from the run's page on GitHub (*Actions* tab).

---

## Debugging tips

- **Breakpoints:** in VS Code or Visual Studio, click left of a line number, then start debugging (F5). Execution stops there; hover over variables to see their values.
- **Debugging a test:** in VS Code's *Testing* panel, or Visual Studio's *Test Explorer*, right-click a test → *Debug Test*.
- **"Why is this field read wrongly?"** Write a tiny console app that calls `FieldExtractor.Extract(path)` and prints `form.Fields`. Seeing the raw data usually answers the question in a minute. During development, we dumped all fields of the six forms this way; `documentation/Issues in the original PDF forms.md` came out of that dump.
- **Look at the PNG.** Image bugs are much easier to see than to reason about.
- **Read exceptions bottom-up.** The *innermost* exception and the first stack frame in *our* code are usually the interesting ones.

---

## Exercises

Ordered from easy to harder. Run `dotnet test` after each one.

1. **Wording.** Change the text of `ErrorMessages.ListLocked`. Where else does the text appear? (Search for `ListLocked`.)
2. **A new test.** Add an `[InlineData]` to `Parses_german_dates` for `"31-12-2026"`. Does it pass? Why? Look at `DmyFormats`.
3. **Window title.** Show the number of files in the title: "Anamnese-Auswertung – 3 Dateien". Hint: `RefreshAll` runs after every change.
4. **Another spelling.** Some forms might write "weibl." for Geschlecht. Make it become "w". Which method, and which test do you extend?
5. **Register a form.** Suppose there's a new "G 41" form. Add it to `forms.json` with `listMatch`, filename pattern and signature fields, put a blank form in `samples/blank/`, and extend the `[Theory]` in `ExtractionTests`.
6. **Fill column H.** The list also has "Untersuchungsart" (Pflicht-, Angebots-, Wunsch-, Eignungsuntersuchung). Where would the value come from, and which classes change? Write the plan before the code.
7. **The PNG again.** Switch the picture of the drawings back on: save it next to the list, one per form with drawings. Which existing helpers do you reuse?
8. **Hard: a second list format.** A customer's list has only *two* grey rows per person. Does the program cope without changes? Prove it with `ListTestHelpers.CreateList(…, greyRows: 2)`.
9. **Hard: label-reading quality.** Write a test for G 24 where the left-column groups end in `_ja` and contain both Ja and Nein. Which labels come out? Read `OptionLabels` and explain why.

---

## Glossary

| Term | Meaning |
|---|---|
| **AcroForm** | The fillable-form part of a PDF: its list of fields. |
| **Widget** | The visible rectangle of a form field on the page. A radio group has one per button. |
| **Appearance state (`/AS`)** | Which look a checkbox or radio widget currently has: its on-name or `Off`. |
| **Annotation** | Something placed on a PDF page on top of the content: comment, drawing, form widget … |
| **Appearance stream** | The small drawing instructions telling a renderer how an annotation looks. |
| **Point (pt)** | PDF length unit, 1/72 inch. A4 ≈ 595 × 842 pt. |
| **DPI** | Dots (pixels) per inch when rendering. At 200 DPI, 1 pt ≈ 2.78 px. |
| **Solution / project** | A solution groups projects; a project compiles to one `.dll` or `.exe`. |
| **NuGet** | .NET's package manager. |
| **LINQ** | Methods like `Where`, `Select`, `GroupBy` for working with sequences. |
| **Record** | A class (or struct) for data, with value equality and `with`. |
| **Nullable reference types** | Compiler checks distinguishing `string` (never null) from `string?` (may be null). |
| **`async`/`await`** | Writing non-blocking code that reads like sequential code. |
| **UI thread** | The one thread allowed to touch WinForms controls. |
| **Dependency injection** | Passing a class what it needs (e.g. a "now" function) instead of letting it fetch it. |
| **Open XML** | The format inside `.xlsx`/`.xlsm`/`.docx`: a ZIP of XML parts. |
| **Shared string / inline string** | Two ways a cell stores text: an index into the workbook's string table, or the text in the cell itself. |
| **Serial date** | How Excel stores a date: days since 30.12.1899 (`DateTime.ToOADate()`), shown as a date by the cell's format. |
| **Data validation (dropdown)** | An Excel rule on a cell, e.g. "choose from this list". The program reads it to know the allowed examinations. |
| **Pure function** | A function that only computes from its inputs and changes nothing else (`ListPlanner.Plan`). Easy to test. |
| **Self-contained single-file** | A published `.exe` that includes the .NET runtime and all libraries. |
| **CI** | Continuous Integration: building and testing automatically on every change. |

# Township aid-form helper

A small Windows program, in early development, to help people applying for township assistance in Wabash Township, Indiana understand and fill in the state's TA-1 application form.

**Status: not in use.** This is a volunteer's work in progress. The township has not approved it or put it in use. **Do not enter real information about anyone.** Development uses blank forms and made-up people only.

- Answers to the form are meant to stay on the office computer.
- An AI explains the form's questions. It never says whether someone qualifies. The township trustee decides that.
- Paper forms and in-person help are always available.

This is not an official Wabash Township website or service.

## Build and test

You need Windows, git and the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0). Run these in the project folder:

| To do this | Run |
|---|---|
| Build | `dotnet build` |
| Test | `dotnet test` |
| Start it | `dotnet run --project src/App` |
| Make one program file for an office computer | `dotnet publish src/App -o publish` |

The published program needs the folders beside it, so copy the whole `publish` folder.

To write the PDF used to compare printing with the paper form, name a file and run the one test that makes it (PowerShell):

```powershell
$env:TRIAL_PDF = "trial.pdf"
dotnet run --project tests/Tests -- -explicit only -method "*WriteTheTrialPdf"
```

## Parts made by others

- **`form/ta1-blank.pdf`** is the State of Indiana's Township Form TA-1, exactly as [posted by Wabash Township](https://wabashtownship79.in.gov/wp-content/uploads/2023/08/TA-1-Form.pdf).
- **Liberation Sans 2.1.5**, from the [Liberation Fonts project](https://github.com/liberationfonts/liberation-fonts), is under the SIL Open Font License 1.1. The full text is in [`src/App/Fonts/LiberationSans-LICENSE.txt`](src/App/Fonts/LiberationSans-LICENSE.txt).
- **PDFsharp 6.2.4**, from [empira Software](https://github.com/empira/PDFsharp), is under the MIT License. Versions 6.5.0 and later have a different license, so the project is locked to this one.

> Copyright (c) 2001-2026 empira Software GmbH, Troisdorf (Cologne Area), Germany
>
> Permission is hereby granted, free of charge, to any person obtaining a copy of this software and associated documentation files (the "Software"), to deal in the Software without restriction, including without limitation the rights to use, copy, modify, merge, publish, distribute, sublicense, and/or sell copies of the Software, and to permit persons to whom the Software is furnished to do so, subject to the following conditions:
>
> The above copyright notice and this permission notice shall be included in all copies or substantial portions of the Software.
>
> THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY, FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM, OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE SOFTWARE.

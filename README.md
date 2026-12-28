# Township aid-form helper

A small Windows program, in early development. It is planned to help people applying for township assistance in Wabash Township, Indiana understand and fill in the state's TA-1 application form.

**Status: not in use.** This is a volunteer's work in progress. The township has not approved it or put it in use. **Do not enter real information about anyone.** Development uses blank forms and made-up people only.

So far it only opens a page saying it is not in use. The rest is planned:

- It is planned to print a person's answers on the TA-1 form and keep them on the office computer.
- It is planned to use an AI to explain the form's questions. The AI is meant never to say whether someone qualifies. The township trustee decides that.

This is not an official Wabash Township website or service.

## Use it, turn it off, and what it costs

- **Start it:** open `AidFormHelper.exe` in the `publish` folder (see below for how to make that folder). It asks Microsoft Edge to open the first page.
- **Turn it off:** close the helper's own window, the black one with text in it. Closing the browser alone does not stop the helper.
- **Cost now:** nothing. It uses no paid service and needs no account. Once the AI is added, the company that provides it will charge for each use.
- **Who holds it:** the code is on a volunteer's personal GitHub account for now. It is planned to move to an account the township owns.

## Build and test

You need Windows, git and the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0). Run these in the project folder:

| To do this | Run |
|---|---|
| Build | `dotnet build` |
| Test | `dotnet test` |
| Start it | `dotnet run --project src/App` |
| Make one program file for an office computer | `dotnet publish src/App -o publish` |

To use the published program, copy the whole `publish` folder and open `AidFormHelper.exe` in it. It does not work without the folders beside it.

To write the PDF used to compare printing with the paper form, give the full path of the file to make and run the one test that makes it (PowerShell):

```powershell
$env:TRIAL_PDF = "$HOME\trial.pdf"
dotnet run --project tests/Tests -- -explicit only -method "*WriteTheTrialPdf"
```

## Keeping private things out of this public repository

One of the tests, `Check16_PublicRepoClean`, searches every file and all past versions for keys, folder paths on someone's computer, email addresses, numbers shaped like Social Security numbers, and working files that are not published. Run the tests before every upload.

**It cannot catch everything.** Look yourself for:

- names, street addresses and phone numbers
- nine digits in a row with no dashes, dots or spaces
- network folders (paths that start with two backslashes)
- folder paths written without the drive letter, with extra backslashes, or in web form (with %5C or %2F)
- text inside pictures and compressed files, which includes most PDF and Word files
- keys and passwords in a form it does not know

If it stops something that is already public, such as a township office's email address, add that exact item to [`tests/Tests/public-items.txt`](tests/Tests/public-items.txt).

## Parts made by others

- **`form/ta1-blank.pdf`** is the State of Indiana's Township Form TA-1, exactly as [posted by Wabash Township](https://wabashtownship79.in.gov/wp-content/uploads/2023/08/TA-1-Form.pdf).
- **Liberation Sans 2.1.5**, from the [Liberation Fonts project](https://github.com/liberationfonts/liberation-fonts), is under the SIL Open Font License 1.1. The full text is in [`src/App/Fonts/LiberationSans-LICENSE.txt`](src/App/Fonts/LiberationSans-LICENSE.txt).
- **PDFsharp 6.2.4**, from [empira Software](https://github.com/empira/PDFsharp), is under the MIT License, copied at the end of this page. Versions 6.5.0 and later have a different license, so the project is locked to this one.
- **.NET 10**, including System.Security.Cryptography.Pkcs, from Microsoft and the .NET Foundation, is under the MIT License. It is built into the published program. Its license and notice files are copied into `publish/licenses`.

> Copyright (c) 2001-2026 empira Software GmbH, Troisdorf (Cologne Area), Germany
>
> Permission is hereby granted, free of charge, to any person obtaining a copy of this software and associated documentation files (the "Software"), to deal in the Software without restriction, including without limitation the rights to use, copy, modify, merge, publish, distribute, sublicense, and/or sell copies of the Software, and to permit persons to whom the Software is furnished to do so, subject to the following conditions:
>
> The above copyright notice and this permission notice shall be included in all copies or substantial portions of the Software.
>
> THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY, FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM, OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE SOFTWARE.

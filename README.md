# Township aid-form helper

A small Windows program, in early development. It is planned to help people applying for township assistance in Wabash Township, Indiana understand and fill in the state's TA-1 application form.

**Status: not in use.** This is a volunteer's work in progress. The township has not approved it or put it in use. **Do not enter real information about anyone.** Development uses blank forms and made-up people only.

**What is here so far:**

- The program starts, lets in only the one browser window it opened, and shows a page saying it is not in use. That is the only page.
- The state's blank TA-1 form, and a trial showing that the program can write on it without changing it. How it prints on paper has not been checked.
- Copies of documents the township has posted, in `material`, and the code that will let the helper use them only after the trustee approves them. The trustee has not approved any of them, and there is no page for doing so yet.

**What is only planned:**

- The questions a person answers, and printing those answers on the TA-1 form. The answers are meant to stay on the office computer.
- Stopping sensitive text, such as a Social Security number, before it could reach an AI.
- An AI that explains the form's questions. It is meant never to say whether someone qualifies. The township trustee decides that.
- The staff pages, including the one for checking and approving the material.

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

To use the published program, copy the whole `publish` folder and open `AidFormHelper.exe` in it. Opened without the folders beside it, the program still starts and shows the page saying it is still being built, but it does not have the TA-1 form or the township's documents.

To write the PDF used to compare printing with the paper form, give the full path of the file to make and run the one test that makes it (PowerShell):

```powershell
$env:TRIAL_PDF = "$HOME\trial.pdf"
dotnet run --project tests/Tests -- -explicit only -method "*WriteTheTrialPdf"
```

## Keeping private things out of this public repository

One of the tests, `Check16_PublicRepoClean`, searches every file, all past versions, commit messages and authors, and the names of files, branches and tags. It looks for:

- keys and passwords in forms it knows
- folder paths in someone's home folder or on any drive (such as D:\ or E:\ and a folder name), including names like O'Brien or J. Smith and names in other alphabets. It cannot tell a folder from ordinary text of the same shape, such as "Plan B:" with a slash and a word right after it. If it stops text like that, put a space after the colon. In files that are not text, such as pictures, sounds and fonts, it finds only longer paths, because short ones turn up there by chance
- email addresses
- numbers shaped like Social Security numbers, with dashes, dots or spaces, even when joined to a word
- files that must stay private: planning papers, key files, the go-live record, and the approval records and copies of them, which hold people's names. It takes any file name with `approval` and then `.json` in it for a copy, in capitals or not, unless a letter comes right after `.json` or the name ends in `.cs`

Run the tests before every upload. Git also leaves those private files out unless someone forces them in.

**Merging on GitHub can publish your email address.** GitHub writes the account's own address into the merge unless "Keep my email addresses private" is turned on, under Settings, then Emails. Turn it on before merging. After every merge, get the new `main` and run the check on it, because nothing on your computer has seen that merge yet.

**It cannot catch everything.** Look yourself for:

- names, street addresses and phone numbers
- nine digits in a row with no dashes, dots or spaces, and Social Security numbers written any other way, such as with long dashes
- network folders (paths that start with two backslashes)
- folders on a drive whose names are a single letter from A to Z, start with a symbol, or are in another alphabet in a file not saved as UTF-8
- in files that are not text, a folder on a drive with no slash after its name, or with an apostrophe or another symbol in it
- copies of approval records under any other name, such as `approval.bak`
- drives written the way Git Bash does, such as `/d/` and a name
- folder paths written without the drive letter, with extra backslashes, or in web form (with %5C or %2F)
- anything written on GitHub itself, such as pull request text and comments
- text inside pictures and compressed files, which includes most PDF and Word files
- keys and passwords in a form it does not know

If it stops something that is already public, such as a township office's email address, add that exact item to [`tests/Tests/public-items.txt`](tests/Tests/public-items.txt). If it stops harmless text that is already committed, look at the file, then list that one version there by its git ID. That turns off every rule for the text in that version, keys included, but not for the file's name or a commit. Any change to the file is checked again. If it finds a real leak, stop and ask for help, because changing the file does not remove older versions.

Do not paste the test's output in public. It says where to look. When a file's own name is the problem, it shows a git ID in place of the name.

## Parts made by others

- **`material/documents`** holds text copies of documents and web pages posted by Wabash Township. `material/versions.txt` says where each came from and when it was copied. They are not official copies and can be out of date.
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

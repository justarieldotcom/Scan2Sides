<img src="assets/app.png" alt="Scan2Sides icon: a chicken on a PDF page under a scanner light bar" width="128" align="right">

# Scan2Sides

Double-sided scanning for scanners whose document feeder only scans one side.
You scan the fronts, flip the stack, scan the backs, and save one PDF in the right order.

![Scan2Sides after a five-sheet scan: each sheet's front and back are shown side by side with their final page numbers](assets/screenshot.png)

<details><summary>More screenshots</summary>

![Scan2Sides ready to scan: three steps across the top (fronts, backs, PDF) and settings on the left](assets/screenshot-start.png)

</details>

## Run it

Download **Scan2Sides.exe** from the [Releases page](https://github.com/justarieldotcom/Scan2Sides/releases) and double-click it. It needs nothing else: it runs on the .NET Framework 4.8 that comes with Windows 10 and 11.

Windows may warn you the first time because the app isn't signed. Choose **More info > Run anyway**.

## Use it

1. **Fronts:** put the stack in the feeder face up, with the first sheet on top. Press **Scan fronts** (Ctrl+1).
2. **Backs:** take the stack out and turn the whole stack over without reordering it. Put it back in the feeder and press **Scan backs** (Ctrl+2).
3. **PDF:** check the preview. Each sheet shows its front and back side by side, with the page number each one gets in the PDF. Then press **Save PDF** (Ctrl+S).

If you have more sheets than the feeder holds, press **Scan more fronts** for each extra batch, and do the same with **Scan more backs**.

Point at a page in the preview to rotate it or leave it out. Leaving a page out doesn't change how the other fronts and backs are paired.

Other shortcuts: Ctrl+N starts a new document, Esc stops a scan and F5 refreshes the scanner list.

## How the page order works

When you scan the fronts, the feeder delivers sheet 1, 2, 3 … n. After you turn the stack over, it delivers the backs in reverse: sheet n … 3, 2, 1. Scan2Sides reverses the backs and interleaves the two batches:

    fronts scanned:  F1 F2 F3 F4 F5
    backs scanned:   B5 B4 B3 B2 B1
    PDF:             F1 B1 F2 B2 F3 B3 F4 B4 F5 B5

If the two counts differ, for example because two sheets went through the feeder together, the app warns you before saving and offers to rescan the backs. Any page it can't pair is kept, and the preview shows exactly how the sheets were matched.

## Options (left panel, remembered between sessions)

| Option | What it does |
|---|---|
| Feed from | Feeder scans until the feeder is empty. Flatbed scans one page each time you press the button. |
| Resolution, Colour, Paper size | Passed to the scanner. 300 dpi colour suits most documents. Auto uses the driver's default page size. B&W saves true 1-bit pages, so text-only PDFs are much smaller and sharper. Very faint or pale-grey print can drop out in B&W, so use Grey for those. |
| Backs come out in reverse | Leave this on for the feeder workflow. Turn it off if you scan the backs in sheet order yourself, for example on the flatbed. |
| Turn backs upside down | Rotates every back 180°. Use it if you flip the stack top-to-bottom rather than like turning a book page. |
| Leave out blank pages | Drops blank sides. This is useful when a stack mixes single- and double-sided sheets. Blank pages are always marked in the preview. |
| Use the scanner's own dialog | Opens the scanner's settings window before each batch. Try this if a scanner ignores the settings above. |
| Open the PDF after saving | Opens the saved PDF in your default viewer. |

Every option is remembered between sessions. PDFs are saved to `Documents\Scans` by default. After that, the app uses the last folder you saved to.

## If something goes wrong

- **Only the first page scans and you see "the scanner is busy":** this happened with version 1.0 on Brother and similar feeders, and version 1.1 fixes it. The app now uses Windows' WIA 2.0 feeder transfer, which collects every page in one pass, the way Windows Scan and NAPS2 do. If it still happens, check whether Windows lists your scanner more than once (Brother's installer often adds a "WIA-Brother …" entry and a plain "Brother …" entry), and try the other one in the scanner list.
- **Something else goes wrong:** the app writes a log of each scan to `%LOCALAPPDATA%\Scan2Sides\scan.log`. Send that file along with the error message.
- **No scanners found:** check that the scanner appears under Settings > Bluetooth & devices > Printers & scanners, then press the refresh button. Scan2Sides uses Windows' built-in WIA scanning, the same system the Windows Scan app uses.
- **"The document feeder is empty":** load the stack and press the button again.
- **A paper jam partway through a batch:** the pages scanned before the jam are kept. Clear that side and scan it again, or keep scanning with "Scan more".
- **Settings are ignored, or you get an unsupported-setting error:** turn on *Use the scanner's own dialog*, or try another resolution or paper size.
- **Want to try it without a scanner:** run `Scan2Sides.exe --demo` to use a simulated feeder with four numbered sheets.

## Explorer still shows an old icon?

Windows caches icons by file path. Press Win+R, run `ie4uinit.exe -show`, then press F5 in the folder.

## Rebuild from source

Run `build.cmd` in this folder. It uses the C# compiler that ships with Windows (`%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe`), so you don't need Visual Studio.

    src/Core       page model, front/back pairing (DuplexAssembler), PDF writer, blank detection, settings
    src/Scanning   WIA scanner access and the demo feeder
    src/UI         window and custom-drawn controls
    tests/         ordering, blank detection, PDF and end-to-end tests (build.sh runs them under Mono)

The scanning approach and the "reverse back sides" option are modelled on NAPS2 (github.com/cyanfish/naps2) and its Manual Duplex feature. The WIA 2.0 code in `src/Scanning/Wia2.cs` is adapted from NAPS2.Wia (MIT licence, see THIRD-PARTY-NOTICES.txt). Scan2Sides talks to Windows' WIA scanning directly and writes its PDFs itself, so it has no other dependencies.

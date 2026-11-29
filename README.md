# snapYOshot photo booth

An in-house photo booth app for Windows. A guest taps the screen, poses for
1 to 4 shots, and gets a printed layout. Planning documents are in `replica/`.

## Run it on Windows

You need the .NET 10 SDK (from dot.net).

```powershell
dotnet build Booth.slnx
dotnet run --project src/Booth.App -- --windowed --camera fake --print-to-folder
```

That starts the booth in a window, using the test camera, and saves "prints"
to `%ProgramData%\snapYOshot\printed`. Remove the flags as your hardware comes online:

| flag | does |
| --- | --- |
| `--windowed` | a normal window instead of a locked full screen; Esc closes it |
| `--camera fake` / `webcam` / `canon` | the test camera, the first webcam, or a Canon over USB (needs Canon's EDSDK DLLs next to snapYOshot.exe) |
| `--printer "DNP DS620"` | a Windows printer by name (default: the Windows default printer) |
| `--print-to-folder` | no printer: copy prints into a folder |
| `--data D:\BoothData` | where the database and event folders live |
| `--design` | the design-check window with every control in both themes |

The operator screen opens with **five taps in the top-left corner** (or F12).
Set a PIN under Security before your first event. Set up the laptop with
`replica/kiosk-setup.md`.

## Run the tests (any OS)

```bash
dotnet test tests/Booth.Tests
```

## Headless demo (any OS)

```bash
dotnet run --project src/Booth.Cli -- sample-output
```

Add `--strip` for the 2x6 strip layout.

## Layout

```
src/Booth.Core            session engine, compositor, PIN rules (no Windows types)
src/Booth.Data            SQLite store; replica/schema.sql is migration 001
src/Booth.Devices         test camera, folder printer, webcam (FlashCap)
src/Booth.Devices.Windows Canon EDSDK camera, Windows driver printer and print-queue status
src/Booth.App             WPF app: guest screens, operator screens, design check
src/Booth.Cli             headless booth for demos and soak tests
tests/Booth.Tests         67 tests on a simulated clock
replica/                  recon, architecture, design tokens, feature matrix, build log
```

Theme files `replica/design/{Stage,Desk,Shared}.xaml` are generated. After
editing `replica/design/tokens.json`, run `python3 replica/design/gen_tokens.py`.

Inter font: SIL Open Font License (`src/Booth.App/Fonts/LICENSE-Inter.txt`).

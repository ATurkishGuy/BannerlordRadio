# Bannerlord Radio

An in-game music player and live internet radio player for Mount & Blade II: Bannerlord (singleplayer, Windows). The same source builds for Bannerlord v1.5.7 and v1.4.8.

## Download

Ready-to-play packages (with songs and ffmpeg), extract into `<Bannerlord>\Modules\`:
- Bannerlord v1.5.7: [Release v1.2.0](https://github.com/ATurkishGuy/BannerlordRadio/releases/tag/v1.2.0)
- Bannerlord v1.4.8: [Release v1.2.0 for Bannerlord v1.4.8](https://github.com/ATurkishGuy/BannerlordRadio/releases/tag/v1.2.0-bannerlord-v1.4.8)

To build for v1.4.8, point `<GameDir>` at a v1.4.8 install (Steam beta branch `v1.4.8`) and set `DependentVersion="v1.4.8"` in `Module\SubModule.xml`.

## Features

- Open/close at any time (main menu, campaign map, towns, battles) via the bottom-left icon or **F10**.
- Plays local **MP3, WAV, AAC, and OGG** files organized into playlist folders under `Songs\`.
- Includes a **Vanilla Songs** playlist that reads tracks from your own Bannerlord installation (including War Sails if installed).
- Play/pause, previous/next, shuffle, repeat, volume up to **200%**, and automatic muting of the vanilla soundtrack while playing (configurable).
- **Radio Stations**: add direct HTTP/HTTPS live radio stream URLs or scan countries via Radio Browser.
- UI localized in 20 languages (follows the game language by default).

## How to build

### Prerequisites
- [.NET SDK](https://dotnet.microsoft.com/download) (e.g., .NET 6 SDK or newer; the project targets `netstandard2.0`)
- Mount & Blade II: Bannerlord installed locally

### Build steps
1. Edit `src/BannerlordRadio.csproj` and set `<GameDir>` to your Bannerlord installation folder (for example, `C:\Program Files (x86)\Steam\steamapps\common\Mount & Blade II Bannerlord`).
2. Build in Release mode from the repository root:
   ```powershell
   dotnet build src -c Release
   ```
3. To install the built mod into the game:
   - Copy everything inside `Module\` (`SubModule.xml` and `GUI\`) to `<GameDir>\Modules\BannerlordRadio\`.
   - Copy `src\bin\Release\BannerlordRadio.dll` to `<GameDir>\Modules\BannerlordRadio\bin\Win64_Shipping_Client\BannerlordRadio.dll`.

### Notes on external assets (not included in source)
- **FFmpeg (`ffmpeg.exe`)**: Live internet radio streaming uses `ffmpeg.exe` (an LGPL/GPL build of FFmpeg), which is not part of this source repository. Download a Windows 64-bit `ffmpeg.exe` build separately and place it at:
  `<GameDir>\Modules\BannerlordRadio\Tools\Radio\ffmpeg.exe`
- **Music files**: No music files are included in this source repository. Place your own MP3, WAV, AAC, or OGG tracks inside playlist subfolders under `<GameDir>\Modules\BannerlordRadio\Songs\`, or use **Vanilla Songs** / **Radio Stations**.

## License

All rights reserved — see [LICENSE](LICENSE).

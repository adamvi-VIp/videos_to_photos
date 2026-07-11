# Videos to Photos

A WinUI 3 desktop app for Windows 11 that scans video folders, runs a hybrid frame-selection pipeline (FFmpeg + OpenCV), and exports organised frames with manifests and contact sheets — all locally, no cloud.

---

## Prerequisites

| Requirement | Version |
|---|---|
| Windows 11 (or Windows 10 22H2+) | — |
| [.NET 10 SDK](https://dotnet.microsoft.com/download) | 10.0+ |
| [Windows App SDK](https://learn.microsoft.com/windows/apps/windows-app-sdk/downloads) | 1.6+ |
| [Visual Studio 2022](https://visualstudio.microsoft.com/) (optional) | 17.9+ with WinUI workload |
| **FFmpeg binaries** | See below |

### FFmpeg setup

1. Download a Windows x64 release from [ffmpeg.org](https://ffmpeg.org/download.html) — either the *essentials* or *full* GPL build.
2. Extract `ffmpeg.exe` and `ffprobe.exe`.
3. Copy both executables into:
   ```
   Assets/ffmpeg/win-x64/
   ```
   The app copies them to the output directory at build time. The first-run health check will show a warning banner if they're missing.

---

## Build

```powershell
# Restore and build (debug, unpackaged)
dotnet build src/VideosToPhotos.App/VideosToPhotos.App.csproj -c Debug

# Or build the whole solution
dotnet build VideosToPhotos.slnx
```

### Release build

Install [Inno Setup](https://jrsoftware.org/isdl.php) once on the build machine, then run:

```powershell
winget install --id JRSoftware.InnoSetup -e -s winget -i
.\rebuild.ps1
```

The rebuild command restores packages, runs both test projects, publishes a self-contained Windows x64 app, and creates:

```text
artifacts/VideosToPhotos-1.1.0-win-x64/VideosToPhotos.exe
artifacts/VideosToPhotos-1.1.0-win-x64.zip
artifacts/VideosToPhotos-1.1.0-Setup.exe
```

The ZIP and installer include .NET, Windows App SDK, and the FFmpeg binaries from `Assets/ffmpeg/win-x64/`. Release artifacts are unsigned by default.

## Run

```powershell
dotnet run --project src/VideosToPhotos.App/VideosToPhotos.App.csproj
```

Or open `VideosToPhotos.slnx` in Visual Studio 2022 and press **F5**.

---

## First Run

1. Launch the app.
2. If the yellow warning bar appears, FFmpeg is missing — follow the setup steps above.
3. Click **Browse…** next to *Input folder* and select a folder with video files.
   - Or drag a folder / individual video files directly onto the drop zone.
4. Set an *Output folder*.
5. Choose a **Preset** (Balanced is a good starting point).
6. Click **▶ Start**.

Extracted frames appear in `<output-folder>/<video-name>/` with a `manifest.json` and `contact-sheet.jpg`.

### Replace source videos and ZIP the input

Normal output-folder mode remains the default. Enable **Replace source videos with photo folders** to put each video's extracted photo folder beside the source and remove only the successfully converted video. Unrelated files are preserved.

Original videos are copied to the app's Local AppData backup cache before removal and can be restored with **Revert** for 7 days. Revert restores the videos and deletes the generated photo folders and converted ZIP archives. Expired temporary video backups are cleaned when the app opens or starts another batch.

Enable **Create a ZIP of the whole input folder** to create a timestamped archive beside the input folder after a fully successful batch.

---

## Presets

| Preset | Max Frames | Use Case |
|---|---|---|
| **Minimal** | 12 | Quick scan, low disk usage |
| **Balanced** | 30 | General purpose |
| **Detailed** | 60 | Full coverage, more disk usage |
| **UI / Design Analysis** | 45 | Screen recordings, tight scene sensitivity |

---

## Advanced Settings

Open the ⚙ settings dialog to tune:

| Setting | Default | Description |
|---|---|---|
| Max frames per video | 30 | Hard cap on extracted frames |
| Min time between frames | 0.5 s | Suppresses near-duplicate timestamps |
| Periodic interval | 8 s | Gap size that triggers a periodic fill frame |
| Scene change sensitivity | 0.35 | Lower = more sensitive (more frames) |
| Duplicate similarity threshold | 0.92 | pHash threshold; higher = stricter dedup |
| Fade detection sensitivity | 0.08 | Luminance threshold for fade-in/out |
| JPEG quality | 90 | Output image quality (JPEG only) |
| Image format | JPEG | JPEG / PNG / WebP |
| Concurrent videos | CPU/2 | Parallel processing limit |
| Generate manifest.json | ✓ | Per-video JSON with frame metadata |
| Generate contact-sheet.jpg | ✓ | Thumbnail grid per video |
| Scan sub-folders | ✓ | Recursively scan nested directories |
| Enable blur filtering | ✓ | Penalises blurry frames in quality score |

---

## Output Layout

```
<output-folder>/
└── <sanitized-video-name>/
    ├── 0001_first_exact.jpg
    ├── 0002_first_visible.jpg
    ├── 0003_scene_001.jpg
    ├── 0004_middle.jpg
    ├── ...
    ├── contact-sheet.jpg
    └── manifest.json
```

### manifest.json schema

```json
{
  "video": "my_video.mp4",
  "durationSeconds": 62.4,
  "resolution": "1920x1080",
  "frameRate": 29.97,
  "extractionDate": "2026-07-11T01:00:00+02:00",
  "totalExtractedFrames": 14,
  "frames": [
    {
      "file": "0001_first_exact.jpg",
      "timestampSeconds": 0.0,
      "type": "exact-first",
      "reason": "Required first frame",
      "qualityScore": 0.85
    }
  ]
}
```

---

## Running Tests

```powershell
# Unit tests (no FFmpeg needed)
dotnet test tests/VideosToPhotos.Analysis.Tests

# Integration tests (requires FFmpeg in PATH or Assets/)
dotnet test tests/VideosToPhotos.Integration.Tests
```

Integration tests auto-generate synthetic video fixtures via FFmpeg and skip gracefully if FFmpeg is unavailable.

---

## Troubleshooting

| Problem | Fix |
|---|---|
| Yellow FFmpeg warning banner | Place `ffmpeg.exe` + `ffprobe.exe` in `Assets/ffmpeg/win-x64/` |
| "Unable to probe video" | Video codec unsupported or file corrupt — check FFmpeg codec support |
| App crashes on startup | Ensure Windows App SDK 1.6+ runtime is installed |
| Frames look rotated | Rotation metadata should be auto-applied; file a bug if not |
| Very long processing time | Reduce **Concurrent videos** or use the **Minimal** preset |
| Missing `ffmpeg.exe` after build | Rebuild — the `.csproj` copies files only when they exist at build time |

---

## Solution Structure

```
VideosToPhotos.slnx
├── src/
│   ├── VideosToPhotos.App/           # WinUI 3 shell, views, view models
│   ├── VideosToPhotos.Core/          # Models, settings, presets, orchestration
│   ├── VideosToPhotos.Video/         # FFmpeg probe, frame grabber, rotation
│   ├── VideosToPhotos.Analysis/      # Frame selection pipeline (pure logic)
│   └── VideosToPhotos.Output/        # Naming, manifest, contact sheet, folders
├── tests/
│   ├── VideosToPhotos.Analysis.Tests/   # Pure unit tests (no FFmpeg)
│   └── VideosToPhotos.Integration.Tests/# Pipeline integration with real videos
├── Assets/ffmpeg/win-x64/            # ← place ffmpeg.exe + ffprobe.exe here
└── samples/                          # (optional) your own test clips
```

## FFmpeg License

FFmpeg is licensed under the [LGPL v2.1+](https://ffmpeg.org/legal.html) (or GPL if you use GPL-only features). The binaries are **not** bundled in this repository — you must download them separately and comply with the FFmpeg license terms.

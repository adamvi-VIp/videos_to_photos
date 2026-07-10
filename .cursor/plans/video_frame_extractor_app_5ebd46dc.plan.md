---
name: Video Frame Extractor App
overview: Build a greenfield C# .NET 8 WinUI 3 desktop app that scans video folders, runs a hybrid frame-selection pipeline (FFmpeg + OpenCV), and exports organized frames with manifests and contact sheets — all locally on Windows 11.
todos:
  - id: scaffold-solution
    content: "Create .NET 8 solution: WinUI 3 App, Core, Video, Analysis, Output projects; bundle FFmpeg; README skeleton"
    status: in_progress
  - id: video-layer
    content: Implement VideoProber (ffprobe JSON) and FrameGrabber (seek decode, rotation, VFR timestamps)
    status: pending
  - id: analysis-pipeline
    content: "Implement FrameSelectionPipeline: anchors, adaptive scan, scene/fade detection, quality score, dedupe, priority cap"
    status: pending
  - id: analysis-tests
    content: Unit tests for fade detection, dedupe clustering, cap priority, preset mapping, duration intervals
    status: pending
  - id: output-layer
    content: Implement FrameExporter, ManifestWriter, ContactSheetBuilder with chronological naming
    status: pending
  - id: batch-orchestrator
    content: BatchOrchestrator with channel queue, parallelism limit, pause/cancel, per-video error isolation
    status: pending
  - id: winui-ui
    content: "WinUI 3 MainWindow: folder selectors, drag-drop, video list, progress, preview, simple/advanced settings, theming"
    status: pending
  - id: integration-tests
    content: FFmpeg-generated sample videos + integration tests asserting manifest types, counts, and anchor frames
    status: pending
  - id: packaging-docs
    content: MSIX packaging config, settings persistence, structured logging, final README with build/install/troubleshooting
    status: pending
isProject: false
---

# Videos to Photos — WinUI 3 Desktop App Plan

## Current state

Greenfield repo ([videos_to_photos](C:\Users\Uzivatel\Documents\GitHub\videos_to_photos)) with only VS Code settings. No application code yet.

## Technology stack

| Layer | Choice | Rationale |
|---|---|---|
| UI | **WinUI 3** (.NET 8, unpackaged or MSIX) | Native Windows 11 Fluent Design, async UI, user choice |
| MVVM | CommunityToolkit.Mvvm | Standard WinUI pattern |
| Video decode/probe | **FFmpeg** via `FFmpeg.AutoGen` + bundled binaries (`ffmpeg`, `ffprobe`) | Reliable format support, HW decode flags, seek-by-timestamp |
| Visual analysis | **OpenCvSharp4** | SSIM, histogram, Laplacian blur, resize for speed |
| Perceptual hash | **CoenM.ImageHash** or inline pHash on downscaled frames | Fast duplicate clustering |
| Image export / contact sheet | **SixLabors.ImageSharp** | Pure managed, good JPG/PNG/WEBP control |
| Settings persistence | JSON in `%LocalAppData%\VideosToPhotos\settings.json` | Simple, no registry |
| Logging | `Microsoft.Extensions.Logging` + file sink | Structured, testable |
| Tests | xUnit + sample video fixtures | Unit tests for algorithm; integration for pipeline |

FFmpeg binaries ship in `Assets/ffmpeg/` and are copied to output on build. First-run health check verifies `ffmpeg -version` and codec availability.

---

## Solution structure

```text
VideosToPhotos.sln
├── src/
│   ├── VideosToPhotos.App/           # WinUI 3 shell, views, view models
│   ├── VideosToPhotos.Core/          # Models, settings, presets, orchestration
│   ├── VideosToPhotos.Video/         # FFmpeg probe, frame grabber, rotation
│   ├── VideosToPhotos.Analysis/      # Frame selection pipeline (pure logic)
│   └── VideosToPhotos.Output/        # Naming, manifest, contact sheet, folders
├── tests/
│   ├── VideosToPhotos.Analysis.Tests/
│   └── VideosToPhotos.Integration.Tests/
├── samples/                          # Short test videos (generated via ffmpeg in CI/local)
└── README.md
```

**Dependency direction:** `App → Core → (Video, Analysis, Output)` with Analysis having no UI references (fully unit-testable).

```mermaid
flowchart TB
    subgraph ui [WinUI3 App]
        MainVM[MainViewModel]
        VideoList[VideoListView]
        Progress[ProgressPanel]
        Preview[FramePreview]
    end

    subgraph core [Core]
        BatchOrchestrator[BatchOrchestrator]
        Settings[AppSettings]
        Presets[ExtractionPresets]
    end

    subgraph video [Video]
        Prober[VideoProber]
        FrameGrabber[FrameGrabber]
    end

    subgraph analysis [Analysis]
        Pipeline[FrameSelectionPipeline]
        FadeDetector[FadeDetector]
        SceneDetector[SceneDetector]
        Deduper[DuplicateRemover]
        Ranker[FrameRanker]
    end

    subgraph output [Output]
        Exporter[FrameExporter]
        Manifest[ManifestWriter]
        ContactSheet[ContactSheetBuilder]
    end

    MainVM --> BatchOrchestrator
    BatchOrchestrator --> Prober
    BatchOrchestrator --> Pipeline
    Pipeline --> FrameGrabber
    Pipeline --> FadeDetector
    Pipeline --> SceneDetector
    Pipeline --> Deduper
    Pipeline --> Ranker
    BatchOrchestrator --> Exporter
    Exporter --> Manifest
    Exporter --> ContactSheet
```

---

## Frame-selection algorithm (core design)

The pipeline is **candidate → enrich → score → dedupe → cap → export**. All steps accept `CancellationToken` and report progress callbacks.

### Phase 0 — Probe video

Using `ffprobe` JSON output:

- Duration, FPS (avg + VFR flag), resolution, rotation metadata, codec
- File size for UI list
- Reject unsupported/corrupt files with actionable error (continue batch)

Apply rotation when decoding (`-noautorotate` off, or explicit transpose filter).

### Phase 1 — Required anchor frames (always kept)

Compute timestamps and grab:

1. `exact-first` — t = 0
2. `exact-last` — t = duration − 1/fps (or last decodable frame)
3. `middle` — t = duration / 2

These three are **protected**: never removed by dedupe or cap logic.

### Phase 2 — Adaptive scan pass (single sequential decode)

Decode at a **coarse sample rate** (not full frame-by-frame for long videos):

| Duration | Scan interval | Target before cap |
|---|---|---|
| &lt; 5 s | every 0.5 s | 3–5 |
| 5–15 s | every 1 s | 5–8 |
| 15–60 s | every 2 s | 8–15 |
| 1–5 min | every 5 s + scene triggers | 15–30 |
| &gt; 5 min | adaptive (wider interval) + scene | up to max (default 60) |

For each sampled frame, compute lightweight metrics on a **320×180 thumbnail**:

- Mean luminance (fade detection)
- 64-bin grayscale histogram
- Laplacian variance (sharpness / blur)
- pHash (64-bit)

**Scene-change trigger:** if any of these exceed preset thresholds vs previous sample:

- Histogram chi-square distance
- SSIM &lt; threshold (computed on thumbnail)
- pHash Hamming distance &gt; threshold

When triggered, mark candidate as `scene-change` and optionally grab the **in-between frame** via FFmpeg seek for finer timestamp.

### Phase 3 — Fade-in / fade-out detection

Run on the luminance time series from Phase 2:

**Fade-in:**

- Keep `exact-first` even if black
- Find first index where luminance rises above `fadeThreshold` and stabilizes (N consecutive samples within ±δ)
- Add `first-visible` at that timestamp
- Skip additional samples while luminance is still ramping (avoid fade sequence duplicates)

**Fade-out:**

- Symmetric scan from end
- Keep `exact-last` even if black/faded
- Add `last-visible` before luminance drops into fade

Fade sensitivity is a user setting (maps to luminance threshold and stabilization window).

### Phase 4 — Periodic timeline fill (only if gaps remain)

After scene + fade candidates, check temporal coverage:

- If largest gap between selected frames &gt; `periodicInterval` (preset-dependent) **and** the gap region has visual stability (low variance in pHash across gap), insert one `periodic` frame at gap midpoint
- If region had scene activity, scene detector already covered it — do not add redundant periodic frame

This satisfies “don’t blindly extract every 5 s when content is unchanged.”

### Phase 5 — Quality scoring

Each candidate gets `qualityScore` (0–1):

- Sharpness (Laplacian variance, normalized)
- Penalty for extreme dark/bright (&lt; 5% or &gt; 95% pixels near black/white)
- Penalty for blank/single-color (histogram peak &gt; 90%)
- Penalty for motion blur when a sharper neighbor exists within ±0.5 s
- Penalty for `loading`-like partial UI if a later frame in ±2 s has higher edge density (UI fully rendered)

### Phase 6 — Duplicate removal

Sort candidates by timestamp. Cluster consecutive/nearby frames (&lt; `minTimeBetweenFrames`) where:

- pHash distance &lt; `duplicateThreshold`, OR
- SSIM &gt; `duplicateThreshold`

Within each cluster, keep the highest `(priority, qualityScore)` frame. Protected anchors bypass removal unless they are **exact duplicates** of another protected frame (only possible for very short clips — keep both types).

### Phase 7 — Frame cap with priority

If count &gt; `maxFramesPerVideo`, drop lowest-priority candidates in this order (never drop protected anchors):

1. `exact-first`, `exact-last`, `first-visible`, `last-visible`, `middle`
2. `scene-change` (highest visual-diff score first)
3. Remaining `periodic` and other unique frames (by coverage value)

**Presets** map to thresholds:

- **Minimal** — max 12, high duplicate threshold, low scene sensitivity
- **Balanced** — max 30, defaults from spec
- **Detailed** — max 60, lower scene threshold, tighter periodic gaps
- **UI/design analysis** — lower scene threshold, extra weight on edge-density jumps (layout/text changes), shorter min time between frames

---

## Output layout

Per video `Output/{sanitized-video-name}/`:

```text
0001_first_exact.jpg
0002_first_visible.jpg
0003_scene_001.jpg
0004_middle.jpg
...
contact-sheet.jpg   # optional
manifest.json       # optional
```

[`ManifestWriter`](src/VideosToPhotos.Output/ManifestWriter.cs) emits the JSON schema from your spec. [`ContactSheetBuilder`](src/VideosToPhotos.Output/ContactSheetBuilder.cs) lays out thumbnails with index, timestamp, and type labels.

Folder naming handles Unicode, collisions (`video-2`), and long paths (use `\\?\` prefix where needed).

---

## UI design (WinUI 3)

**Main window sections:**

1. **Toolbar** — input folder, output folder, preset selector (Simple/Advanced toggle), theme toggle
2. **Drop zone** — drag folder or video files
3. **Video list** (`ListView` + `DataGrid`) — name, duration, size, status, frame count, error
4. **Action bar** — Start, Pause, Cancel, Retry failed, Open output folder
5. **Progress** — overall progress bar + per-video progress ring/bar
6. **Preview panel** — thumbnail grid of last completed video’s frames
7. **Log/warnings panel** — collapsible, per-video messages

**Responsive processing:**

- `BatchOrchestrator` uses `Channel<T>` + `SemaphoreSlim` (default parallelism = `max(1, ProcessorCount / 2)`)
- All heavy work on thread pool; UI updates via `DispatcherQueue.TryEnqueue`
- Pause = block channel reader; Cancel = CTS per batch + per video
- One video failure → mark failed, continue others

**Settings:**

- Simple mode: preset dropdown only
- Advanced mode: expand `SettingsFlyout` with sliders/inputs for all tunables from spec
- Persist last folders, preset, theme, window size

Use **WinUI 3 native theming** (`ElementTheme Default/Light/Dark`) for system-aware light/dark mode.

---

## Reliability checklist (implementation notes)

- **Unsupported/corrupt:** catch FFmpeg exit codes; surface stderr tail in UI
- **Missing codecs:** probe step warns; link to FFmpeg codec doc in README
- **VFR:** use frame timestamps from FFmpeg, not `frameIndex/fps`
- **Rotated mobile video:** honor display matrix
- **Disk space:** pre-check estimated output size (frames × avg JPEG size); warn before batch
- **Read-only output:** fail fast with clear message
- **Temp files:** `%TEMP%\VideosToPhotos\{guid}\` cleaned in `finally`

---

## Testing strategy

### Unit tests ([`VideosToPhotos.Analysis.Tests`](tests/VideosToPhotos.Analysis.Tests))

Pure functions with synthetic metric sequences (no video files):

- Fade-in/out detection on luminance arrays
- Duplicate clustering with known pHash pairs
- Priority cap never drops protected types
- Duration → scan interval mapping
- Preset threshold mapping

### Integration tests ([`VideosToPhotos.Integration.Tests`](tests/VideosToPhotos.Integration.Tests))

Generate fixtures via FFmpeg in test setup:

| Fixture | Purpose |
|---|---|
| `static_10s.mp4` | Should yield ~anchors + 1–2 frames, not 10 |
| `hard_cuts.mp4` | Scene changes detected |
| `fade_in_out.mp4` | first-visible / last-visible |
| `short_3s.mp4` | 3–5 frames total |
| `long_6min.mp4` | Caps at max, good coverage |

Assert manifest frame types, counts, chronological order, and that exact-first/last/middle exist.

### Manual QA script (README)

Checklist covering drag-drop, pause/cancel, dark mode, Unicode paths, batch of mixed formats.

---

## Build, packaging, and README

- **Build:** `dotnet build` + Windows App SDK 1.6+
- **Run:** unpackaged debug for dev; **MSIX** for installable Windows 11 app
- Bundle FFmpeg GPL/shared build in `Assets/ffmpeg/win-x64/` (document license in README)
- README sections: prerequisites, build, first run, presets explained, advanced settings table, troubleshooting codecs

---

## Implementation order

Work in vertical slices so each milestone is demoable:

1. **Scaffold** — solution, WinUI shell, settings model, FFmpeg bundle + health check
2. **Video layer** — probe + single-frame grab at timestamp
3. **Analysis core** — pipeline with anchors, scan, scene, fade, dedupe, cap (unit tested)
4. **Output layer** — folder structure, manifest, contact sheet
5. **Batch orchestrator** — concurrency, cancel, pause, error isolation
6. **UI wiring** — folder pickers, video list, progress, preview
7. **Polish** — drag-drop, themes, advanced settings, retry
8. **Integration tests + sample generators + README**

Estimated touchpoints: ~35–45 source files, ~15 test files.

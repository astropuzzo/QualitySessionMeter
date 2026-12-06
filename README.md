# QualitySessionMeter

**Subframe quality control and session monitoring for N.I.N.A.**

QualitySessionMeter (QSM) evaluates LIGHT frames as they are acquired. It combines exposure-specific guiding analysis with rolling same-context image-signal baselines, presents a diagnostic **Quality score (0–100)** and independently applies explicit hard rejection rules.

> **QSM never deletes rejected images in its normal workflow.**

## Release status

**1.4.4.2** — [Download and changelog](https://github.com/astropuzzo/QualitySessionMeter/releases/tag/1.4.4.2).

QSM is listed in the N.I.N.A. plugin catalog; its first entry, 1.4.0.2, was accepted on September 16, 2026. New versions appear in the Plugin Manager after the corresponding catalog update is accepted and published.

This update improves measurements of compact stars and increases the outer field samples. Moderate star-count losses supported by measured stellar signal are retained for review, and replacement references require consistent signal. Guiding and confirmed stellar-damage rejections remain active.

Compatibility floor:

- N.I.N.A. **3.3.0.1057 / NIGHTLY #057**;
- `NINA.Plugin 3.3.0.1057-nightly`;
- .NET **10** / `net10.0-windows7.0`;
- Windows x64.

The official catalog package uses the **production source set only**. Synthetic Lab and test harnesses are excluded from the public package and remain development/field-test tooling.

## Decision model

QSM deliberately separates the human-readable score from hard frame rejection:

```text
Quality score != reject switch
Guide or star-count rule fails -> optional stellar verification -> final verdict
Measured stellar damage or enabled signal-loss rule fails -> REJECTED
Any remaining failed rule -> REJECTED
```

Frames are **ACCEPTED**, **ACCEPTED (REVIEW)**, **REJECTED**, **PROVISIONAL** or **NOT ASSESSED** (exported as `ACCEPTED`, `WARNING`, `REJECTED`, `LEARNING`, `ERROR`). Provisional frames are the first frames of a target and setup: they are accepted or rejected once enough of them agree on a reference, and a degraded start is re-checked when clearly better conditions follow. See [METRICS.md](docs/METRICS.md#reference-validation).

The current hard-rule channels are:

- exposure-window Guide RMS;
- sustained total guide-error excursion;
- hard peak total guide-error excursion;
- relative star-count loss versus the mature same-context clean baseline;
- measured stellar signal loss against matched prior clean frames;
- combined sudden signal loss and fewer stars;
- a halo around the brightest saturated star, compared with its clean level in the same session;
- star width compared with the sharpest frames of the same session;
- signal weight compared with the best frames of the same target, from this night and earlier nights.

Stellar analysis measures eccentricity, asymmetric tails and repeated secondary images. Stellar damage can reject a frame without a guiding alarm. Guide and star-count flags require sufficient measured evidence to be cleared. Background changes require review and cannot reject a frame alone. Signal comparison samples the center and four outer regions; its coverage is shown separately from shape coverage. Exact bounds are listed in [SETTINGS.md](docs/SETTINGS.md#star-analysis).

Baselines are isolated by:

```text
target + filter + exposure + gain + offset + readout mode + binning + camera + image dimensions + pier side
```

Reference eligibility is checked independently for count, background and stellar photometry. Uncertain transparency freezes learning; a guide defect can still leave a valid background measurement. See **[docs/METRICS.md](docs/METRICS.md)** for the metric definitions.

## N.I.N.A. integration

QSM has one configuration surface: **Plugin Options**. The duplicate development-era Control Center was removed before the first catalog release.

The Imaging dock panel shows, from top to bottom:

- the last frame: its verdict in a sentence, Quality, Evidence strength and the measured star profile;
- what was measured in that frame: Guide RMS, star count, sky background, star width, star brightness, halo and signal weight;
- the session counts: captured, accepted, to review, rejected, provisional, share of frames kept and their mean quality;
- suggested limits with **Apply these limits** and **Ignore**, only while a suggestion is ready or in use;
- a three-band timeline with the limits in use, event markers and an adaptive **Frame #** axis;
- the rejected frames, with review in N.I.N.A.'s Image tab (in color when the file has a supported Bayer pattern) and an undo for a `BAD_` rename or a move to `Rejected`;
- every frame of the session, the grouped events, and the best and weakest frames kept;
- **Review a past night**, described below;
- the session report and its folder.

### Review a past night

**Choose a LIGHT frame of that night…** checks a night that is already on disk against the limits in use now. It is meant for a night taken without QSM, or with an older version. Pick any frame of the night: QSM reads every FITS and XISF LIGHT frame in that frame's folder and its subfolders, oldest first, and shows the progress frame by frame.

When the review ends, the whole panel shows that night: last frame, measurements, counts, timeline, rejected frames, all frames and events. A click on a rejected frame opens it in N.I.N.A.'s Image view. A bar on top names the night and has **Back to the live session**. A frame saved by N.I.N.A. in the meantime brings the live session back by itself. **Show this night in the panel** returns to the night. While a past night is shown, the suggested limits are hidden and **Start a new session** is off, because both act on the live session.

- If QSM wrote a report that night, in a `QualitySessionMeter` or `QSM` folder beside the images or up to three folders above, star count, sky background and guiding come from it. The panel then lists each frame whose verdict changed, with the verdict before and now.
- Without a report, stars and sky are measured again through N.I.N.A. and the night gets a first assessment.
- Guiding is judged only when an earlier report holds guide data for every frame, because guide data is not stored in image files. Otherwise the guiding checks are left out for the whole night and the summary says so.
- The result goes to `QualitySessionMeter/Reviews/<date and time>` beside the images: the usual report files plus `comparison.csv`. If the image folder cannot be written to, the report goes to the plugin's local data folder and the summary gives the path.
- A review does not start while a sequence is running. It keeps the processor and the disk busy, and the checks on the frames being taken have a fixed time to finish.
- Choose a frame in the folder as the camera saved it. Calibrated or registered copies in a subfolder would be read as more frames of the same night.

A review never renames or moves an image, and it does not change Plugin Options or the live session.

### Frames to check

The public setting intentionally has only two scopes:

1. **Advanced Sequencer LIGHTs** — default;
2. **All saved LIGHTs** — also includes manual/external LIGHT saves visible to N.I.N.A.

The former controlled-block-only monitoring mode has been removed.

## Advanced Sequencer

**QSM Valid Frame Target** repeats its container until the requested number of accepted frames (ACCEPTED or ACCEPTED (REVIEW)) is reached. Provisional frames count when their reference is validated. When a rebuilt reference revises a frame that was already counted, the count follows the new verdict.

Smart Recovery was removed in 1.4. QSM does not pause acquisition to wait for better conditions. Old saved recovery items deserialize as immediate no-ops, preserving sequence compatibility.

## Rejected-file safety

Available behavior includes Monitor Only, Keep in Place, Prefix `BAD_`, and Move to a sibling `Rejected` folder.

Safety rules:

- QSM never deletes rejected images;
- physical actions occur only after save completion and when provenance is eligible;
- Monitor Only suppresses physical rename/move actions;
- collision protection prevents overwriting an existing target filename;
- undoing a QSM file action changes only physical disposition and does not rewrite the original automatic verdict or sequence accounting.

## Read-only Web Dashboard

QSM can optionally serve a self-contained browser dashboard directly from the Windows PC running N.I.N.A.

Defaults:

```text
Web Dashboard: OFF
Port:          18974
Password:      optional / OFF
```

It requires no cloud account and QSM performs no UPnP, router forwarding, DNS or outbound-tunnel configuration. The settings page displays a selectable/copyable LAN URL and prefers a physical private Ethernet/Wi-Fi IPv4 address over common VPN/virtual adapters.

The dashboard includes:

- current-frame diagnostics;
- latest real saved LIGHT preview;
- session summaries;
- the timeline with Frame # references;
- live guiding with signed RA/DEC error plus separate total error magnitude;
- rolling RA/DEC/Total RMS and maximum excursion;
- metric definitions and recent frame data.

The latest LIGHT preview is generated in memory from the image payload N.I.N.A. already supplies at save time. QSM does not reopen or modify the acquisition FITS/XISF to produce the preview. The same preview cache is shared with the optional OpenAstro companion API.

The browser dashboard is **read-only**. Optional password storage uses salted PBKDF2-HMAC-SHA256 derived data. Direct public-Internet exposure of the plain HTTP listener is unsupported; use a trusted VPN or HTTPS reverse proxy for remote access. See **[SECURITY.md](SECURITY.md)**.

## OpenAstro companion API

The OpenAstro integration remains separate from the universal dashboard and preserves its tokenized read-only `/api/v1/...` contract. Installing QSM does not connect another user to the maintainer's server or to any other QSM installation.

## Session artifacts

Session diagnostics are stored under:

```text
%LOCALAPPDATA%\NINA\QualitySessionMeter\Sessions\YYYY-MM-DD_HH-mm-ss\
```

Typical artifacts include `frames.csv`, `events.csv`, `session.json`, `quality.svg` and a self-contained `report.html`. Reports can contain filenames and imaging metadata; review them before sharing publicly.

## Recommended starting values

These are conservative starting points, not universal astrophotography constants:

```text
Reference window:           8 accepted frames
Frames to validate reference: 4
Guide RMS maximum:          1.50"
Excursion threshold:        2.00"
Excursion minimum duration: 2.0 s
Hard excursion:             5.00"
Maximum star loss:          35%
Background increase:        30%
Background decrease:        30%
Worst-channel influence:    0.70
File handling:              Monitor Only for first validation
```

Image scale, seeing, guider cadence, mount behavior, filters and sky conditions determine sensible limits for a particular setup. Full setting semantics are in **[docs/SETTINGS.md](docs/SETTINGS.md)**.

## Build from source

Requirements: Windows, .NET 10 SDK and a compatible N.I.N.A. 3.3 host for runtime validation.

Production build:

```powershell
dotnet restore QualitySessionMeter.csproj
dotnet build QualitySessionMeter.csproj -c Release -p:QsmDevelopmentBuild=false
```

Development/field-test build with Synthetic Lab:

```powershell
dotnet build QualitySessionMeter.csproj -c Release -p:QsmDevelopmentBuild=true
```

The production project references `NINA.Plugin 3.3.0.1057-nightly`.

## Release quality gates

The official release pipeline verifies:

- production source-set isolation;
- absence of Synthetic Lab/test harnesses and the removed Control Center;
- Web Dashboard security/preview contracts;
- WPF/AvalonDock dispatcher-safety contracts;
- independent-STA template validation;
- full deterministic V1/V2/V3 SyntheticCheck regression;
- final catalog artwork/metadata;
- manifest generation from the immutable final DLL;
- manifest validation against the current `isbeorn/nina.plugin.manifests` repository.

Online visual regression also renders the QSM WPF templates and embedded Web Dashboard on GitHub-hosted runners.

## N.I.N.A. catalog and updates

The official catalog is driven by `isbeorn/nina.plugin.manifests`. QSM's `.github/workflows/nina-release.yml` creates the production archive, checksum and manifest from a four-part official tag without a leading `v`, validates it with the upstream manifest pipeline and can submit it upstream after the maintainer fork is available.

After the manifest is accepted, discovery and future compatible updates are handled by the **N.I.N.A. Plugin Manager**. QSM does not implement a separate self-updater.

See **[docs/PUBLISHING.md](docs/PUBLISHING.md)** for the exact publication procedure.

## AI-assisted development disclosure

QualitySessionMeter has used **material AI-assisted development**. The repository owner is the accountable human maintainer and retains responsibility for understanding, testing, security, privacy, licensing, provenance, debugging and maintenance. This is disclosed in the official manifest submission in accordance with the current N.I.N.A. repository policy.

## License

Apache License 2.0. See [LICENSE](LICENSE).

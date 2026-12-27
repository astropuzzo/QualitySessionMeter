# Changelog

## [2.0.0.0] - 2026-12-27

Version 2.0.0.0 is for N.I.N.A. 3.1 and later, 1.5.0.0 for N.I.N.A. 2.1 and later. Both have the same features.

New

- Runs on N.I.N.A. 2, on N.I.N.A. 3 stable and on the 3.3 nightlies.
- Simple settings with three levels: Tolerant, Balanced and Strict. Expert settings show every limit.
- Every frame is explained by the same six checks in the panel, the report and the phone page: guiding, star shape, star width, clouds and sky, halo, signal weight.
- New panel, options page, report and phone page. They follow the N.I.N.A. themes, and the phone page has a red-light mode.
- Click any frame to see why it was kept or rejected.

Changed

- Halos are rejected from 3× the normal glow, before from 4×.
- Suggested limits are only used when you apply them.
- Frames without a target name are grouped by sky position.

Fixed

- Sessions that stayed provisional or in review after cloud, a meridian flip or a wrong start.
- Halo, wide stars and low signal weight in the first frames of a session.
- Star analysis switched off by a missing focal length, and wrong scaling of 12 and 14-bit cameras.
- Unguided mounts, and exposures the guider covered only in part.
- Valid Frame Target missing a verdict that came late or after a new session had started.
- Saved nights lost with two N.I.N.A. windows open, and rows missing from `frames.csv` while it was open in another program.
- Text that could not be read in the light and red themes.

## [1.4.4.2] - 2026-12-06

- Show a reviewed past night in the whole dock panel, with a bar to return to the live session.
- Choose a past night by picking one of its LIGHT frames.
- New signal weight check, (star signal to noise / star width)², the same idea as PixInsight's PSF Signal Weight. Each frame is compared with the best frames of the same target, filter and exposure from this night and the nights of the last 30 days: review below 45%, reject below 33% by default.
- Compare star width with the five sharpest frames of the session. The default rejection limit is now 2.0×.
- Show the guiding limits in pixels in Plugin Options, from the focal length and pixel size in the N.I.N.A. profile.

## [1.4.4.1] - 2026-12-04

- Compare star width with the sharpest frames of the same session. The rolling references follow slow change, so stars that widened all night as the target sank stayed accepted. A frame is marked for review from 1.5× and rejected from 1.8× by default. Both limits and a rejection switch are in Plugin Options, with an example in pixels that follows the values entered.
- State the altitude of the target in the verdict of a wide-star frame when the mount supplies it, and export it with the star-size ratio in `frames.csv`, `session.json` and the mobile bridge.
- Review a past night from the dock panel. Choose the folder with the LIGHT frames and QSM checks every FITS or XISF frame against the limits in use now, with a progress bar and a Stop button. When a report from that night exists, star count, sky background and guiding are taken from it and the panel lists every frame whose verdict changed. Without one, the night gets a first assessment. Guiding is judged only when the earlier report covers every frame, because guide data is not stored in image files. The result is saved in `QualitySessionMeter/Reviews/<date and time>` beside the earlier reports, with a `comparison.csv`. No image is renamed or moved and no setting is changed.
- Rebuild the dock panel. The last frame and its verdict come first, then what was measured in it, including star width and halo, the session counts, the timeline and the tables. Status lines are sentences, and an empty cell stays empty instead of showing a dash.
- Bring the Web Dashboard and the HTML session report in line with the panel. Both show the same counts (accepted, to review, rejected, frames kept, mean quality), add star width and halo for the last frame and for every frame in the tables, and use the names from Plugin Options for the guiding limits. Labels are sentence case, the decorative glow and gradients are gone, and a missing value reads `N/A`.
- Fix the timeline of the HTML session report on systems that write decimals with a comma. The plotted points were split in two and the chart came out as crossing lines.
- Rewrite Plugin Options. Each check is a block with a heading, one sentence on what it does and rows named after the action, with units and allowed ranges in words. Rejected-file handling moves to General. The settings and their stored values are unchanged; the old and new names are listed in `docs/SETTINGS.md`.
- Reject a frame for wide stars or for a halo only once seven earlier frames of the session have been measured. With four to six, the comparison level is a single frame, so the frame is marked for review instead.
- Refuse a review of a past night while a sequence is running, so the frames being taken keep the processor and the disk.
- Make the halo review limit a setting.
- Keep the halo clean level for the whole session. It used to forget frames older than six hours, so a halo that built up over a long night could raise its own reference.
- Save session reports beside the images by default, in `QualitySessionMeter/<session date and time>` next to the LIGHT folder. The subfolder was named `QSM`, and the default was the local N.I.N.A. data folder; a location already chosen in Plugin Options is kept.

## [1.4.4.0] - 2026-12-04

- Detect halos around bright stars. QSM measures the glow around the brightest saturated star of each frame and compares it with the clean level of the same star earlier in the session. Thin cloud, fog and dew raise this glow before the matched field stars lose measurable signal.
- Mark a glow of at least 2× the clean level for review and reject it from 4× by default. `Reject Bright-star Halo` and `Maximum Halo` are in Plugin Options. A halo frame is not used as a reference. The check needs a saturated star in the frame.
- Take the clean level from a low quantile of earlier frames and carry it across a meridian flip, so a slow build-up cannot raise its own reference.
- Export the halo index, clean level, ratio and reference count in `frames.csv`, `session.json` and the mobile bridge.
- Fix `Apply` on a calibration suggestion. The thresholds were written, but the panel kept offering the same suggestion. It now shows the suggestion as applied and offers a new one only when a threshold would move by more than 15%.
- Label a session event as mixed when a guiding event is joined by a frame that also lost signal. Report a missing reference as a data event instead of unclassified.

## [1.4.3.2] - 2026-11-10

- Fix the Valid Frame Target count when a rebuilt reference revises frames that were already accepted or rejected. The count followed only provisional frames, so a loop could end with fewer valid frames than requested.
- Fix a Valid Frame Target loop that stopped with a classification timeout after a N.I.N.A. restart or a session reset. Saved progress still pointed at frame numbers from the earlier session.
- Stop a trending replacement reference from being extrapolated beyond the frames it was built from. Earlier frames could be rejected, or returned to provisional, against a level the run never measured.
- Keep the star-shape verdict measured at capture when a reference revision repeats the signal comparison. A guiding flag cleared for stable corner elongation could come back as a rejection.
- Measure the sky-background change while its own rule is off, so a brighter sky still corroborates signal loss.
- Score evidence strength for signal-loss and star-shape rejections from their own distance to the limit. A marginal rejection no longer shows the same strength as a severe one.
- Stop lowering evidence strength for a darker sky, which no rule penalizes.
- Remove the predictive warning for a darkening sky. Describe a brightening sky as approaching the review limit, and skip the star-count forecast when that rule is disabled.
- Keep predictive trends inside one acquisition context, including pier side, camera offset, readout mode and image size.
- Request the extended star check with the same expected star count as the count rule while a gradual trend is in use.
- Report Quality 0 instead of 100 for a frame on which nothing could be measured.

## [1.4.3.1] - 2026-10-04

- Fix shape measurements for compact, resolved stars with a pixel-integrated profile fit. Keep unresolved sensor artifacts excluded.
- Increase the four outer field samples to 512 × 512 pixels and measure up to 60 stars per region. Keep the minimum of 20 reliable stars and the existing analysis budgets.
- Retain moderate star-count losses for review when measured stellar signal supports them, even if shape classification is inconclusive. Independent guiding and confirmed shape rejections remain active.
- Fix clear-reference validation when earlier spatial-signal warnings prevented comparison between replacement candidates. Require consistent stellar signal before adopting a replacement reference.

## [1.4.3.0] - 2026-10-02

- Measure stellar signal independently in the center and four outer field regions. Report uneven attenuation, missing reference stars and measured coverage.
- Keep severe signal loss measurable below the former fixed peak thresholds. Remeasure faint or missing reference stars with conservative measurement allowances when alignment is reliable.
- Estimate local background and noise separately from sky gradients; preserve stellar flux through ordinary PSF broadening.
- Treat sky-background changes as diagnostics. A darker sky is retained; a brighter sky can require review and cannot reject a frame by itself.
- Protect each reference channel independently during uncertain transparency changes and retain valid background information from guide-damaged frames.
- Rebuild stellar anchors together with the star-count/background reference and recompute stored signal comparisons after retrospective decisions.
- Separate references by camera offset, readout mode, image dimensions and pier side as well as target, filter, exposure, gain, binning and camera.
- Show signal coverage, regional measurements and comparison status in frame inspection and exports.
- Clear guiding flags when peripheral elongation matches at least three previous accepted exposures. Keep the central rescue margin and tail/secondary-peak limits.
- Retain moderate star-count changes for review when the measured regions support usable signal; incomplete coverage cannot clear a count flag as a false positive.
- Preserve available image measurements when guiding or another diagnostic is unavailable.
- Preserve Monitor Only file protection through consecutive reference revisions, including after the current setting changes.
- Fit the stellar inspector and session report to narrow screens while keeping regional tables scrollable.
- Display rejected color-camera frames debayered in the N.I.N.A. Image view, using the file's Bayer pattern and offsets. Preserve monochrome images and original raw data.

## [1.4.2.2] - 2026-09-23

### Reference validation

- Treat the first frames of a target and setup as **PROVISIONAL**. When enough exist, re-evaluate them against a reference built from the better half of the set: frames taken through cloud or haze are rejected and never form the reference; the others are accepted.
- Rebuild the reference when, early in a context, a run of frames shows far more stars without a brighter sky, and re-check the earlier frames against it. A hazy or cloudy start no longer leaves the clear frames that follow rejected as "darker sky background".
- Update the panel, reports, `frames.csv`, the Valid Frame Target count and the rejected-file action when a verdict is decided retrospectively.
- **QSM Valid Frame Target** always counts frames accepted for review; the *Count WARNING as valid* switch is removed. Saved sequences load unchanged.

### Terminology and display

- Name frame states ACCEPTED, ACCEPTED (REVIEW), PROVISIONAL, REJECTED and NOT ASSESSED in the panel, reports and dashboard. Exported state codes are unchanged.
- Name every failed rule in words ("Fewer stars than reference", "Guide RMS above limit", …) and name the failed channel instead of guessing a cause: "Guiding", "Star shape", "Transparency", "Sky background". Rule codes stay in exports and the companion API.
- Map the 1.4 rules (star shape, stellar signal loss, minimum session signal) to timeline markers and session events. They previously appeared as "?" and "UNKNOWN". Markers are now G guiding, S star shape, T transparency and B sky background.
- Rewrite decision summaries as short statements with the measured value where useful. Show evidence strength as "/ 100" everywhere, background in ADU, and hide empty "N/A" detail lines.
- Show the monitoring scope in words, report the accepted count next to the acceptance rate, and show the real assessment version in the report header.
- Replace the plugin and Valid Frame Target icons with closed, filled shapes: a three-band quality gauge around a star, and a ring with a check. The old outline icons rendered as filled blobs in N.I.N.A. Update the catalog artwork to match.
- Rename *Baseline Window* to **Reference Window** and *Minimum Learning Frames* to **Frames to Validate Reference** in Options. Stored settings are unchanged.

### Fixes

- Fix the corrupted "Stars Δ" and "Background Δ" series labels sent to the OpenAstro companion API.
- Keep rejected manual or external LIGHTs in place without recording a false "Rejected-file action failed" error.
- Write rule codes, not display text, to the `RejectReasons` column of `frames.csv`.

## [1.4.2.1] - 2026-09-21

- Raise the default combined sudden signal-and-star loss limit from 20% to 35%, and the direct sudden signal-loss limit from 35% to 50%.
- Lower the minimum session signal from 40% to 35%. Moderate 20–35% sudden losses remain usable warnings and cannot lower the clean reference.
- Migrate the complete 1.4.2.0 default triplet once. Profiles with customized signal limits keep their values.
- Correct the Options text: combined signal loss does not require a brighter background.

## [1.4.2.0] - 2026-09-21

- Keep matched-star photometry available when shape classification is inconclusive. Ignore unresolved single-pixel detections when counting failed shape measurements.
- Follow coherent, timestamped stellar-signal trends and recent star/background levels. Normal gradual changes no longer become accumulated losses against the start of the night.
- Reject sudden matched-signal loss with fewer stars without requiring a brighter sky. Freeze reference learning during suspicious changes, including rapid multi-frame attenuation.
- Add **Minimum Session Signal**, default 40% of the initial matched reference and configurable from 5–80%. Signal limits include a measured-scatter allowance.
- Keep clean references up to six hours through rejected intervals, with bounded trend extrapolation. References older than two hours cannot authorize a star-count recovery.
- State why guide recovery was not established, including verified regions and borderline eccentricity.
- Add session report locations: default local folder, a chosen folder, or beside the LIGHT folder. Keep the active session in one location; use the new location from the next session. Show the actual folder and any fallback or write failure in Options.
- Show photometry separately from unavailable shape evidence in the public and OpenAstro inspectors.

## [1.4.1.1] - 2026-09-19

### Added

- Check central stellar shapes on every monitored LIGHT, including frames with normal guiding. Inspect four outer regions and an extended stellar profile on suspect frames to detect elongation and faint secondary images.
- Compare matched-star signal with earlier clean exposures. Reject signal loss above the configured limit, or a smaller loss accompanied by brighter sky and fewer stars.
- Show extended stellar profiles, measured regions, signal comparisons and rejection reasons in the N.I.N.A. panel, Web Dashboard, reports and companion API.

### Fixed

- Prevent gradually degraded frames from lowering the clean reference. Keep clean matched-star references for up to 120 minutes, separated by imaging context and pier side.
- Preserve signal rejection when a guide flag is cleared. Do not clear a star-count rejection solely because matched-star flux passes while the sky is brightening.
- Retain guide rejections when the image analysis cannot cover the expected displacement or provide enough reliable stars.

### Settings and compatibility

- New **Reject Stellar Signal Loss** option, enabled by default with image analysis. Default limits: 35% direct stellar-signal loss; 20% combined loss with at least 3% brighter background and a qualifying star-count drop. Limits remain configurable.
- Same plugin identifier and minimum N.I.N.A. version: **3.3.0.1057**, .NET 10. Existing profiles are retained. Rejected-file handling remains reversible; acquisition is never paused for recovery.

### Validation

- Chronological replay of 241 real LIGHTs, independent five-region photometry, prior-night shape regression, automated assessment and dispatcher checks, and desktop/mobile visual checks. See [validation results and limitations](docs/1.4.1.1-FIELD-VALIDATION.md).
- Official packages exclude development tools. Release notes are taken from this changelog; development builds are available only as CI artifacts.

## [1.4.1.0] - Superseded field-test candidate

- Measure central stellar shapes on every monitored LIGHT; reject confirmed elongation even when guiding does not flag the frame. Fit adequately sampled cores to reduce aperture-truncation bias.
- Check four outer regions and an expanded median profile on guide, shape or star-count suspects. Detect faint repeated distant images and require search coverage before clearing severe guide flags.
- Verify star-count drops against matched aperture flux from prior clean frames in the same imaging context and pier side. Preserve independent background rejections and inconclusive cases.
- Record extended proof, signal references, FWHM, coverage and original cleared flags. Show the new measurements in the native panel, public dashboard, companion API and HTML report.
- Replay 241 real LIGHTs chronologically: 195 usable, 42 rejected and 4 learning, versus 192 / 45 / 4 originally. Retain all 37 reviewed defect/signal cases and the previous-night 0565 regression. See [validation](docs/1.4.1-FIELD-VALIDATION.md).

## [1.4.0.2] - 2026-09-13

- Give the public dashboard a dedicated, persistent stellar inspector: median profile, six measured stars, rescue/damage limits, tail, secondary peak, flux and final decision.
- Expose applied limits and verification state through the read-only companion API for OpenAstro. Missing limits stay unavailable, never replaced by assumed defaults.
- Keep selected/expanded evidence during polling, show unavailable session quality without a misleading zero, and distinguish a cleared guide flag from a final rejection due to independent rules.
- Preserve the 0.05 eccentricity rescue margin and all decision thresholds from 1.4.0.1; frame 0565 remains rejected.

## [1.4.0.1] - 2026-09-13 (field-test candidate)

- Require a 0.05 eccentricity margin below the configured damage limit for automatic guide-flag rescue. Borderline measured shapes retain the original rejection with an explicit explanation.
- Add decision-margin tests and update the private replay: six recoveries, seven retained rejects, including the user-reviewed borderline exposure.

## [1.4.0.0] - 2026-09-13 (field-test candidate)

- Verify guide-reject candidates using a bounded central raw field, with Bayer-cell averaging, isolated-star moments, median-profile tail detection and repeated-secondary-peak evidence.
- Add adjustable eccentricity, tail, secondary-peak and star-sample limits. Rescue moderate false positives before file handling; unavailable/insufficient evidence, extreme guiding and independent signal failures keep their rejection.
- Preserve stellar PNG proof, measurements, applied limits and original guide flags per frame. Show the proof in the dock, timeline hover, browser and report.
- Replace peak-driven score collapse with duration-aware stability and a less dominating worst-channel weight. Distinguish last-frame quality, usable-session mean and diagnostic evidence strength.
- Remove Smart Recovery settings and toolbox export; retain an immediate no-op type for old sequence deserialization.
- Add an independent 1.4 assessment suite and optional private real-frame replay. Historical regression contracts remain explicitly isolated from the new engine.
- Retain .NET 10 / N.I.N.A. 3.3.0.1057 requirements, plugin identity, provenance and collision-safe file handling. This candidate still needs a live N.I.N.A. acquisition run.

## [1.3.1.1] - 2026-09-12

### Production packaging correction

- Preserve the production DLL before the synthetic regression rebuilds the shared output as a development assembly.
- Check compiled type metadata and the preserved DLL checksum before packaging; reject Synthetic Lab, test harnesses and the removed dockable.
- Supersede the 1.3.1.0 package, whose development DLL was detected during post-release inspection and was not submitted to the N.I.N.A. catalog.
- Keep runtime behavior, plugin GUID and minimum N.I.N.A. version unchanged.

## [1.3.1.0] - 2026-09-10

### First N.I.N.A. catalog candidate

- Froze the first production catalog candidate after the completed 1.3.0.x real-host field-test cycle.
- Confirmed **Plugin Options** as the only QSM configuration surface; the duplicate development-era **QSM Control Center** dockable was removed.
- Kept the normal Imaging dock focused on live telemetry, multichannel timeline, session events/history, rejected-frame review and session actions.
- Preserved Adaptive Calibration **Suggest Only** through a compact Apply/Ignore row that appears in the normal QSM dock only when a real proposal exists.
- Finalized **Frames to Monitor** with exactly two public scopes: **Advanced Sequencer LIGHTs** and **All saved LIGHTs**. The former controlled-block-only scope is removed.
- Finalized dispatcher-safe WPF theming after real N.I.N.A./AvalonDock cross-thread failures discovered during field testing.
- Finalized the canonical three-band timeline with Quality/Confidence, exposure Guide RMS, Stars Δ/Background Δ, active limits, events and adaptive **Frame #** axis.
- Finalized the read-only local Web Dashboard, including physical-LAN address selection, optional password protection, live RA/DEC/total guiding diagnostics, generation-aware latest-LIGHT preview and mobile/desktop layouts.
- Preserved the separate tokenized read-only OpenAstro companion API and shared latest-LIGHT preview cache.
- Added current N.I.N.A. catalog artwork and assembly metadata for featured image and screenshots.
- Hardened the official tag-driven release pipeline to build only the production source set, exclude Synthetic Lab/test harnesses, run V1/V2/V3 regression, validate WPF dispatcher boundaries, generate the manifest from the immutable DLL and validate it against `isbeorn/nina.plugin.manifests`.
- Material AI assistance is disclosed for the catalog submission; `astropuzzo` remains the accountable human maintainer.

## [1.3.0.9] - 2026-09-10

### Single configuration surface

- Removed the separate exported QSM Control Center dockable and its ResourceDictionary.
- Moved the only operational action worth retaining from that panel—Adaptive Calibration Apply/Ignore—into the main QSM monitoring dock and show it only while a proposal exists.
- Removed dead duplicate Options presentation resources.
- Kept configuration exclusively under the plugin's Options page.

## [1.3.0.8] - 2026-09-10

### Monitoring-scope and Options simplification

- Removed the former **QSM-controlled blocks only** monitoring mode from the model, policy and UI.
- Reduced **Frames to Monitor** to Advanced Sequencer LIGHTs or All saved LIGHTs.
- Added automatic migration of the legacy pre-store numeric scope to Advanced Sequencer LIGHTs.
- Reduced Options visual density, increased spacing and moved detailed explanations to contextual help/tooltips.

## [1.3.0.5–1.3.0.7] - 2026-09-09/10

### N.I.N.A. UI and dispatcher hardening

- Fixed real-host `XamlParseException`/cross-dispatcher failures caused first by mutable bound `SolidColorBrush` resources and then by shared keyed WPF Styles.
- Frozen shared fallback brushes and moved live host-theme resolution onto the materialized element's owning dispatcher.
- Added independent-STA dispatcher regression testing.
- Corrected Options alignment, dark/light foregrounds and native N.I.N.A. theme behavior.
- Added online WPF/browser visual-regression rendering.
- Added the adaptive Frame # axis and layout guards preventing event/legend/plot overlap.

## [1.3.0.4] - 2026-09-08

### Shared latest-LIGHT preview and catalog pipeline

- Added one in-memory latest-LIGHT JPEG cache shared by the universal Web Dashboard and OpenAstro companion bridge.
- Ensured preview generation never reopens or modifies the acquisition FITS/XISF and never participates in frame classification.
- Added generation ordering/ETag metadata so an older encode cannot replace a newer preview.
- Added the separate official N.I.N.A. release workflow and publishing documentation.

## [1.3.0.0–1.3.0.3] - 2026-09-08

### Universal Web Dashboard and release hardening

- Added the optional local read-only browser dashboard, disabled by default.
- Added physical LAN address preference, one-click URL copy and optional password authentication.
- Added browser/server security controls, safe HTML rendering and session invalidation on relevant configuration changes.
- Replaced simplified charts with the same multichannel measurement model used by QSM in N.I.N.A.
- Reworked live guiding into signed RA/DEC plus separate total-error diagnostics.
- Added authoritative metric/security documentation and release-quality CI gates.

## [1.2.0.0] - 2026-09-08

- Added rejected-frame visual review in N.I.N.A., collision-safe reversible `BAD_`/Rejected-folder actions and richer companion telemetry.

## [1.1.x] - 2026-09-08

- Added the tokenized read-only OpenAstro companion bridge.
- Completed V3 acquisition provenance, Valid Frame Target integration, Smart Recovery behavior and production/field-test Synthetic Lab isolation.

## [1.0.x] - 2026-09-07

- Established the V1/V2 frame-quality engine, hard rejection rules, confidence/session intelligence, multichannel diagnostics, reporting and deterministic synthetic regression foundation.

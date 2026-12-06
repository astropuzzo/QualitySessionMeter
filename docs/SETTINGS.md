# QualitySessionMeter settings guide

This document explains what each setting does, when it matters, and what it does **not** do.

A core rule applies throughout QSM:

```text
Quality score != hard rejection
```

The displayed 0–100 Quality score is diagnostic. A frame is rejected when an enabled rule remains failed after the optional stellar second pass. The score itself never clears a rejection.

All configurable QSM settings live in **N.I.N.A. Plugin Options**. The Imaging dock is operational only: it shows session state, metrics, history/review tools and, when Suggest Only has a proposal ready, compact **Apply / Ignore** actions. There is no second QSM settings/control-center panel.

## Setting names

Plugin Options was rewritten in 1.4.4.1. Each check is a block with a heading, one sentence on what it does and rows named after the action. The settings and their stored values are unchanged; only the labels moved. Older posts and screenshots use the names on the left.

| Before 1.4.4.1 | Now |
| --- | --- |
| Frames to Monitor | Frames to check |
| Monitor Only | Monitor only |
| Reference Window | Frames kept as reference |
| Frames to Validate Reference | Frames needed to start |
| Reject on Exposure RMS | Reject on guide RMS |
| Max Exposure Guide RMS | Guide RMS: Reject above |
| Reject Sustained Excursion | Reject long excursions |
| Excursion Threshold | Long excursion: Counts as an excursion above |
| Minimum Excursion Duration | Long excursion: Reject when it lasts |
| Reject Hard Excursion | Reject large jumps |
| Hard Excursion | Large jump: Reject from |
| Reject Relative Star Loss | Reject when stars go missing |
| Maximum Star Loss | Star count: Reject from a loss of |
| Monitor Sky Background | Watch the sky background |
| Background Review Threshold | Sky background: Mark for review from |
| Calibration Mode | Suggestions |
| Stable Calibration Window | Good frames needed |
| Auto Safety caps | Highest values a suggestion may set |
| Rejected File Action | Rejected files |
| Predictive Warnings | Early warnings |
| Use environmental data for hints | Use weather data |
| Dashboard Address | Address |
| Require Password | Require a password |
| Enable Stellar Analysis | Enable star analysis |
| Maximum Eccentricity | Star shape: Reject from an elongation of |
| Maximum Asymmetric Tail | Star shape: Reject from a tail of |
| Maximum Repeated Secondary Peak | Star shape: Reject from a second peak of |
| Maximum Distant Stellar Image | Star shape: Reject from a distant copy of |
| Reject Stellar Signal Loss | Reject loss of star brightness |
| Maximum Sudden Signal Loss | Star brightness: Reject from a sudden loss of |
| Sudden Signal and Star Loss | Star brightness: Reject from a loss of |
| Minimum Session Signal | Star brightness: Reject below |
| Verify Star-count Flags | Star count: Confirm with star brightness |
| Save Location | Save reports |

## General

### Enable QualitySessionMeter

Master switch for frame assessment and QSM sequencer helpers.

- **ON:** eligible LIGHT frames are evaluated by QSM.
- **OFF:** QSM does not assess new frames.

The optional Web Dashboard and the separate OpenAstro companion API have their own enable/configuration rules.

### Frames to check

QSM intentionally exposes only two analysis scopes:

- **Advanced Sequencer LIGHTs (default):** every LIGHT produced by N.I.N.A.'s Advanced Sequencer.
- **All saved LIGHTs:** Advanced Sequencer LIGHTs plus manual/external LIGHT saves visible to N.I.N.A.

The former controlled-block-only monitoring mode has been removed. Profiles that stored that legacy value are automatically migrated to **Advanced Sequencer LIGHTs**.

This setting controls which LIGHTs QSM assesses. File rename/move safety remains independently protected by acquisition provenance and the **Monitor only** setting.

### Monitor only

Safety switch for file handling.

- **ON:** QSM still evaluates, classifies, counts and reports frames, but never performs its rename/move action.
- **OFF:** the configured **Rejected files** may be performed on an eligible rejected frame.

Recommended during first real-sky testing.

### Frames kept as reference

Maximum number of recent accepted frames kept in the star/background reference of each independent imaging context:

```text
target + filter + exposure + gain + offset + binning + readout mode + camera + image size + pier side
```

A larger window is more stable but follows genuine long-term changes more slowly.

### Frames needed to start

Number of frames needed to validate the star/background reference of a new target and setup (default 4).

Until then frames are **PROVISIONAL**. When enough of them agree, they are accepted, outliers are rejected, and only the agreeing frames form the reference. See [METRICS.md](METRICS.md#reference-validation).

## Guiding

### Reject on guide RMS

Enables the exposure-RMS hard rejection rule.

QSM uses guide samples whose timestamps fall inside the actual camera exposure. This is different from the Web Dashboard's rolling 20-second live RMS display.

### Guide RMS: Reject above

Maximum allowed total guide RMS for the completed exposure.

Example:

```text
Configured limit: 1.60 arcsec
Measured exposure RMS: 1.72 arcsec
Result: GUIDE_RMS hard rule fails -> REJECTED
```

Lower values are stricter. There is no universal correct value: image scale, seeing, guider cadence and mount behaviour matter.

### Reject long excursions

Catches guiding disturbances that remain too far from the lock position for too long.

A single short spike is not enough to satisfy the sustained-duration rule.

### Long excursion: Counts as an excursion above

Total guide-error magnitude above which the sustained-excursion timer starts.

Crossing this threshold alone does not reject a frame. The condition must also persist for **Long excursion: Reject when it lasts**.

### Long excursion: Reject when it lasts

Continuous time above **Long excursion: Counts as an excursion above** required before the sustained-excursion hard rule fails.

Higher values ignore short disturbances more aggressively.

### Reject large jumps

Emergency peak-error rule.

A sufficiently severe instantaneous guide excursion can reject a frame even when it is too brief to satisfy the sustained-duration rule.

### Large jump: Reject from

Peak total guide-error magnitude used by the hard-excursion rule.

It is intentionally separate from RMS: RMS describes the exposure-wide spread, while Hard Excursion catches a severe individual departure.

## Stars and sky

### Reject when stars go missing

Compares detected star count against the mature rolling clean baseline for the same imaging context.

Star count, stellar signal and shape have separate limits. FWHM contributes to the quality score; it has no independent rejection rule.

### Star count: Reject from a loss of

Maximum allowed percentage drop in detected stars relative to the mature baseline.

Example:

```text
Limit: 35%
Measured star delta: -40%
Result: STAR_COUNT_DROP hard rule fails
```

### Watch the sky background

Compares image-background median with the mature same-context baseline.

Background changes are diagnostic. A brighter background may require review and protect the reference from learning a suspected transparency change. A darker background is retained. Neither change independently rejects an exposure.

With this option off, QSM raises no background review and leaves the sky level out of the Quality score. While signal rejection is enabled it still measures the change, because a brighter sky corroborates stellar signal loss.

### Sky background: Mark for review from

Positive background change that marks a frame for review. Default: 30% above its expected level.

Large positive changes can accompany illuminated cloud, haze or moonlight. Stellar measurements determine whether a signal-loss rejection limit has been crossed.

The former background-decrease setting remains in stored profiles for compatibility and is no longer shown as a rejection limit.

## Suggested limits

Adaptive Calibration is optional threshold assistance. It learns only from stable, high-quality **ACCEPTED** frames in the same imaging context.

Rejected, warning and error frames do not train it.

### Suggestions

#### Off

No automatic calibration assistance. Current thresholds remain manual.

#### Suggest Only — recommended

QSM calculates a bounded recommendation. When a proposal is ready, a compact **Adaptive Calibration Suggestion** row appears in the normal QualitySessionMeter Imaging dock with **Apply** and **Ignore** actions.

Nothing changes until the user explicitly applies the suggestion. The row is hidden when there is no proposal, and it contains no configuration controls.

This is the recommended mode while validating a setup because the proposed limits remain visible and reviewable without duplicating Plugin Options.

#### Automatic

When a stable calibration window is available, QSM applies a bounded recommendation automatically for that imaging context.

Automatic calibration is constrained by the **Auto Safety** caps below. Those caps are limits on what the calibrator may set; they are not rejection thresholds by themselves.

### Good frames needed

Number of stable accepted same-context frames required before a calibration proposal becomes available.

Calibration samples must be high quality and sufficiently confident; unstable/rejected data is excluded.

### Highest values a suggestion may set

These values define the loosest limits Automatic calibration is permitted to generate/apply:

- **Auto Safety: Max RMS**
- **Auto Safety: Max Excursion**
- **Auto Safety: Max Hard Excursion**
- **Auto Safety: Max Star Loss**
- **Auto Safety: Max Background**

They exist to prevent automatic learning from silently creating excessively permissive rejection thresholds.

<a id="stellar-second-pass"></a>
## Star analysis

**Enable star analysis** measures shapes and stellar signal in the central raw field and four outer regions of every monitored LIGHT. Confirmed stellar damage can reject a frame even with normal guiding. Disabling it leaves guide and count rules active; background remains diagnostic.

| Setting | Default | Meaning |
| --- | --- | --- |
| Star shape: Reject from an elongation of | 0.60 | Reject when the shape limit is reached in at least 60% of measured stars. Rescue requires eccentricity below 0.55 (a 0.05 margin). |
| Star shape: Reject from a tail of | 2% | Asymmetric median-profile wings relative to the central peak. |
| Star shape: Reject from a second peak of | 8% | Repeated close secondary peak. |
| Star shape: Reject from a distant copy of | 0.5% | Repeated asymmetric signal in the extended profile, supported by at least 60% of sampled stars and above the measured noise threshold. |
| Minimum reliable stars (fixed) | 20 | Minimum count; distribution and valid-measurement fraction must also pass. |
| Stars to measure | 100 | Upper target for the central sample. |
| Star count: Confirm with star brightness | On | Match stellar identities to previous clean references before clearing or confirming a count-loss flag. |
| Star brightness: Reject from a sudden loss of | 50% | Rejects loss beyond this limit relative to the recent expected signal; also confirms an existing count flag when count verification is enabled. |
| Star brightness: Reject below | 35% | Minimum relative to the first three eligible matched references in the same context and pier side. Configurable from 5–80%; this is not an absolute SNR limit. |
| Wide stars: Mark for review from | 1.5 | Times the width of the sharpest stars of the same session and context. The frame is kept. Allowed 1.1 to 4; never above the rejection limit. |
| Wide stars: Reject wide stars | On | Off: no frame is rejected for star width, wide stars are only marked for review. |
| Wide stars: Reject from | 2.0 | Times the width of the sharpest stars. Allowed 1.2 to 4. With sharpest stars at 3.0 px, review starts at 4.5 px and rejection at 6.0 px; Options shows this example for the values entered. A frame is rejected only once seven earlier frames of the session have been measured; before that it is marked for review. See [METRICS.md](METRICS.md#star-size). |
| Signal weight: Mark for review below | 45 | Percent of the best frames of the same target. The frame is kept. Allowed 5 to 100; never below the rejection limit. |
| Signal weight: Reject low signal weight | On | Off: no frame is rejected for signal weight, low frames are only marked for review. |
| Signal weight: Reject below | 33 | Percent of the best frames. Allowed 5 to 95. A frame is rejected only once seven frames to compare with exist. See [METRICS.md](METRICS.md#signal-weight). |
| Signal weight: Compare with earlier nights | On | Off: each night is compared with its own best frames only, so a whole night under a worse sky is not rejected, and the night is not saved. |
| Signal weight: Use nights from the last | 30 | Days. Earlier nights older than this are not compared. Allowed 1 to 365. |
| Signal weight: Forget earlier nights | Button | Clears the saved best frames of every target after asking. Use it after changing the optics, the camera or the filter behind the same name. |
| Halo: Mark for review from | 2 | Times the normal glow of the brightest saturated star in the same session and context. The frame is kept. Allowed 1.5 to 20; never above the rejection limit. |
| Halo: Reject halo | On | Off: no frame is rejected for a halo, it is only marked for review. |
| Halo: Reject from | 4 | Times the normal glow of that star. Allowed 2 to 20. A frame is rejected only once seven earlier frames have measured that star; before that it is marked for review. See [METRICS.md](METRICS.md#bright-star-halo). |

**Reject loss of star brightness** (default On) enables direct measured loss, combined sudden loss and the session minimum. **Star brightness: Reject from a loss of** defaults to 35% below the recent expected level, with star-count loss of at least `max(10%, half the configured star-count loss limit)`. The sky may brighten, darken or stay unchanged. The direct loss limit defaults to 50%. Both rules require at least 20 matched stars against two prior clean references. A robust scatter allowance must still cross the threshold before rejection.

With timestamps, each reference follows recent eligible samples or a coherent fitted trend. Matched photometry follows a log-linear trend in past clean frames when sufficiently consistent; otherwise it uses their rolling median. Fits require R² at least 0.85, log scatter at most 0.025, and bounded rates. Extrapolation through a rejected gap stops after two usual frame intervals (at least five minutes for photometry). Unexpected signal loss of at least 10%, together with at least 10% fewer stars or 3% higher background, protects reference learning. Uneven attenuation and a failed comparison against a mature reference also require review. These review conditions do not lower the configured rejection limits.

References are separated by imaging context and pier side and retained for at most six hours. Count recovery still requires references no older than two hours and successful shape evidence. Photometry can remain available when shape classification is inconclusive. Missing shape evidence cannot clear a guide rejection. Gradual cloud attenuation and altitude-related changes can resemble one another; these rules measure relative image quality, not a calibrated weather probability.

The central sample is bounded to 1024 × 1024 pixels. Four outer samples are bounded to 512 × 512 each, with a target of 60 stars per region and a minimum of 20 reliable stars. Coverage denotes these five samples, not every sensor pixel. Bayer data uses aligned 2 × 2 cell averages; decisions use linear pixels. Compact resolved stars with too few bright core pixels use a pixel-integrated fit, with residual and width checks that exclude unresolved sensor artifacts. Local background and noise estimates separate sky gradients from pixel noise. Aperture measurements include uncertainty and remeasure missing reference stars when enough surviving identities establish alignment. A 25-tile whole-sensor background grid is diagnostic and does not independently classify clouds.

Guide-reject candidates, confirmed core damage and star-count drops trigger the extended profile, with radius 32–64 sampled pixels (48 without a known image scale). Central/outer measurements share a bounded analysis budget; reference comparison has a 1.2-second budget. An incomplete comparison cannot establish reliable field coverage or clear a count flag.

Moderate guide recovery requires the eccentricity margin and clean core checks, no measured compromised outer region, and a completed extended check when attempted. The original moderate bounds are: RMS at or below its enabled maximum, peak below `max(6 arcsec, 2 × hard limit)`, and longest sustained excursion below `max(configured duration, 10% of exposure)`.

Recovery beyond those bounds additionally requires:

- at least four of five regions verified, none compromised, and every verified region below the eccentricity limit;
- tail and close secondary peak below half their limits, with no confirmed distant image;
- known image scale and the recorded guide peak contained within the searched area;
- RMS at or below three times its enabled limit;
- longest sustained excursion below `max(configured duration, 25% of exposure)` when that rule is enabled.

These are limits on recovery, not new guide-rejection thresholds. A guide flag remains if this proof is missing.

Signal verification requires at least 20 reliable measurements against two prior clean references. References expire after six hours; count recovery requires references no older than two hours. Each region reports expected, matched and no-longer-detected stars, signal and local background/noise. Nonuniform attenuation remains visible even when the median signal is high. A count flag can be cleared only with clean extended shapes, reliable signal coverage in every sampled region, no measured spatial inconsistency and flux loss no greater than `min(20%, configured direct-loss limit − 5 percentage points)`. With signal rejection enabled, count rescue also requires background rise below 3%. Suspected transparency changes protect learning; guide-damaged frames may still provide valid background samples. A rebuilt reference also replaces its stellar anchors and recomputes stored comparisons without retaining raw images. The shape verdict measured at capture is kept. A reference fitted to a trending run holds its first and last values outside that run.

Moderate signal can retain a star-count drop as ACCEPTED (REVIEW) when shape classification is inconclusive. This does not certify the count flag as a false positive, clear any independent guiding or shape rejection, or permit reference learning. Clear-reference replacement compares candidate catalogs independently of warnings from the previous reference. Available central and regional signal ratios must remain between 0.80 and 1.25 in that comparison before a replacement can be adopted; this requirement defers reference replacement and does not reject an image.

The verdict is finalized before a file action. QSM does not rename historical files during replay. JSON, CSV and reports retain the measurements, applied limits and cleared flags. Native and browser inspectors show central and extended proof; display contrast enhances faint wings without altering measurements. Missing measurements display as unavailable. FWHM is reported in original pixels and relative to matched prior references; its change contributes to the diagnostic score, not an independent reject rule.

## Rejected files and extras

### Rejected files

Used only when:

1. a frame is eligible for QSM file mutation;
2. it is REJECTED;
3. Monitor Only is OFF.

Choices:

- **Keep in Place:** no filesystem change.
- **Prefix BAD_:** rename with `BAD_` prefix.
- **Move to Rejected Folder:** move to a sibling `Rejected` folder.

QSM does not delete rejected images.

### Early warnings

Enables advisory early-warning diagnostics derived from recent trends.

Predictive warnings do not reject a frame by themselves.

QSM forecasts star-count loss toward its limit, sky brightening toward the review limit and a rapid drop in Quality. Each forecast uses recent frames from the same acquisition context, so it does not continue across a meridian flip or a camera change. A darkening sky produces no warning.

### Use weather data

Internal setting name: `EnvironmentalCorrelationEnabled`.

If N.I.N.A. has a connected weather/environment source, QSM records available values such as:

- cloud cover;
- humidity;
- wind speed/gust;
- sky quality;
- temperature;
- dew point.

QSM can then add explanatory hints, for example:

- wind/gust data may support a guiding-disturbance interpretation;
- cloud cover may support a transparency-loss interpretation;
- high humidity may support haze/fog interpretation;
- temperature close to dew point is reported as relevant context.

**Environmental data is not an independent hard rejection rule in this release.**

## Retired Smart Recovery

QSM 1.4 removes Smart Recovery controls and the toolbox item. It never inserts recovery waits between exposures. Old saved sequences can deserialize the existing item type; it completes immediately and can be removed from the sequence.

## Web dashboard

### Enable Web Dashboard

Starts QSM's local, read-only HTTP dashboard on the Windows computer running N.I.N.A.

QSM does not configure UPnP, port forwarding, DNS or an outbound tunnel.

### Port

TCP port used by the local Web Dashboard. Default: `18974`.

### Address

Convenience LAN address detected for the N.I.N.A. computer.

QSM prefers active physical Ethernet/Wi-Fi RFC1918 addresses and excludes common VPN/virtual adapters when selecting the displayed address.

### Require a password

Optional browser authentication.

- **OFF:** any device that can reach the dashboard listener can open it directly.
- **ON:** the configured dashboard password is required.

QSM stores a salted PBKDF2-HMAC-SHA256 derived password hash, not the clear-text password.

The dashboard itself uses plain HTTP. Password authentication therefore does not turn direct public-Internet exposure into a supported deployment. Use a trusted LAN/VPN or an HTTPS reverse proxy for remote access.

## OpenAstro companion API

The OpenAstro integration is separate from the normal Web Dashboard. It keeps its dedicated tokenized, read-only `/api/v1/...` contract so existing OpenAstro installations remain compatible.

## Session reports (1.4.2)

**Save Location** defaults to **Beside the images**: the parent of a LIGHT or LIGHTS directory in the first saved image's path, or the image directory when there is none. Reports go to `QualitySessionMeter/<session date and time>` there, so they travel with the night they describe. **Custom folder** creates the same structure below the selected folder. **N.I.N.A. local data folder** uses the local `NINA/QualitySessionMeter/Sessions` directory. Before 1.4.4.1 the local folder was the default and the subfolder was named `QSM`; existing reports are not moved.

A review of a past night, started from the dock panel, is saved in `QualitySessionMeter/Reviews/<date and time>` beside the images of that night, whatever **Save Location** is set to. It uses the limits in Plugin Options at that moment and never changes them.

The destination is fixed for the active QSM session. Changes apply after Reset Session or the next N.I.N.A. run. Options shows the actual path. If the selected folder is unavailable when the session starts, reports fall back to the default local folder with a visible warning. A later write failure is shown without changing an image verdict. Existing reports are not moved.

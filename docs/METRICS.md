# QualitySessionMeter metric reference

This document defines the meaning of the values shown by QualitySessionMeter (QSM). The N.I.N.A. dock, Web Dashboard, reports and remote snapshot should use the same terminology and semantics.

## Decision model

QSM deliberately separates **display scores** from **hard rejection rules**.

- `Quality` is a 0–100 composite presentation score.
- **Evidence strength** (stored as `ConfidenceScore` for compatibility) describes completeness/agreement of the available diagnostics; it is not a calibrated probability.
- `ACCEPTED`, `WARNING`, `REJECTED`, `LEARNING` and `ERROR` are frame states. The interface shows them as **ACCEPTED**, **ACCEPTED (REVIEW)**, **REJECTED**, **PROVISIONAL** and **NOT ASSESSED**; exports keep the state codes.
- A frame is `REJECTED` when at least one enabled rule remains failed after the optional stellar second pass. A high Quality score does not override a failed hard rule.
- A `WARNING` frame is accepted with reservation: it has reduced diagnostic quality, inconclusive/borderline stellar evidence, or a guide/count flag cleared by stellar verification. It counts as valid.
- A `LEARNING` frame is provisional. It passed every rule QSM could evaluate, but star count and background cannot be judged before a reference exists. It is settled when the reference is validated (see below).

This separation is intentional. It prevents a good value in one channel from numerically hiding a severe failure in another.

## Frame states

| State (shown as) | Meaning | Counts as valid? | Forms the reference? |
|---|---|---:|---:|
| `LEARNING` (PROVISIONAL) | Reference for this context not validated yet. | Not until settled | Only after validation |
| `ACCEPTED` (ACCEPTED) | No enabled rule failed. | Yes | Eligible channels |
| `WARNING` (ACCEPTED (REVIEW)) | Accepted with a review finding or a quality score below 65. | Yes | Only independently healthy channels |
| `REJECTED` (REJECTED) | One or more enabled rules failed. | No | Background only, if independently healthy |
| `ERROR` (NOT ASSESSED) | No valid active measurement was available. | No | No |

### Reference validation

Star count and background are relative measurements, so the first frames of a target and setup cannot be judged when they arrive. They are provisional until **Frames to Validate Reference** (default 4) exist:

1. The star reference uses an observed high-count group supported by multiple frames. A coherent gradual trend retains its samples and is evaluated at the original exposure times. The reference never interpolates a fictitious count between separated populations.
2. Every provisional frame is re-evaluated against that reference. Frames that fail are rejected and never enter the reference. If too few frames agree, the outliers are rejected at once and the rest stay provisional until enough agree.
3. If the whole start was degraded, the frames can agree and be accepted. A later consistent improvement in count, corroborated by darker sky or stronger measured signal, can rebuild the reference. A change that follows the recent gradual forecast does not trigger that rebuild. Earlier retained and rejected frames are re-evaluated; established gradual history is protected.

Retrospective verdicts update the panel, reports, `frames.csv`, the Valid Frame Target count and, outside Monitor Only, the rejected-file action. The decision text ends with "Decided after the session reference was validated."

File handling preserves the acquisition authorization through every revision. A frame acquired in **Monitor Only** cannot be renamed or moved automatically after that setting changes.

## Exposure Guide RMS

**Unit:** arcseconds (″)  
**Direction:** lower is better.

Guide samples whose timestamps fall inside the actual camera exposure are converted to arcseconds and combined into the exposure-specific total guide error. QSM computes the RMS of that total error over the exposure.

This is the value used by the optional `Maximum RMS` hard rule.

The Web Dashboard also shows a **rolling 20-second live RMS**. That live value is diagnostic and must not be confused with the exposure-specific RMS used to classify a completed subframe.

## Sustained guide excursion

**Unit:** arcseconds (threshold) + seconds (duration).

QSM evaluates the **total vector guide error magnitude**, not one signed RA/DEC axis in isolation. An excursion becomes sustained only when consecutive valid guide samples remain above the configured threshold for at least the configured duration.

A single isolated spike has sustained duration zero and cannot satisfy a duration-based rejection rule by itself.

## Hard guide excursion

**Unit:** arcseconds.

The hard-excursion rule flags total guide-error magnitude. In 1.4.1 a failure can be cleared by stellar verification only within the evidence and safety bounds described in SETTINGS.md. A sufficiently large individual excursion can reject a frame even when it is too short to meet the sustained-duration rule.

Because excursion thresholds apply to total magnitude, the Web Dashboard draws them on the **Total error magnitude** guide plot, not over the signed RA/DEC plot.

## Stars Δ

**Unit:** percent relative to rolling baseline.

`Stars Δ` compares the current detected-star count with the mature clean-frame baseline for the same imaging context.

- `0%` = current count equals the rolling baseline.
- negative = fewer stars than baseline.
- positive = more stars than baseline.

When the star-count rule is enabled, a loss beyond the configured threshold (default `35%`) flags the frame. Healthy matched signal with adequate regional coverage can clear a count false positive. Moderate measured signal with incomplete coverage can retain the frame for review without declaring it clean or teaching the reference.

QSM does not treat a universal absolute star count as meaningful because target, filter, exposure, gain, binning and camera strongly affect the detected count.

## Background Δ

**Unit:** percent relative to rolling baseline.

`Background Δ` compares the image background statistic with the mature clean-frame baseline for the same imaging context.

- `0%` = current background equals baseline.
- positive = brighter background.
- negative = darker background.

The increase limit (default `30%`) is a review threshold. A darker sky alone does not reject or lower background quality. Background changes alone never reject: transparency decisions use matched stellar signal, count changes and regional evidence. Raw sky brightness is not a cloud measurement.

## Baseline isolation

A clean baseline is separated by:

- target;
- filter;
- exposure duration;
- gain;
- binning;
- camera;
- camera offset and readout mode;
- image dimensions and sampling step;
- pier side.

A baseline from one acquisition context must never silently become the reference for another context.

Count, background and photometric references have separate eligibility checks. Uncertain transparency freezes all three. Guide or shape rejection blocks count and photometry but may retain a valid independent background. Healthy warning frames may train eligible channels; a cleared count flag never teaches that count. References expire after six hours. Temporary startup references cannot prove stable peripheral optics.

## Quality 0–100

Quality combines available channel sub-scores while deliberately weighting the weakest channel more heavily than the arithmetic mean.

`Quality = weight × min(available channel scores) + (1 − weight) × mean(available channel scores)`, with default weight `0.70`. Stored custom weights are respected. Only finite available channels participate. Stability is `clamp(100 − 300 × longest sustained excursion / exposure duration, 0, 100)`. A lone spike does not zero that component. This duration is the longest run, not total disturbed time.

For measured LIGHTs the stellar channel is also included: `clamp(100 − max(180 × max(0, axisRatio − 1.10), 2200 × max(0, tailStrength − 0.003)), 0, 100)`. It is a heuristic diagnostic, not a calibrated image-quality estimate. A secondary peak can confirm rejection even if its composite score is high. The score and the rule result are separate.

In 1.4.1, a cleared guide flag removes guide/stability penalties from the score; a cleared count flag removes its count penalty. Available matched flux contributes `clamp(100 × relative flux, 0, 100)`. FWHM ratio contributes `clamp(100 − 100 × max(0, ratio − 1.1), 0, 100)`. These remain diagnostics; they cannot override remaining hard rules.

Disabling stellar verification keeps strict guide rejection. Historical V1/V2/V3 fixtures select their legacy assessment only in development builds.

Rejected frames show **REJECTED**, frames accepted for review **REVIEW**, provisional frames **PROVISIONAL** and unassessed frames **NOT ASSESSED** under the score, so a disposition is never disguised as an aesthetic grade. Other frames use these score labels:

| Score | Label |
|---:|---|
| 90–100 | EXCELLENT |
| 80–89 | GOOD |
| 65–79 | FAIR |
| 50–64 | POOR |
| 0–49 | BAD |

## Evidence strength 0–100

The existing completeness, baseline maturity, threshold separation and channel agreement diagnostics are retained. In 1.4 the displayed score is capped at 85 with usable stellar evidence and 65 without it. These caps deliberately avoid false certainty; they are not empirically calibrated probabilities. `85 / 100` does not mean an 85% probability of a bad photograph. A low score is not itself a reject rule.

Threshold separation covers guiding, star count, sky brightening, measured stellar signal and star shape. A rejected frame is scored by the rule that failed, so a value just past its limit scores lower than one far beyond it. A darker sky does not lower the score. A frame on which nothing could be measured is not assessed and reports Quality 0.

## Session summary values

The dock panel, the Web Dashboard and the HTML report show the same figures:

- **Captured**: every frame of the session, provisional and not assessed ones included.
- **Accepted**: frames that passed every check (`ACCEPTED`).
- **To review**: frames kept with a finding worth a look (`ACCEPTED (REVIEW)`, status `WARNING` in the exports).
- **Rejected**: `REJECTED` frames.
- **Provisional**: frames waiting for enough frames to compare them with. Shown in the panel and the report.
- **Frames kept**: `(Accepted + To review) / (Accepted + To review + Rejected) × 100`. Provisional and not assessed frames are left out until they have a verdict. The exports call it `acceptanceRate`.
- **Mean quality**: mean Quality of the frames kept.

The exports also carry `usable` (Accepted + To review) and the mean evidence strength of the frames kept.

## Failed rules and channels

Each rule has a stable code in exports and a name in the interface:

| Code | Name | Channel (marker) |
|---|---|---|
| `GUIDE_RMS` | Guide RMS above limit | Guiding (G) |
| `SUSTAINED_GUIDE_EXCURSION` | Sustained guide excursion | Guiding (G) |
| `HARD_GUIDE_EXCURSION` | Guide excursion peak | Guiding (G) |
| `STAR_SHAPE_CONFIRMED` | Distorted star shapes | Star shape (S) |
| `STAR_COUNT_DROP` | Fewer stars than reference | Transparency (T) |
| `STELLAR_FLUX_LOSS` | Stellar signal loss | Transparency (T) |
| `SKY_SIGNAL_LOSS` | Signal and star loss | Transparency (T) |
| `LOW_SESSION_SIGNAL` | Signal below session minimum | Transparency (T) |
| `STELLAR_HALO` | Halo around bright stars | Transparency (T) |
| `STAR_SIZE_INCREASE` | Stars wider than the session's sharpest | Star shape (S) |
| `LOW_SIGNAL_WEIGHT` | Signal weight below the target's best | Transparency (T) |
| `BACKGROUND_HIGH` | Brighter sky background (review) | Sky background (B) |
| `COUNT_SIGNAL_MISMATCH` | Count flag retained for review with moderate measured signal | Transparency (T) |
| `SIGNAL_COMPARISON_FAILED` | Established signal comparison unavailable | Transparency (T) |
| `SPATIAL_SIGNAL_VARIATION` | Uneven stellar signal | Transparency (T) |

The `ProbableCause` field holds the failed channels in words, for example "Guiding + Transparency". QSM names what it measured; it does not claim wind, cloud or haze. Only when a weather device is connected does the environmental hint relate a failure to measured wind, cloud cover or humidity. Session events group consecutive abnormal frames by the same channels.

## Bright-star halo

**Unit:** multiples of the clean level (×)
**Direction:** lower is better; about 1× is clean.

Thin cloud, fog and dew scatter starlight into a wide glow. Around a saturated star that glow is measurable while the matched field stars still look normal. QSM finds the brightest saturated stars of the whole frame and, for each, measures the light above the far sky in an inner ring (20–40 pixels from the star) and an outer ring (100–240 pixels). The **halo index** is outer over inner. Each ring uses its lower quartile, which ignores diffraction spikes, field stars and nebulosity. Radii shrink in proportion on sensors smaller than 4176 pixels on the short side.

The **clean level** is the 15th percentile of the index of the same star in earlier frames of the same context, in the same session. At least four earlier frames are needed, and a pause of six hours starts a new session. A low quantile is used because a halo can only raise the index: frames with a halo do not move it, and a slow build-up is measured against the early clean frames. After a meridian flip the same star is found at its position turned by 180 degrees, so the clean level carries over.

A frame is marked for review when the ratio reaches 2× and the extra glow also exceeds the sky noise. It is rejected from 4×. Both limits and the rejection switch are in Plugin Options under Halo around bright stars. A flagged frame is not used as a reference for star count, background or signal. The check needs a saturated star whose inner ring stands clear of the sky; without one, no halo is reported and no other rule changes. QSM names the measurement and does not decide between cloud, fog and dew.

## Star size

**Unit:** multiples of the session's sharpest frames (×)
**Direction:** lower is better; about 1× is as sharp as the session gets.

The rolling references follow slow change, so a target that sinks all night never looks wider than the frames just before it. This check compares the median star width (FWHM) of a frame with the **sharpest frames of the same session**: the median of the five sharpest widths measured so far in the same context, on either side of the meridian. A percentile of all earlier frames would climb as wide frames pile up, and the limit would rise with the stars. At least four earlier frames with a complete shape measurement are needed, and a pause of six hours starts a new session.

A frame is marked for review from 1.5× and rejected from 2.0× by default. Both limits and the rejection switch are in Plugin Options under Wide stars. With sharpest frames at 3.0 px that is 4.5 px and 6.0 px. A low target, worse seeing and focus drift all widen the stars; QSM reports the ratio and, when the mount supplies it, the altitude of the target, and does not choose between causes. Wide stars do not freeze the references: star count, background and signal keep following the session.

## Signal weight

**Unit:** percent of the target's best frames (%)
**Direction:** higher is better; about 100% is as good as the target gets.

The signal weight of a frame is (S / W)², where S is the median brightness of the measured stars divided by the noise of the sky around them and W is the star width (FWHM) in pixels. It follows the same idea as PixInsight's PSF Signal Weight: thin cloud, a brighter sky, a low target and soft stars all lower it, and a weighted stack counts the frame in proportion to it.

Each frame is compared with the **best frames of the same target**: the median of the five highest values for the same target, filter, exposure, gain, binning and image size, on either side of the meridian. The values come from earlier frames of the session and, when **Compare with earlier nights** is on (default), from the seven best frames of each earlier night of the last 30 days, kept in `%LOCALAPPDATA%\NINA\QualitySessionMeter\SignalWeightHistory.json`. Saved frames with an image scale more than 5% away from the current one are not used, so another telescope on the same camera starts again. A whole night under a worse sky looks fine against itself; against the target's good nights its frames are marked. Reviewing a past night also adds its best frames to the history. Nights older than **Use nights from the last** (30 days by default) are not compared, so a target taken again after months starts from its new nights; saved nights are dropped after a year, and **Forget earlier nights** clears them at once. A night under the Moon is darker than a moonless night of the same target and much of it can fall below the limit; to keep such a night, turn **Compare with earlier nights** off for it, and that night is not saved either. At least four frames to compare with are needed and a rejection needs seven. Cloudy frames only add low values, so they cannot lower the reference.

A frame is marked for review below 45% and rejected below 33% by default. Both limits and the earlier-nights settings are in Plugin Options under Signal weight. A low value does not freeze the references: star count, background and signal keep following the session.

## Stellar shape, tails and repeated peaks

Optional stellar analysis measures raw stars on every monitored LIGHT. Signal comparison samples the center and four outer regions, with local background and noise. Guide, shape and star-count suspects also receive an extended profile. Eccentricity alone can miss a round core with a faint distant image. Stable peripheral elongation requires three distinct earlier accepted references within six hours, MAD ≤ 0.02 and range ≤ 0.06; the central rescue margin and tail/secondary-peak limits remain mandatory. See [SETTINGS.md](SETTINGS.md#star-analysis) for thresholds and computational bounds.

Matched flux normally uses prior clean references in the same context. Retrospective startup review can compare signal with later validated references; these later frames cannot prove that peripheral elongation was already present at the time of an earlier exposure. Missing alignment, stars or regional coverage is displayed explicitly and cannot certify a clear sky.

## Measured sky and signal loss (1.4.1.1)

Matched stellar flux is also an enabled hard-rule input. A loss above 35% (default) can reject independently of the star-count rule. A loss of at least 20% together with brighter sky (+3%) and fewer stars (at least half the star-loss limit, minimum 10%) triggers the combined rule. All thresholds and switches are described in [SETTINGS.md](SETTINGS.md#star-analysis).

This is an image-degradation diagnosis; it is not proof of a particular weather condition. The intensity is measured above local background in matched stellar apertures, not inferred from a stretched preview. Moderately degraded usable frames are excluded from reference training. The reference age limit is 120 minutes in this candidate; context and pier-side isolation remain enforced.

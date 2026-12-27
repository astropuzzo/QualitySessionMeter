# How QSM judges a frame

Six checks. A frame is rejected when one of them fails, whatever its quality number says.

| Letter | Check | Codes in the files |
| --- | --- | --- |
| G | Guiding | `GUIDE_RMS`, `SUSTAINED_GUIDE_EXCURSION`, `HARD_GUIDE_EXCURSION`, `GUIDE_DATA_UNAVAILABLE` |
| S | Star shape | `STAR_SHAPE_CONFIRMED`, `BORDERLINE_STAR_SHAPE`, `STELLAR_CHECK_UNAVAILABLE` |
| W | Star width | `STAR_SIZE_INCREASE` |
| C | Clouds and sky | `STAR_COUNT_DROP`, `STELLAR_FLUX_LOSS`, `SKY_SIGNAL_LOSS`, `LOW_SESSION_SIGNAL`, `TRANSPARENCY_CHANGE`, `BACKGROUND_HIGH`, `COUNT_SIGNAL_MISMATCH`, `SPATIAL_SIGNAL_VARIATION`, `SIGNAL_COMPARISON_FAILED`, `SIGNAL_REFERENCE_UNAVAILABLE` |
| H | Halo | `STELLAR_HALO` |
| L | Signal weight | `LOW_SIGNAL_WEIGHT` |

## Verdicts

| Shown as | In the files | Meaning |
| --- | --- | --- |
| ACCEPTED | `ACCEPTED` | every check passed |
| ACCEPTED (REVIEW) | `WARNING` | kept, with something worth a look |
| REJECTED | `REJECTED` | a check failed |
| PROVISIONAL | `LEARNING` | waiting for enough frames to compare |
| NOT ASSESSED | `ERROR` | nothing could be measured |

A verdict can change later. The first frames are judged when four exist, and again when eight exist for star width, halo and signal weight. If the session began under cloud and then cleared, the early frames are judged against the clear ones.

## What a frame is compared with

Only with frames of the same target, filter, exposure, gain, offset, readout mode, binning, camera and image size. Star count and sky follow the last good frames, so a rising Moon or a setting target does not count as a fault. Frames without a target name are grouped by where the telescope points. After a pause of more than six hours the comparison starts again.

A rejected frame never becomes part of the comparison level. If four frames in a row agree with each other but not with the level, as after an unreported meridian flip, the level is rebuilt from them.

## Guiding

QSM uses the guider readings taken while the shutter was open. The average error is the RMS of the total distance from the target. A long excursion is a run of readings beyond a distance for a number of seconds. A large jump is one reading.

If the readings cover less than half of the exposure, guiding is not judged. A mount that does not guide is not a fault.

A frame that fails only on guiding is kept for review when its stars prove round in the centre and in the four corners.

## Star shape

QSM measures up to 200 stars in the linear image. **Elongation** is the eccentricity: 0 for a circle, 1 for a line. **Tail**, **second peak** and **distant copy** are the light found outside the star, as a share of its peak. Most measured stars must agree. Elongation of the corners that was there in earlier good frames is the telescope, not a fault.

## Star width

The median width of the stars (FWHM) divided by the median of the five sharpest frames of the session. 1.5 means half as wide again. The comparison does not follow slow change, so stars that widen all night are found. The verdict gives the altitude of the target when the mount reports it.

## Clouds and sky

Star count and sky level come from N.I.N.A. QSM also matches the same stars from frame to frame and compares their light. A frame that lost stars but not light is kept for review. A brighter sky alone never rejects a frame.

## Halo

Around the brightest saturated star QSM compares the light in a wide ring with the light in a narrow one. Thin cloud, fog and dew raise the wide ring before field stars dim. The normal glow of that star is learned from the session. The check needs a saturated star.

## Signal weight

(star signal ÷ sky noise ÷ star width)², the idea behind the PSF Signal Weight of PixInsight: about how much the frame counts in a weighted stack. 50% means it counts half as much as the best frames of the target. The best frames are the top five of the session and, unless each night is judged alone, of the last 30 days. Saved nights are kept in `%LOCALAPPDATA%\NINA\QualitySessionMeter`.

## Quality

A number from 0 to 100 for sorting. It gives 70% weight to the worst measurement and 30% to the average of all. It never accepts or rejects a frame.

## Files of a session

`frames.csv` and `session.json` hold every measurement, `events.csv` the problems that lasted, `report.html` a page to read. Reports contain file names and target names: look at them before sharing.

# Settings

All settings are in N.I.N.A. under **Plugins**, **QualitySessionMeter**. They belong to the active profile.

## Simple and Expert

**Simple** asks one question: how strict QSM should be. **Expert** shows every limit. Switching to Simple keeps the limits written in Expert, and they return when you switch back.

| Level | Use it for |
| --- | --- |
| Tolerant | short nights, poor seeing, a target you rarely get |
| Balanced | most nights |
| Strict | long projects with frames to spare |

A profile from an older version opens in Expert when it has limits of its own, otherwise in Simple with Balanced.

## Limits of each level

| Limit | Tolerant | Balanced | Strict |
| --- | ---: | ---: | ---: |
| Guiding: average error | 2.5″ | 1.5″ | 1.0″ |
| Guiding: large jump | 8″ | 5″ | 3.5″ |
| Guiding: long excursion | 3.5″ for 5 s | 2″ for 2 s | 1.5″ for 2 s |
| Star shape: elongation | 0.70 | 0.60 | 0.55 |
| Star shape: tail | 3% | 2% | 1.5% |
| Star shape: second peak | 12% | 8% | 6% |
| Star shape: distant copy | 1% | 0.5% | 0.4% |
| Star width: review / reject | 1.8× / 2.5× | 1.5× / 2.0× | 1.35× / 1.7× |
| Missing stars | 50% | 35% | 25% |
| Dimmed stars: sudden loss | 65% | 50% | 35% |
| Dimmed stars, with stars missing too | 45% | 35% | 25% |
| Star light left from the start of the session | 25% | 35% | 45% |
| Brighter sky (review only) | 50% | 30% | 20% |
| Halo: review / reject | 2.5× / 5× | 2× / 3× | 1.6× / 2.2× |
| Signal weight: review / reject | 33% / 20% | 45% / 33% | 60% / 45% |

In Simple the guiding limits also depend on the image scale. With a short focal length 1.5″ is a small part of a pixel, so each limit is at least this many pixels of the image: average error 1.5, 1.0 or 0.7; long excursion 2.2, 1.4 or 1.0; large jump 5, 3.5 or 2.5.

**Arcseconds** are an angle on the sky, the unit PHD2 and N.I.N.A. use for guiding. One pixel covers 206 × pixel size in µm ÷ focal length in mm. Expert shows your limits in pixels when the profile has both numbers.

## Night and files

- **Judge each night alone.** Off, the signal weight of a frame is also compared with the best frames of the same target from the last 30 days. A whole night under a bright Moon then falls below its good nights. Turn it on to judge that night by its own best frames.
- **Rejected files.** Only mark them in the report, add `BAD_` to the name, or move them to a `Rejected` folder. The panel can undo a rename or a move.
- **Frames to check.** LIGHT frames of the Advanced Sequencer, or every LIGHT frame N.I.N.A. saves. Frames taken by hand are never renamed or moved.

## Reports and phone

- **Save reports.** Beside the images (`QualitySessionMeter/<date and time>`), in the N.I.N.A. data folder, or in a folder you choose.
- **Show on phone or tablet.** The [phone page](WEB-DASHBOARD.md). Off at first.

## Expert only

- **Start again from** replaces every limit with those of a level.
- **Measure the stars** off leaves only guiding, star count and sky level.
- **Confirm with star light** checks the light of the remaining stars before a frame is rejected for missing stars.
- **Forget them** clears the best frames saved from earlier nights. Use it after changing the telescope, the camera, or the filter behind the same name.
- **Frames needed to start** (4) and **Frames to compare with** (8) set how the comparison level is built.
- **Suggested limits** works out guiding, star and sky limits after a run of steady frames and shows them in the panel. They are used only when you apply them and are never tighter than Strict.
- **Use weather data** and **Early warnings** add notes to the report. They never reject a frame.

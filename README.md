# QualitySessionMeter

A N.I.N.A. plugin that looks at every LIGHT frame as soon as it is saved, says whether it is worth keeping, and explains why.

![The QSM panel in N.I.N.A.](docs/store/nina-panel.png)

## Install

QSM is in the N.I.N.A. plugin catalog: **Plugins**, **Available**, QualitySessionMeter, **Install**, then restart N.I.N.A.

| N.I.N.A. | QSM |
| --- | --- |
| 3.1 and later, 3.2 stable, 3.3 nightly | 2.0.0.0 |
| 2.1 to 2.3 | 1.5.0.0 |

Both have the same features and settings. N.I.N.A. picks the right one.

To install by hand, take the file for your version from [Releases](https://github.com/astropuzzo/QualitySessionMeter/releases), close N.I.N.A. and unpack it in `%LOCALAPPDATA%\NINA\Plugins\3.0.0\QualitySessionMeter`. For N.I.N.A. 2 the folder is `%LOCALAPPDATA%\NINA\Plugins\QualitySessionMeter`.

## Start

1. Open **Plugins**, **QualitySessionMeter** and turn on **Check my frames**.
2. Choose how strict it should be: Tolerant, Balanced or Strict.
3. Choose what happens to rejected files. At first they are only marked in the report.
4. Open the **QualitySessionMeter** panel in the Imaging tab.

That is all the Simple settings ask. Expert shows every limit. The [settings guide](docs/SETTINGS.md) lists the values of each level.

## What it checks

| Check | What it finds |
| --- | --- |
| Guiding | the mount wandered or jumped while the shutter was open |
| Star shape | long stars, tails, double stars after a jump |
| Star width | soft stars: focus drift, poor seeing, a low target |
| Clouds and sky | missing stars, dimmed stars, a brighter sky |
| Halo | thin cloud, fog or dew around bright stars |
| Signal weight | a frame that adds little to a weighted stack |

Each frame is **accepted**, **accepted for review** or **rejected**. The first frames of a target are **provisional** until there are enough to compare. When guiding looks bad but the stars are round, the frame is kept.

Limits compare a frame with the good frames of the same target, filter and setup, so they work with any telescope. [How each check measures](docs/METRICS.md).

## Rejected files

QSM never deletes an image. It can leave rejected files alone, add `BAD_` to their name, or move them to a `Rejected` folder beside the others. The panel can undo both. Frames taken by hand are never renamed or moved.

## More

**Check a past night.** Pick a LIGHT frame of a night already on disk. QSM judges the whole night with the limits in use now and shows it in the panel. Nothing is renamed or changed.

**Session report.** Each session leaves a folder beside the images with `report.html`, `frames.csv` and `session.json`.

**QSM Valid Frame Target.** An Advanced Sequencer condition that repeats its block until the number of good frames you ask for is reached. Rejected frames are taken again.

**Phone page.** A read-only page for phones and tablets on your network, with a red-light mode. It is off until you turn it on. [Details](docs/WEB-DASHBOARD.md) and [security](SECURITY.md).

## Build

Windows and the .NET 10 SDK.

```powershell
dotnet build QualitySessionMeter.csproj -c Release
dotnet run --project QualitySessionMeter.AssessmentCheck -c Release -f net8.0-windows7.0
```

The build makes one file for N.I.N.A. 2 (`net48`) and one for N.I.N.A. 3 (`net8.0-windows7.0`). [How the code is arranged](docs/ARCHITECTURE.md) and [how a version is published](docs/PUBLISHING.md).

Parts of QSM were written with AI assistance. The maintainer, astropuzzo, reviews, tests and answers for it.

Apache License 2.0. See [LICENSE](LICENSE).

# How the code is arranged

One source builds two plugin files. `Compatibility/` holds the differences between N.I.N.A. 2 and 3; nothing else should need `#if`.

| Folder | Holds |
| --- | --- |
| `Core/` | measuring, comparing, judging, reports, servers |
| `Models/` | frames, measurements, names shown to people |
| `Settings/` | settings and the table of strictness levels |
| `UI/` | panel, options page, sequencer item |
| `Sequencer/` | QSM Valid Frame Target |

## From an image to a verdict

1. `QualitySessionRuntime` receives the saved image from N.I.N.A. and queues it.
2. `ImageEvidenceAnalyzer` and `ExtendedStarAnalyzer` measure stars. `StellarAnalysisPipeline` compares light, width, halo and signal weight with earlier frames.
3. `QualityEngine` and `ExposureAssessment` apply the limits. `FrameChecks` sums up the result as the six checks people see.
4. `ReferenceReview` goes back to earlier frames when the comparison level becomes known or changes.
5. `SessionStore` writes the files, `RejectedFileService` renames or moves.

`SessionReviewer` sends a past night through the same steps.

Verdict names and letters live in `QualityVocabulary`, `FrameChecks` and `RejectionVisual`. The panel, the report, the phone page and the API all read them from there.

## Checks

| Project | What it proves |
| --- | --- |
| `AssessmentCheck` | verdicts, references, files, settings, on both generations |
| `HostCheck` | every method of the plugin compiles against a given N.I.N.A. version |
| `DispatcherCheck` | templates made on one UI thread work on another |
| `VisualCheck` | draws every page with the N.I.N.A. themes and measures contrast |
| `tools/visual/render-web.mjs` | uses the phone page and the report in a browser |
| `NightReview` | runs a real folder of images from the command line |

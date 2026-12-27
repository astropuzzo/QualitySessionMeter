# Publishing a version

One release carries two packages. The tag is the version for N.I.N.A. 3.

| Package | N.I.N.A. | Catalog folder |
| --- | --- | --- |
| 2.x | 3.1.0.9001 and later | `manifests/Q/QualitySessionMeter/3.1.0.9001/<version>` |
| 1.x | 2.1.0.9001 and later | `manifests/Q/QualitySessionMeter/2.1.0.9001/<version>` |

N.I.N.A. installs the highest version its own version allows, and N.I.N.A. 3 ignores plugins made for N.I.N.A. 2. Keep 1.x below 2.x.

1. Raise both versions in `QualitySessionMeter.csproj` and add a dated entry to `CHANGELOG.md` for the 2.x version.
2. Merge with every check green.
3. Push the tag, for example `2.0.0.0`, without a leading v. The release workflow repeats the checks and publishes the archives and manifests that passed them.
4. Download the published archives and compare them with the checksums in the manifests.
5. Open a pull request on [nina.plugin.manifests](https://github.com/isbeorn/nina.plugin.manifests) with both manifests.

Published archives are never replaced: the catalog checks their hash. `tools/Package.ps1` builds the same packages on a local computer.

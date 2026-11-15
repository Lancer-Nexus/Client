# EW06 Sun2 lens-flare runtime check (2026-10-25)

This NAP-only Release capture checks that the parsed Retail lens-flare beads
reach the renderer and that `render_sun_lens_flare` independently enables and
disables them. The save uses EW06 Sun2's `circle_green_lens_flare` profile
(`lenscircle2`, 10 beads), at 100,000 units from the sun. Its camera is offset
15 degrees so the flare beads do not all overlap the sun disk.

## Result

The current Release build loads the EW06 profile and visibly renders flare
beads when the setting is `on`; the matching `off` capture removes them. In the
captured 300x250 sun crop, the two images differ at 8,127 pixels above RGB
magnitude 2 and 1,019 pixels above magnitude 12 (maximum channel difference
21). This is a Client toggle/runtime check, not a Retail pixel-parity claim.

This check exposed a real omission: `StarArch.ini`'s `[Texture] tex_shape`
names were parsed, and `fx/sun.txm` was loaded, but the names were never added
to `GameResourceManager`'s texture-shape registry. Every flare bead was
therefore skipped because `TryGetShape("lenscircle2")` returned false. The
Client now registers StarArch texture shapes with their full-texture UV bounds
when game data is loaded, while retaining any shape already registered from
`EffectShapes`.

## Reproduction

The two captures use the same source save from
`Data/NAP/QA/spines-ab-ew06-20261025/ew06-sun-view.fl`; the QA script changes
only the player's `rotate` in a generated copy. The current Client Release was
built with:

```sh
dotnet build src/lancer/lancer.csproj -c Release --no-restore
```

The build output was staged into
`Data/NAP/QA/atmosphere-frozen-20261025/application-current-release/lib/`.
Then run `Data/NAP/QA/lens-flare-toggle-ew06-20261025/run-lens-flare-toggle.sh`
from `Client/`. The script verifies the active manifests at the application and
`lib` levels before and after both runs. They remain the baseline NAP package set
with active-manifest SHA-256
`3ab8e3b80092665679e8838e56c78c7113894ee4cddc11d77db1244fa1788d61`. No
archive was assembled from files outside `Data/NAP/`.

The QA bundle retains the generated save, on/off PNGs and hashes, runtime logs,
manifest verification output, a previous-binary diagnostic showing the missing
shape lookups, and hashes for the staged Release assemblies.

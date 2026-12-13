# P-3 / 16 storeys: scale comparison

`DrivingPlayground.unity` contains a single grey Unity cube named
`P3-16 scale block · 2 sections · 53.5 x 15.1 x 48 m`.
It is east of Courtyard House 14, parallel to that house, at world position
(52, 24, -26), yaw 90°. Local dimensions (length, height, depth) are
(53.5, 48, 15.1) metres. Bottom elevation is zero. It has a BoxCollider.

This is an approximate external envelope of a straight two-section P-3,
not a surveyed replica of a specific building. The series has different
section combinations, so storey count alone does not specify its dimensions.

Reference: [P-3/16 catalogue sheet, 1970](https://resog.ru/wp-content/uploads/legacy-gallery/p-3/List-kataloga-p-3.jpg),
linked from [the series description](https://resog.ru/seriya-p-3-informaciya-dlya-soglasovaniya-pereplanirovki/).
The chosen planning module is 26.4 m per section and 14.4 m depth.
The block adds a nominal 0.35 m at either outer end/face: 2 × 26.4 + 0.7 =
53.5 m, and 14.4 + 0.7 = 15.1 m. These envelope allowances are assumptions.

Height allowance: 16 × 2.8 = 44.8 m for the occupied storeys,
plus 3.2 m combined allowance for plinth, technical attic and parapet.
The 2.8 m storey pitch is consistent with the documented 2.64 m clear height
and 0.14 m slab, with finishes. The 48 m total has not been confirmed by an
elevation drawing. Do not treat these external dimensions as exact as-built data.

Reinstall/update in Edit Mode using **Driving → Buildings → Install P3 scale block**.
The installer updates the same named cube and saves the current game scene.
Inspection/capture commands follow the project's existing editor polling pattern:
write `inspect`, `install`, `preview` or `stop` to `Artifacts/P3Blockout/command.txt`.
`preview` enters Play Mode, checks the block against generated house bounds,
and writes `runtime.txt` and `comparison.png` to that ignored artifact folder.

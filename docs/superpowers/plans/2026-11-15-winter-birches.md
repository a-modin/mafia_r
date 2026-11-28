# Winter birches implementation plan

**Goal:** Replace courtyard placeholder trees with snowy birches generated with official Sapling in Blender, matching the accepted concept at Artifacts/WinterTreeConcept/winter-birch-concept.png.

**Architecture:** Sapling 0.3.7 (official commit df5f512fde5ab75d87288177f6cc23ec9b2b7f27) runs locally in Blender 4.4.1 without changing user preferences. Preserve editable source curves in the blend. Export three shared FBX variants, each with three mesh detail levels, bark texture and separate snow geometry. Unity prefabs share materials and meshes; preserve original placements and trunk collision, vary rotation/scale deterministically. Retain the legacy generator only in Backups.

**Constraints:** Unity 6000.3.5f1, Built-in renderer. No new paid dependencies. Existing houses, driving systems, road layout and weather settings must remain intact. Back up the loaded scene before replacement. Work in place: this workspace is not a git repository.

- [x] Write and run asset validation before generation (expected missing asset failure).
- [x] Generate, inspect and validate three Sapling birches and snow in Blender; save source blend and FBX exports.
- [x] Build persistent Unity LOD prefabs; replace the courtyard group preserving tree positions and collisions; update CourtyardTreesBuilder for future rebuilds.
- [x] Verify asset integrity, collisions, LODs, district preservation and saved scene; capture day/night and close-up previews and check Play Mode.
- [x] Document source, regeneration, backup, statistics and verification results.

## Execution record

Official Sapling 0.3.7 used unmodified. Blender asset checks passed after correcting measured crown scale. New Unity checks first failed, then passed (3/3). Full suite: 95 passed, 0 failed, 4 GPU skips. Fresh reviewer found no functional blockers and verified unrelated serialized scene blocks were preserved. User flagged initial 8–10m trees as too small; visual model scale was increased to measured12.29–14.99m, LOD bounds recalculated, scene saved/reloaded and height verified. Root collisions were retained. Play timing data is explicitly diagnostic because the editor lost focus; no stable-performance claim is made.

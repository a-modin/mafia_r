# Courtyard substation refinement

**Goal:** Repair the downloaded TP as a clean, weathered 1995 courtyard asset, add project-controlled roof snow, and place it near a house in DrivingPlayground.

**Approach:** Preserve the concept's silhouette and door arrangement, rebuilding the fragmented generated shell as closed low-poly components at 6 × 4 × approximately 3 m. Keep the download untouched. Use aged silicate brick, rusty painted steel, bitumen and concrete PBR materials. Place faded illegible graffiti sparingly on side/rear masonry. Reuse CourtyardPropSnow and the existing Bench Snow material with a dedicated roof accumulation surface. Create persistent FBX, prefab, materials, textures and a Blender source.

**Constraints:** Work in the current Unity checkout so the live editor imports assets. Preserve unrelated dirty files and existing scene contents. Use an additive installer rather than rebuilding the scene. Keep the original download unchanged.

- [x] Build clean geometry and materials in Tools/Substation; export to Assets/Driving/Models/Substation and retain Artifacts/Substation source/report.
- [x] Validate 6 × 4 m footprint, floor-level pivot, closed nondegenerate components, consistent normals, bounded triangle count and all texture references.
- [x] Create a Unity installer: material import, prefab, simple collision, dedicated roof surface and existing dynamic snow; add to model catalog and place at an unobstructed house end.
- [x] Validate Unity import, shaders, collision and snow at zero/full coverage; capture asset and in-scene views. Inspect images before reporting completion.

Results: 5,300 body triangles, one 2048 PBR material, zero boundary/nonmanifold/degenerate geometry in the closed body. Roof snow uses 651 source vertices. Unity import, collision and zero/full snow preview checks pass. Actual Play Mode verifies world snow events and object-editor registration. Scene instance is at (-20, .025, 7), yaw 90, by the end of house 12. Final screenshots inspected in Artifacts/Substation.

Implementation notes: converted curve caps needed coincident-ring welding. The generated bake atlas must be the sole exported UV channel (Unity uses UV0). Explicitly record the imported prefab's orientation override. Materials are authored PBR approximations, not measured scans; doors remain static.

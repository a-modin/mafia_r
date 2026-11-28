# Brick Khrushchevka

Goal: replace beige house 14 with a detailed five-storey model based on the user-approved concept.
Architecture: native Unity combined meshes and Standard materials, reusable prefab, 42 x 11 metre footprint and existing transform, following the user’s instruction to prioritize house proportions over courtyard size. Keep all other district objects. Model real window reveals, varied balconies, three entrances, pitched roof, brick chimneys, gutters, restrained aging and snow. Reconnect emissive windows to WorldAtmosphere.

- [x] Back up saved scene and save the concept.
- [x] Create deterministic model generator with metric UVs and persistent mesh/material assets.
- [x] Replace only house 14; save reusable prefab and update repeatable scene builder.
- [x] Verify mesh/material integrity, collisions, retained transform, night window bindings; render day/night and inspect.

Validation: in-editor installation checks and rendered previews, then Play Mode smoke check. This is an asset replacement; no gameplay behavior changes. Repository has no git metadata.

Result: 12 combined meshes / 33,984 triangles. Installation checks passed in Edit Mode and Play Mode. Day/night previews rendered from the actual scene; standalone model preview also inspected.

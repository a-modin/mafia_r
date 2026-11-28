# Bench workshop

Goal: separate bench workshop matching the house workshop, initially selected in editor Play Mode and player builds.

Use the existing Courtyard_Bench prefab and BenchMetalWear values. Expose paint wear, chips, rust, variant seed, randomize-on-play, and wood tint. Reuse OrbitCamera, SceneMeshView and additive SceneModeSwitch so state survives tab changes. Keep the existing house workshop available.

- Create a dedicated scene with the existing prefab, preview camera, light and ground.
- Add runtime controls, reset to prefab values and orbit input excluding interface regions.
- Register the fourth mode and make its scene first in builds and editor Play Mode.
- Validate prefab settings, material property blocks, scene startup and retained state after switching.

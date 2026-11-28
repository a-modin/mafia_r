# Camera height and orbit controls

**Goal:** Add an in-game height slider and optional action-style orbit mode; default remains the existing following camera.
**Approach:** Extend TopDownCamera with height scaling and perspective orbit. RMB drag changes azimuth/elevation, bounded pitch; cursor restored on release, focus loss or disable. Follow the current car/walker and avoid clipping through scene colliders. UI below the existing weather panel. Keep default follow heading/pitch/zoom unchanged.

- [x] Add behavioral tests for height, opt-in orbit, default restoration, target switching and obstruction.
- [x] Run them in an isolated Unity project copy (no generated scenes overwrite the user's project).
- [x] Implement camera controls and rerun relevant existing/new camera tests.
- [x] Exercise UI slider, orbit toggle and RMB capture/release in the real game; leave mode off. Rotation behavior covered by automated tests.

User has authorized implementation. No external dependencies or new gameplay input system.

Red run: all five new tests failed on missing controls. Isolated batch results: Artifacts/CameraControls/red.xml.

Green run: 8/8 focused EditMode tests passed, including existing heading/reverse/walking transitions. UI verified: default orbit OFF, slider changed height 27.7→12.2 m and enlarged the view, toggle enabled perspective, RMB released cursor correctly, toggle restored follow view. Full mouse-drag trajectory was not simulated through CUA. Game left running with orbit OFF.

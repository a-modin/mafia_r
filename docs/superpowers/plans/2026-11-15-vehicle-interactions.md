# VAZ-2106 opening panels and controls

User authorized automatic door opening during entry/exit plus buttons near the existing sliders for openings, headlights, hazards and engine. Reuse the current model pivots, VehicleInput, WorldAtmosphere, VehicleEffects and VehicleAudio.

Add VehicleInteractions: four doors, hood and trunk; sliding side windows and front vents; manual/automatic headlights; timed hazard flashing. Add staged E access (open, transfer, close) only for equipped vehicles, preserving legacy instant access for other cars. Engine switch removes torque and engine sound/exhaust while retaining brakes and hazards. Panel selects the current equipped car or nearest equipped car within 8 m; explicit VAZ label avoids ambiguity. Door/window animation is visual; detailed interior and character seating animation are outside this request.

- [x] Failing behavior tests in an isolated project copy.
- [x] Implement interactions, staged access, engine/light integration and control panel.
- [x] Extend installer with movable glass pivots and isolated amber lenses; save scene/prefab.
- [x] Verify imported hinge directions, entry/exit phases, lamp override/blinking, engine-off behavior and legacy regressions.
- [x] Exercise the UI in Play Mode and leave game running.

Behavior/regression tests: 32 passed, 0 failed, 3 GPU-render checks skipped in nographics batch. All five new interaction tests passed. See Artifacts/VehicleInteractions/green.xml.

Imported-prefab check passed: all six hinge directions, four attached sliding panes, two vent pivots, synchronized hazard lenses/lights, exact closure. Live Play Mode: panel visible below camera controls, exit door visibly opens during transfer, hood/trunk buttons open the actual model, amber hazard lamps illuminate with engine stopped. Game left running; user is interacting with it. Entry sequencing is covered by the automated staged access test.

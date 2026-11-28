# Snow footprints extension

Spec: user now explicitly wants footprints for the walking player. Keep 5 cm
snow, existing car tracks, movement physics, camera, lighting and models.
Chosen minimal approach: a separate SnowFootprints observer records actual
grounded travel, alternating left/right rounded sole impressions every 0.55 m.
Impressions are 0.22 x 0.34 m and up to 3 cm deep in the existing heightfield.
A max-depth merge preserves deeper wheel grooves. No swept pedestrian ribbon.

- [x] Back up scene, snow system, installer and tests before changes.
- [x] Add footprint stamp and grounded distance sampler; reject standstill,
  airborne motion, disabled walking and teleports; interpolate missed steps.
- [x] Install observer in existing scene and validate geometry, cadence,
  reset behavior, wheel interactions and actual Play Mode walking.
- [x] Save scene and leave game running with footsteps visible.

Verification: missing footprint API test failed first (6 passed / 1 failed), then 10/10 tests passed. Metal Play Mode produced 27 footprints while moving forward, turning and reversing; stationary count stayed at 27. Existing wheel tests still pass. Independent review found no important issues.

Deferred visual detail: footprints use actual travel distance, not exact animated leg phase. Existing character gait is left unchanged.

# Live snow controls

User request: sliders for snow height and the quantity of falling snowflakes.
Use existing upper-right WorldAtmosphere IMGUI panel. Height: 1–150 cm, default
5 cm; snowfall: 0–10000 particles/s, default existing 520/s. The checkbox enables
precipitation independently of the ground layer. Zero clears falling particles.
Physics, camera, lighting and original models remain unchanged.

Height changes keep track compression as a normalized fraction; existing wheel
and foot impressions scale without disappearing, crossing the base surface,
or changing terrain elevation. Only tiles with tracks need deformation updates;
untouched terrain geometry is translated, not rebuilt. UI values apply live.

- [x] Back up scene, affected runtime scripts and tests.
- [x] Add adjustable snow depth and bounded snowfall emission; test limits,
  retained tracks and minimum residual snow, off/on behavior.
- [x] Add panel controls and test actual mouse operation in Metal Play Mode.
- [x] Save scene with original defaults and leave the game running.

User follow-up: increase both maxima 10–100 times; selected 10x (1.5 m and 10000/s). Height slider uses a logarithmic scale to retain fine centimetre control. Particle capacity follows maximum rate and lifetime. Dense mesh bounds cover the increased possible deformation.

Validation: 13/13 targeted EditMode tests passed. Metal Play Mode at 1.5 m and 10000 flakes/s reached 73746 live particles (capacity110000); measured frame median8.32ms, p99 12.62ms, max16.85ms after12s warmup. Mouse clicks verified height150cm and1cm, and snowfall0 with immediate particle clearing. Independent review found no important issues. Scene retains original5cm/520s defaults and only two new serialized settings.

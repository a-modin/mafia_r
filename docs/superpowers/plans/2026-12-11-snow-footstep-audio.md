# Snow footstep audio

Goal: play footsteps for the hero on loose and packed snow; no asphalt audio (user choice).

Approach: reuse SnowFootprints' existing foot-plant detection instead of a separate timer.
Sample the actual remaining snow layer before pressing each boot. Below 6 mm is silent,
6–55 mm uses packed-snow steps, deeper snow uses soft steps. Elevated non-snow objects
are silent. Load six mono CC0 excerpts per surface and avoid consecutive repeats.
Install only on the controlled hero when WalkingPlayer starts, without resaving scenes.

- [x] Add failing surface-selection and planted-step cadence tests; run in Unity.
- [x] Extract CC0 loose and packed recordings to short mono clips with source timestamps.
- [x] Add FootstepAudio, emit planted-step events, and attach to the hero.
- [x] Run focused tests, existing footprint regressions, and the EditMode suite.
- [x] Verify Unity imports, record results and any pre-existing failures.

Review focus: idle/turning/teleports, being seated/airborne/paused, sampling before the
current footprint compacts the snow, changed snow depth, and repeat-free clip selection.
Existing dirty files belong to ongoing user work; preserve unrelated changes.

Validation: final focused Unity batch run passed 9/9, including an actual Play Mode
audio-emitter check and existing footprint cadence cases. Full EditMode suite was
attempted but stopped responding and produced no final result; Unity was restarted
with explicit user approval. Diagnostic sample and interrupted log are saved in
Artifacts/SnowFootstepAudio. No full-suite pass is claimed. Review found tyre-track
silence; a failing regression confirmed it, and the final run verifies the fix.

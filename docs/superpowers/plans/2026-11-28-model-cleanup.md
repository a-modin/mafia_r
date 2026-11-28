# Retired model cleanup implementation plan

**Goal:** Remove Stalinka, Street Kiosk, the unused HumanM catalog entry, and retired vehicle models before recreating the private repository.

**Architecture:** Archive retired assets locally outside the Unity project. Preserve shared vehicle materials and their GUIDs, keeping the current VAZ-2107, Mercedes and hero unchanged.

**Tech stack:** Unity 6000.3.5f1, EditMode tests, Git LFS.

- [x] Add and run catalog, retired asset and shared material checks before cleanup (6 expected failures, 2 passes).
- [x] Archive retired model folders, source experiments and obsolete installers; retain generic regression coverage on the current car.
- [x] Move shared vehicle materials with their metadata; update editor paths and remove retired catalog entries from the builder and saved scene.
- [x] Verify active scenes have no references to removed GUIDs and run the relevant EditMode tests (10 passed, 0 failed).
- [x] Prepare one clean Git snapshot; user deleted and recreated the private GitHub repository, then uploaded only the current snapshot and its 80 required LFS objects (168 MB).

Constraints: never delete the current hero or its animation sources; never discard archived files; do not rebuild the gameplay scene as part of validation. Model-specific historical tests and reports belong with the archived model, rather than pointing at missing assets.

# Deformable snow prototype

User specification: 3–5 cm visual snow, real persistent wheel ruts, player and traffic, unchanged physics/camera/lighting/district, Unity 6000.3.5f1 Built-in Metal. Back up affected files before edits.

Chosen approach: CPU heightfield split into 5 m tiles, 1/12 m vertex spacing only where touched. Untouched tiles share a flat quad. 5 cm snow (user follow-up), minimum 4 mm residual layer; a separate opaque lit material uses compaction tint and true geometric normals. Existing ground colliders remain untouched. WheelCollider contact paths sampled in FixedUpdate, interpolated with wheel direction. No track aging or capacity eviction during a run. Reset on exiting Play.

Alternatives rejected: decals/normal maps fail geometry requirement; GPU displacement/height textures require more shader and persistence machinery for this small prototype.

- [x] Back up existing scene, builder and tire marks; preserve hashes of physics/camera/AI.
- [x] Add heightfield and read-only wheel contact recorder; protect seams, reverse, repeated passes, teleports and airborne wheels.
- [x] Install into existing scene without rebuilding district, save assets and scene. Prevent old skid overlays from intersecting snow.
- [x] Validate deformation numerically and with actual vehicles in Play Mode, render existing camera and oblique detail; measure update cost and inspect logs.
- [x] Review, save scene and leave Play Mode running for user.

Review focus: tile seams, ground/asphalt transition, raised paint flicker, reset/traffic pooling, long-running memory and per-frame allocations.

Ruling: work in existing non-git Unity project as requested; backups provide rollback. Implementation choice delegated by user. Minimal prototype, no extra design approval.

Review: independent review identified raised ground coverage and incomplete timing. Fixed with 26 source-derived ground patches (only horizontal tops <=0.3 m), and timing includes Stamp plus mesh uploads. High-speed stress uses an unobstructed stretch of the central road.

Final verification: 6/6 targeted tests passed. Real Metal Play Mode straight/reverse/repeat/turn verified; 12 traffic cars and player at 104.46 km/h. Total snow CPU mean 1.03 ms, max 10.09 ms. Original vehicle physics, camera and AI hashes unchanged. Session-local persistence is intentional.

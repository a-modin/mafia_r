# Longer NPC route, impact physics, and persistent house settings

User requests: walk past multiple houses; the woman must fall and be thrown using existing ragdoll when hit by a car; house edits, including lit windows, must survive game restarts.

- Extend existing patrol with optional world-space waypoints, retaining the starting location beside the player. Route follows X=12.7 from Z=-52 to 68, passing both houses on the eastern courtyard side. Existing offset patrols retain behavior.
- Preserve the downloaded Generic walk. Bind its named Tripo bones to the same articulated physics construction used for Humanoid characters; recognize it in vehicle-impact and blast handling. Keep humanoid-only procedural get-up gated to humanoid rigs.
- Fix live house settings capture and dirty detection in the existing layout persistence, covering global window edits, originals and copies, house count and building snow, explicit saves and lifecycle flushes. Preserve the existing layout format and user saves.
- Run regression tests in the cached isolated Unity project. Validate impacts, threshold/direction, articulated displacement, full 120 m route clearance, start position, and house settings round trips. Deliver updated prefab and scripts to the live project without rebuilding the courtyard.

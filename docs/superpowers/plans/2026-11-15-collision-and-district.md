# Collision response and district update

Authorized scope: reduce excessive vehicle rebound, replace all 14 apartment houses with the approved model, set default snow to 7 cm.

- Reproduce post-contact artificial impulse using an isolated PhysicsScene. Assert that a stopped vehicle is not relaunched and tangential velocity remains intact.
- Remove added rebound impulse; retain bounded tire grip during the short impact recovery.
- Instantiate the shared new prefab for all houses while retaining individual names and transforms. Register all emissive window renderers. Route future scene construction through the same model.
- Set serialized scene snow and future installation defaults to 0.07m without changing the reference depth used by snow deformation calculations.
- Check all 14 models, 28 window groups, traffic-route clearance and runtime snow height; rerun impact regression.

Completed: regression reproduced 6 m/s artificial rebound before the fix and 0 m/s afterward; tangential motion and minimum tire grip checks passed. All 14 houses and 28 window groups verified in Edit Mode and Play Mode; traffic route has 2 m clearance. Eleven snow regression tests passed, with depth assertions updated for the configurable layer thickness. Scene saved with 0.07 m snow and confirmed on the game HUD.

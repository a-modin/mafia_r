# Winter woman by the playground

Import the downloaded Tripo FBX and supplied texture without changing the rig or animation. Use the existing WalkingPlayer patrol so movement respects collisions and snow. Place her on the courtyard side of the house at (23, 42), opposite the playground at (-20, 38). Move the on-foot player start nearby and preserve this scene spawn through VehicleInput.Awake while retaining the fire-preview cars.

1. Verify the imported model, original walk clip, scale and material in Unity. Add focused checks for the route, animation and player spawn, and observe failure before installation.
2. Create a reusable NPC prefab with a looped walk controller and the existing patrol component. Add an opt-in scene-spawn setting to VehicleInput; other scenes retain their current behavior.
3. Install only this NPC and player/camera placement into the existing saved game scene. Preserve all unrelated scene and source edits. Update the scene builder to reproduce the placement.
4. Verify animation changes the legs, the NPC moves along the facade and turns at route ends, collision clearance and spawn persist after entering Play Mode/reloading. Render an in-game preview; save verification output under Artifacts/WinterPedestrian.

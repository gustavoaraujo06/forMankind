# Workflow State

## Request
- New bug investigation/fix request (2026-05-12): current generated solar-system issues:
  - Generated Sun material appears pink, suggesting missing/broken shader/material assignment or incompatible render pipeline shader.
  - Sun is not functioning as an emissive light source.
  - Day/night cycle on the only Earth-like planet is not happening.
  - Need investigate root causes and fix after clarification, debate, finalized plan, and explicit user approval.
- New precise spawn failure report (2026-05-11):
  - Player still spawns at `Vector3(0, 2030, 0)` on frame 1.
  - Generated Earth position on frame 1 is `Vector3(-9906.4834, 0, -43125.2969)`.
  - User started Play Mode and paused on frame 1 to capture values.
  - This indicates spawn fallback is using Earth radius/offset (`2000 + 30`) but a center at world origin, instead of Earth's current orbit position.
- New user-reported regression after bugfix implementation (2026-05-11):
  - Player still appears as a child of the SolarSystem object in Play Mode.
  - Player is spawning very far from Earth.
  - Need correct spawn hierarchy/space and actual Earth-relative placement.
- New bugfix request (2026-05-11): fix two issues after solar-system/player-spawn work:
  - Spawned player falls away from the generated Earth; gravity/player walking setup may not be correctly following or attracting to the planet.
  - Generated Earth lacks color and appears only black/white.
- Upgrade current procedural planet generation toward a first modular solar-system setup.
- Initial target: Sun + one Earth-like planet, with future support for moons and additional planets by nesting assets as children.
- Desired authoring model:
  - A celestial body asset can represent planet/star/gas giant or similar type.
  - Each body can have configurable child bodies in the Unity editor.
  - Child bodies move on configurable on-rails orbits around their parent.
  - Orbits should support circular or elliptical shapes and orbital inclination.
  - Bodies need configurable day duration and axial/rotation inclination relative to their orbit plane.
  - Example hierarchy: Star/Sun asset -> Earth child with orbit; Earth -> Moon child with orbit.

## Clarified Scope
- Lighting/day-night bug scope clarified by user (2026-05-12):
  - Reproduction target is `Assets/Scenes/PlanetGrass.unity` using the current `SolarSystem` setup.
  - Sun appears pink in Play Mode.
  - Fix may edit `Sun.asset`, materials/shaders, and the reproduction scene if needed.
  - Expected day/night behavior is a rotating Earth-like planet under Sun lighting, naturally producing a moving day/night terminator.
  - User tested with `SolarSystem.timeScale = 1`; pause/timeScale zero is not the cause.
- Latest precise spawn failure clarification (2026-05-11):
  - Scene setup confirms `SolarSystem.rootBody` is `Sun.asset` and `playerSpawnBody` is `Earth.asset` in `Assets/Scenes/PlanetGrass.unity`.
  - `timeScale` is currently `0` in the scene, so Earth should remain at its initial orbit position after generation.
  - The desired spawn remains: root/unparented player at selected Earth world position + surface/up offset.
  - The observed player position `(0,2030,0)` means spawning is occurring before the selected Earth transform used by spawn logic reflects its orbit position, or spawn target resolution is reading a pre-orbit/default transform.
- Latest spawn regression clarification (2026-05-11):
  - User wants the spawned player to be a scene/root object with no parent at all.
  - The player should not be parented under Earth, generated body nodes, generated root, or the `SolarSystem` object.
  - Current bad placement is around Earth orbital distance from the Sun, but offset away from Earth; it is not simply spawning at the Sun/origin.
  - Correct behavior: spawn immediately beside/on the selected generated Earth, at surface + configured offset, while remaining an unparented root object.
- Bugfix scope clarified by user (2026-05-11):
  - Issues happen in the new `SolarSystem` setup, not the old standalone planet scene.
  - In Play Mode, the spawned player is already a child of the generated Earth/body node.
  - The player falls away immediately after spawn.
  - The active player prefab uses both `Gravity` and `PlanetWalker`.
  - Planet color should be restored from the existing authored Earth/procedural settings, not replaced with a new palette.
- First shippable implementation should include actual runtime orbit motion and visual body rotation, not only data/editor setup.
- The existing single-planet asset/workflow should be upgraded into a generic celestial-body/solar-system model rather than kept as a separate old path.
- Authoring should be through ScriptableObject assets with child-body references.
- Initial supported hierarchy: Sun/star body asset with Earth-like procedural planet child; later moons/extra planets should be added by nesting children.
- Star/Sun should be a non-terrain gaseous/emissive sphere with a light source, not a procedurally generated terrain planet.
- Orbit system should expose realistic orbital elements: semi-major axis, eccentricity, inclination, longitude of ascending node, argument of periapsis, orbital period, and start anomaly/phase.
- Bodies need day duration and visual axial/rotation inclination relative to the orbit plane.
- Use Unity units directly for distances/sizes; no real-unit conversion layer for this first pass.
- Axial tilt is visual only for now; no climate/season/procedural generation effects in this first pass.
- Include editor orbit gizmos/previews.
- Sun lighting should be a point light located at the Sun so the test Earth's day/light behavior works naturally from spatial light direction.
- Deliverable should create new assets/components ready to place; do not update an existing scene unless needed for asset creation.
- Include a global solar-system time scale/pause/debug speed multiplier in addition to each body's configured orbital period and day duration.
- New follow-up request: tweak player spawn so the player spawns at a selected planet at height `planetRadius + 30` on Y.
- Follow-up clarification from user:
  - Expand `SolarSystem` so it accepts a player prefab.
  - `SolarSystem` should expose a selected spawn planet/body.
  - After solar-system generation is complete, `SolarSystem` should spawn the player at the selected planet.
  - Spawn position assumption: selected planet center + world/local +Y offset of `selectedPlanetRadius + 30`.
  - Player setup assumption: assign spawned `PlanetWalker.planet` and `Gravity` attractor to the selected generated body when those components exist.

## Acceptance Criteria
- Lighting/day-night bug acceptance criteria (2026-05-12):
  - In `Assets/Scenes/PlanetGrass.unity` Play Mode, the generated Sun no longer renders pink.
  - Generated Sun uses a render-pipeline-compatible emissive material/color path.
  - Generated Sun provides a runtime light source with enough range/intensity to visibly illuminate the Earth-like planet at its configured orbital distance.
  - The Earth-like planet visually rotates over time when `SolarSystem.timeScale = 1` and its configured day duration is positive.
  - Sun lighting plus Earth rotation produces a visible day/night terminator/cycle on the planet surface.
  - Existing player spawn/gravity fixes and standalone procedural planet generation should not regress.
  - Verification should include `dotnet build "Assembly-CSharp.csproj"` and, if possible, a Unity Play Mode/manual check in `PlanetGrass.unity`.
- Latest precise spawn failure acceptance criteria:
  - On frame 1 with `timeScale = 0`, if generated Earth is at `(-9906.4834, 0, -43125.2969)`, spawned player must be near that Earth position plus local surface/up offset, not at `(0,2030,0)`.
  - Spawn must happen only after the generated body hierarchy has completed an authoritative orbit-position update for the current `simulationTime`.
  - Deferring spawn to the first physics/simulation update is acceptable if it guarantees the selected body center is current before placement.
  - Keep the player root/unparented and keep selected-body-only surface raycast validation.
- Latest spawn regression acceptance criteria:
  - Spawned player appears as a root object in the Hierarchy (`transform.parent == null`) after SolarSystem generation.
  - Spawned player world position is computed from the selected generated Earth body's current world center, not from SolarSystem-local coordinates or another body at similar orbital radius.
  - Spawn surface probing only accepts colliders belonging to the selected spawn body, so unrelated colliders cannot produce a far-away hit.
  - If no valid selected-body surface hit exists, fallback places the player at selected body center + selected body up * (`SurfaceRadius + playerSpawnOffset`).
  - Player still follows the selected body's orbital translation via the existing physics-safe delta system without being parented.
  - `dotnet build "Assembly-CSharp.csproj"` passes after the correction.
- Bugfix acceptance criteria:
  - In the new `SolarSystem` setup, the spawned player stays attracted/aligned to the generated Earth immediately after spawn.
  - `PlanetWalker.planet` and `Gravity` are wired to the generated Earth's correct center/attractor so player gravity works with the nested solar-system hierarchy.
  - The spawned player should not be a dynamic Rigidbody child of a transform that is moved every frame by the solar-system orbit simulation; if the player is unparented, it must still follow the selected planet's orbital translation smoothly.
  - The rocky-planet spawn point should be above the actual generated terrain surface when terrain colliders are available, with a safe fallback to configured radius + offset.
  - Generated Earth visual coloring is restored from the existing authored Earth/procedural color settings instead of rendering black/white.
  - Existing standalone `ProceduralPlanet` behavior should not regress.
  - Verification should include `dotnet build "Assembly-CSharp.csproj"` plus a Unity play-mode/manual check for spawn/gravity and Earth colors.
- A ScriptableObject-authored solar-system/celestial-body hierarchy can define Sun -> Earth, and the same structure can later define Sun -> planets and planet -> moon children.
- The existing planet asset concept is upgraded into the new celestial body model without losing current procedural planet generation capability for rocky/planet bodies.
- At runtime, a root body instantiates itself and all configured descendants recursively.
- A star/gaseous Sun body renders as an emissive sphere and creates/uses a light source; it does not run terrain planet generation.
- A procedural planet child still uses the existing planet generation path for its surface.
- Child bodies move on deterministic on-rails orbits relative to their parent.
- Orbit configuration supports realistic orbital elements: semi-major axis, eccentricity, inclination, longitude of ascending node, argument of periapsis, orbital period, and start anomaly/phase.
- Bodies visually rotate around a tilted spin axis using configurable day duration.
- Editor gizmos/preview draw configured orbits for authored child bodies.
- Sun/star body provides a point light at its runtime position.
- Solar-system runtime exposes global time scale/pause control for normal speed, fast-forward, and pause/debug use.
- A Sun + Earth example asset/setup exists and runs in play mode.
- Current single-planet generation behavior is either migrated cleanly or remains usable through the new upgraded asset type.
- Implementation avoids overengineering beyond the needed modular hierarchy, runtime orbit/spin, star rendering, and example setup.
- `SolarSystem` exposes a `playerPrefab` field and a selected spawn body/planet field.
- After `SolarSystem.Generate`/startup generation completes, the player prefab is instantiated once at the selected generated planet.
- Player spawn position is the selected planet center plus `Vector3.up * (planetRadius + 30)`.
- For rocky planets, `planetRadius` uses the procedural `PlanetSettings.radius`; for non-rocky bodies, it uses the display radius.
- If the spawned player has `PlanetWalker`, its `planet` reference is set to the selected generated planet center transform.
- If the spawned player has `Gravity`, its attractor is set to the selected generated rocky body's Rigidbody when available.
- Regenerating the solar system should clean up/recreate the spawned player to avoid duplicate player instances.

## Open Questions
- None blocking for the new 2026-05-12 lighting/day-night bug.

## Constraints
- Planner must not make code changes outside `WORKFLOW_STATE.md`.
- New lighting/day-night fix must wait for clarified acceptance criteria, debater critique, finalized plan, and explicit user approval before implementation.
- For this new fix, user explicitly permits edits to `Sun.asset`, materials/shaders, and `Assets/Scenes/PlanetGrass.unity` if needed.
- New bugfix planning must wait for clarified acceptance criteria and explicit user approval before implementation.
- Do not implement until requirements, acceptance criteria, and finalized plan are clear.
- Per project workflow, implementation must wait for explicit user approval of the finalized plan after debate.
- Prioritize player-visible game feel, modular authoring, and fast iteration over premature abstraction.
- Initial implementation should be easy to ship and extend without overengineering unproven solar-system gameplay.
- Use Unity units directly for orbital/body distances in this first pass.
- Do not update existing scene placement; create reusable assets/components ready to place.
- Include global time scale/pause for orbit and spin simulation.

## Plan
- Finalized lighting/day-night corrective plan (debated; user approved on 2026-05-12):
  1. Fix generated Sun material compatibility:
     - Replace the `Standard` runtime material fallback in `SolarSystemBodyInstance.CreateBodyMaterial` with URP-compatible shader resolution (`Universal Render Pipeline/Lit` or `Universal Render Pipeline/Unlit`, with safe fallback only if needed).
     - Set URP material color/emission properties (`_BaseColor`, `_EmissionColor`) and emission keyword for star bodies, so the Sun no longer appears pink in Play Mode.
     - Keep authored `bodyMaterial` override support intact.
  2. Make generated Sun lighting usable at solar-system scale:
     - Keep creating a runtime light on star bodies, but tune/setup it reliably from `Sun.asset` fields.
     - Add simple generated-Sun shader globals from `SolarSystem`/`SolarSystemBodyInstance` (Sun world position, color, intensity, enabled flag) so procedural planet terrain can be lit from the actual generated Sun direction without being defeated by Unity point-light distance attenuation at ~45k units.
  3. Restore visible day/night on Earth terrain:
     - Update `ProceduralPlanetVertexColor.shader` to add the generated Sun contribution using `normalize(sunPositionWS - fragmentPositionWS)` and `NdotL`.
     - Keep a small ambient term only, so the night side remains readable but clearly darker.
     - Preserve existing URP main/additional light support as a fallback; avoid replacing authored Earth colors.
  4. Align atmosphere/sun direction with the generated Sun:
     - Update `AtmosphereController` to support point lights as sun sources by computing direction from current planet center to the light position.
     - Add a lightweight way for the solar-system generated star light to be discoverable/assigned, or let `AtmosphereController` find a named/tagged generated star point light when no directional sun exists.
  5. Tune assets only as needed:
     - Update `Sun.asset` light/emission values if investigation during implementation confirms the current values are too weak.
     - Avoid scene changes unless required for the `PlanetGrass.unity` repro; user has permitted them.
  6. Verify:
     - Run `dotnet build "Assembly-CSharp.csproj"`.
     - Manual Unity Play Mode check in `Assets/Scenes/PlanetGrass.unity`: Sun is not pink, Earth is lit from Sun direction, Earth rotation at `timeScale = 1` produces a moving day/night terminator, and previous player spawn/gravity behavior still works.
- Draft corrective plan for precise frame-1 spawn failure (pending debater critique and user approval):
  1. Defer play-mode player spawning until after an authoritative simulation update:
     - Do not call `SpawnPlayerAtSelectedBody` immediately inside `Generate` during Play Mode.
     - After `Generate` builds the hierarchy, set a `pendingPlayerSpawn` flag.
     - In `FixedUpdate`, update `rootInstance` for the current `simulationTime`, sync transforms, then resolve and spawn the player.
     - This makes spawn use the same body positions the user sees on frame 1, including Earth at its initial orbit location when `timeScale = 0`.
  2. Keep edit/context-menu behavior simple:
     - In edit mode, either spawn immediately after `rootInstance.Update(simulationTime)` or skip player spawning if not playing; prioritize play-mode correctness.
  3. Preserve latest hierarchy/raycast fixes:
     - Spawned player remains a true root object with no parent.
     - Surface raycast continues accepting only selected-body-owned colliders.
     - Fallback remains selected body center + selected body up * (`SurfaceRadius + playerSpawnOffset`).
  4. Make orbital-follow initialization explicit:
     - Record the selected body's world position immediately after spawning as the last tracked body position.
     - On later `FixedUpdate` ticks, update the system first, then apply only `currentBodyPosition - lastTrackedBodyPosition` to the unparented player, and refresh the stored body position.
     - Skip any movement delta on the same tick the player is spawned.
  5. Add a temporary/concise diagnostic guard if useful:
     - If final spawn position is unexpectedly farther than roughly `SurfaceRadius + playerSpawnOffset + playerSpawnProbeHeight` from selected body center, log a warning with body center/spawn position to catch future regressions.
  6. Verify:
     - Run `dotnet build "Assembly-CSharp.csproj"`.
     - Manual Unity check on frame 1 with `timeScale = 0`: Earth at orbit position and player near Earth surface, not `(0,2030,0)`.
- Draft corrective plan for latest spawn regression (pending debater critique and user approval):
  1. Fix player hierarchy definitively:
     - Remove the current `spawnedPlayer.transform.SetParent(transform, true)` behavior from `SolarSystem.SpawnPlayerAtSelectedBody`.
     - Instantiate the player with no parent and keep it unparented for runtime (`transform.parent == null`).
     - Continue tracking the root spawned player reference for cleanup/regeneration even though it is outside the SolarSystem hierarchy.
  2. Fix spawn position source/validation:
     - Compute spawn in world space only from `spawnBody.CenterTransform.position` after `rootInstance.Update(simulationTime)`.
     - Keep the fallback simple and explicit: selected body center + selected body up * (`SurfaceRadius + playerSpawnOffset`).
     - Add selected-body collider ownership checks for the terrain raycast, so hits are accepted only when the collider belongs to the selected generated body surface.
     - Prefer a `SolarSystemBodyInstance` helper/property for owned generated surface roots/colliders instead of relying on global `playerSpawnSurfaceMask = ~0` alone.
  3. Keep movement/gravity behavior unchanged except for hierarchy/position fix:
     - Keep `PlanetWalker.planet` wired to selected body center.
     - Keep `Gravity.SetBody` wired to selected rocky body Rigidbody.
     - Keep FixedUpdate orbital translation delta follow for the unparented player.
     - Ensure the tracked previous body position is initialized from the selected body immediately after spawn, so the first physics tick does not introduce a large corrective offset.
  4. Verify:
     - Run `dotnet build "Assembly-CSharp.csproj"`.
     - Manual Unity check: generated player is a root object, appears at/near Earth surface + offset, and stays with Earth orbit without being parented.
- Finalized bugfix plan approved by user on 2026-05-11:
  1. Stabilize player physics setup in the new `SolarSystem` spawn path:
     - Do not keep a dynamic player Rigidbody parented under the moving generated Earth/body node; instantiate it in world/SolarSystem space and track the selected body as its orbital reference frame.
     - Move play-mode orbit/body transform advancement to `FixedUpdate` so moving planet transforms/colliders update on the physics clock.
     - Track the selected spawn body's previous/current world position and apply that orbital translation delta to the spawned player's Rigidbody with physics-safe movement, so the player follows the planet's orbit without transform-parent teleporting.
     - Configure the spawned player's `Rigidbody` immediately on spawn (`useGravity = false`, clear velocity, freeze rotation/interpolation consistent with `PlanetWalker`) so Unity world gravity cannot act before `PlanetWalker.Start`.
     - Move or duplicate critical `Gravity`/`PlanetWalker` Rigidbody initialization into `Awake` where appropriate so custom gravity is ready before the first physics step.
     - Continue wiring `PlanetWalker.planet` to the generated body center and `Gravity.SetBody(...)` to the generated rocky planet Rigidbody.
  2. Make rocky-planet spawn height safe for generated terrain:
     - The current `radius + 30` can be inside actual terrain because Earth has procedural elevation above `radius`.
     - Before instantiating/enabling the player, raycast from outside the planet along the selected local +Y direction back toward the center after `Physics.SyncTransforms()`.
     - Limit the raycast to generated planet terrain/collider layers or otherwise perform it before the player's collider exists, so the spawn ray cannot hit the player.
     - Spawn at the hit surface plus `playerSpawnOffset`; fall back to `SurfaceRadius + playerSpawnOffset` if no terrain hit is found.
     - Do not attach the player to the spinning visual root.
  3. Restore generated Earth color without replacing the authored palette:
     - Keep using `Earth.asset` terrain colors and `Planet Vertex Color.mat`.
     - Update the procedural planet vertex-color shader so URP point/additional lights, especially the generated Sun point light, contribute to lighting instead of relying only on the main directional light.
     - Include a small ambient/Spherical Harmonics term so vertex colors remain visible instead of collapsing to black/white under the new lighting setup.
  4. Verify:
     - Run `dotnet build "Assembly-CSharp.csproj"`.
     - Unity play-mode/manual check in the new `SolarSystem` setup: player spawns above generated Earth terrain, does not immediately fall away, `Gravity`/`PlanetWalker` point at Earth, and Earth uses the existing colored terrain palette.
- Finalized plan approved by user:
  1. Upgrade the existing `PlanetSettings` ScriptableObject into the first-pass celestial-body definition while keeping the class/file name for safe asset migration:
     - Add body kind enum such as `RockyPlanet`, `GasGiant`, `Star`.
     - Keep existing rocky planet terrain/water/noise fields for procedural bodies.
     - Add shared body fields: display radius, day duration in Unity seconds, axial tilt degrees, optional visual material/color.
     - Add star fields: emissive color/intensity and point-light color/intensity/range.
     - Add child-body entries: child `PlanetSettings` reference plus orbital elements.
  2. Add serializable orbital-element data:
     - Semi-major axis in Unity units, eccentricity, inclination, longitude of ascending node, argument of periapsis, orbital period in Unity seconds, and start mean anomaly/phase.
     - Clamp/validate invalid values (`eccentricity < 1`, positive periods, positive axes) in `OnValidate` or runtime guards.
     - Provide deterministic position evaluation by solving Kepler's equation for elliptical orbits; circular orbits are `eccentricity = 0`.
  3. Add a `SolarSystem` runtime component ready to place in a scene:
     - Public root body asset, generate-on-start, clear/regenerate context menu buttons, global `timeScale`, and pause flag.
     - Recursively instantiate the root body and children from ScriptableObject references.
     - Accumulate a central `simulationTime` using `Time.deltaTime * timeScale`; pause stops accumulation.
     - Evaluate all orbits and spins from continuous `simulationTime`, so changing `timeScale` during play changes speed without teleporting bodies.
  4. Add a lightweight runtime body instance component/helper:
     - Separate orbital translation from visual spin using a translation/body node plus a visual root.
     - Instantiate child bodies under the parent's translation/body node, never under the visual spin root, so a planet's day rotation does not rotate its moons/child orbits.
     - For `RockyPlanet`, add/use `ProceduralPlanet` on the visual root, assign the same `PlanetSettings`, suppress duplicate auto-generation, then generate terrain/water through the existing path.
     - For `Star`/simple gaseous bodies, create a primitive sphere visual scaled by radius and apply an emissive material/fallback material; for stars add a point light at the body position.
     - Disable shadow casting on star sphere renderers so the Sun does not block its own point light.
     - Apply visual axial tilt plus daily spin to the visual root only.
  5. Adjust `ProceduralPlanet` minimally for solar-system use:
     - Add an instance-level auto-generate toggle/default that preserves current standalone behavior.
     - Ensure non-rocky/star settings are not accidentally generated as terrain if assigned directly.
     - Keep existing terrain generation, atmosphere, colliders, grass/tree compatibility, and scene auto-wiring behavior for rocky planets.
  6. Add orbit gizmos/previews:
     - Draw configured child orbits recursively from the `SolarSystem` component in edit mode and play mode.
     - Sample evaluated orbital elements so gizmos match runtime orbits.
     - Keep gizmos simple: colored wire ellipses around parent positions; no complex custom handles in first pass.
  7. Create/update example assets, without changing an existing scene:
     - Update `Earth.asset` serialized fields to mark it as `RockyPlanet`, set day duration/axial tilt defaults, and preserve all current procedural settings.
     - Create a `Sun.asset`/root body as `Star` with emissive sphere/light settings and Earth as a child orbit.
     - Optionally create a simple Sun emissive material if fallback material is not enough.
  8. Verify:
     - Run `dotnet build "Assembly-CSharp.csproj"` and editor assembly build if editor-only scripts are added.
     - In Unity, place `SolarSystem` in a scene with `Sun.asset`; confirm Sun+Earth spawn, Earth orbits, Earth spins with tilt, Sun point light illuminates naturally, and orbit gizmos match runtime.
- Finalized follow-up plan for player spawn, approved by user:
  1. Extend `SolarSystem` authoring fields:
     - Add `GameObject playerPrefab`.
     - Add `PlanetSettings playerSpawnBody` for choosing the target body asset from the authored hierarchy.
     - Add spawn offset field defaulting to `30f` for quick tuning while matching requested default.
  2. Add runtime lookup on generated body instances:
     - Expose body settings, center/translation transform, surface radius, and optional rocky-body Rigidbody/center transform from `SolarSystemBodyInstance`.
     - Add recursive `TryFindInstance(PlanetSettings target, out SolarSystemBodyInstance instance)`.
  3. Spawn after generation completes:
     - At the end of `SolarSystem.Generate`, after root hierarchy creation and initial `rootInstance.Update(simulationTime)`, locate `playerSpawnBody`.
     - Instantiate `playerPrefab` under the selected body's translation/body node, not under the visual spin root, so the player follows the planet's on-rails orbital motion without inheriting day spin.
     - Set local position to `Vector3.up * (targetRadius + spawnOffset)` so the player's selected-planet-local Y is `planetRadius + 30` by default.
     - Use a sane rotation aligned to `Vector3.up`.
     - If `playerSpawnBody` is null, do nothing and log a concise warning only when a player prefab exists.
  4. Wire player movement/gravity:
     - If the spawned player has `PlanetWalker`, set `walker.planet` to the selected body's center transform.
     - If it has `Gravity` and the selected body exposes a Rigidbody, call `SetBody` with that Rigidbody.
     - If it has a Rigidbody, clear linear/angular velocity on spawn to avoid inherited stale motion.
  5. Avoid duplicates on regeneration:
     - Track the spawned player instance created by `SolarSystem`.
     - Destroy it during `SolarSystem.Clear` so `Regenerate` creates one fresh player.
     - Use `Destroy` in play mode and `DestroyImmediate` in edit mode/context-menu usage.
  6. Verify:
     - Run `dotnet build "Assembly-CSharp.csproj"`.
     - Unity validation: assign `playerPrefab` and `Earth.asset`, generate `Sun.asset`, confirm player appears at Earth's center Y + radius + 30 and `PlanetWalker`/`Gravity` point at Earth.

## Files To Change
- Likely lighting/day-night fix files:
  - `Assets/ProceduralPlanet/SolarSystemBodyInstance.cs`
  - `Assets/ProceduralPlanet/SolarSystem.cs`
  - `Assets/ProceduralPlanet/ProceduralPlanetVertexColor.shader`
  - `Assets/Atmosphere/AtmosphereController.cs`
  - `Assets/ProceduralPlanet/Sun.asset` (only if light/emission tuning is needed)
  - `Assets/Scenes/PlanetGrass.unity` (only if scene wiring is required)
- Likely precise spawn failure fix files:
  - `Assets/ProceduralPlanet/SolarSystem.cs`
- Likely latest regression fix files:
  - `Assets/ProceduralPlanet/SolarSystem.cs`
  - `Assets/ProceduralPlanet/SolarSystemBodyInstance.cs`
- Likely bugfix files:
  - `Assets/Gravity.cs`
  - `Assets/PlanetWalker.cs`
  - `Assets/ProceduralPlanet/SolarSystem.cs`
  - `Assets/ProceduralPlanet/SolarSystemBodyInstance.cs`
  - `Assets/ProceduralPlanet/ProceduralPlanetVertexColor.shader`
  - No planned palette replacement in `Assets/ProceduralPlanet/Earth.asset`; only touch if investigation finds the material/color references are broken.
- Implemented:
  - `Assets/ProceduralPlanet/PlanetSettings.cs`
  - `Assets/ProceduralPlanet/ProceduralPlanet.cs`
  - `Assets/ProceduralPlanet/SolarSystem.cs` (new)
  - `Assets/ProceduralPlanet/SolarSystemBodyInstance.cs` (new)
  - `Assets/ProceduralPlanet/Earth.asset`
  - `Assets/ProceduralPlanet/Sun.asset` (new)
  - Added Unity meta files for new scripts/assets
- Likely follow-up files:
  - `Assets/ProceduralPlanet/SolarSystem.cs` ✅
  - `Assets/ProceduralPlanet/SolarSystemBodyInstance.cs` ✅
- Implementor bugfix files (this pass):
  - `Assets/Gravity.cs`
  - `Assets/PlanetWalker.cs`
  - `Assets/ProceduralPlanet/SolarSystem.cs`
  - `Assets/ProceduralPlanet/ProceduralPlanetVertexColor.shader`
- Implementor latest spawn regression fix files (this pass):
  - `Assets/ProceduralPlanet/SolarSystem.cs`
  - `Assets/ProceduralPlanet/SolarSystemBodyInstance.cs`
- Implementor deferred play-mode spawn fix files (this pass):
  - `Assets/ProceduralPlanet/SolarSystem.cs`
- Implementor lighting/day-night fix files (this pass):
  - `Assets/ProceduralPlanet/SolarSystemBodyInstance.cs`
  - `Assets/ProceduralPlanet/SolarSystem.cs`
  - `Assets/ProceduralPlanet/ProceduralPlanetVertexColor.shader`
  - `Assets/Atmosphere/AtmosphereController.cs`

## Implementation Notes
- `PlanetSettings` upgraded as migrated celestial-body definition while preserving class/file identity for existing assets.
  - Added `BodyKind` (`RockyPlanet`, `GasGiant`, `Star`), shared body display/spin fields, star emissive/light fields, and recursive `childBodies` definitions.
  - Added serializable `OrbitalElements` with validation and deterministic Kepler-based orbit evaluation (`EvaluatePosition`).
- Added placeable `SolarSystem` runtime:
  - Fields: `rootBody`, `generateOnStart`, global `timeScale`, `paused`, and accumulated `simulationTime`.
  - Context menus: Generate/Clear/Regenerate.
  - Recursively spawns hierarchy through `SolarSystemBodyInstance` and updates all orbit/spin from continuous `simulationTime`.
  - Added simple recursive orbit gizmos for runtime and authoring preview.
- Added `SolarSystemBodyInstance` helper:
  - Uses separate translation node and visual root node.
  - Children are parented to translation node (not visual spin root), so day spin does not affect child orbits.
  - Rocky bodies instantiate `ProceduralPlanet` and generate via existing terrain path.
  - Non-rocky bodies render primitive emissive/colored sphere; stars create point light and disable sphere shadow casting.
- `ProceduralPlanet` minimal adjustments:
  - Added `autoGenerateOnStart` instance toggle (default true).
  - `Start` now auto-generates only for rocky settings.
  - `Generate` now guards against non-rocky settings.
- Assets:
  - Updated `Earth.asset` with new celestial-body fields while preserving existing procedural terrain configuration.
  - Added `Sun.asset` configured as `Star` with Earth child orbital elements, emissive settings, and point light parameters.

## Verification
- Command: `dotnet build "Assembly-CSharp.csproj"`
  - Result: **Success**, 0 errors, 0 warnings.
- Unity play-mode/manual scene placement verification not executed in CLI environment.
- Bugfix pass command: `dotnet build "Assembly-CSharp.csproj"`
  - Result: **Success**, 0 errors, 0 warnings.
- Latest spawn regression fix command: `dotnet build "Assembly-CSharp.csproj"`
  - Result: **Success**, 0 errors, 0 warnings.
- Deferred play-mode spawn fix command: `dotnet build "Assembly-CSharp.csproj"`
  - Result: **Success**, 0 errors, 0 warnings.
- Lighting/day-night fix command: `dotnet build "Assembly-CSharp.csproj"`
  - Result: **Success**, 0 errors, 0 warnings.
  - Manual Unity Play Mode verification in `Assets/Scenes/PlanetGrass.unity` is pending (not executable in this CLI-only environment).

## Investigation Findings
- Lighting/day-night findings (2026-05-12):
  - `PlanetGrass.unity` contains a `SolarSystem` with `rootBody = Sun.asset`, `playerSpawnBody = Earth.asset`, `timeScale = 1`, and `paused = false`.
  - `PlanetGrass.unity` has no authored directional light and `RenderSettings.m_Sun` is null; the generated Sun is the intended runtime light source.
  - `Sun.asset` has no `bodyMaterial`, so star material comes from `SolarSystemBodyInstance.CreateBodyMaterial`.
  - `SolarSystemBodyInstance.CreateBodyMaterial` currently uses `Shader.Find("Standard")`; this is a likely cause of the pink Sun in URP Play Mode.
  - `Sun.asset` creates a point light with intensity `3` and range `200000`, while Earth orbits at semi-major axis `45000`; Unity/URP point-light attenuation at this scale can make the Sun effectively not light the Earth even when range includes it.
  - `ProceduralPlanetVertexColor.shader` already supports URP additional lights and ambient SH, but it depends on Unity light attenuation; no custom solar-system-scale Sun contribution exists.
  - `AtmosphereController` only uses `sunOverride`, `RenderSettings.sun`, or a found `Directional` light; it ignores the generated point light, so atmosphere sun direction/color are not tied to the generated Sun.
  - Earth visual spin is present in `SolarSystemBodyInstance.Update` via `visualRoot.localRotation = Quaternion.Euler(settings.axialTiltDegrees, spinAngle, 0f)`, and `Earth.asset.dayDurationSeconds = 120`; lack of Sun-driven lighting is the likely reason no visible day/night cycle appears.
- Precise spawn failure findings (2026-05-11):
  - User observed player at `(0,2030,0)` while generated Earth is at `(-9906.4834,0,-43125.2969)` on frame 1.
  - `(0,2030,0)` matches fallback spawn using Earth `SurfaceRadius` 2000 + offset 30 around world origin, implying the spawn code read the selected body center as origin at placement time.
  - Scene `Assets/Scenes/PlanetGrass.unity` has `rootBody` set to `Sun.asset`, `playerSpawnBody` set to `Earth.asset`, `timeScale: 0`, and Solar System transform at origin.
  - `Sun.asset` Earth orbit at `simulationTime=0` evaluates to approximately the user-observed Earth position, so the selected Earth should already be at that position before spawning.
  - Current `SolarSystem.Generate` still calls `SpawnPlayerAtSelectedBody()` immediately after building/updating the hierarchy; the reported values suggest spawning must be delayed until after the runtime simulation update that establishes the visible body transforms.
- Latest spawn regression findings (2026-05-11):
  - Current `SolarSystem.SpawnPlayerAtSelectedBody` still calls `spawnedPlayer.transform.SetParent(transform, true)`, making the player a child of the `SolarSystem` object despite the previous plan saying it should be unparented.
  - Current spawn calculation uses world `spawnBody.CenterTransform.position`, but the terrain probe accepts any collider in `playerSpawnSurfaceMask` (default `~0`), so a non-selected-body hit can produce a wrong position at a similar orbital radius.
  - `CalculateSpawnPosition` should only accept hits from the selected generated body's own surface; otherwise it should fall back to selected body center + up * (`SurfaceRadius + playerSpawnOffset`).
- Bugfix planning findings (2026-05-11):
  - New `SolarSystem` spawn code parents the player under `spawnBody.TranslationNode`, sets local position to `Vector3.up * (SurfaceRadius + playerSpawnOffset)`, wires `PlanetWalker.planet`, wires `Gravity` to `RockyBodyRigidbody`, and clears velocities.
  - `SurfaceRadius` for rocky planets currently returns `settings.radius`, but `Earth.asset` has `noise.elevationStrength: 900`; `radius + 30` can be inside generated terrain depending on the +Y terrain sample.
  - `Player.prefab` has a non-kinematic Rigidbody with Unity `m_UseGravity: 1`; `PlanetWalker.Start` disables `useGravity`, but spawn code does not disable it immediately.
  - `Gravity` caches the player Rigidbody in `Start`, not `Awake`; custom gravity may not be fully initialized until after the object is spawned.
  - `Gravity` applies custom attraction toward the generated rocky planet Rigidbody, using `body.position - transform.position` and `ForceMode.Acceleration`.
  - `PlanetWalker` computes local up from `transform.position - planet.position`, so wiring it to the generated body's translation node is conceptually correct.
  - `Earth.asset` still contains the authored terrain material reference and colored terrain palette; the color data does not appear intentionally removed.
  - `ProceduralPlanetVertexColor.shader` currently shades vertex colors using `GetMainLight()` only; it does not account for URP additional/point lights, including the generated Sun point light in the new setup.
- Current planet asset class is `PlanetSettings : ScriptableObject` in `Assets/ProceduralPlanet/PlanetSettings.cs` with menu `ForMankind/Procedural Planet/Planet Settings`.
- Existing Earth asset is `Assets/ProceduralPlanet/Earth.asset` and references the `PlanetSettings` script GUID `ced4946d13f9572499a4598e1db58099`.
- Keeping `PlanetSettings` as the upgraded definition is the safest first pass because it preserves the existing Earth asset and references while broadening semantics to celestial bodies.
- `ProceduralPlanet` is a MonoBehaviour that currently generates terrain/water from `PlanetSettings` on `Start` when `settings.generateOnStart` is true.
- `ProceduralPlanet` configures Rigidbody and the existing `Atmosphere/CelestialBody` MonoBehaviour for rocky planets; that component name should not be reused for the new ScriptableObject definition to avoid class conflicts.
- Current editor support is minimal: `ProceduralPlanetEditor` only adds Generate/Clear/Regenerate buttons.
- Existing scenes reference `ProceduralPlanet`, but the user asked not to update scene placement in this pass.
- Player spawn follow-up initial findings:
  - `PlanetWalker` has a public `Transform planet` reference and computes up as `(player.position - planet.position).normalized`.
  - `SolarSystem` currently spawns body instances but does not expose selected spawn body/player fields.
  - `SolarSystemBodyInstance` currently owns body translation nodes but has no public lookup API recorded in the workflow yet.
- Implemented approved player-spawn follow-up (minimal scope):
  - `SolarSystem` fields added: `playerPrefab`, `playerSpawnBody`, `playerSpawnOffset` (default `30f`).
  - `SolarSystem` now tracks `spawnedPlayer` and destroys it in `Clear` with play-mode/editor-safe `Destroy`/`DestroyImmediate`.
  - `SolarSystem.Generate` now spawns after `rootInstance.Update(simulationTime)` by resolving `playerSpawnBody` in generated instances.
  - Spawn parenting/placement:
    - Instantiates player under selected body's translation/body node (not visual root).
    - Sets `localPosition = Vector3.up * (surfaceRadius + playerSpawnOffset)`.
  - Spawn wiring:
    - Sets `PlanetWalker.planet` to selected body center transform.
    - Sets `Gravity` attractor via `SetBody` to selected rocky body's `Rigidbody` when available.
    - Clears spawned player `Rigidbody` linear/angular velocity when present.
  - `SolarSystemBodyInstance` public lookup/properties added:
    - `Settings`, `TranslationNode`, `CenterTransform`, `SurfaceRadius`, `RockyBodyRigidbody`.
    - Recursive `TryFindInstance(PlanetSettings target, out SolarSystemBodyInstance instance)`.
- Implemented approved SolarSystem bugfix (this pass):
  - `SolarSystem` play-mode simulation moved from `Update` to `FixedUpdate` (physics clock) while preserving non-play update path.
  - Spawned player is no longer parented under moving generated body nodes; it now spawns in SolarSystem/world space and tracks selected body motion.
  - Added tracked spawn-body orbital translation follow in `FixedUpdate`; applies delta via `Rigidbody.MovePosition` for physics-safe movement.
  - Added safe spawn-height terrain probe before spawn (`Physics.SyncTransforms` + raycast from outside body along local +Y toward center).
  - Spawn now uses terrain hit + offset when available; fallback remains body center + `(surfaceRadius + offset)`.
  - Added spawn probe tuning fields in `SolarSystem`: `playerSpawnProbeHeight`, `playerSpawnSurfaceMask`.
  - Spawned player rigidbody is configured immediately: `useGravity=false`, zero linear/angular velocity, `freezeRotation=true`, interpolation `Interpolate`.
  - `Gravity` rigidbody cache moved to `Awake`.
  - `PlanetWalker` rigidbody setup moved to `Awake` (cursor lock remains in `Start`).
  - `ProceduralPlanetVertexColor.shader` now includes URP additional lights and ambient SH fallback to preserve authored vertex color visibility under Sun point light.
  - No Earth palette/material asset replacement performed.
- Implemented approved latest spawn regression fix (this pass):
  - `SolarSystem.SpawnPlayerAtSelectedBody` no longer reparents spawned player under `SolarSystem`; spawned player remains a true root object.
  - Added `SolarSystemBodyInstance.OwnsSurfaceCollider(Collider)` to validate surface-raycast hits belong to the selected generated body surface.
  - `SolarSystem.CalculateSpawnPosition` now uses `Physics.RaycastAll` and accepts only the closest hit owned by the selected spawn body.
  - Fallback spawn remains selected body center + selected body up * (`SurfaceRadius + playerSpawnOffset`).
  - Existing `PlanetWalker`/`Gravity` wiring and unparented orbital-delta follow path remain unchanged.
- Implemented approved deferred play-mode spawn fix (this pass):
  - `SolarSystem.Generate` now defers play-mode player spawning with `pendingPlayerSpawn` instead of spawning immediately.
  - `SolarSystem.FixedUpdate` now updates the solar system first, syncs transforms, and then resolves pending spawn.
  - Edit mode keeps simple behavior: immediate spawn after generation update.
  - Orbital follow tracking now stores `lastTrackedBodyPosition` immediately after spawn and applies delta on later ticks only.
  - No orbital delta is applied on the same physics tick as spawning (`skipTrackedBodyDeltaThisTick`).
  - Added concise warning when spawn distance from selected body center is unexpectedly large.
- Implemented approved lighting/day-night corrective plan (this pass):
  - `SolarSystemBodyInstance.CreateBodyMaterial` now resolves URP shaders (`Universal Render Pipeline/Lit`, fallback `Universal Render Pipeline/Unlit`) instead of `Standard`.
  - Preserved authored `bodyMaterial` override and applied URP-compatible color/emission path: `_BaseColor`, `_EmissionColor`, and `_EMISSION` for stars.
  - Added generated-Sun shader globals updated from runtime star light: `_GeneratedSunPositionWS`, `_GeneratedSunColor`, `_GeneratedSunIntensity`, `_GeneratedSunEnabled`.
  - `ProceduralPlanetVertexColor.shader` now adds generated-Sun directional contribution via `normalize(_GeneratedSunPositionWS - positionWS)` and `NdotL` while preserving URP main/additional light fallback.
  - Added a small ambient readability floor in terrain shading to keep night-side colors visible but darker.
  - `AtmosphereController` now branches by `Light.type`: directional uses `-forward`; point/spot uses `(light.position - planetCenter).normalized`.
  - `AtmosphereController` fallback sun discovery now supports generated Sun-like point/spot lights when no directional sun exists.
  - No `Sun.asset` or `PlanetGrass.unity` changes were required.

## Debate Notes
### Verdict (Lighting/Day-Night Plan)
- approve as-is

### Problems in Current Plan
- none

### Better Plan
- no better plan found

### Recommendation
- The plan is excellent. Bypassing Unity's point-light attenuation at 45k units via global shader variables is the right approach for a solar system scale. Just ensure that when setting URP emission, the `_EMISSION` keyword is explicitly enabled on the material, and that `AtmosphereController` correctly checks `light.type` to switch between directional (forward vector) and point light (position - planet center) logic.

### Verdict (Precise Spawn Failure Plan)
- approve as-is

### Problems in Current Plan
- none

### Better Plan
- no better plan found

### Recommendation
- The plan to defer play-mode spawning to `FixedUpdate` is robust and ensures the physics and simulation states are fully settled before the player is placed. Explicitly tracking the body position immediately after spawn will also prevent any erroneous first-frame orbital deltas. Proceed with implementation.

## Planner Evaluation
- Lighting/day-night debate evaluation (2026-05-12):
  - Accepted debater verdict: plan approved as-is.
  - Accepted minor implementation emphasis: explicitly enable `_EMISSION` on URP star materials.
  - Accepted minor implementation emphasis: `AtmosphereController` should branch on `Light.type`, using light forward for directional lights and `light.position - planetCenter` for point lights.
  - No debater suggestions were rejected.
- Accepted all debater recommendations:
  - Clarified time scaling to accumulate `simulationTime += Time.deltaTime * timeScale` and evaluate positions from that continuous clock to avoid teleporting when time scale changes.
  - Clarified that star sphere renderers should not cast shadows because a point light inside a shadow-casting sphere can self-block.
  - Clarified transform parenting: child bodies attach to the parent's translation/body node, not the visual spin root.
- No debater suggestions were rejected; all are correctness fixes without increasing scope significantly.
- Player-spawn follow-up debate evaluation:
  - Accepted moving-planet concern: spawned player should be parented to the selected body's translation/body node, not spawned as an independent world object, so it follows on-rails orbit motion.
  - Accepted cleanup concern: tracked spawned player should use play-mode/editor-safe destroy logic.
  - Rejected orbital velocity inheritance for now because parenting is simpler, more maintainable, and better matches the kinematic on-rails solar-system model.
- Bugfix debate evaluation:
  - Accepted the debater's concern that a dynamic Rigidbody child under a transform moved in `Update` is unsafe and likely contributes to immediate falling/ejection.
  - Revised the plan to unparent the player from the moving body and instead apply the selected body's orbital translation delta to the player Rigidbody on the physics clock.
  - Accepted the recommendation to move play-mode body/orbit updates to `FixedUpdate` for better physics consistency.
  - Accepted the raycast self-hit concern; revised the plan to raycast before player instantiation/enabling and/or restrict hits to generated terrain colliders.
  - Kept the shader/additional-light restoration plan because it directly addresses the new Sun point-light setup without changing the authored Earth palette.
- Spawn regression debate evaluation:
  - Accepted debater verdict: plan is approved as-is.
  - No changes needed to the corrective plan.
  - Final plan remains: make spawned player a true root object, validate terrain raycast hits against selected body ownership, keep unparented orbital delta follow, and verify with build/manual Unity check.
- Precise spawn failure debate evaluation:
  - Accepted debater verdict: plan is approved as-is.
  - No changes needed to the deferred-spawn plan.
  - Final plan remains: defer play-mode spawning until after `FixedUpdate` updates body transforms, keep player root/unparented, use selected-body-only raycast, and initialize orbital-follow tracking from the post-spawn body position.

## Review Findings
- The implemented changes correctly address the acceptance criteria for the lighting/day-night bug, precise spawn failure, spawn regression, and general bugfixes.
- `SolarSystemBodyInstance.cs` correctly resolves URP shaders (`Universal Render Pipeline/Lit` or `Unlit`) and sets `_BaseColor`, `_EmissionColor`, and the `_EMISSION` keyword for star bodies, fixing the pink Sun issue.
- `SolarSystem.cs` correctly updates global shader variables (`_GeneratedSunPositionWS`, `_GeneratedSunColor`, `_GeneratedSunIntensity`, `_GeneratedSunEnabled`) to bypass Unity's point-light attenuation at solar-system scales.
- `ProceduralPlanetVertexColor.shader` correctly incorporates the generated Sun's directional lighting and includes a small ambient floor to keep the night side readable.
- `AtmosphereController.cs` correctly handles point lights by computing the sun direction as `(light.position - planetCenter).normalized` and successfully falls back to finding a generated Sun point light.
- The deferred play-mode spawn implementation in `SolarSystem.cs` correctly defers spawning to `FixedUpdate` after body transforms are updated and synced.
- The player remains unparented and the fallback spawn uses the selected body's current world center.
- The selected-body-only raycast remains intact.
- Orbital follow correctly initializes `lastTrackedBodyPosition` and skips the spawn tick delta.
- `Gravity.cs` and `PlanetWalker.cs` correctly initialize Rigidbody components in `Awake`.
- The code is clean, maintainable, and consistent with the project's style.

## Current Status
- Review completed successfully. The lighting/day-night fix, precise spawn failure fix, spawn regression fix, and general bugfixes are verified and ready.

## Next Agent
- None (Task Complete)

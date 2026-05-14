# Procedural Planet Implementation

# Physically Based Volumetric Atmosphere

- [x] Add profile/controller globals for direct volumetric raymarch settings.
- [x] Rewrite the atmosphere composite shader as a depth-clamped full-screen raymarcher.
- [x] Move atmosphere rendering after transparents so depth-writing water occludes the volume.
- [x] Remove generated atmosphere shell mesh/material integration entirely.
- [x] Verify C# compilation and record Unity Editor validation requirements.

## Physically Based Volumetric Atmosphere Plan

- Replace the hybrid LUT plus shell atmosphere with one full-screen pass that reconstructs world rays from camera depth.
- Clamp each raymarch interval by atmosphere sphere entry/exit, scene depth, and the planet ground sphere so terrain and depth-writing water terminate the volume.
- Support cameras inside and outside the atmosphere with the same interval math.
- Use exponential altitude density, RGB Rayleigh scattering, scalar Mie scattering, Mie anisotropy, and sun-ray optical depth for sunset/terminator behavior.
- Add stable per-pixel jitter to the first view sample to hide banding at the balanced default of 32 steps.
- Preserve existing artistic controls where useful, but retune defaults toward a better physical look.

## Physically Based Volumetric Atmosphere Review

- Replaced the RenderGraph atmosphere feature with a single post-transparent full-screen pass that reads active color/depth, guards against backbuffer sampling, and writes through an intermediate texture.
- Set the PC renderer to always use an intermediate texture so the post-transparent atmosphere pass can safely sample scene color after depth-writing water renders.
- Rewrote `Hidden/FullScreen/AtmosphereComposite` as a direct volumetric raymarcher with scene-depth clamping, ground-sphere clamping, camera-inside support, RGB Rayleigh, scalar Mie, sun optical-depth marching, sky/background composition, and stable per-pixel dithering.
- Added `densityFalloffScale`, scalar `mieScatteringCoefficient`, and balanced `raymarchStepCount = 32` profile controls, and updated the Earth profile defaults for the new model.
- Removed procedural atmosphere shell generation/material handling and deleted the shell shader asset; legacy cleanup still destroys previously generated shell meshes on regeneration.
- Verified `dotnet build "ForMankind.sln"` succeeds with 0 errors and 0 warnings.
- Unity shader import, Frame Debugger validation, water-depth occlusion, and Play Mode visual tuning still need to be checked in the Editor.

# Atmosphere Shell Depth Integration

- [x] Add a true outer-sphere atmosphere shader using spherical ray intersections and scene-depth clamping.
- [x] Generate an atmosphere shell mesh for rocky planets at sea-level radius plus atmosphere height.
- [x] Make transparent water contribute depth before atmosphere rendering so it occludes the shell.
- [x] Reduce the existing full-screen composite to depth-clamped surface aerial perspective only.
- [x] Verify C# compilation and record Unity Editor validation requirements.

## Atmosphere Shell Depth Integration Plan

- Keep `AtmosphereController` globals as the single active-body source of truth.
- Render the halo from a real shell mesh instead of a full-screen sky/limb approximation.
- Clamp shell volume integration by `_CameraDepthTexture` and the sea-level planet sphere so atmosphere never integrates behind terrain or water.
- Preserve surface haze, but only where the camera ray has a valid atmosphere segment before the scene depth hit.
- Keep water visually transparent while adding depth participation for atmosphere occlusion.

## Atmosphere Shell Depth Integration Review

- Added `ForMankind/Atmosphere Shell`, a transparent outer-sphere shader that ray-marches only the valid atmosphere segment, clamps against `_CameraDepthTexture`, and stops at the sea-level planet sphere.
- Procedural rocky planets now generate an `Atmosphere Shell` child mesh at `settings.radius + atmosphereHeight` with dedicated shell tessellation and use the shell shader through a generated fallback material.
- Generalized the water sphere mesh generator into a reusable sphere mesh path for water and atmosphere shells.
- Updated water to write depth during its transparent pass and added a `DepthOnly` pass so it can occlude the later atmosphere shell.
- Changed the full-screen atmosphere composite so sky pixels pass through unchanged and opaque/transparent scene pixels receive only depth-clamped surface aerial perspective.
- Corrected that sky pass-through by restoring in-atmosphere sky-view rendering and space background replacement, then moved the composite pass to `BeforeRenderingTransparents` so the shell limb renders afterward instead of being overwritten.
- Verified `dotnet build "ForMankind.sln"` succeeds with 0 errors and 0 warnings.
- Unity shader import and Play Mode validation still need to confirm shell shader compilation, water depth occlusion, stable 3D limb silhouette, and acceptable surface haze strength.

# 64-bit Spatial Architecture Replacement

- [x] Add a 64-bit simulation core (`Vector3d`, universe pose, floating origin manager, and origin-shift participants).
- [x] Add inertial/reference-frame runtime (`ReferenceFrame`, `ReferenceFrameManager`, body frame provider).
- [x] Implement a new spherical `PlayerKinematicMotor` with dynamic gravity alignment, spherecast grounding, and dynamic-rigidbody pushing.
- [x] Wire `SolarSystem`/`SolarSystemBodyInstance` spawn and body updates to the new systems with the legacy movement/gravity stack removed.
- [x] Run C# build verification and record implementation review notes.

## 64-bit Spatial Architecture Replacement Plan

- Keep authoritative body/player motion in 64-bit space and project into Unity local float space each physics tick.
- Add explicit body surface/orbital frames so grounded locomotion is frame-relative and momentum transitions are mathematically correct.
- Introduce a new kinematic motor that supports spherical worlds and pushes dynamic rigidbodies while inheriting/releasing moving-surface momentum.
- Integrate with existing `SolarSystem` generation/spawn flow using the new components directly and remove legacy `PlanetWalker`/`Gravity` behavior.

## 64-bit Spatial Architecture Replacement Review

- Added `Assets/SpaceSimulation` with `Vector3d`, `UniversePose`, `UniverseManager`, origin-shift participants, reference frames, `UniverseBody`, `UniverseRigidbody`, `DynamicGravityAligner`, and `PlayerKinematicMotor`.
- Refactored generated solar-system body instances so on-rails body position/velocity are evaluated in 64-bit space and projected into Unity transforms through `UniverseBody`.
- Replaced `PlanetWalker` and `Gravity` with `PlayerKinematicMotor`; updated the player prefab and legacy scene references to use the new motor or `UniverseRigidbody` where appropriate.
- Removed old scene/prefab references to the deleted movement/gravity scripts; grep finds no remaining `PlanetWalker` or legacy `Gravity` script references.
- Verified `dotnet build "Assembly-CSharp.csproj"` succeeds with 0 errors and 0 warnings.

# Fractal Tree GPU Rescue Finish

- [x] Stabilize the existing Burst bake path and make it the default runtime tree library bake.
- [x] Keep first-pass LOD3 as the current crossed billboard mesh instead of adding baked impostor textures.
- [x] Keep tree placement CPU-generated for this pass, preserving suitability, spacing, chunking, and interaction pooling behavior.
- [x] Add GPU tree culling, LOD bucketing, indirect rendering, and proxy-only shadow rendering.
- [x] Replace trunk and foliage shadow casting with generated shadow proxy meshes.
- [x] Verify C# compilation and document Unity Editor profiling/visual validation requirements.

## Fractal Tree GPU Rescue Finish Plan

- First harden `FractalTreeBurstBaker` so generated LOD and proxy meshes are deterministic, budget-safe, and cleanup-safe.
- Then wire `FractalTreeLibrary.Bake` to use the Burst bake result by default while keeping the managed generator available for preview fallback.
- Add persistent tree GPU buffers and a `TreeCull.compute` path modeled after the existing grass indirect renderer.
- Convert tree shaders to consume indirect instance data by `SV_InstanceID`, while preserving existing color, wind, and ground-blend behavior.
- Draw visible tree LOD buckets and shadow proxy buckets indirectly, and keep active pooled interactive trees hidden from the indirect path.

## Fractal Tree GPU Rescue Finish Review

- Hardened `FractalTreeBurstBaker` with cleanup-safe native allocation handling, fixed terminal-cluster measurement RNG order, added mesh-vertex budget checks, and corrected shadow-proxy local-space/basis generation.
- Made `FractalTreeLibrary.Bake` use the Burst baker by default and expose LOD, billboard, and shadow-proxy meshes while preserving LOD0 meshes for interactive pooled objects.
- Added `TreeCull.compute`, per-bucket visible buffers, indirect draw args, GPU frustum/backside/distance culling, LOD bucketing, and shadow-proxy bucketing.
- Converted tree trunk/leaf shaders to support `_TREE_INDIRECT` structured-buffer rendering while keeping normal instanced property rendering for pooled interactive GameObjects.
- Removed normal trunk/leaf shadow caster passes and added a dedicated `ForMankind/Tree Shadow Proxy` shader/material for proxy-only shadows.
- Preserved CPU tree placement and interaction pooling; active pooled trees are hidden from indirect color rendering but still participate in proxy shadow rendering.
- Verified `dotnet build "ForMankind.sln"` succeeds with 0 errors and 0 warnings. Unity shader import, Play Mode visuals, and Profiler/Frame Debugger validation still need to run in the Editor.

# Fractal Tree Billboard Impostor Polish

- [ ] Add simplified LOD1/LOD2 foliage proxy generation so mid-distance trees keep a foliage mass.
- [ ] Bake 256px runtime neutral-mask billboard atlases per tree profile/variant.
- [ ] Add a dedicated indirect billboard impostor shader that tints baked masks from per-instance trunk/leaf colors.
- [ ] Route final tree LOD buckets through the baked billboard material and per-variant atlas rects.
- [ ] Verify C# compilation and document Unity shader/import/profiling validation requirements.

## Fractal Tree Billboard Impostor Polish Plan

- Keep CPU tree placement and the existing GPU indirect culling/render buckets unchanged.
- Keep billboard baking runtime-only: no `AssetDatabase`, no saved generated textures, and all generated objects use transient cleanup.
- Bake a neutral mask atlas from generated LOD0 meshes using a hidden orthographic camera at 256px per variant.
- Use a billboard-specific shader instead of the leaf shader for the final LOD so the tree silhouette is represented by the baked atlas, not repeated foliage texture.
- Preserve the performance win by keeping LOD2 foliage to a tiny proxy mesh and final LOD to one impostor draw per variant.

# Fractal Tree Planet Scatter Migration

- [x] Add planet scatter placement, suitability, color, leaf mesh, and interaction fields to `FractalTreeProfile`.
- [x] Update fractal foliage generation so assigned leaf meshes are optional and procedural cards remain the fallback.
- [x] Apply fractal profile tints and cluster material properties in preview and planet rendering paths.
- [x] Migrate `PlanetTreeSystem` and `PlanetTreeRenderer` to consume `FractalTreeProfile` / `FractalTreeLibrary` only.
- [x] Remove the old `PlanetTreeProfile` tree skeleton, mesh baker, variant library, and legacy preview/editor code.
- [x] Leave scene tree profile arrays empty for manual assignment and fill the fractal profile assets with sensible density/suitability values.
- [x] Verify C# compilation and record remaining Unity Editor validation.

## Fractal Tree Planet Scatter Migration Plan

- Preserve `PlanetTreeSystem` and `PlanetTreeRenderer` names to avoid scene component churn while replacing their internals with the fractal system.
- Keep profile assignment manual-only; migrated scenes should not auto-populate fractal profile references.
- Move all scatter rules into `FractalTreeProfile` so each profile fully describes mesh generation, placement, suitability, colors, and interaction behavior.
- Use `FractalTreeLibrary` as the only runtime variant source, with bark on submesh 0 and foliage on submesh 1 when available.
- Keep existing chunking, culling, instancing, pooling, removal, and collider behavior because those systems are already independent of the old skeleton generator.
- Delete legacy generator files only after the renderer no longer references them.

## Fractal Tree Planet Scatter Migration Review

- Migrated `PlanetTreeSystem` to expose `FractalTreeProfile[]` while preserving the component name and scene-facing settings.
- Migrated `PlanetTreeRenderer` to bake `FractalTreeLibrary` variants, render fractal bark/foliage submeshes, and keep existing chunking, culling, instancing, interaction pooling, removal, and generated colliders.
- Added placement, suitability, forest-noise, color, leaf mesh, and interaction fields directly to `FractalTreeProfile` with validation.
- Added optional custom leaf mesh support for terminal fractal foliage, with safe fallback to procedural cards when no mesh is assigned or an assigned mesh is unreadable.
- Added preview/runtime property-block support for trunk color, randomized leaf color, ground color, and cluster interior/edge material controls.
- Removed legacy profile, skeleton, mesh baker, variant library, and legacy preview/editor files.
- Cleared `PlanetGrass.unity` tree profiles to `[]` for manual assignment.
- Filled every curated fractal profile asset with explicit density, spacing, suitability, color, and cluster material values.
- Verified `dotnet build "ForMankind.sln"` succeeds with 0 errors and 0 warnings.
- Unity Editor profile import and Play Mode visual validation still need to run in the Editor.

# Clean-Slate Fractal Procedural Trees


- [x] Add standalone fractal tree profile/data models for runtime-baked variant libraries.
- [x] Implement deterministic recursive branch skeleton generation using radial-out growth context.
- [x] Generate transported branch rings and seamless cylindrical bark mesh with arclength UVs and branch collars.
- [x] Implement dual foliage paths: terminal spherical-normal cluster canopy and continuous pine shell foliage along branch rings.
- [x] Add runtime library and preview component for baking hero-tree variants during initialization.
- [x] Verify C# compilation and record remaining Unity visual validation.

## Clean-Slate Fractal Procedural Trees Plan

- Keep the new system isolated under `Assets/ProceduralPlanet/Trees/Fractal` so it can replace the existing tree path incrementally.
- Generate a compact recursive skeleton first, then reuse sampled ring data for both bark and pine shell foliage to avoid duplicate math.
- Treat radial-out growth as a generation context vector rather than planet-surface-normal alignment.
- Prioritize hero-tree fidelity: transported frames, arclength bark UVs, branch collars, smooth radius decay, spherical leaf-cluster normals, and alpha-shell pine foliage.
- Bake deterministic variant meshes at runtime initialization and render/reuse those variants per instance.

## Clean-Slate Fractal Procedural Trees Review

- Added `FractalTreeProfile` and serializable fractal/bark/foliage/LOD settings under `Assets/ProceduralPlanet/Trees/Fractal`.
- Added deterministic runtime data models, seed hashing, radial-out generation context, skeleton/terminal/ring structures, and a disposable generated asset wrapper.
- Implemented recursive branch generation with explicit stack traversal, smooth length/radius decay, radius conservation, radial-out tropism, droop, curvature, and deterministic terminal extraction.
- Implemented transported branch rings and a bark mesh builder with cylindrical UVs, branch collar scaling, caps, depth/height metadata in UV1, and separate bark/foliage submeshes.
- Implemented both foliage paths: spherical-normal terminal card clusters and continuous pine shell foliage generated directly from branch rings.
- Added `FractalTreeLibrary` for runtime-baked variant libraries and `FractalTreePreviewGenerator` for edit/play-mode previewing.
- Added profile generation budgets for segment, node, and mesh vertex limits to prevent runaway recursive profiles during runtime initialization.
- Verified `dotnet build "ForMankind.sln"` succeeds with 0 errors and 0 warnings.
- Unity Editor visual/material validation still needs to be checked after Unity imports the new assets.

## Fractal Tree Profile Library Review

- Reauthored the previous test `Acacia Profile 1.asset` into a real umbrella-acacia style profile with high lateral branching and a flattened canopy.
- Added a curated library of nine `FractalTreeProfile` assets under `Assets/ProceduralPlanet/Trees/Fractal/Profiles`.
- Included broadleaf, pine-shell, columnar, drooping, massive-trunk, palm, and rounded-canopy silhouettes: Acacia Umbrella, Ancient Oak Monarch, Highland Pine Spire, Silver Birch Column, Weeping Willow Veil, Mediterranean Cypress, Baobab Sentinel, Desert Fan Palm, and Red Maple Lantern.
- Added a short README describing the intended silhouette of each profile.
- Verified `dotnet build "ForMankind.sln"` still succeeds with 0 errors and 0 warnings.

# Tree Profile Preview Generator

- [x] Add a scene preview component that bakes one tree from a `PlanetTreeProfile`.
- [x] Add inspector buttons for regenerate, seed randomization, variant stepping, and clear.
- [x] Hook profile validation so preview objects can refresh while profile settings are tweaked.
- [x] Verify C# compilation and record Unity validation requirements.

## Tree Profile Preview Generator Plan

- Reuse the existing `TreeSkeletonGenerator` and `TreeMeshBaker` path so previews match runtime procedural trees.
- Keep generated preview meshes transient with `HideFlags.DontSave`, avoiding saved generated assets.
- Apply profile trunk/leaf materials plus material-property preview colors so existing instanced tree shaders render correctly on a normal `MeshRenderer`.
- Keep regeneration deterministic through planet seed, profile index, and variant index, with a randomize button for fast exploration.
- Add editor controls only in the existing `Editor` folder and keep runtime tree generation unchanged except for reusable preview hooks.

## Tree Profile Preview Generator Review

- Added `TreePreviewGenerator`, an edit-mode scene component that bakes a transient preview mesh from a `PlanetTreeProfile` using the existing skeleton and mesh baker.
- Added inspector controls and a `GameObject/ForMankind/Tree Preview` menu item for regeneration, variant stepping, seed randomization, and clearing.
- Added `PlanetTreeProfile.ProfileValidated` and `TreeVariantLibrary.GetVariantSeed` so previews can refresh from profile edits while matching runtime variant seeds.
- Verified `dotnet build "ForMankind.sln"` succeeds with 0 errors and 0 warnings.
- Unity Editor visual validation still needs to be checked with an assigned tree profile asset.

# Prefab-Based Procedural Tree Scatter

- [x] Add multi-definition tree config and runtime instance metadata.
- [x] Generate deterministic tree placements from generated planet faces using biome/noise rules.
- [x] Render distant trees with instanced batches and activate nearby pooled prefab objects for colliders/metadata.
- [x] Add URP leaf wind and trunk ground-blend shaders using authored vertex colors.
- [x] Wire the existing pine materials to the new shaders.
- [x] Verify C# compilation and record Unity validation requirements.

## Prefab-Based Procedural Tree Scatter Plan

- Reuse the `ProceduralPlanet.Generated` / `Cleared` lifecycle used by grass so trees are generated only after terrain faces exist and are cleared on regeneration.
- Keep tree definitions data-driven: each definition references a prefab plus suitability, density, spacing, scale, color, pooling, and rendering settings.
- Use `TerrainEvaluator` output as the primary suitability source, with sampled mesh color retained for ground tint and optional diagnostics.
- Store deterministic planet-local instance data and chunk membership once; avoid per-frame terrain sampling.
- Use a hybrid runtime path: far instances render with `Graphics.DrawMeshInstanced`, near instances are pooled prefabs with `PlanetTreeInstance` metadata and colliders.
- Implement shaders as handwritten URP HLSL matching existing project style; leaf red vertex color is fixed/stiff, trunk green vertex color blends to sampled ground color.

## Prefab-Based Procedural Tree Scatter Review

- Added `PlanetTreeSystem`, `PlanetTreeRenderer`, `PlanetTreeDefinition`, and `PlanetTreeInstance` under `Assets/ProceduralPlanet/Trees`.
- Tree definitions now support multiple prefabs with per-tree density, spacing, scale, biome/noise suitability, colors, prefab rotation offsets, and generated collider settings.
- Tree generation samples generated planet face meshes after `ProceduralPlanet.Generated`, evaluates `TerrainEvaluator` biome data, enforces deterministic spacing, and stores planet-local chunked instance data.
- Far trees render through instanced mesh batches; nearby trees activate pooled prefab wrappers with `PlanetTreeInstance` metadata and optional generated capsule colliders.
- Added `ForMankind/Tree Leaf Wind` and `ForMankind/Tree Trunk Ground Blend`, then wired `Leaf.mat` and `Tree.mat` to those shaders.
- Verified `dotnet build "ForMankind.sln"` succeeds with 0 errors and 0 warnings.
- Unity shader import and Play Mode visual validation still need to run in the Editor.

## Tree Scatter Acceptance Correction Review

- Fixed suitability range masks so ranges starting at `0` accept exact-zero terrain masks instead of fading them to zero.
- Increased default pine density, loosened biome ranges, lowered forest noise threshold, reduced spacing, and increased per-patch candidate budget for easier first-pass visibility.

## Tree Planet-Up Orientation Correction Review

- Changed generated tree instance orientation to use planet-radial up from the placement position instead of the sampled terrain normal.
- Changed tree surface offset to move along planet-radial up, keeping visual placement consistent with the new growth direction.

## Tree Model-Axis Orientation Correction Review

- Added `autoAlignLongestAxisToPlanetUp` to tree definitions so zero-rotation imported tree prefabs can stand upright even when their model height axis is not Unity `+Y`.
- Kept `prefabRotationOffsetEuler` as an explicit override; non-zero offsets disable automatic longest-axis alignment for that definition.

# Grass Wind Visual Refresh

- [x] Remove grass height gradient and base AO darkening so blades render from terrain color.
- [x] Replace independent bend/color wind with one shared directional gust signal.
- [x] Make wind color modulation darken only and keep it synchronized with bending.
- [x] Keep grass GPU buffer layouts unchanged.
- [ ] Verify shader import and visual behavior in Unity Play Mode.

## Grass Wind Visual Refresh Review

- Updated `ProceduralGrassIndirect.shader` so grass renders from terrain color without tip gradient or base AO darkening.
- Replaced separate geometry and color wind paths with one directional world-space gust signal.
- Slowed the default wind, strengthened moving dark bands, and changed bending away from lateral world-space push.
- Corrected the active-scene assumption for `_Recovery/0 (1).unity`, then removed flutter, changed bending to height-only vertex color `R`, and rebuilt color darkening as a moving world-space wind band without per-blade phase.
- Replaced color darkening with a pure position-plus-time noise field so terrain color stays uniform until the moving wind field darkens it, and increased default wind speed.
- Updated `PlanetGrassRenderer` runtime material property copying to only include active grass shader controls.
- Verified `dotnet build "ForMankind.sln"` succeeds with 0 errors and 0 warnings.
- Unity shader import and visual Play Mode validation still need to run in the Editor.

# Direct GPU-Driven Grass Rewrite

- [x] Replace CPU per-blade grass streaming with GPU patch/candidate rendering.
- [x] Build grass patches from generated terrain mesh color/normal data so green terrain receives grass.
- [x] Add GPU patch culling and blade candidate generation with fixed visible budgets for stable FPS.
- [x] Update the indirect grass shader to consume GPU-generated visible blade records directly.
- [x] Add visual-only base-building suppression hooks without gameplay grass state.
- [x] Verify C# compilation/build where possible and document results.

## Direct GPU-Driven Grass Rewrite Plan

- Keep `PlanetGrassSystem` as the scene-facing component so existing scene references stay valid.
- Generate compact patch records after the planet mesh exists; patches store sampled terrain positions, green coverage, center bounds, seed, and candidate count.
- Use final generated mesh vertex colors as the primary grass signal: green terrain gets coverage, water/beach/snow/rock colors naturally fall out through color dominance.
- Keep CPU state limited to patch buffers, suppression spheres, runtime material, and debug counters; do not generate or retain individual blade transforms on CPU.
- Cull patches and generate visible blade records on the GPU each frame, then draw with one indirect grass draw.
- Support future base-building by clearing grass through GPU suppression spheres/masks, not by deleting blade instances.

## Direct GPU-Driven Grass Rewrite Review

- Replaced CPU-resident streamed blade generation with mesh-derived green terrain patches and GPU visible blade generation.
- Simplified `PlanetGrassSystem` settings around density, patch resolution, green coverage, LOD, and fixed GPU budgets.
- Replaced the compute shader with patch culling, GPU candidate generation, suppression-sphere rejection, and indirect args finalization.
- Replaced the indirect grass shader to render `VisibleGrassBladeGpu` records directly, removing CPU/uploaded instance buffers.
- Added `RefreshGrass`, `AddGrassSuppressionSphere`, and `ClearGrassSuppressions` hooks for future terrain edits/base-building clearing.
- Verified `dotnet build "ForMankind.sln"` succeeds with 0 errors and 0 warnings.
- Unity shader/import validation still needs to run in the Editor because this verification only compiles C#.

# Async Grass CPU Optimization

## Grass Job Blocking Refactor

- [x] Add emission throttling settings and generation profiler markers.
- [x] Replace whole-chunk grass emission with range-based async emit batches.
- [x] Refactor generation polling so `LateUpdate` only completes already-finished jobs.
- [x] Make runtime generation cancellation asynchronous.
- [x] Verify compilation/build where possible and document profiler expectations.

## Grass Job Blocking Refactor Review

- Replaced whole-chunk emission with range-based `IJobFor` emit batches controlled by per-job and per-frame instance budgets.
- Refactored generation polling into a staged non-blocking pipeline: count, emit batches, bounds, then chunk consumption.
- Kept `JobHandle.Complete()` behind `IsCompleted` in the runtime generation path and added profiler markers for each completion fence.
- Added async runtime generation cancellation using scheduled NativeArray disposal, while preserving blocking disposal for final teardown.
- Verified `dotnet build "ForMankind.sln"` succeeds with 0 errors and 0 warnings.

- [x] Add asynchronous grass chunk generation with persistent job state.
- [x] Remove blocking chunk generation from `PlanetGrassSystem.LateUpdate()` / `PlanetGrassRenderer.Render()`.
- [x] Replace per-blade terrain noise with cell-interpolated placement data.
- [x] Change grass compute culling to chunk-dispatch mode so active chunk slots are not patched per instance.
- [x] Add bounded completion and GPU upload processing to stabilize frame time.
- [x] Verify C# compilation or Unity build where possible.

## Async Grass CPU Optimization Review

- Converted runtime chunk generation to persistent asynchronous job work so normal rendering only polls completed handles.
- Added Burst offset and bounds jobs, persistent NativeArray chunk storage, and cancellation-safe disposal for in-flight work.
- Replaced per-blade terrain sampling with cell-corner interpolation and shared cell color data.
- Changed compute culling to dispatch by active chunk and local instance index, removing per-instance active-slot rewrites.
- Replaced full active instance repacks with bounded per-chunk GPU upload requests and dirty metadata updates.
- Verified `dotnet build "ForMankind.sln"` succeeds with 0 errors and 0 warnings.

# Player-Centered Grass Streaming

- [x] Convert grass instance data from full-planet world-space storage to streamed planet-local chunks.
- [x] Add camera-driven streaming settings for active, preload, unload, update, batching, throttling, and fade controls.
- [x] Replace full-planet generation with deterministic chunk-local Burst jobs.
- [x] Compact resident chunks into one active GPU instance buffer and one active chunk metadata buffer.
- [x] Update grass culling and indirect rendering shaders for local-space active-window rendering.
- [x] Verify C# compilation or Unity build where possible.

## Player-Centered Grass Streaming Plan

- Keep grass data anchored in planet-local space so planet orbit, rotation, and floating-origin shifts do not force regeneration or GPU buffer rewrites.
- Use the active camera as the only streaming origin.
- Discover chunks near the camera-projected planet surface without scanning the whole planet.
- Generate deterministic chunk payloads only for chunks in the preload radius.
- Keep CPU payloads and GPU buffers bounded by the resident streaming set, never by total planet size.
- Batch resident chunks into one compact active instance buffer, one active chunk metadata buffer, one compute culling dispatch, and one indirect draw.
- Fade chunks in/out and unload faded chunks beyond the unload radius.

## Player-Centered Grass Streaming Review

- Replaced full-planet grass buffer allocation with camera-centered chunk streaming and deterministic chunk-local generation.
- Stored grass positions and normals in planet-local space so orbiting, rotating planets and floating-origin shifts do not require grass regeneration.
- Added active/preload/unload radius controls, streaming cadence controls, active buffer capacities, generation throttling, fade timing, and debug metrics.
- Compacted resident active chunks into one active instance buffer and one active chunk metadata buffer for one compute culling dispatch and one indirect draw.
- Kept preloaded invisible chunks CPU-resident until they enter the active radius so they do not consume active GPU buffer capacity.
- Updated compute and indirect shaders to transform local-space grass through the current planet matrix and apply chunk fade plus distance fade.
- Verified `dotnet build "ForMankind.sln"` succeeds with 0 errors and 0 warnings.
- Unity build/import/shader validation was confirmed successful by the user.

- [x] Create implementation plan for runtime procedural planet generation.
- [x] Add settings data structures for planet, noise, terrain samples, and mesh output.
- [x] Implement cube-sphere terrain face generation with future patch UV bounds.
- [x] Implement `Unity.Mathematics.noise.snoise` terrain evaluation.
- [x] Add runtime generation lifecycle and editor regeneration controls.
- [x] Add separate water sphere generation.
- [x] Verify C# compilation or Unity build where possible.

## Review

- Added runtime procedural planet generation under `Assets/ProceduralPlanet`.
- Verified runtime and editor C# scripts with Roslyn against Unity assemblies.
- Unity batch build could not run because the project is already open in another Unity instance.
- Integrated generated planets with `CelestialBody`, central `Rigidbody`, terrain mesh colliders, atmosphere camera registration, and scene reference auto-wiring for walking/orbit testing.
- Fixed atmosphere/procedural terrain depth interaction so the atmosphere pass uses rendered planet geometry depth instead of flattening the planet to the analytic radius sphere.
- Removed analytic planet-disk fallback from atmosphere sky pixels and retuned the Earth atmosphere profile for the 2000-unit planet radius to avoid an opaque white shell from space.
- Smoothed procedural terrain generation by limiting high-frequency detail to mountain regions and reducing existing Earth planet noise/elevation settings for broad plains.

# Dramatic Colorful Planet Upgrade

- [x] Extend terrain samples with continent, biome, mountain, plateau, cliff, canyon, moisture, and temperature masks.
- [x] Replace the flat two-layer terrain evaluator with warped continents and province-based terrain shaping.
- [x] Add exaggerated mountains, colorful plains, stepped plateaus, cliffs, and canyon cuts for radius 4000 planets.
- [x] Replace hardcoded terrain color bands with vibrant biome color blending.
- [x] Recalculate terrain mesh normals from generated geometry so lighting shows cliffs and mountains.
- [x] Update the Earth preset to radius 4000 with stronger elevation, deeper oceans, and a colorful palette.
- [x] Verify C# compilation or Unity build where possible.

## Future Todo

- Add runtime quadtree LOD and nearby-only terrain colliders for close planetary exploration.
- Add biome-driven object scattering for grass, trees, rocks, crystals, and landmark formations.
- Add triplanar terrain materials with biome-specific textures, detail normals, and roughness variation.
- Add rivers, lakes above sea level, waterfalls, and wet coastal transitions.
- Add artist-facing preset assets for different planet personalities: lush, desert, frozen, volcanic, and alien.

## Dramatic Colorful Planet Upgrade Review

- Added warped continent generation, mountain chains, stepped plateaus, cliff masks, canyon cuts, moisture, temperature, slope, and biome IDs.
- Switched terrain coloring from simple height bands to saturated ocean, beach, plains, plateau, canyon, cliff, mountain, and snow blending.
- Recalculated terrain normals from displaced mesh triangles so exaggerated geometry catches light correctly.
- Updated `Earth.asset` to radius 4000 with 850-unit land relief and 360-unit ocean depth.
- Verified `dotnet build "ForMankind.sln"` succeeds with 0 errors and 0 warnings.

## Smooth Mountain Correction Review

- Replaced sharp high-frequency ridged mountain height with broad low-frequency mountain masses and only a subtle ridge hint.
- Removed hard terraced `Floor` height shaping from plateaus because it created spiky/crashed terrain instead of smooth mountains.
- Reduced canyon cuts, cliff influence, warp strength, and detail noise in `Earth.asset` while increasing broad mountain relief to keep large silhouettes.
- Verified `dotnet build "ForMankind.sln"` succeeds with 0 errors and 0 warnings after the correction.

## Playable Smooth Terrain Correction Review

- Changed lowland height to a deliberately smooth playable base instead of directly following all continent noise variation.
- Reduced plain undulation and detail displacement so areas between mountains remain suitable for bases and traversal.
- Made mountains depend almost entirely on broad low-frequency mass noise, with ridge noise reduced to a minor silhouette hint.
- Reduced cliff, canyon, plateau, warp, and octave settings in `Earth.asset` so visual variety remains without rough displacement everywhere.
- Verified `dotnet build "ForMankind.sln"` succeeds with 0 errors and 0 warnings after the playable smooth terrain correction.

# Burst Planet Generation

- [x] Add explicit Burst and Collections package dependencies.
- [x] Port terrain evaluation to Burst-compatible job data while preserving formulas.
- [x] Generate terrain vertices, indices, colors, and normals through synchronous jobs.
- [x] Generate water vertices and indices through synchronous jobs.
- [x] Add explicit generation timing output to the Unity Console.
- [x] Verify compilation/build and update this review with results.

## Burst Planet Generation Review

- Added `PlanetMeshJobs.cs` with Burst-compatible terrain and water generation jobs, unmanaged settings, and interleaved mesh vertex data.
- Updated `PlanetMeshGenerator` to allocate writable mesh data, schedule all terrain faces together, complete synchronously, and apply meshes on the main thread.
- Kept terrain normal accumulation as a Burst `IJob` per face to preserve the existing triangle accumulation order and lighting result.
- Updated `ProceduralPlanet` to use the job-backed generator and log explicit generation timings for setup, jobs, mesh apply, colliders, and scene wiring.
- Added direct `com.unity.burst` and `com.unity.collections` dependencies.
- Verified `dotnet build "ForMankind.sln"` succeeds with 0 errors and 0 warnings.
- Unity batch build could not run because another Unity instance currently has this project open.
- Fixed `MeshData.SetSubMesh` ordering so Unity validates indices only after generation jobs have populated the index buffers.
- Fixed Unity job safety dependencies between vertex-buffer and index-buffer writes from the same `MeshData` allocation.
- Fixed normal recalculation job alias safety for simultaneous read-only index and writable vertex views from the same `MeshData` allocation.
- Fixed terrain `MeshDataArray` safety by capturing all mesh data buffer views before scheduling any face jobs.
- Reordered generated vertex layout to Unity's standard `Position`, `Normal`, `Color`, `TexCoord0` order.
- Kept terrain faces parallel by adding targeted safety annotations to generated mesh buffer fields after verifying each face writes distinct `MeshData` buffers.

# Procedural Tree Generator

- [x] Add `TreeSettings` and tree style preset data.
- [x] Implement reusable mesh assembly helpers with flat-shaded normals and vertex colors.
- [x] Implement low-poly cylinder, cone, pyramid, and cube primitives.
- [x] Implement runtime pine tree generation with stacked leaf layers.
- [x] Implement optional blocky cube-cluster tree generation using the same mesh builder.
- [x] Add a simple preview component for generating and refreshing a mesh in scene.
- [x] Verify C# compilation or Unity build where possible.

## Procedural Tree Generator Review

- Added runtime procedural vegetation scripts under `Assets/ProceduralVegetation`.
- Added `TreeSettings` presets for pine and blocky styles with trunk, foliage, color, scale, and controlled variation parameters.
- Added `MeshBuilder` with flat-shaded vertex duplication, explicit normals, vertex colors, triangle indexing, and mesh bounds recalculation.
- Added `TreePrimitiveFactory` for low-poly tapered cylinders, cones, pyramids, and cube clusters.
- Added `ProceduralTreeGenerator` with deterministic seeded mesh generation, pine stacked leaf layers, blocky crown clusters, and reusable variant generation.
- Added `ProceduralTreePreview` for scene preview generation with the existing vertex-color shader when no material is assigned.
- Verified `dotnet build "ForMankind.sln"` succeeds with 0 errors and 0 warnings.

# Procedural Tree System Upgrade

- [x] Preserve the existing tree preview and `ProceduralTreeGenerator.GenerateMesh` API.
- [x] Add skeleton data for trunk, roots, branches, and leaf attachment points.
- [x] Implement deterministic trunk, root, recursive branch, and foliage-point generation.
- [x] Convert skeleton branches and roots into tapered low-poly mesh geometry.
- [x] Add low-poly blob, cube-cluster, and pine-mass foliage generation.
- [x] Extend `TreeSettings` with species, branch, root, foliage, variation, and LOD controls.
- [x] Add LOD mesh generation from the same skeleton.
- [x] Update preview tooling with seed randomization and optional LOD preview.
- [x] Verify C# compilation or Unity build where possible.

## Procedural Tree System Upgrade Plan

- Keep the implementation focused inside `Assets/ProceduralVegetation` and avoid environment scattering, wind, animation, or gameplay systems.
- Use `TreeSettings` as the current ScriptableObject preset asset to avoid breaking existing scene references, while expanding it into species-style structural settings.
- Generate a deterministic `TreeSkeleton` first, then build all meshes from that skeleton so LODs remain visually consistent.
- Use one combined vertex-color mesh per LOD for now because the existing renderer path is vertex-color based and already efficient for preview/runtime generation.
- Keep low-poly style by using low radial segment counts, flat-shaded triangles, chunky roots, and geometric foliage primitives.
- Verify with `dotnet build "ForMankind.sln"`; if Unity is locked by the editor, record that separately.

## Procedural Tree System Upgrade Review

- Added a skeleton-first tree pipeline with `TreeSkeleton`, `BranchNode`, `RootNode`, `LeafClusterPoint`, and deterministic generation entry points.
- Replaced primitive-only generation with curved segmented trunks, exposed roots, recursive branches, leaf attachment points, geometric foliage, and LOD mesh output.
- Expanded `TreeSettings` into species-style controls for pine, blocky, broadleaf, dead, shrub, and alien/fantasy variants while keeping the existing asset type and `GenerateMesh` API.
- Added `TreeMeshBuilder` for low-poly tapered tubes, root meshes, blob foliage, cube clusters, pine masses, branch/root caps, vertex colors, and LOD filtering.
- Updated `ProceduralTreePreview` with random seed regeneration, LOD preview, optional `LODGroup` hierarchy generation, and edit-mode cleanup for generated meshes/materials/default settings.
- Verified `dotnet build "ForMankind.sln"` succeeds with 0 errors and 0 warnings.

## Procedural Tree Continuity Correction Review

- Replaced independent trunk/branch segment tubes with chain-based ring generation so connected skeleton segments share aligned ring positions and no longer look like disconnected log pieces.
- Added transported ring frames along branch chains to reduce sudden radial rotation changes across curved trunks and branches.
- Added low-poly branch joint collars to softly blend child branches into parent wood while preserving the faceted style.
- Embedded root starts slightly into the trunk base, blended root color toward trunk color, and added root flare lobes so exposed roots visually grow from the base.
- Tuned pine presets to keep root flare minimal while broadleaf and alien variants retain stronger root grounding.
- Verified `dotnet build "ForMankind.sln"` succeeds with 0 errors and 0 warnings.

# Hybrid Stylized Tree Upgrade

- [x] Inspect the existing skeleton-first tree generator and mesh builders.
- [x] Add hybrid detail, shading, LOD, and editor-generation settings.
- [x] Add shared-vertex mesh support for smooth mid-poly bark and foliage normals.
- [x] Wire adaptive radial resolution by trunk, primary branch, secondary branch, twig, and root.
- [x] Keep broadleaf branch collars enabled by default and disable them below LOD0.
- [x] Add smooth stylized broadleaf blob foliage support.
- [x] Add very simple geometric silhouette handling for LOD3.
- [x] Verify C# compilation or Unity build where possible.

## Hybrid Stylized Tree Upgrade Review

- Added hybrid detail, shading, and editor-generation setting groups to the existing `TreeSettings` asset without replacing the current ScriptableObject type.
- Upgraded default LOD radial budgets to hybrid values and made LOD3 use simple geometric silhouettes instead of billboard impostors.
- Added shared-vertex mesh support and smooth normal generation for mid-poly trunks, primary branches, roots, and smooth stylized blob foliage.
- Added adaptive branch radial selection for trunk, primary branch, secondary branch, twig, and root geometry.
- Kept broadleaf branch collars enabled by default for LOD0 primary branches and added branch sink/collar controls.
- Added editor preview mesh statistics and triangle-budget warnings.
- Verified `dotnet build "ForMankind.sln"` succeeds with 0 errors and 0 warnings.

# Runtime Procedural Vegetation Integration

- [x] Add runtime vegetation settings, placement rules, instance data, and chunk data structures.
- [x] Add deterministic hash/random helpers for seed-stable placement.
- [x] Add cube-sphere surface sampling using the existing `TerrainEvaluator` and planet noise settings.
- [x] Add runtime tree variation library generation from `ProceduralTreeGenerator.GenerateLODMeshes`.
- [x] Add chunked jittered grid sampling with biome, slope, elevation, moisture, temperature, density, and spacing validation.
- [x] Add `Graphics.DrawMeshInstanced` rendering batched by mesh/material/LOD.
- [x] Hook vegetation generation after `ProceduralPlanet.Generate()` completes.
- [x] Verify C# compilation or Unity build where possible.

## Runtime Procedural Vegetation Integration Review

- Added runtime vegetation rule/settings assets, biome constants, instance data, chunk data, and deterministic hash helpers under `Assets/ProceduralVegetation`.
- Added `PlanetSurfaceSampler` to sample the existing cube-sphere planet through `TerrainEvaluator`, including elevation, biome, moisture, temperature, slope, world position, and computed surface normals.
- Added `TreeVariationLibrary` to generate and cache reusable deterministic LOD mesh variations from `ProceduralTreeGenerator.GenerateLODMeshes` instead of generating one mesh per tree instance.
- Added `PlanetVegetationSystem` with deterministic chunked jitter-grid sampling, density noise, environmental validation, spacing checks, normal-aligned placement, low-poly mesh LOD selection, frustum culling, and `Graphics.DrawMeshInstanced` batching.
- Added `Generated` and `Cleared` events to `ProceduralPlanet` so vegetation generates after the planet phase and clears safely on regeneration.
- Verified `dotnet build "ForMankind.sln"` succeeds with 0 errors and 0 warnings.

# Runtime Mid-Poly Vegetation Redesign

- [x] Add deterministic runtime foliage settings and mid-poly cluster generation.
- [x] Replace legacy low-poly tree foliage output with the new branch-aware foliage generator.
- [x] Add deterministic runtime bush settings, generator, and variation library.
- [x] Add deterministic runtime rock settings, generator, and variation library.
- [x] Generalize vegetation rules, instance data, placement, variation lookup, and rendering for trees, bushes, and rocks.
- [x] Verify C# compilation or Unity build where possible.

## Runtime Mid-Poly Vegetation Redesign Plan

- Generate all foliage, tree, bush, rock libraries at runtime during the world-build/loading stage, deterministically from the world seed.
- Do not use editor baking, `AssetDatabase`, saved generated meshes, or prefab generation as production paths.
- Treat generated vegetation as static after runtime world build: cached in memory for the active world session and regenerated from seed on load.
- Preserve the existing planet vegetation sampling/rule structure while expanding it from tree-only to tree, bush, and rock asset categories.
- Prioritize mid-poly visual quality, silhouettes, crown layering, grounded bushes, and sculpted rocks over mesh budget or generation time.

## Runtime Mid-Poly Vegetation Redesign Review

- Added deterministic runtime `FoliageGenerator` with sculpted clusters, leaf-card clusters, hybrid clusters, conifer masses, crown profile masks, and inner/middle/outer layering.
- Replaced tree mesh foliage output with the new branch-aware foliage path while keeping existing trunk, branch, root, and LOD generation intact.
- Added independent runtime bush generation with grounded volumes, optional stems, layered foliage anchors, bush settings, and an in-memory bush variation library.
- Added runtime rock generation with mid-poly sculpted forms, controlled deformation, flattened bases, rock settings, and an in-memory rock variation library.
- Generalized vegetation rules, instance data, runtime library generation, placement lookup, and render batching across trees, bushes, and rocks.
- Verified `dotnet build "ForMankind.sln"` succeeds with 0 errors and 0 warnings.

# Burst Vegetation Generation

- [x] Snapshot vegetation scatter settings/rules into Burst-compatible job data.
- [x] Generate vegetation scatter candidates through synchronous Burst jobs.
- [x] Keep deterministic main-thread chunk assembly, variation lookup, and Unity object lifecycle.
- [x] Replace global spacing scans with a spatial-grid acceptance pass.
- [x] Add explicit vegetation generation timing diagnostics.
- [x] Move rock mesh vertex/index generation to `Mesh.MeshData` Burst jobs.
- [x] Move deterministic bush stem generation to a Burst job while keeping variable foliage mesh assembly managed.
- [x] Verify C# compilation or Unity build where possible.

## Burst Vegetation Generation Review

- Added job-backed vegetation scatter candidate generation using existing planet terrain job evaluation and unmanaged rule snapshots.
- Kept final acceptance on the main thread so chunk data, managed lists, mesh/material references, and render batching remain safe.
- Added spatial-grid spacing checks during acceptance to avoid scanning every accepted instance for each candidate.
- Added vegetation generation timing logs for variation generation, scatter setup, scatter jobs, apply, and total time.
- Added job-backed procedural rock mesh generation for all rock types, including clustered formations, using `Mesh.MeshData` and the shared planet vertex layout.
- Added Burst generation for deterministic bush stems; foliage anchors and foliage mesh assembly remain managed because their variable topology still depends on managed lists and color utilities.
- Verified `dotnet build "ForMankind.sln"` succeeds with 0 errors and 0 warnings.

# Full-Coverage GPU Grass Redesign

- [x] Remove grass instance count caps and make density per square meter the only coverage control.
- [x] Generate grass for the whole planet after planet generation as a loading phase.
- [x] Use inland plains biome IDs as the primary grass suitability rule.
- [x] Replace random retry placement with deterministic area-based cell coverage.
- [x] Upload compact grass instance data to GPU buffers and render with indirect draws.
- [x] Add a URP indirect grass shader for the existing 3-plane tuft mesh.
- [x] Verify C# compilation or Unity build where possible.

## Full-Coverage GPU Grass Redesign Plan

- Treat one grass instance as one 3-plane tuft, with a default density of 5 tufts per square meter for fluffy ground.
- Compute generated count from valid surface area only: `count = densityPerSquareMeter * validArea` plus deterministic stochastic rounding.
- Never reject an entire grass chunk from a center sample; evaluate coverage cells inside each chunk instead.
- Keep chunks only for culling, bounds, diagnostics, and indirect draw ranges, never as instance limits.
- Render visible chunks from GPU buffers using indirect draws and distance-density thinning instead of global visible caps.

## Full-Coverage GPU Grass Redesign Review

- Replaced capped CPU matrix scatter with deterministic area-based generation over all planet grass chunks.
- Removed per-chunk and visible-instance caps; density per square meter now drives generated tuft count.
- Added compact GPU instance buffers and indirect drawing with per-chunk distance-density thinning.
- Added `ForMankind/Procedural Grass Indirect` for the existing 3-plane grass tuft mesh.
- Verified `dotnet build "ForMankind.sln"` succeeds with 0 errors and 0 warnings.
- Unity batch player build could not run because another Unity instance currently has this project open.

# Burst Grass Generation Optimization

- [x] Extract shared `PlanetNoiseJobSettings` creation for mesh and grass jobs.
- [x] Add Burst-compatible grass generation job structs and utilities.
- [x] Replace managed grass sampling with count/prefix/emit job pipeline.
- [x] Rebuild existing managed chunk metadata from job output while preserving indirect rendering.
- [x] Verify C# compilation/build where possible and record results.

## Burst Grass Generation Optimization Plan

- Keep the existing `PlanetGrassSystem` lifecycle and indirect rendering path.
- Make `GenerateGrass()` synchronous from the caller perspective so gameplay starts only after grass is ready.
- Move expensive terrain sampling, placement, validation, and normals into Burst jobs.
- Use a simple main-thread prefix sum in the first pass to reduce implementation risk.
- Accept visually equivalent grass distribution instead of preserving exact previous placement.

## Burst Grass Generation Optimization Review

- Added shared `PlanetNoiseJobSettingsFactory` so grass and terrain mesh generation use the same Burst-compatible terrain settings.
- Added `PlanetGrassJobs.cs` with Burst jobs for chunk metadata, grass cell counting, and final instance emission.
- Replaced managed per-cell/per-instance terrain sampling in `PlanetGrassRenderer` with a synchronous count/prefix/emit job pipeline.
- Replaced per-instance three-sample normal calculation with cell-derived world normals to reduce terrain evaluation cost.
- Kept existing indirect rendering, chunk culling, distance-density behavior, and per-chunk LOD hash sorting.
- Added safe generation-cell and instance-buffer caps to avoid extreme settings freezing or exhausting memory.
- Verified `dotnet build "ForMankind.sln"` succeeds with 0 errors and 0 warnings.

# Procedural Foliage Cluster Assembly

- [x] Add cluster-specific controls to tree leaf placement settings.
- [x] Bake `ClusteredAlongBranches` attachments as volumetric multi-card clusters instead of single leaf meshes.
- [x] Write spherical normals plus original face-normal and cluster-depth metadata into the generated tree mesh.
- [x] Update the existing leaf shader for camera edge fading, interior cool tint, and leaf-card self-shadow handling.
- [x] Verify C# compilation and record Unity validation requirements.

## Procedural Foliage Cluster Assembly Plan

- Keep the existing procedural tree lifecycle and submesh layout so distant instancing, interaction pooling, and trunk rendering remain unchanged.
- Treat each `ClusteredAlongBranches` leaf attachment as a cluster origin, then emit several randomized textured cards inside a configurable ellipsoid around that origin.
- Assign spherical normals from cluster origin to each generated vertex while preserving the original card face normal in an auxiliary stream for edge fading.
- Store cluster origin/radius in UV streams so the existing `TreeLeafWind.shader` can add interior depth tint without new material assets.
- Preserve `AlongTrunk` behavior by routing only `ClusteredAlongBranches` through the new cluster-card baker.

## Procedural Foliage Cluster Assembly Review

- Added branch-cluster controls for card count, cluster radius, ellipsoid scale, card scale jitter, rotation jitter, camera edge fading, and interior tint.
- Changed `ClusteredAlongBranches` baking so each attachment emits randomized volumetric leaf-card clusters while `AlongTrunk` and `PerBranchTip` keep the previous single-mesh behavior.
- Added generated vertex colors, tangents, and UV1 cluster metadata; clustered cards now use spherical normals and preserve original card face normals for camera edge fading.
- Updated `TreeLeafWind.shader` to fade cluster cards when edge-on, darken/cool cluster interiors by distance to origin, and keep leaves casting shadows while not receiving leaf-card shadows in the forward pass.
- Verified `dotnet build "ForMankind.sln"` succeeds with 0 errors and 0 warnings.
- Unity shader import and Play Mode visual validation still need to run in the Editor after leaf materials/meshes are assigned.

# Stylized Tree Profile Tuning

- [x] Retune broadleaf trunk/branch proportions around the current Pine scale reference.
- [x] Give each clustered foliage profile a distinct canopy silhouette and cluster-card setup.
- [x] Keep Pine's existing along-trunk proportions intact while serializing default cluster fields.
- [x] Verify C# compilation and record Unity validation requirements.

## Stylized Tree Profile Tuning Review

- Oak now uses a shorter chunky trunk, lower stronger limbs, and larger rounded foliage clusters for a readable hero-tree dome.
- Acacia now leans into a high, flat umbrella silhouette with long lateral branches and flattened foliage clusters.
- Birch now has a much thinner pale trunk, airy branchlets, and smaller lighter clusters instead of a bulky generic tree shape.
- Cypress and Spruce now diverge: Cypress is a tight dark vertical column, while Spruce is a compact dark conifer with short layered branch clusters.
- Maple now has a rounded warm canopy with richer orange-red color variation and medium-large clusters.
- Willow now uses longer outward limbs, a downward leaf offset, and tall narrow clusters to create hanging curtain foliage.
- Sapling now uses clustered branch foliage for a small charming crown, and Dead is slimmer, taller, and more gnarled.
- Verified `dotnet build "ForMankind.sln"` succeeds with 0 errors and 0 warnings.
- Unity Play Mode visual validation still needs to run after the clustered profiles receive leaf meshes/materials.

# PlayerBody Sphere-of-Influence Refactor

- [x] Add `soiRadius` field to `PlanetSettings` under World Integration (0 = auto, falls back to radius * 5).
- [x] Add `SoiRadius` getter to `GravityBody` exposing the setting with the auto-fallback.
- [x] Rewrite `PlayerBody.cs` to store state in the owner's rotating surface frame (body-local `localPos` / `localVel` / `localRot`).
- [x] Implement rotating-frame gravity (always) + Coriolis/centrifugal (airborne only), keeping grounded co-rotation geometric.
- [x] Implement `StartCircularOrbit(axis)` by converting to inertial, setting tangential velocity, and re-expressing in the rotating frame.
- [x] Implement automatic SOI handoff when `|localPos| > owner.SoiRadius` or the dominant body changes — world pose stays continuous across the swap.
- [x] Keep collision in Unity space using `CapsuleCast` + `ComputePenetration`, then reconvert the resolved pose back to the rotating local frame.
- [x] Snapshot world-space `PreviousState` / `CurrentState` for `IUniverseObject` so the existing presenter interpolation keeps visuals smooth.
- [x] Update `SolarSystem.SpawnPlayerAtSelectedBody` to convert the world spawn pose into the owner's surface frame before calling `motor.Initialize`.
- [ ] Verify in Play mode: stationary co-rotation, walking, jumping, orbit start period, off-axis orbit, SOI handoff, 144 FPS jitter, and floating-origin pop test (`snapRadius = 50`).

## PlayerBody Sphere-of-Influence Refactor Plan

- Fix the treadmill bug rooted in inertial-frame storage by moving the player's state into the owner planet's rotating surface frame so co-rotation is geometric instead of velocity-matched.
- Keep `Universe`, `UniversePresenter`, `Vector3d`, `UniverseState`, `IUniverseObject`, `GravityBody.SetState`, and the Kepler integrator untouched; only add the additive `SoiRadius` getter to `GravityBody`.
- Apply true gravity in body-local axes every step; add Coriolis and centrifugal only while airborne so a grounded player never drifts.
- Convert between rotating and inertial frames only at boundaries (`StartCircularOrbit`, SOI handoff, collision velocity reconciliation).
- Preserve serialized field names on `PlayerBody` so the existing Player prefab keeps its tuning; rename `dominantBody` to `owner` with `FormerlySerializedAs` and drop only the now-unused `groundAcceleration`.
- Keep collision and ground probing in Unity space against the same colliders; reconvert the resolved pose back to the rotating local frame.

## PlayerBody Sphere-of-Influence Refactor Review

- Added `soiRadius` to `PlanetSettings` with a clamp in `OnValidate`; 0 means auto-default.
- Added `GravityBody.SoiRadius` that returns `settings.soiRadius` when positive, otherwise `radius * 5`.
- Replaced `PlayerBody.cs` storage: `Vector3d localPos / localVel` and `Quaternion localRot` live in the owner's rotating surface body-local axes; standing still is literally `localVel = 0`.
- `FixedUpdate` now aligns the rig in body-local axes, probes ground in world space, applies radial gravity in body-local, adds Coriolis + centrifugal only when airborne, translates `localPos` by `wishDir * walkSpeed * dt` when grounded, integrates `localPos += localVel * dt`, runs the existing Unity-space collision pass, then converts the resolved pose back to local.
- World-space snapshots derived from `owner.CurrentState + localPos/localVel/localRot` feed `IUniverseObject.PreviousState` / `CurrentState`; the presenter keeps interpolating world-space, so visuals stay glass-smooth.
- `StartCircularOrbit` computes the tangential inertial velocity, then sets `localVel = tangent_local * speed - omega_local × localPos`.
- `TrySoiHandoff` fires when `|localPos| > owner.SoiRadius` or `Universe.FindDominantBody` returns a stronger body; both `localPos` and `localVel` are re-expressed in the new owner's surface frame, and `localRot` is rebased so world rotation stays continuous.
- `SolarSystem.SpawnPlayerAtSelectedBody` now converts the world spawn pose into the spawn body's surface frame and calls `motor.Initialize(owner, localPos, localRot)`; orbit start still uses the body's surface-up axis.
- `PlayerBody.cs.meta` was not touched, so the Player.prefab script reference (GUID `d723511d24ab4c81ba466e8b61ca1010`) survives the rewrite; `FormerlySerializedAs("dominantBody")` keeps the old field value mapped to the new `owner` reference.
- Unity Play Mode verification still needs to run (no automated tests). Manual checklist: stationary co-rotation, walking, jumping, orbit start period, off-axis orbit, SOI handoff, 144 FPS jitter, and floating-origin snap with `snapRadius = 50`.

# Atmosphere Lighting Bug Finish

- [x] Route grass lighting through the atmosphere-resolved sun direction and illuminance.
- [x] Apply the same directional-light fallback fix to tree shaders that use `GetMainLight()`.
- [x] Prevent game/scene camera LUT races by enqueueing the atmosphere pass for game cameras only.
- [x] Scale aerial-perspective max distance from the active planet at runtime and keep the renderer default as fallback.
- [x] Replace the space-to-surface composite branch with an aerial-perspective LUT sample instead of sky-view inscatter.
- [x] Verify C# compilation and record Unity Editor shader/visual validation requirements.

## Atmosphere Lighting Bug Finish Plan

- Preserve the existing runtime architecture: `AtmosphereController` remains the owner of active planet/sun globals, while `AtmosphereRendererFeature` remains the pass/LUT owner.
- Prefer `_AtmoSunDirectionWS` and `_AtmoSunIlluminance` in grass/tree forward passes so point-star scenes light vegetation the same way the atmosphere does.
- Keep existing generated-sun fallback paths in shaders that already had them, then fall back to URP `GetMainLight()` for non-atmosphere scenes.
- Use one active AP max distance from `AtmosphereSystem`, written by the controller and consumed by the renderer pass, so the renderer inspector value is only a fallback.
- For camera-in-space surface pixels, sample the baked aerial-perspective LUT by screen UV and scene depth instead of adding the full sky-view column over the planet silhouette.

## Atmosphere Lighting Bug Finish Review

- Updated `ProceduralGrassIndirect.shader` to prefer `_AtmoSunDirectionWS` / `_AtmoSunIlluminance`, then fall back to the existing generated point sun, then URP `GetMainLight()`.
- Updated `TreeLeafWind.shader`, `TreeTrunkGroundBlend.shader`, and `Tree Mass Canopy Opaque.shader` so vegetation no longer depends on a directional URP main light when the atmosphere controller has resolved the runtime point-star sun.
- Changed `AtmosphereRendererFeature` to enqueue only for `CameraType.Game`, avoiding shared persistent LUTs being re-baked by SceneView with a different camera.
- Added `AtmosphereSystem.CurrentAerialPerspectiveMaxDistance`; `AtmosphereController` now computes it from active planet radius, atmosphere height, and camera altitude, and the renderer consumes it as the runtime AP distance.
- Replaced the camera-in-space surface composite branch with an AP LUT sample based on screen UV and clamped scene/atmosphere depth, removing the sky-view full-column inscatter from planet surface pixels.
- Verified `dotnet build "ForMankind.sln"` succeeds with 0 errors and 0 warnings.
- Unity Editor shader import and Play Mode visual validation still need to run in the Editor: grass lit side/night side, tree lighting, orbit rim glow, surface sky gradient, and no uniform glowing planet ball.

## Atmosphere Terminator Pixelation Review

- Increased sky-view LUT resolution from `192x108` to `256x144` for smoother sky/rim gradients.
- Increased aerial-perspective LUT resolution from `32x32x32` to `128x72x48`; this is the LUT now used over surface pixels and was the most likely source of blocky dark-side transitions.
- Set all atmosphere LUT RTHandles to bilinear filtering and clamp wrap mode so compute-generated LUT samples interpolate instead of stepping between texels.
- Verified `dotnet build "ForMankind.sln"` succeeds with 0 errors and 0 warnings after the quality change.
- Unity Editor visual validation still needs to confirm terminator smoothness and GPU cost in Play Mode.

## Atmosphere Surface Washout Review

- Found that `AtmosphereComposite.shader` applied `_AtmoExposure` after compositing, which multiplied the already-rendered terrain/vegetation color as well as atmospheric inscatter.
- Changed sky/space paths to expose only sky, limb, and sun terms; changed surface paths to keep `sceneColor.rgb * ap.a` unexposed and apply `_AtmoExposure` only to `ap.rgb`.
- Found a second scale mismatch from the vegetation lighting fix: `_AtmoSunIlluminance` is atmosphere-scaled (`Light.intensity * AtmosphereProfile.sunIntensity`) and was too bright for grass/tree materials.
- Added `_AtmoSurfaceSunColor` from `AtmosphereController` as scene-scale light color (`Light.color * Light.intensity`) while preserving `_AtmoSunIlluminance` for atmospheric scattering.
- Updated grass and tree shaders to use `_AtmoSurfaceSunColor` with the atmosphere-resolved sun direction, falling back only when that global is unavailable.
- Verified `dotnet build "ForMankind.sln"` succeeds with 0 errors and 0 warnings.
- User validation showed surface washout still remained, proving the issue was AP inscatter being applied across opaque terrain, not only final exposure or vegetation light scale.
- Added `CompositeSurfaceAerialPerspective` to gate surface AP contribution: close terrain keeps scene color, in-atmosphere terrain fog ramps with distance, and space-to-surface AP ramps only for long atmosphere paths near the limb.
- Verified `dotnet build "ForMankind.sln"` succeeds with 0 errors and 0 warnings after the AP surface gating fix.
- Unity Editor visual validation still needs to confirm bright-side terrain remains visible while sky, rim glow, horizon haze, and dark-side transition stay intact.

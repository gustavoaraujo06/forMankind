# Procedural Planet Implementation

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

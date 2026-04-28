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

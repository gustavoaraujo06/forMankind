# Lessons

- For dramatic planet terrain, build the large smooth silhouette first. High-frequency ridged noise, hard terracing, or strong detail displacement can easily create spike fields that look broken rather than stunning.
- Use sharp masks primarily for color/material classification until the base terrain shape is proven visually. Height displacement should transition smoothly unless cliffs are explicitly requested.
- Planet terrain must support player activities like base building. Default plains/lowlands should be broad, smooth, and low-variation; dramatic height should come from sparse broad mountains, not rough detail everywhere.
- When using `Mesh.MeshData`, write or intentionally skip index validation before calling `SetSubMesh`; setting the submesh before jobs populate the index buffer can make Unity validate uninitialized indices.
- Unity job safety may treat vertex and index buffers from the same `Mesh.MeshData` as the same unknown safety object, so jobs writing both buffers need explicit dependencies even when the memory ranges are logically independent.
- Jobs that need simultaneous vertex and index views from the same `Mesh.MeshData` may require targeted `NativeDisableContainerSafetyRestriction`; only use it where access is manually proven safe and dependency-ordered.
- Capture all `MeshDataArray` elements and buffer views before scheduling jobs; accessing another element of the same `MeshDataArray` while any job writes one of its buffers can trip Unity safety checks.
- Match custom mesh vertex struct field order to Unity's standard attribute order (`Position`, `Normal`, `Color`, `TexCoord0`) to avoid Unity silently adjusting the layout.
- Parallel jobs writing distinct elements of one `MeshDataArray` can still appear as the same unknown safety object; when manually proven distinct, annotate the mesh buffer fields with targeted container safety restrictions instead of serializing all work.
- Procedural mesh builders should validate generated face winding against an expected outward direction for tubes, caps, and custom primitives; hand-authored vertex order is easy to invert when local basis vectors change.
- Procedural tree trunks/branches should be meshed as continuous chains with transported ring frames; separate per-segment tubes create visible disconnected log sections even when their endpoints touch.
- Exposed roots need embedded starts, trunk-colored flare lobes, and base collars to read as grown from the trunk rather than separate tubes intersecting it.
- `Graphics.DrawMeshInstanced` requires `Material.enableInstancing`; runtime instancing systems should guarantee this at material resolution time, preferably by creating a runtime material copy instead of mutating assigned asset materials.
- Runtime vegetation generation should not require users to alter source `TreeSettings` assets; clone procedural settings for the generation pass and enable runtime-generation flags on the temporary clone.
- Runtime scatter systems need clear rejection diagnostics and a missed-event recovery path; otherwise lifecycle/order issues or over-restrictive procedural rules look identical to "nothing spawned".
- Instanced procedural meshes using a custom shader need actual shader instancing support (`#pragma multi_compile_instancing` plus instance setup macros), not just `Material.enableInstancing` on the C# side.

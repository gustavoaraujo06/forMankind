# Workflow State

## Request
- User profiled the current grass scene in a dev build and found grass is the dominant GPU cost.
- With current grass enabled:
  - CPU ~4ms, GPU ~14ms, roughly 60 FPS with VSync / ~75 FPS uncapped.
  - Rendering stats: 184 SetPass, 202 draws, 202 batches, 1.9M triangles, 900.9k vertices, 10 instancing batches / 20 instanced draws, 32 shadow casters.
  - Top profiler cost: `DXGI.WaitOnSwapChain`.
- With grass disabled in the same scene:
  - CPU ~4ms, GPU ~3.6ms, ~193-200 FPS even with many trees visible.
  - Rendering stats: 177 SetPass, 187 draws, 1.8M triangles, 900.9k vertices, no instancing batches, 28 shadow casters.
- Initial conclusion: grass adds roughly 10ms GPU cost while only adding about 15 draw calls / 100k triangles, pointing to a likely pixel/fill-rate, shader, shadow, render-target, or overdraw issue rather than CPU or raw triangle count.
- User requests analysis of the current grass implementation and current URP settings file for performance improvements.
- New follow-up request: user proposes true grass chunking with culling per chunk, partial patch culling inside visible chunks, multiple grass buffers per chunk, and mesh LODs (editor-assigned high-detail mesh plus low-detail triangle mesh). User asks whether this chunk idea is good and whether to proceed.

## Clarified Scope
- Analyze and plan performance improvements for the current grass implementation and PC URP settings only.
- Profiling target: RTX 2060 GPU, Ryzen 3600G CPU, 1080p, render scale 1.0.
- Performance target: >120 FPS now; practical budget is about 8ms total GPU frame, with grass ideally <=4ms GPU.
- Current grass cost is roughly +10ms GPU while CPU remains ~4ms, so the plan should prioritize GPU-side savings.
- Visual compromises are acceptable to regain performance: reduce density/distance, disable grass shadows, simplify shader, stronger fades, far proxies/impostors, or removing far grass.
- Deliverable for this phase: static analysis + technical action plan + explicit user approval request before implementation.

## Acceptance Criteria
- Static analysis identifies likely grass bottlenecks from code/shaders/material/settings and records them in `WORKFLOW_STATE.md`.
- PC URP asset/settings are reviewed for grass-relevant GPU costs and safe performance reductions.
- Final plan prioritizes high-impact, shippable changes that can plausibly reduce grass from ~10ms toward <=4ms GPU at 1080p on RTX 2060.
- Plan lists likely affected files, validation steps, profiling metrics, and acceptance targets.
- No implementation starts until the user explicitly approves the finalized plan.

## Open Questions
- No blocking questions; PC-only target and aggressive grass visual compromise are acceptable.
- Still useful during implementation/profiling: confirm which PC URP asset/quality level was active in the profiled dev build if Unity uses multiple quality assets.
- For chunked grass follow-up: has the just-implemented indirect-dispatch/shader optimization been profiled yet? This determines whether full chunking is still worth the complexity immediately.
- If proceeding, should chunking optimize primarily GPU cost, memory/residency, or authoring/LOD control?
- Desired chunk behavior still needs scope: per-chunk buffers/draws vs shared global LOD buffers fed by visible chunks.

## Constraints
- Planner must not make code changes outside `WORKFLOW_STATE.md`.
- `WORKFLOW_STATE.md` is the handoff source of truth.
- Do not draft the final plan until requirements and acceptance criteria are clear.
- Preserve stylized art direction and prioritize player-visible performance/game feel over technical purity.
- Prefer solutions that are easy to ship and iterate; avoid premature abstraction.
- No code changes outside `WORKFLOW_STATE.md` during planning.
- Implementation must wait for explicit user approval of the finalized plan.
- Optimize for immediate performance and game feel over preserving maximum grass fidelity.

## Plan
- Final grass performance plan after debate (pending user approval):
  1. Grass-specific primary fix first: indirect compute dispatch.
     - Add a `PrepareGrassDispatch` compute kernel and a 3-uint indirect dispatch args buffer.
     - After `CullGrassPatches`, write blade-generation dispatch args from actual visible patch count (`_GrassCounters[0]`) instead of CPU-side `visiblePatchCapacity`.
     - Dispatch `GenerateGrassBlades` with `DispatchIndirect`; clamp zero visible patches safely to avoid invalid dispatch behavior.
     - Add diagnostics for actual visible patches, max candidates, requested/actual dispatch groups, visible blades, and cap hits.
  2. Add a PC performance grass preset / guardrails.
     - Disable grass shadows by default.
     - Clamp or tune heavy values from the current grass scene: `densityPerSquareMeter=160`, `patchResolution=256`, `maxCandidatesPerPatch=4096`, `lodDistances=200/300/400`, `lodRatios=1/0.75/0.35`, `visibleBladeCapacity=1200000`.
     - Initial target values should be aggressive and easy to tune: shorter render distance (~120-160m), wider fade, far ratio ~0.02-0.08, visible blade cap roughly a few hundred thousand rather than 1.2M.
     - Keep settings exposed so visual quality can be raised after the frame budget is recovered.
  3. Simplify grass shader cost.
     - Add/use a cheap performance path: no wind texture sample, much cheaper wind/noise, cheaper lighting, and optional/no wind for depth.
     - Make `DepthOnly` extremely cheap rather than trying to exclude opaque grass from URP depth prepass.
     - Disable/avoid the grass `ShadowCaster` pass for the performance preset; if shadows return later, use near-only/proxy/blob shadows.
     - Test `Cull Back`; keep `Cull Off` only if the current blade mesh visibly needs double-sided rendering.
  4. Gate nonessential profiling/debug overhead.
     - Keep GPU readback counters useful for tuning, but gate `AsyncGPUReadback` behind diagnostics or update it at a lower rate.
  5. PC URP settings: analyze and optionally tune after grass-specific fixes.
     - `m_RequireOpaqueTexture` appears unused by project shaders/scripts; candidate to disable after visual validation.
     - `m_RequireDepthTexture` is used by `AtmosphereRendererFeature`, so do not blindly disable it.
     - Full-res SSAO is active; consider disabling/downsampling only as optional global tuning if grass-specific changes do not reach the target.
     - Shadow cascades/soft shadow quality can be reduced as optional global tuning, separate from the grass-specific +10ms fix.
  6. Validate on the reported target.
     - Same scene/camera, RTX 2060, Ryzen 3600G, 1080p, render scale 1, uncapped FPS.
     - Record CPU/GPU ms, grass incremental GPU ms, visible patch/blade counts, dispatch dimensions, cap hits, draw/SetPass deltas, shadow caster delta, render texture changes.
     - Acceptance target: total GPU frame near <=8ms and grass incremental cost <=4ms, with quality tradeoffs accepted.

- The final plan accepts debater feedback: compute dispatch waste is priority #1; global URP changes are optional/global rather than the main grass fix; cheap depth pass is preferred over fragile depth-prepass exclusion.

- Current grass performance draft plan for debate:
  1. Add a fast, measurable PC grass performance preset:
     - Default grass shadows off and avoid the grass `ShadowCaster` path for the runtime material.
     - Reduce grass distances toward 120 FPS, e.g. LOD0 40-60m, LOD1 80-120m, render distance 120-160m, with a wider fade band.
     - Lower far density ratios aggressively, e.g. near 0.5-0.75, mid 0.15-0.25, far 0.02-0.08, then tune visually.
     - Clamp dangerous scene values like `densityPerSquareMeter=160`, `maxCandidatesPerPatch=4096`, and `visibleBladeCapacity=1200000` unless an explicit high-quality override is enabled.
  2. Fix the biggest compute waste before deeper rewrites:
     - `GenerateGrassBlades` currently dispatches against `visiblePatchCapacity` every frame; in the heavy scene this can launch `ceil(4096/64) * 12000 * 64 ~= 49M` compute threads before early exits.
     - Add a small `PrepareGrassDispatch` compute kernel and indirect dispatch args buffer so blade generation runs only for actual visible patch count from `_GrassCounters[0]`.
     - Add guardrails/diagnostics for candidate count, visible patch capacity, visible blade capacity, and generated dispatch dimensions.
  3. Simplify the grass shader for the performance preset:
     - Keep the indirect opaque path, but add a cheap shader mode with no wind texture sample, less/no procedural noise, no per-vertex `sin`/`pow` in depth/shadow passes, and cheaper lighting.
     - Prefer unlit or half-Lambert + ambient from terrain color for grass; avoid shadow/additional-light work.
     - Expose/test `Cull Back` for the performance mesh/material; keep `Cull Off` only if the blade mesh visually requires it.
  4. Make grass pass count explicit and cheap:
     - Disable grass shadows by default; if needed later, use near-only/proxy/blob shadows.
     - For depth-only/prepass use, create a minimal non-wind depth vertex path or exclude grass from prepass-related layers if visually acceptable.
     - Gate `AsyncGPUReadback` counters behind a diagnostics toggle or lower update rate.
  5. Tune PC URP settings for the 120 FPS target:
     - Review disabling `m_RequireOpaqueTexture` unless a visible effect requires it.
     - Review disabling `m_RequireDepthTexture` if no effects need camera depth, or avoid extra grass depth cost.
     - Disable or downsample SSAO for the performance target; current PC renderer has full-res SSAO active.
     - Reduce main-light shadow cost: fewer cascades and/or lower soft shadow quality if grass/forest shadows are not critical.
  6. Validate in Unity after implementation:
     - Same camera/scene at 1080p render scale 1 on RTX 2060.
     - Record CPU/GPU ms, uncapped FPS, visible grass blades/patches, dispatch dimensions, draw/SetPass deltas, shadow caster delta, and render texture changes.
     - Target: total GPU frame near <=8ms and grass incremental cost <=4ms.

- Historical previous plans follow below.

- Final technical action plan after first debate:
  1. Baseline/instrument first:
     - Capture Frame Debugger/RenderDoc with tree draws grouped by pass/material/mesh/LOD/shadow cascade.
     - Expose runtime counters: profile count, variant count, render buckets, shadow buckets, total indirect draw calls, visible instances per bucket, and zero-instance buckets.
     - Toggle `castShadows`, leaf rendering, billboard-only/proxy-only rendering, and tree render distance to isolate state vs fill vs shadow cost.
  2. Immediate low-risk state reduction:
     - Current code already uses `Graphics.DrawMeshInstancedIndirect`; the problem is bucket granularity, not missing indirect rendering.
     - `PlanetTreeRenderer.BuildDrawBuckets` creates buckets per profile/variant/LOD/submesh plus per-variant shadow proxy. With ~80 variants and ~8 draws/variant, this explains ~630 draw/SetPass calls.
     - Hard-cap profile `variantCount` to 2-3 for mass rendering first; recover variety through per-instance color/scale/yaw/wind/noise instead of unique meshes.
     - Pool/shared runtime materials by shader+texture+keyword instead of cloning per profile where material properties are equivalent; sort indirect draws by material/pass to reduce SetPass churn.
     - Add debug display/logging for bucket formulas so artists immediately see the draw-call cost of variants/profiles/LODs.
  3. Main renderer refactor:
     - Introduce render archetypes per profile/LOD (`HeroMesh`, `MassCanopyProxy`, `Billboard`, `ShadowProxy`) so mass forest indirect draws are grouped by profile/material/LOD, not by every procedural variant mesh.
     - Preserve full unique procedural variants only for close/interactive/hero trees; render the bulk forest with canonical/profile proxy meshes and per-instance visual variation.
     - Update `TreeCull.compute` mapping so collapsed variants append to shared archetype/shadow buckets efficiently.
  4. Foliage fill-rate refactor:
     - Avoid runtime convex-hull generation for now; use pre-authored generic low-poly puff/ellipsoid meshes or a simple generated parametric puff mesh for mass foliage LODs.
     - Add an opaque stylized canopy shader/variant: `Queue=Geometry`, `ZWrite On`, `Cull Back`, no `clip()`, color/rim/interior stylization via normals/vertex colors/procedural gradients rather than alpha.
     - Keep alpha-card silhouettes only for close hero LOD if visually required; aggressively transition mid/far trees to opaque puffs or analytical billboard impostors.
     - For remaining alpha billboards/cards, tighten masks/raise cutoff, trim geometry where practical, and benchmark URP depth prepass vs no prepass instead of enabling it blindly.
  5. Shadow refactor:
     - Keep main tree/leaf draws `ShadowCastingMode.Off`; render only opaque shadow proxies.
     - Collapse shadow buckets from per-variant to per-profile/per-archetype proxy meshes.
     - Add tree-specific shadow policy: near-only shadow distance, screen-size/world-size cutoff, no far leaf shadows, optional stylized blob/projected shadows for distant forest.
     - Verify no alpha-clip `ShadowCaster` pass is active for leaf/card materials in tree rendering.
  6. Validate against targets:
     - Phase 1 tactical target: tree draws/SetPass from ~630 to ~150-220 mainly via variant caps/material pooling/sorting.
     - Refactor target: mass forest tree draws <40-80 and tree shadow draw buckets <10-20 before cascade multiplication.
     - GPU target: reduce tree GPU from ~17ms toward 4-6ms on the same clean Game view capture, with near-tree art preserved.

- Final next-phase implementation plan after debate (foliage fill-rate refactor):
  1. Add opt-in mass foliage controls to `PlanetTreeSystem`:
     - `useOpaqueMassFoliage` default true.
     - `opaqueMassFoliageStartLod` default 2 or 3 so close LOD0/LOD1 can keep full trunk+alpha leaves.
     - Optional `opaqueMassFoliageMaterial` override, with a runtime fallback shader lookup.
  2. Add an opaque indirect canopy/proxy shader:
     - New shader e.g. `ForMankind/Tree Mass Canopy Opaque`.
     - Uses the same `VisibleTreeInstanceGpu` buffer and `_PlanetLocalToWorld` transform path as existing tree indirect shaders.
     - Tags `RenderType=Opaque`, `Queue=Geometry`, URP pipeline; `Cull Back`, `ZWrite On`; no `clip()`, no alpha texture sampling.
     - Stylization via per-instance `LeafColor`/`TrunkColor`, normals, simple rim/interior tint, and optional vertex `uv1`/height data.
  3. Reuse existing generated opaque proxy meshes first instead of generating new convex hulls:
     - `FractalTreeBurstBaker` already creates `ShadowProxyMeshes` with trunk capsule + canopy ellipsoid from terminal bounds.
     - For mass foliage LODs, draw this proxy mesh with the opaque canopy material as a visible render bucket, not only as a shadow bucket.
     - This is the simplest shippable opaque geometry path and avoids touching Burst mesh generation initially.
  4. Modify `PlanetTreeRenderer.BuildDrawBuckets` and GPU bucket mapping:
     - For LODs at/after `opaqueMassFoliageStartLod`, replace alpha billboard/cross-card render buckets with the opaque proxy mesh/material bucket.
     - Collapse opaque mass foliage render buckets per profile, not per variant, so all variants of the profile append to one shared visible opaque proxy bucket for those LODs.
     - Keep existing full trunk+leaf buckets for near LODs and interactive/pooled trees.
     - Preserve existing shadow-proxy bucket behavior from first pass.
     - Ensure bucket diagnostics report opaque mass foliage bucket count.
     - If the existing `TreeCull.compute` render bucket base assumes contiguous per-variant LOD buckets, update the source instance bucket mapping minimally and safely rather than adding a broad renderer rewrite.
  5. Verify:
     - Build runtime/editor C# projects.
     - Static grep/inspection confirms the opaque mass shader has no `clip()`/AlphaTest and is only used for mass LODs.
     - Runtime profiling still required by user in Unity to validate fill-rate reduction.

- Current shader compile bugfix plan:
  1. Treat `Tree Mass Canopy Opaque.shader` as an indirect-only shader, matching `Tree Billboard Cross.shader` style.
  2. Remove or bypass the `_TREE_INDIRECT` conditional path in ForwardLit so `Attributes` always declares `uint instanceID : SV_InstanceID` and vertex code can always index `_VisibleTreeInstances`.
  3. Remove unnecessary `_TREE_INDIRECT` local variant compilation if not needed, preventing Unity from compiling a non-indirect variant that lacks `instanceID`.
  4. Fix DepthOnly `Vert` warning by zero-initializing `Varyings output` or reducing DepthOnly varyings to only `positionCS`.
  5. Verify shader statically still has `Queue="Geometry"`, `RenderType="Opaque"`, and no `clip()`/AlphaTest/TransparentCutout; run C# builds if feasible.

## Debate Notes
- Current grass performance plan debate: completed.

## Planner Evaluation - Grass Plan
- Accepted debater feedback:
  - Treat the compute dispatch waste as the likely primary grass-specific GPU bottleneck and top implementation priority.
  - Keep global URP changes separate from grass-specific optimization because they affect whole-project visual fidelity.
  - Do not rely on excluding grass from URP depth prepass; make the grass `DepthOnly` path cheap instead.
- Rejected/avoided scope expansion:
  - No broad render-pipeline rewrite before the indirect dispatch, budget, and shader simplification pass is validated.

## Files To Change
- Implemented files:
  - `Assets/ProceduralPlanet/PlanetGrassSystem.cs`
  - `Assets/ProceduralPlanet/PlanetGrassRenderer.cs`
  - `Assets/ProceduralPlanet/GrassCulling.compute`
  - `Assets/ProceduralPlanet/ProceduralGrassIndirect.shader`
  - `Assets/ProceduralPlanet/Grass Indirect Shader.mat`
  - `Assets/Scenes/PlanetGrass.unity`

## Implementation Notes
- Implemented plan item #1 (indirect dispatch from actual visible patches):
  - Added `PrepareGrassDispatch` kernel in `GrassCulling.compute`.
  - Added `_DispatchArgs` (3 uint indirect dispatch args) and now run `GenerateGrassBlades` via `DispatchIndirect`.
  - Dispatch Y now derives from actual visible patch count (`_GrassCounters[0]`, clamped to capacity), not `visiblePatchCapacity`.
  - Zero-visible safety: dispatch args force `max(1, visiblePatchCount)` and blade kernel early-outs on `visiblePatchSlot >= visiblePatchCount`.
  - Added diagnostics counters: `_GrassCounters[2]=candidateGroups`, `_GrassCounters[3]=visiblePatchCount`.

- Implemented plan item #2 (guardrails / tunable budgets):
  - `PlanetGrassSystem` defaults adjusted for performance:
    - `castShadows=false`
    - `visiblePatchCapacity=4096`
    - `visibleBladeCapacity=350000`
  - Added diagnostics controls in `PlanetGrassSystem`:
    - `enableGrassDiagnostics` (default false)
    - `diagnosticsReadbackIntervalFrames` (default 15)
  - Tuned heavy serialized values in `Assets/Scenes/PlanetGrass.unity` (aggressive but editable):
    - `densityPerSquareMeter: 48`
    - `patchResolution: 128`
    - `maxCandidatesPerPatch: 512`
    - `lodDistances: 60/110/150`
    - `lodRatios: 1/0.25/0.05`
    - `fadeBandMeters: 35`
    - `castShadows: 0`
    - `visiblePatchCapacity: 4096`
    - `visibleBladeCapacity: 350000`

- Implemented plan item #3 (shader simplification):
  - `ProceduralGrassIndirect.shader` simplified:
    - Default `Cull Back` (`_CullMode=2`), same in `Grass Indirect Shader.mat`.
    - Replaced heavy noise + wind texture sampling path with cheap analytic wind wave.
    - Simplified ForwardLit shading math.
    - Added cheap depth vertex path (`GrassDepthVert`) that skips expensive tangent/yaw/wind work.
    - Removed `ShadowCaster` pass from this shader (performance-oriented preset path).
  - Runtime material creation preserves compatibility with existing materials that still use `_Cull`.

- Implemented plan item #4 (AsyncGPUReadback overhead gating):
  - `PlanetGrassRenderer.UpdateCounterReadback()` now early-outs when diagnostics are disabled.
  - Readback throttled by frame interval when enabled.
  - Added conditional diagnostic log for zero visible patches and blade-cap hits including requested candidate/patch groups.

- Clarification for user question on grass chunking:
  - Grass has patch-based GPU culling/generation, not full CPU chunk streaming.
  - `GeneratedChunkCount`, `ResidentChunkCount`, and `ActiveChunkCount` are currently aliases for patch counts (`patchCount` / `activePatchCount`), and `QueuedChunkCount` is always 0.
  - One global indirect draw is used; there are no per-chunk meshes/draws or chunk residency queues.

- Plan item #5 (global URP):
  - No global URP downgrades were made in this implementation pass.
- Current grass static findings:
  - Grass is already GPU-driven through `Graphics.DrawMeshInstancedIndirect`; draw-count reduction is not the main issue.
  - User stats support this: grass adds only ~15 draws / ~7 SetPass, but ~10ms GPU.
  - `Assets/Scenes/PlanetGrass.unity` contains very heavy serialized values: `densityPerSquareMeter=160`, `patchResolution=256`, `maxCandidatesPerPatch=4096`, `lodDistances=200/300/400`, `lodRatios=1/0.75/0.35`, `visiblePatchCapacity=12000`, `visibleBladeCapacity=1200000`, shadows on.
  - Heavy values can create huge GPU work: `GenerateGrassBlades` can launch about 49M threads/frame before early exits because it dispatches against `visiblePatchCapacity`, not actual visible patch count.
  - The 1.2M visible blade buffer is ~73MB alone, matching much of the user's observed buffer-memory delta.
  - Grass shader is opaque/ZWrite but defaults `_CullMode=0` / Cull Off; runtime material may keep this because `grass_alpha.mat` uses `_Cull`, not `_CullMode`.
  - Grass ForwardLit uses main light + SH; wind path uses `sincos`, `pow`, procedural noise, and a wind texture sample.
  - DepthOnly and ShadowCaster reuse the expensive winded vertex path.
  - PC URP has depth texture on, opaque texture on, HDR on, main light shadows, 4 cascades, high soft shadows, additional light shadows, and full-res SSAO active.
  - Project search found no `_CameraOpaqueTexture` use; `AtmosphereRendererFeature` requests depth, so depth texture is likely required.

- Historical previous debate notes follow below.

## Verdict
- revise before implementation

## Problems in Current Plan
- The plan correctly identifies the massive compute dispatch waste (~49M threads) but doesn't explicitly emphasize that this is likely the primary cause of the +10ms GPU time. Compute dispatches run on the GPU, and launching that many threads, even with early exits, will severely bottleneck GPU wave occupancy.
- The plan suggests modifying global URP settings (SSAO, Depth/Opaque textures) to hit the 120 FPS target. While helpful for overall performance, this alters global visual fidelity and doesn't directly address the *grass* +10ms incremental cost.
- The plan mentions excluding grass from the depth prepass. In URP, excluding specific opaque objects from the depth prepass is difficult without custom render features or changing render queues, which might break sorting or SSAO for grass.

## Better Plan
- Prioritize the `PrepareGrassDispatch` compute kernel and indirect dispatch args buffer fix as the absolute #1 action item. This alone might recover the majority of the 10ms GPU cost.
- Ensure the simplified grass shader's `DepthOnly` pass is extremely cheap (e.g., static position or very basic wind) rather than trying to exclude grass from the depth prepass entirely.
- Move the global URP settings tweaks (SSAO, Opaque/Depth textures) to an "Optional / Global Tuning" section, to be done only if the grass-specific fixes (compute dispatch, shader simplification, density reduction) don't reach the <=4ms target.

## Recommendation
- Approve the core technical fixes (especially the indirect dispatch args buffer), but revise the plan to prioritize the compute dispatch fix and separate global URP downgrades from grass-specific optimizations.

## Review Findings
- **Correctness**: The indirect dispatch logic in `GrassCulling.compute` and `PlanetGrassRenderer.cs` is correctly implemented. `PrepareGrassDispatch` calculates the required thread groups based on actual visible patches (`_GrassCounters[0]`), and `GenerateGrassBlades` safely early-outs if `visiblePatchSlot >= visiblePatchCount`. Zero-visible patches are handled safely by clamping dispatch args to `max(1, visiblePatchCount)`.
- **Safety**: The changes are safe. The `AsyncGPUReadback` is properly gated behind `enableGrassDiagnostics` and throttled by `diagnosticsReadbackIntervalFrames`, preventing unnecessary CPU-GPU sync overhead.
- **Maintainability**: The code is clean and well-structured. The shader simplification removes expensive operations (texture sampling, complex math) from the vertex and fragment stages, and the `DepthOnly` pass is now extremely cheap.
- **Performance Impact**: The massive compute dispatch waste (~49M threads) has been eliminated. The shader cost is significantly reduced. These changes are highly likely to achieve the <=4ms GPU target.
- **Build Verification**: `dotnet build "Assembly-CSharp.csproj"` completed successfully with 0 errors and 0 warnings.

## Current Status
- Implementation reviewed and verified via static analysis and successful C# build.
- The changes align perfectly with the approved plan and acceptance criteria.
- Ready for runtime performance and visual validation in Unity.
- Planner assessment requested for chunked grass + mesh LOD idea before any new implementation.

## Next Agent
- user (review planner assessment of chunked grass idea / provide profiling data or approval to plan next phase)

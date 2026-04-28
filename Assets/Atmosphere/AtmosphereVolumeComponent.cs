using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

[VolumeComponentMenu("ForMankind/Atmosphere Effect")]
[SupportedOnRenderPipeline(typeof(UniversalRenderPipelineAsset))]
public class AtmosphereVolumeComponent : VolumeComponent, IPostProcessComponent
{
    // Uses the inherited VolumeComponent.active bool — no BoolParameter needed.
    public bool IsActive() => active;
    public bool IsTileCompatible() => false;
}

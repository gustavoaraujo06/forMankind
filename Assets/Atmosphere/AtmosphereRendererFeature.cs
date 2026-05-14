using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.Rendering.RenderGraphModule;

public class AtmosphereRendererFeature : ScriptableRendererFeature
{
    [SerializeField] Shader compositeShader;

    static readonly int s_CameraDepthTexture = Shader.PropertyToID("_CameraDepthTexture");

    Material       _compositeMaterial;
    AtmospherePass _pass;

    public override void Create()
    {
        if (compositeShader == null)
            compositeShader = Shader.Find("Hidden/FullScreen/AtmosphereComposite");

        if (compositeShader != null)
            _compositeMaterial = CoreUtils.CreateEngineMaterial(compositeShader);
        else
            Debug.LogWarning("[AtmosphereRendererFeature] Composite shader 'Hidden/FullScreen/AtmosphereComposite' not found.");

        _pass = new AtmospherePass
        {
            compositeMaterial = _compositeMaterial,
        };
    }

    public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData)
    {
        if (_compositeMaterial == null) return;
        var camType = renderingData.cameraData.cameraType;
        if (camType != CameraType.Game) return;
        renderer.EnqueuePass(_pass);
    }

    protected override void Dispose(bool disposing)
    {
        CoreUtils.Destroy(_compositeMaterial);
    }

    class AtmospherePass : ScriptableRenderPass
    {
        public Material compositeMaterial;

        public AtmospherePass()
        {
            renderPassEvent = RenderPassEvent.AfterRenderingTransparents;
            ConfigureInput(ScriptableRenderPassInput.Depth);
        }

        class CompositeData
        {
            public Material      material;
            public TextureHandle source;
            public TextureHandle depth;
        }

        class CopyData { public TextureHandle source; }

        public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
        {
            if (compositeMaterial == null) return;
            if (AtmosphereSystem.CurrentProfile == null) return;

            var stack = VolumeManager.instance.stack;
            var comp  = stack.GetComponent<AtmosphereVolumeComponent>();
            if (comp == null || !comp.IsActive()) return;

            var resourceData = frameData.Get<UniversalResourceData>();
            var cameraData   = frameData.Get<UniversalCameraData>();
            if (resourceData.isActiveTargetBackBuffer) return;
            if (!resourceData.activeColorTexture.IsValid()) return;
            if (!resourceData.activeDepthTexture.IsValid()) return;

            var desc = cameraData.cameraTargetDescriptor;
            desc.depthBufferBits = 0;
            TextureHandle temp = UniversalRenderer.CreateRenderGraphTexture(renderGraph, desc, "_AtmosphereTemp", false);
            TextureHandle activeColor = resourceData.activeColorTexture;
            TextureHandle activeDepth = resourceData.activeDepthTexture;

            using (var builder = renderGraph.AddRasterRenderPass<CompositeData>("VolumetricAtmosphere", out var data))
            {
                data.material = compositeMaterial;
                data.source   = activeColor;
                data.depth    = activeDepth;

                builder.UseTexture(activeColor);
                builder.UseTexture(activeDepth);
                builder.SetRenderAttachment(temp, 0);
                builder.AllowPassCulling(false);
                builder.AllowGlobalStateModification(true);

                builder.SetRenderFunc(static (CompositeData d, RasterGraphContext ctx) =>
                {
                    ctx.cmd.SetGlobalTexture(s_CameraDepthTexture, d.depth);
                    Blitter.BlitTexture(ctx.cmd, d.source, new Vector4(1f, 1f, 0f, 0f), d.material, 0);
                });
            }

            using (var builder = renderGraph.AddRasterRenderPass<CopyData>("VolumetricAtmosphereCopyBack", out var data))
            {
                data.source = temp;
                builder.UseTexture(temp);
                builder.SetRenderAttachment(activeColor, 0);
                builder.AllowPassCulling(false);

                builder.SetRenderFunc(static (CopyData d, RasterGraphContext ctx) =>
                {
                    Blitter.BlitTexture(ctx.cmd, d.source, new Vector4(1f, 1f, 0f, 0f), 0f, false);
                });
            }
        }
    }
}

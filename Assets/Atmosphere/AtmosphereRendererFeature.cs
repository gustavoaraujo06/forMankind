using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.Rendering.RenderGraphModule;

public class AtmosphereRendererFeature : ScriptableRendererFeature
{
    [SerializeField] Shader shader;
    [SerializeField] bool   mobileQuality;

    static readonly int s_UseMobile = Shader.PropertyToID("_AtmoUseMobileQuality");

    Material       _material;
    AtmospherePass _pass;

    public override void Create()
    {
        if (shader == null)
            shader = Shader.Find("Hidden/FullScreen/Atmosphere");

        if (shader != null)
            _material = CoreUtils.CreateEngineMaterial(shader);
        else
            Debug.LogWarning("[AtmosphereRendererFeature] Shader 'Hidden/FullScreen/Atmosphere' not found.");

        Shader.SetGlobalInt(s_UseMobile, mobileQuality ? 1 : 0);
        _pass = new AtmospherePass(_material);
    }

    public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData)
    {
        if (_material == null) return;

        var camType = renderingData.cameraData.cameraType;
        if (camType != CameraType.Game && camType != CameraType.SceneView) return;

        renderer.EnqueuePass(_pass);
    }

    protected override void Dispose(bool disposing)
    {
        CoreUtils.Destroy(_material);
        _pass?.Dispose();
    }

    // ── Pass data structs ────────────────────────────────────────────────────

    class EffectPassData
    {
        public Material      material;
        public TextureHandle source;
        public TextureHandle depth;
    }

    class CopyPassData
    {
        public TextureHandle source;
    }

    // ── Render pass ──────────────────────────────────────────────────────────

    class AtmospherePass : ScriptableRenderPass, System.IDisposable
    {
        readonly Material _material;
        RTHandle          _tempHandle; // used only in compatibility mode

        static readonly int s_DepthTex = Shader.PropertyToID("_CameraDepthTexture");

        public AtmospherePass(Material mat)
        {
            _material       = mat;
            renderPassEvent = RenderPassEvent.BeforeRenderingPostProcessing;
            ConfigureInput(ScriptableRenderPassInput.Depth);
        }

        // ── Render Graph path (Unity 6 default) ─────────────────────────────
        public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
        {
            if (_material == null) return;

            var stack = VolumeManager.instance.stack;
            var comp  = stack.GetComponent<AtmosphereVolumeComponent>();
            if (comp == null || !comp.IsActive()) return;

            var resourceData = frameData.Get<UniversalResourceData>();
            var cameraData   = frameData.Get<UniversalCameraData>();

            TextureHandle activeColor = resourceData.activeColorTexture;
            if (!activeColor.IsValid()) return;

            var desc = cameraData.cameraTargetDescriptor;
            desc.depthBufferBits = 0;
            TextureHandle temp = UniversalRenderer.CreateRenderGraphTexture(
                renderGraph, desc, "_AtmosphereTemp", false);

            // Pass 1: blit through atmosphere shader → temp
            using (var builder = renderGraph.AddRasterRenderPass<EffectPassData>(
                       "AtmosphereEffect", out var passData))
            {
                passData.material = _material;
                passData.source   = activeColor;
                passData.depth    = resourceData.activeDepthTexture;

                builder.UseTexture(activeColor);
                if (passData.depth.IsValid())
                    builder.UseTexture(passData.depth);
                builder.SetRenderAttachment(temp, 0);
                builder.AllowPassCulling(false);
                builder.AllowGlobalStateModification(true);

                builder.SetRenderFunc(static (EffectPassData data, RasterGraphContext ctx) =>
                {
                    if (data.depth.IsValid())
                        ctx.cmd.SetGlobalTexture(s_DepthTex, data.depth);
                    Blitter.BlitTexture(ctx.cmd, data.source,
                        new Vector4(1f, 1f, 0f, 0f), data.material, 0);
                });
            }

            // Pass 2: copy temp → active color
            using (var builder = renderGraph.AddRasterRenderPass<CopyPassData>(
                       "AtmosphereCopyBack", out var passData))
            {
                passData.source = temp;
                builder.UseTexture(temp);
                builder.SetRenderAttachment(activeColor, 0);
                builder.AllowPassCulling(false);

                builder.SetRenderFunc(static (CopyPassData data, RasterGraphContext ctx) =>
                {
                    Blitter.BlitTexture(ctx.cmd, data.source,
                        new Vector4(1f, 1f, 0f, 0f), 0f, false);
                });
            }
        }

        // ── Compatibility mode path (RenderGraph disabled) ───────────────────
        [System.Obsolete("Compatibility-mode fallback. The default Unity 6 path uses RecordRenderGraph.")]
        public override void OnCameraSetup(CommandBuffer cmd, ref RenderingData renderingData)
        {
            var desc = renderingData.cameraData.cameraTargetDescriptor;
            desc.depthBufferBits = 0;
#pragma warning disable CS0618
            RenderingUtils.ReAllocateIfNeeded(ref _tempHandle, desc, name: "_AtmosphereTemp");
#pragma warning restore CS0618
        }

        [System.Obsolete("Compatibility-mode fallback. The default Unity 6 path uses RecordRenderGraph.")]
        public override void Execute(ScriptableRenderContext context, ref RenderingData renderingData)
        {
            if (_material == null) return;

            var stack = VolumeManager.instance.stack;
            var comp  = stack.GetComponent<AtmosphereVolumeComponent>();
            if (comp == null || !comp.IsActive()) return;

            var cmd         = CommandBufferPool.Get("AtmosphereEffect");
#pragma warning disable CS0618
            var colorTarget = renderingData.cameraData.renderer.cameraColorTargetHandle;
            var depthTarget = renderingData.cameraData.renderer.cameraDepthTargetHandle;
#pragma warning restore CS0618

            cmd.SetGlobalTexture(s_DepthTex, depthTarget);
            Blitter.BlitCameraTexture(cmd, colorTarget, _tempHandle, _material, 0);
            Blitter.BlitCameraTexture(cmd, _tempHandle, colorTarget);

            context.ExecuteCommandBuffer(cmd);
            CommandBufferPool.Release(cmd);
        }

        public void Dispose()
        {
            _tempHandle?.Release();
            _tempHandle = null;
        }
    }
}

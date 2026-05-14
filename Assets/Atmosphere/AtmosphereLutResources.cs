using System;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;

public class AtmosphereLutResources : IDisposable
{
    public const int TransmittanceWidth  = 256;
    public const int TransmittanceHeight = 64;
    public const int MultiScatterWidth   = 32;
    public const int MultiScatterHeight  = 32;
    public const int SkyViewWidth        = 256;
    public const int SkyViewHeight       = 144;
    public const int APWidth             = 128;
    public const int APHeight            = 72;
    public const int APDepth             = 48;

    public RTHandle TransmittanceLUT { get; private set; }
    public RTHandle MultiScatterLUT  { get; private set; }
    public RTHandle SkyViewLUT       { get; private set; }
    public RTHandle AerialPerspectiveLUT { get; private set; }

    public int LastBakedVersion { get; set; } = int.MinValue;

    public void Allocate()
    {
        TransmittanceLUT ??= RTHandles.Alloc(
            TransmittanceWidth, TransmittanceHeight,
            colorFormat: GraphicsFormat.R16G16B16A16_SFloat,
            enableRandomWrite: true, dimension: TextureDimension.Tex2D,
            filterMode: FilterMode.Bilinear, wrapMode: TextureWrapMode.Clamp,
            name: "_AtmoTransmittanceLUT");

        MultiScatterLUT ??= RTHandles.Alloc(
            MultiScatterWidth, MultiScatterHeight,
            colorFormat: GraphicsFormat.R16G16B16A16_SFloat,
            enableRandomWrite: true, dimension: TextureDimension.Tex2D,
            filterMode: FilterMode.Bilinear, wrapMode: TextureWrapMode.Clamp,
            name: "_AtmoMultiScatterLUT");

        SkyViewLUT ??= RTHandles.Alloc(
            SkyViewWidth, SkyViewHeight,
            colorFormat: GraphicsFormat.R16G16B16A16_SFloat,
            enableRandomWrite: true, dimension: TextureDimension.Tex2D,
            filterMode: FilterMode.Bilinear, wrapMode: TextureWrapMode.Clamp,
            name: "_AtmoSkyViewLUT");

        if (AerialPerspectiveLUT == null)
        {
            var desc = new RenderTextureDescriptor(APWidth, APHeight, GraphicsFormat.R16G16B16A16_SFloat, 0)
            {
                dimension = TextureDimension.Tex3D,
                volumeDepth = APDepth,
                enableRandomWrite = true,
                useMipMap = false,
                autoGenerateMips = false,
            };
            AerialPerspectiveLUT = RTHandles.Alloc(desc, filterMode: FilterMode.Bilinear, wrapMode: TextureWrapMode.Clamp, name: "_AtmoAerialPerspectiveLUT");
        }
    }

    public void Dispose()
    {
        TransmittanceLUT?.Release(); TransmittanceLUT = null;
        MultiScatterLUT?.Release();  MultiScatterLUT = null;
        SkyViewLUT?.Release();       SkyViewLUT = null;
        AerialPerspectiveLUT?.Release(); AerialPerspectiveLUT = null;
    }
}

using System;
using System.Collections.Generic;
using UnityEngine;

public enum FractalBranchingStrategy
{
    Monopodial = 0,
    Sympodial = 1,
    Dichotomous = 2,
    Whorled = 3,
    MultiStem = 4,
    Columnar = 5,
    Palmate = 6
}

public enum FractalCrownEnvelopeShape
{
    None = 0,
    Umbrella = 1,
    Sphere = 2,
    Cone = 3,
    WeepingBell = 4,
    Cup = 5
}

public enum FractalPhyllotaxis
{
    Golden = 0,
    Alternate = 1,
    Opposite = 2,
    WhorledK = 3
}

[Serializable]
public sealed class FractalSympodialSettings
{
    [Range(2, 5)] public int successorCount = 3;
    [Range(0.5f, 1f)] public float dominanceRatio = 0.85f;
    public Vector2 forkAngleDegrees = new Vector2(28f, 50f);
    [Range(0f, 1f)] public float verticalReorientation = 0.25f;
    public bool coplanar;

    public void Validate()
    {
        successorCount = Mathf.Clamp(successorCount, 2, 5);
        dominanceRatio = Mathf.Clamp(dominanceRatio, 0.5f, 1f);
        forkAngleDegrees = NormalizeRange(forkAngleDegrees, 0f, 89f);
        verticalReorientation = Mathf.Clamp01(verticalReorientation);
    }

    private static Vector2 NormalizeRange(Vector2 value, float min, float max)
    {
        value.x = Mathf.Clamp(value.x, min, max);
        value.y = Mathf.Clamp(value.y, min, max);
        if (value.y < value.x)
            (value.x, value.y) = (value.y, value.x);
        return value;
    }
}

[Serializable]
public sealed class FractalWhorledSettings
{
    [Range(0.05f, 0.5f)] public float whorlSpacingNormalized = 0.18f;
    [Range(2, 8)] public int branchesPerWhorl = 5;
    public Vector2 whorlAngleDegrees = new Vector2(45f, 75f);
    public Vector2 azimuthJitterDegrees = new Vector2(-12f, 12f);
    [Range(0f, 1f)] public float perWhorlAzimuthOffset = 0.5f;
    [Range(0f, 1f)] public float startHeightNormalized = 0.18f;

    public void Validate()
    {
        whorlSpacingNormalized = Mathf.Clamp(whorlSpacingNormalized, 0.05f, 0.5f);
        branchesPerWhorl = Mathf.Clamp(branchesPerWhorl, 2, 8);
        whorlAngleDegrees = NormalizeRange(whorlAngleDegrees, 0f, 89f);
        azimuthJitterDegrees = NormalizeRange(azimuthJitterDegrees, -180f, 180f);
        perWhorlAzimuthOffset = Mathf.Clamp01(perWhorlAzimuthOffset);
        startHeightNormalized = Mathf.Clamp01(startHeightNormalized);
    }

    private static Vector2 NormalizeRange(Vector2 value, float min, float max)
    {
        value.x = Mathf.Clamp(value.x, min, max);
        value.y = Mathf.Clamp(value.y, min, max);
        if (value.y < value.x)
            (value.x, value.y) = (value.y, value.x);
        return value;
    }
}

[Serializable]
public sealed class FractalMultiStemSettings
{
    [Range(2, 8)] public int stemCount = 4;
    public Vector2 stemSpreadDegrees = new Vector2(8f, 22f);
    [Range(0.5f, 1.5f)] public float stemBaseRadiusFraction = 0.85f;
    [Range(0f, 0.6f)] public float baseClumpRadius = 0.18f;
    [Range(0f, 0.6f)] public float perStemLengthJitter = 0.18f;

    public void Validate()
    {
        stemCount = Mathf.Clamp(stemCount, 2, 8);
        stemSpreadDegrees = NormalizeRange(stemSpreadDegrees, 0f, 60f);
        stemBaseRadiusFraction = Mathf.Clamp(stemBaseRadiusFraction, 0.5f, 1.5f);
        baseClumpRadius = Mathf.Clamp(baseClumpRadius, 0f, 0.6f);
        perStemLengthJitter = Mathf.Clamp(perStemLengthJitter, 0f, 0.6f);
    }

    private static Vector2 NormalizeRange(Vector2 value, float min, float max)
    {
        value.x = Mathf.Clamp(value.x, min, max);
        value.y = Mathf.Clamp(value.y, min, max);
        if (value.y < value.x)
            (value.x, value.y) = (value.y, value.x);
        return value;
    }
}

[Serializable]
public sealed class FractalColumnarSettings
{
    [Range(0f, 30f)] public float narrowAngleDegrees = 12f;
    public Vector2 lengthDecay = new Vector2(0.62f, 0.82f);
    public Vector2 radiusDecay = new Vector2(0.42f, 0.62f);
    [Range(0f, 1f)] public float verticalBias = 0.85f;
    public Vector2Int childrenPerLevel = new Vector2Int(3, 5);
    public Vector2 childStartRange = new Vector2(0.18f, 0.96f);

    public void Validate()
    {
        narrowAngleDegrees = Mathf.Clamp(narrowAngleDegrees, 0f, 30f);
        lengthDecay = NormalizeRange(lengthDecay, 0.05f, 0.98f);
        radiusDecay = NormalizeRange(radiusDecay, 0.05f, 0.95f);
        verticalBias = Mathf.Clamp01(verticalBias);
        childrenPerLevel.x = Mathf.Clamp(childrenPerLevel.x, 0, 12);
        childrenPerLevel.y = Mathf.Clamp(childrenPerLevel.y, 0, 12);
        if (childrenPerLevel.y < childrenPerLevel.x)
            (childrenPerLevel.x, childrenPerLevel.y) = (childrenPerLevel.y, childrenPerLevel.x);
        childStartRange = NormalizeRange(childStartRange, 0.02f, 0.98f);
    }

    private static Vector2 NormalizeRange(Vector2 value, float min, float max)
    {
        value.x = Mathf.Clamp(value.x, min, max);
        value.y = Mathf.Clamp(value.y, min, max);
        if (value.y < value.x)
            (value.x, value.y) = (value.y, value.x);
        return value;
    }
}

[Serializable]
public sealed class FractalPalmateSettings
{
    [Min(0.5f)] public float crownRadius = 2.4f;
    [Range(8, 64)] public int frondCount = 22;
    public Vector2 frondLength = new Vector2(2.0f, 3.2f);
    [Range(0f, 90f)] public float frondPitchDegrees = 38f;
    [Range(0f, 1f)] public float frondDroop = 0.35f;

    public void Validate()
    {
        crownRadius = Mathf.Max(0.5f, crownRadius);
        frondCount = Mathf.Clamp(frondCount, 8, 64);
        frondLength = NormalizeRange(frondLength, 0.1f, 20f);
        frondPitchDegrees = Mathf.Clamp(frondPitchDegrees, 0f, 90f);
        frondDroop = Mathf.Clamp01(frondDroop);
    }

    private static Vector2 NormalizeRange(Vector2 value, float min, float max)
    {
        value.x = Mathf.Clamp(value.x, min, max);
        value.y = Mathf.Clamp(value.y, min, max);
        if (value.y < value.x)
            (value.x, value.y) = (value.y, value.x);
        return value;
    }
}

[Serializable]
public sealed class FractalDepthBand
{
    [Min(0)] public int fromDepth;
    [Min(0)] public int toDepth = 12;
    public FractalBranchingStrategy strategy = FractalBranchingStrategy.Monopodial;

    public FractalSympodialSettings sympodial = new FractalSympodialSettings();
    public FractalWhorledSettings whorled = new FractalWhorledSettings();
    public FractalMultiStemSettings multiStem = new FractalMultiStemSettings();
    public FractalColumnarSettings columnar = new FractalColumnarSettings();
    public FractalPalmateSettings palmate = new FractalPalmateSettings();

    public bool Contains(int depth) => depth >= fromDepth && depth <= toDepth;

    public void Validate()
    {
        fromDepth = Mathf.Max(0, fromDepth);
        toDepth = Mathf.Max(fromDepth, toDepth);
        sympodial ??= new FractalSympodialSettings();
        whorled ??= new FractalWhorledSettings();
        multiStem ??= new FractalMultiStemSettings();
        columnar ??= new FractalColumnarSettings();
        palmate ??= new FractalPalmateSettings();
        sympodial.Validate();
        whorled.Validate();
        multiStem.Validate();
        columnar.Validate();
        palmate.Validate();
    }
}

[Serializable]
public sealed class FractalWeepingModifier
{
    public bool enabled;
    [Range(0f, 1f)] public float archThreshold = 0.4f;
    [Range(0f, 1f)] public float droopStrength = 0.6f;
    [Range(0f, 2f)] public float archCurvature = 1f;
    [Range(0, 12)] public int minDepth = 1;

    public void Validate()
    {
        archThreshold = Mathf.Clamp01(archThreshold);
        droopStrength = Mathf.Clamp01(droopStrength);
        archCurvature = Mathf.Clamp(archCurvature, 0f, 2f);
        minDepth = Mathf.Clamp(minDepth, 0, 12);
    }
}

[Serializable]
public sealed class FractalReiterationModifier
{
    public bool enabled;
    [Range(0f, 0.3f)] public float probabilityPerBranch = 0.05f;
    [Range(1, 4)] public int miniTreeDepth = 2;
    [Range(0.1f, 1f)] public float miniTreeScale = 0.45f;
    [Range(0, 8)] public int minDepth = 1;

    public void Validate()
    {
        probabilityPerBranch = Mathf.Clamp(probabilityPerBranch, 0f, 0.3f);
        miniTreeDepth = Mathf.Clamp(miniTreeDepth, 1, 4);
        miniTreeScale = Mathf.Clamp(miniTreeScale, 0.1f, 1f);
        minDepth = Mathf.Clamp(minDepth, 0, 8);
    }
}

[Serializable]
public sealed class FractalApicalGradientModifier
{
    public bool enabled;
    [Range(0f, 1f)] public float tipWeakening = 0.4f;
    [Range(0f, 1f)] public float baseStrengthening = 0.2f;

    public void Validate()
    {
        tipWeakening = Mathf.Clamp01(tipWeakening);
        baseStrengthening = Mathf.Clamp01(baseStrengthening);
    }
}

[Serializable]
public sealed class FractalCrownEnvelopeSettings
{
    public FractalCrownEnvelopeShape shape = FractalCrownEnvelopeShape.None;
    [Range(0f, 1f)] public float pullStrength = 0.3f;
    [Min(0.5f)] public float targetHeight = 8f;
    [Min(0.5f)] public float targetRadius = 6f;
    [Range(0f, 1f)] public float verticalCenter = 0.65f;

    public bool IsActive => shape != FractalCrownEnvelopeShape.None && pullStrength > 0f;

    public void Validate()
    {
        pullStrength = Mathf.Clamp01(pullStrength);
        targetHeight = Mathf.Max(0.5f, targetHeight);
        targetRadius = Mathf.Max(0.5f, targetRadius);
        verticalCenter = Mathf.Clamp01(verticalCenter);
    }
}

[Serializable]
public sealed class FractalPhyllotaxisSettings
{
    public FractalPhyllotaxis mode = FractalPhyllotaxis.Golden;
    [Range(2, 8)] public int kForWhorled = 3;

    public float StepDegrees(int childIndex)
    {
        switch (mode)
        {
            case FractalPhyllotaxis.Alternate: return 180f * childIndex;
            case FractalPhyllotaxis.Opposite: return (childIndex % 2 == 0 ? 0f : 180f);
            case FractalPhyllotaxis.WhorledK: return (360f / Mathf.Max(2, kForWhorled)) * childIndex;
            case FractalPhyllotaxis.Golden:
            default: return FractalTreeMath.GoldenAngleDegrees * childIndex;
        }
    }

    public void Validate()
    {
        kForWhorled = Mathf.Clamp(kForWhorled, 2, 8);
    }
}

[Serializable]
public sealed class FractalBranchingArchitecture
{
    public List<FractalDepthBand> bands = new List<FractalDepthBand>();
    public FractalWeepingModifier weeping = new FractalWeepingModifier();
    public FractalReiterationModifier reiteration = new FractalReiterationModifier();
    public FractalApicalGradientModifier apicalGradient = new FractalApicalGradientModifier();
    public FractalCrownEnvelopeSettings crownEnvelope = new FractalCrownEnvelopeSettings();
    public FractalPhyllotaxisSettings phyllotaxis = new FractalPhyllotaxisSettings();

    public FractalDepthBand GetBandForDepth(int depth)
    {
        if (bands == null)
            return null;
        for (int i = 0; i < bands.Count; i++)
        {
            FractalDepthBand band = bands[i];
            if (band != null && band.Contains(depth))
                return band;
        }
        return null;
    }

    public FractalBranchingStrategy GetStrategyForDepth(int depth)
    {
        FractalDepthBand band = GetBandForDepth(depth);
        return band != null ? band.strategy : FractalBranchingStrategy.Monopodial;
    }

    public void Validate()
    {
        bands ??= new List<FractalDepthBand>();
        weeping ??= new FractalWeepingModifier();
        reiteration ??= new FractalReiterationModifier();
        apicalGradient ??= new FractalApicalGradientModifier();
        crownEnvelope ??= new FractalCrownEnvelopeSettings();
        phyllotaxis ??= new FractalPhyllotaxisSettings();

        for (int i = 0; i < bands.Count; i++)
        {
            FractalDepthBand band = bands[i];
            if (band == null)
                continue;
            band.Validate();
        }

        weeping.Validate();
        reiteration.Validate();
        apicalGradient.Validate();
        crownEnvelope.Validate();
        phyllotaxis.Validate();
    }
}

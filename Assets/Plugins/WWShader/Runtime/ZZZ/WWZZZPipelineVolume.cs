using System;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace WWShader.ZZZ
{
    public enum WWZZZDebugViewMode
    {
        None = 0,
        EncodedRim = 1,
        LutWeight = 2,
        HairTransmittance = 3,
        HairShadowMask = 4,
        CharAndSkinMask = 5
    }

    [Serializable]
    public sealed class WWZZZDebugViewModeParameter : VolumeParameter<WWZZZDebugViewMode>
    {
        public WWZZZDebugViewModeParameter(WWZZZDebugViewMode value, bool overrideState = false)
            : base(value, overrideState) { }
    }

    [Serializable]
    [VolumeComponentMenu("WWShader/ZZZ Character Pipeline")]
    [SupportedOnRenderPipeline(typeof(UniversalRenderPipelineAsset))]
    public sealed class WWZZZPipelineVolume : VolumeComponent, IPostProcessComponent
    {
        [Header("Pipeline Master")]
        public BoolParameter enablePipeline = new BoolParameter(false);
        public BoolParameter showcaseMode = new BoolParameter(false);

        [Header("1. Stencil Hair Shadow")]
        public BoolParameter enableHairShadow = new BoolParameter(true);

        [Header("2. Eye-Through-Hair Feature Composite")]
        public BoolParameter enableEyeThroughHair = new BoolParameter(true);
        public ClampedFloatParameter eyeThroughIntensity = new ClampedFloatParameter(1.0f, 0f, 1.5f);

        [Header("3. Character 32^3 Log2 LUT (PS26)")]
        public BoolParameter enableCharacterLut = new BoolParameter(true);
        public Texture3DParameter customCharacterLut = new Texture3DParameter(null);
        public ClampedFloatParameter lutIntensity = new ClampedFloatParameter(0.65f, 0f, 1f);
        public ClampedFloatParameter lutExposure = new ClampedFloatParameter(1.0f, 0.25f, 3.0f);
        public BoolParameter lutCharacterOnly = new BoolParameter(true);

        [Header("4. Screen-Space Depth Rim (PS26)")]
        public BoolParameter enableScreenSpaceRim = new BoolParameter(true);
        public ClampedFloatParameter rimWidth = new ClampedFloatParameter(1.0f, 0.2f, 3.0f);
        public ClampedFloatParameter rimIntensity = new ClampedFloatParameter(0.75f, 0f, 2.5f);
        public ColorParameter globalRimColor = new ColorParameter(Color.white, false, false, true);

        [Header("5. Late Transparent Cloth Layer")]
        public BoolParameter enableTransparentPass = new BoolParameter(true);

        [Header("6. Native NAP Bloom (R11G11B10)")]
        public BoolParameter enableNapBloom = new BoolParameter(true);
        public MinFloatParameter bloomThreshold = new MinFloatParameter(0.88f, 0f);
        public ClampedFloatParameter bloomPrefilterGain = new ClampedFloatParameter(1.0f, 0f, 3.0f);
        public ClampedFloatParameter bloomIntensity = new ClampedFloatParameter(0.32f, 0f, 2.0f);
        public Vector4Parameter bloomLevelWeights = new Vector4Parameter(new Vector4(0.38f, 0.30f, 0.22f, 0.14f));

        [Header("7. Native Entity & Ambient Overrides")]
        public Vector4Parameter entityParams = new Vector4Parameter(new Vector4(1f, 1f, 0f, 1f));
        public Vector4Parameter rimStyle = new Vector4Parameter(new Vector4(1f, 0f, 1f, 1f));
        public ColorParameter showcaseAmbientColor = new ColorParameter(new Color(0.26f, 0.26f, 0.31f, 1f), false, false, true);
        public ClampedFloatParameter showcaseAmbientBlend = new ClampedFloatParameter(0f, 0f, 1f);

        [Header("Debug")]
        public WWZZZDebugViewModeParameter debugView = new WWZZZDebugViewModeParameter(WWZZZDebugViewMode.None);

        public bool IsActive() => enablePipeline.value;
    }
}

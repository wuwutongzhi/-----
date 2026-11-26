using System;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RendererUtils;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.RenderGraphModule.Util;
using UnityEngine.Rendering.Universal;

namespace WWShader.ZZZ
{
    public sealed class WWZZZRendererFeature : ScriptableRendererFeature
    {
        [Serializable]
        public sealed class Settings
        {
            public LayerMask characterLayerMask = ~0;
            public Shader featureCompositeShader;
            public Shader characterLutShader;
            public Shader screenSpaceRimShader;
            public Shader napBloomShader;
            public Texture3D fallbackCharacterLut;
        }

        public Settings settings = new Settings();

        private Material _featureCompositeMat;
        private Material _characterLutMat;
        private Material _screenSpaceRimMat;
        private Material _napBloomMat;

        private PreOpaquePass _preOpaquePass;
        private DeferredResolvePass _deferredResolvePass;
        private NapBloomPass _napBloomPass;

        private static readonly int HairShadowMaskId = Shader.PropertyToID("_ZZZHairShadowMaskTex");
        private static readonly int HairShadowEnabledId = Shader.PropertyToID("_ZZZHairShadowEnabled");
        private static readonly int CharacterLutTexId = Shader.PropertyToID("_ZZZCharacterLutTex");
        private static readonly int CharacterLutEnabledId = Shader.PropertyToID("_ZZZCharacterLutEnabled");
        private static readonly int CharacterLutIntensityId = Shader.PropertyToID("_ZZZCharacterLutIntensity");
        private static readonly int CharacterLutExposureId = Shader.PropertyToID("_ZZZCharacterLutExposure");
        private static readonly int CharacterLutSizeId = Shader.PropertyToID("_ZZZCharacterLutSize");
        private static readonly int LutCharacterOnlyId = Shader.PropertyToID("_ZZZLutCharacterOnly");
        private static readonly int ShowcaseModeId = Shader.PropertyToID("_ZZZShowcaseMode");
        private static readonly int GlobalEntityParamsId = Shader.PropertyToID("_ZZZGlobalEntityParams");
        private static readonly int GlobalRimStyleId = Shader.PropertyToID("_ZZZGlobalRimStyle");
        private static readonly int GlobalRimColorId = Shader.PropertyToID("_ZZZGlobalRimColor");
        private static readonly int GlobalAmbientColorId = Shader.PropertyToID("_ZZZGlobalAmbientColor");

        private static readonly int AuxRimLutTexId = Shader.PropertyToID("_ZZZAuxRimLutTex");
        private static readonly int AuxRimGeoTexId = Shader.PropertyToID("_ZZZAuxRimGeoTex");
        private static readonly int AuxMasksTexId = Shader.PropertyToID("_ZZZAuxMasksTex");
        private static readonly int FeatureColorTexId = Shader.PropertyToID("_ZZZFeatureColorTex");
        private static readonly int FeatureIntensityId = Shader.PropertyToID("_ZZZFeatureIntensity");
        private static readonly int DebugModeId = Shader.PropertyToID("_ZZZDebugMode");

        private static readonly int RimWidthId = Shader.PropertyToID("_ZZZRimWidth");
        private static readonly int RimIntensityId = Shader.PropertyToID("_ZZZRimIntensity");
        private static readonly int ProjectionM11Id = Shader.PropertyToID("_ZZZProjectionM11");

        private static readonly int BloomParamsId = Shader.PropertyToID("_ZZZBloomParams");
        private static readonly int BloomTexelId = Shader.PropertyToID("_ZZZBloomTexel");
        private static readonly int BloomWeightsId = Shader.PropertyToID("_ZZZBloomWeights");
        private static readonly int BloomBaseTexId = Shader.PropertyToID("_ZZZBloomBaseTex");
        private static readonly int BloomL1TexId = Shader.PropertyToID("_ZZZBloomL1Tex");
        private static readonly int BloomL2TexId = Shader.PropertyToID("_ZZZBloomL2Tex");
        private static readonly int BloomL3TexId = Shader.PropertyToID("_ZZZBloomL3Tex");
        private static readonly int BloomGlowTexId = Shader.PropertyToID("_ZZZBloomGlowTex");

        public override void Create()
        {
            EnsureMaterials();

            _preOpaquePass = new PreOpaquePass
            {
                renderPassEvent = RenderPassEvent.BeforeRenderingOpaques
            };
            _deferredResolvePass = new DeferredResolvePass
            {
                renderPassEvent = RenderPassEvent.AfterRenderingOpaques
            };
            _napBloomPass = new NapBloomPass
            {
                renderPassEvent = RenderPassEvent.BeforeRenderingPostProcessing
            };
        }

        private void EnsureMaterials()
        {
            if (settings.featureCompositeShader == null)
                settings.featureCompositeShader = Shader.Find("Hidden/WWShader/Character_zzz/FeatureComposite");
            if (settings.characterLutShader == null)
                settings.characterLutShader = Shader.Find("Hidden/WWShader/Character_zzz/CharacterLut");
            if (settings.screenSpaceRimShader == null)
                settings.screenSpaceRimShader = Shader.Find("Hidden/WWShader/Character_zzz/ScreenSpaceRim");
            if (settings.napBloomShader == null)
                settings.napBloomShader = Shader.Find("Hidden/WWShader/Character_zzz/NapBloom");

            RecreateMaterial(ref _featureCompositeMat, settings.featureCompositeShader);
            RecreateMaterial(ref _characterLutMat, settings.characterLutShader);
            RecreateMaterial(ref _screenSpaceRimMat, settings.screenSpaceRimShader);
            RecreateMaterial(ref _napBloomMat, settings.napBloomShader);
        }

        private static void RecreateMaterial(ref Material mat, Shader shader)
        {
            if (shader == null)
                return;
            if (mat == null || mat.shader != shader)
            {
                CoreUtils.Destroy(mat);
                mat = CoreUtils.CreateEngineMaterial(shader);
            }
        }

        protected override void Dispose(bool disposing)
        {
            CoreUtils.Destroy(_featureCompositeMat);
            CoreUtils.Destroy(_characterLutMat);
            CoreUtils.Destroy(_screenSpaceRimMat);
            CoreUtils.Destroy(_napBloomMat);
            WWZZZLutGenerator.DisposeRuntimeLut();
        }

        public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData)
        {
            CameraType camType = renderingData.cameraData.cameraType;
            if (camType != CameraType.Game && camType != CameraType.SceneView)
                return;
            if (UniversalRenderer.IsOffscreenDepthTexture(ref renderingData.cameraData))
                return;

            var volume = VolumeManager.instance.stack?.GetComponent<WWZZZPipelineVolume>();
            if (volume == null || !volume.IsActive())
            {
                Shader.SetGlobalFloat(HairShadowEnabledId, 0f);
                Shader.SetGlobalFloat(CharacterLutEnabledId, 0f);
                Shader.SetGlobalFloat(ShowcaseModeId, 0f);
                Shader.SetGlobalVector(GlobalAmbientColorId, Vector4.zero);
                return;
            }

            EnsureMaterials();

            Texture3D activeLut = volume.customCharacterLut.value is Texture3D customLut
                ? customLut
                : (settings.fallbackCharacterLut != null
                    ? settings.fallbackCharacterLut
                    : WWZZZLutGenerator.GetOrCreateDefaultLut(32));

            _preOpaquePass.Setup(volume, activeLut, settings.characterLayerMask);
            _preOpaquePass.ConfigureInput(ScriptableRenderPassInput.Depth);
            renderer.EnqueuePass(_preOpaquePass);

            _deferredResolvePass.Setup(
                volume,
                activeLut,
                settings.characterLayerMask,
                _featureCompositeMat,
                _characterLutMat,
                _screenSpaceRimMat);
            _deferredResolvePass.ConfigureInput(ScriptableRenderPassInput.Depth);
            _deferredResolvePass.requiresIntermediateTexture = true;
            renderer.EnqueuePass(_deferredResolvePass);

            if (volume.enableNapBloom.value && volume.bloomIntensity.value > 0.0001f && _napBloomMat != null)
            {
                _napBloomPass.Setup(volume, _napBloomMat);
                _napBloomPass.requiresIntermediateTexture = true;
                renderer.EnqueuePass(_napBloomPass);
            }
        }

        // ====================================================================
        // Pass 1: Pre-Opaque Globals & Stencil Hair Shadow Mask (R8)
        // ====================================================================
        private sealed class PreOpaquePass : ScriptableRenderPass
        {
            private static readonly ShaderTagId HairShadowTag = new ShaderTagId("ZZZHairShadowCaster");
            private WWZZZPipelineVolume _volume;
            private Texture3D _lut;
            private LayerMask _layerMask;

            public void Setup(WWZZZPipelineVolume volume, Texture3D lut, LayerMask layerMask)
            {
                _volume = volume;
                _lut = lut;
                _layerMask = layerMask;
            }

            private sealed class GlobalPassData
            {
                public Texture3D lut;
                public bool lutEnabled;
                public float lutIntensity;
                public float lutExposure;
                public bool hairShadowEnabled;
                public bool showcaseMode;
                public Vector4 entityParams;
                public Vector4 rimStyle;
                public Vector4 rimColor;
                public Vector4 ambientColor;
            }

            private sealed class CasterPassData
            {
                public RendererListHandle rendererList;
            }

            public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
            {
                var cameraData = frameData.Get<UniversalCameraData>();
                var renderingData = frameData.Get<UniversalRenderingData>();
                var resourceData = frameData.Get<UniversalResourceData>();

                using (var builder = renderGraph.AddRasterRenderPass<GlobalPassData>("ZZZ Push Globals", out var data))
                {
                    data.lut = _lut;
                    data.lutEnabled = _volume.enableCharacterLut.value && _lut != null;
                    data.lutIntensity = _volume.lutIntensity.value;
                    data.lutExposure = _volume.lutExposure.value;
                    data.hairShadowEnabled = _volume.enableHairShadow.value;
                    data.showcaseMode = _volume.showcaseMode.value;
                    data.entityParams = _volume.entityParams.value;
                    data.rimStyle = _volume.rimStyle.value;
                    Color rc = _volume.globalRimColor.value;
                    data.rimColor = new Vector4(rc.r, rc.g, rc.b, Mathf.Max(_volume.rimIntensity.value, 0.001f));
                    Color ac = _volume.showcaseAmbientColor.value;
                    data.ambientColor = new Vector4(ac.r, ac.g, ac.b, _volume.showcaseAmbientBlend.value);

                    builder.AllowPassCulling(false);
                    builder.AllowGlobalStateModification(true);
                    builder.SetRenderFunc((GlobalPassData d, RasterGraphContext ctx) =>
                    {
                        if (d.lut != null)
                        {
                            Shader.SetGlobalTexture(CharacterLutTexId, d.lut);
                            Shader.SetGlobalFloat(CharacterLutSizeId, d.lut.width);
                        }
                        Shader.SetGlobalFloat(CharacterLutEnabledId, d.lutEnabled ? 1f : 0f);
                        Shader.SetGlobalFloat(CharacterLutIntensityId, d.lutIntensity);
                        Shader.SetGlobalFloat(CharacterLutExposureId, d.lutExposure);
                        Shader.SetGlobalFloat(HairShadowEnabledId, d.hairShadowEnabled ? 1f : 0f);
                        Shader.SetGlobalFloat(ShowcaseModeId, d.showcaseMode ? 1f : 0f);
                        Shader.SetGlobalVector(GlobalEntityParamsId, d.entityParams);
                        Shader.SetGlobalVector(GlobalRimStyleId, d.rimStyle);
                        Shader.SetGlobalVector(GlobalRimColorId, d.rimColor);
                        Shader.SetGlobalVector(GlobalAmbientColorId, d.ambientColor);
                    });
                }

                if (!_volume.enableHairShadow.value)
                    return;

                var colorDesc = cameraData.cameraTargetDescriptor;
                var maskDesc = new TextureDesc(colorDesc.width, colorDesc.height)
                {
                    name = "_ZZZHairShadowMaskTex",
                    colorFormat = GraphicsFormat.R8_UNorm,
                    clearBuffer = true,
                    clearColor = Color.black,
                    filterMode = FilterMode.Bilinear,
                    wrapMode = TextureWrapMode.Clamp,
                    msaaSamples = MSAASamples.None
                };
                TextureHandle maskHandle = renderGraph.CreateTexture(maskDesc);

                using (var builder = renderGraph.AddRasterRenderPass<CasterPassData>("ZZZ Stencil Hair Shadow", out var data))
                {
                    var rlDesc = new RendererListDesc(HairShadowTag, renderingData.cullResults, cameraData.camera)
                    {
                        sortingCriteria = SortingCriteria.CommonOpaque,
                        renderQueueRange = RenderQueueRange.all,
                        layerMask = _layerMask
                    };
                    data.rendererList = renderGraph.CreateRendererList(rlDesc);

                    builder.UseRendererList(data.rendererList);
                    if (resourceData.cameraDepthTexture.IsValid())
                        builder.UseTexture(resourceData.cameraDepthTexture, AccessFlags.Read);

                    builder.SetRenderAttachment(maskHandle, 0, AccessFlags.Write);
                    builder.SetGlobalTextureAfterPass(maskHandle, HairShadowMaskId);
                    builder.SetRenderFunc((CasterPassData d, RasterGraphContext ctx) =>
                    {
                        ctx.cmd.DrawRendererList(d.rendererList);
                    });
                }
            }
        }

        // ====================================================================
        // Pass 2: Aux MRT -> Eye-Through-Hair -> 3D LUT -> Depth Rim -> Late Transparent
        // ====================================================================
        private sealed class DeferredResolvePass : ScriptableRenderPass
        {
            private static readonly ShaderTagId AuxTag = new ShaderTagId("ZZZAuxData");
            private static readonly ShaderTagId FeatureEyeTag = new ShaderTagId("ZZZFeatureEye");
            private static readonly ShaderTagId TransparentTag = new ShaderTagId("ZZZTransparent");

            private WWZZZPipelineVolume _volume;
            private Texture3D _lut;
            private LayerMask _layerMask;
            private Material _featureCompositeMat;
            private Material _characterLutMat;
            private Material _screenSpaceRimMat;

            public void Setup(
                WWZZZPipelineVolume volume,
                Texture3D lut,
                LayerMask layerMask,
                Material featureCompositeMat,
                Material characterLutMat,
                Material screenSpaceRimMat)
            {
                _volume = volume;
                _lut = lut;
                _layerMask = layerMask;
                _featureCompositeMat = featureCompositeMat;
                _characterLutMat = characterLutMat;
                _screenSpaceRimMat = screenSpaceRimMat;
            }

            private sealed class RendererPassData
            {
                public RendererListHandle rendererList;
            }

            private sealed class FeatureCompositeData
            {
                public TextureHandle source;
                public TextureHandle featureColor;
                public TextureHandle auxMasks;
                public Material material;
                public float intensity;
            }

            private sealed class LutPassData
            {
                public TextureHandle source;
                public TextureHandle auxRimLut;
                public TextureHandle auxMasks;
                public Texture3D lut;
                public Material material;
                public float intensity;
                public float exposure;
                public float charOnly;
            }

            private sealed class RimPassData
            {
                public TextureHandle source;
                public TextureHandle auxRimLut;
                public TextureHandle auxRimGeo;
                public TextureHandle auxMasks;
                public TextureHandle depthTex;
                public Material material;
                public float rimWidth;
                public float rimIntensity;
                public float projectionM11;
            }

            private sealed class DebugPassData
            {
                public TextureHandle source;
                public TextureHandle auxRimLut;
                public TextureHandle auxRimGeo;
                public TextureHandle auxMasks;
                public Material material;
                public int debugMode;
            }

            public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
            {
                var cameraData = frameData.Get<UniversalCameraData>();
                var renderingData = frameData.Get<UniversalRenderingData>();
                var resourceData = frameData.Get<UniversalResourceData>();

                if (!resourceData.activeColorTexture.IsValid() || resourceData.isActiveTargetBackBuffer)
                    return;

                var baseDesc = cameraData.cameraTargetDescriptor;
                int w = baseDesc.width;
                int h = baseDesc.height;
                GraphicsFormat colorFmt = baseDesc.graphicsFormat != GraphicsFormat.None
                    ? baseDesc.graphicsFormat
                    : GraphicsFormat.R16G16B16A16_SFloat;

                // 1. Auxiliary 1x non-MSAA MRT (safe alongside 8x MSAA main color target)
                TextureHandle auxRimLut = renderGraph.CreateTexture(new TextureDesc(w, h)
                {
                    name = "_ZZZAuxRimLutTex",
                    colorFormat = GraphicsFormat.R16G16B16A16_SFloat,
                    clearBuffer = true,
                    clearColor = Color.clear,
                    filterMode = FilterMode.Bilinear,
                    wrapMode = TextureWrapMode.Clamp
                });
                TextureHandle auxRimGeo = renderGraph.CreateTexture(new TextureDesc(w, h)
                {
                    name = "_ZZZAuxRimGeoTex",
                    colorFormat = GraphicsFormat.R16G16B16A16_SFloat,
                    clearBuffer = true,
                    clearColor = Color.clear,
                    filterMode = FilterMode.Bilinear,
                    wrapMode = TextureWrapMode.Clamp
                });
                TextureHandle auxMasks = renderGraph.CreateTexture(new TextureDesc(w, h)
                {
                    name = "_ZZZAuxMasksTex",
                    colorFormat = GraphicsFormat.R8G8B8A8_UNorm,
                    clearBuffer = true,
                    clearColor = Color.clear,
                    filterMode = FilterMode.Bilinear,
                    wrapMode = TextureWrapMode.Clamp
                });
                TextureHandle auxDepth = renderGraph.CreateTexture(new TextureDesc(w, h)
                {
                    name = "_ZZZAuxDepthTex",
                    depthBufferBits = DepthBits.Depth24,
                    clearBuffer = true
                });

                using (var builder = renderGraph.AddRasterRenderPass<RendererPassData>("ZZZ Aux MRT", out var data))
                {
                    var rlDesc = new RendererListDesc(AuxTag, renderingData.cullResults, cameraData.camera)
                    {
                        sortingCriteria = SortingCriteria.CommonOpaque,
                        renderQueueRange = RenderQueueRange.opaque,
                        layerMask = _layerMask
                    };
                    data.rendererList = renderGraph.CreateRendererList(rlDesc);

                    builder.UseRendererList(data.rendererList);
                    builder.SetRenderAttachment(auxRimLut, 0, AccessFlags.Write);
                    builder.SetRenderAttachment(auxRimGeo, 1, AccessFlags.Write);
                    builder.SetRenderAttachment(auxMasks, 2, AccessFlags.Write);
                    builder.SetRenderAttachmentDepth(auxDepth, AccessFlags.Write);
                    builder.SetRenderFunc((RendererPassData d, RasterGraphContext ctx) =>
                    {
                        ctx.cmd.DrawRendererList(d.rendererList);
                    });
                }

                // Helper to allocate a scratch copy of activeColorTexture for ping-pong fullscreen passes
                TextureDesc scratchDesc = new TextureDesc(w, h)
                {
                    colorFormat = colorFmt,
                    clearBuffer = false,
                    filterMode = FilterMode.Bilinear,
                    wrapMode = TextureWrapMode.Clamp,
                    msaaSamples = MSAASamples.None
                };

                // 2. Eye-Through-Hair Feature Pass & Composite (before LUT, matching feature_layers.py)
                if (_volume.enableEyeThroughHair.value && _volume.eyeThroughIntensity.value > 0.001f && _featureCompositeMat != null)
                {
                    TextureHandle featureColor = renderGraph.CreateTexture(new TextureDesc(w, h)
                    {
                        name = "_ZZZFeatureColorTex",
                        colorFormat = GraphicsFormat.R16G16B16A16_SFloat,
                        clearBuffer = true,
                        clearColor = Color.clear,
                        filterMode = FilterMode.Bilinear,
                        wrapMode = TextureWrapMode.Clamp
                    });

                    using (var builder = renderGraph.AddRasterRenderPass<RendererPassData>("ZZZ Feature Eye Pass", out var data))
                    {
                        var rlDesc = new RendererListDesc(FeatureEyeTag, renderingData.cullResults, cameraData.camera)
                        {
                            sortingCriteria = SortingCriteria.CommonOpaque,
                            renderQueueRange = RenderQueueRange.all,
                            layerMask = _layerMask
                        };
                        data.rendererList = renderGraph.CreateRendererList(rlDesc);
                        builder.UseRendererList(data.rendererList);
                        builder.SetRenderAttachment(featureColor, 0, AccessFlags.Write);
                        builder.SetRenderFunc((RendererPassData d, RasterGraphContext ctx) =>
                        {
                            ctx.cmd.DrawRendererList(d.rendererList);
                        });
                    }

                    scratchDesc.name = "_ZZZPreFeatureCopy";
                    TextureHandle copy = renderGraph.CreateTexture(scratchDesc);
                    renderGraph.AddBlitPass(resourceData.activeColorTexture, copy, Vector2.one, Vector2.zero, passName: "ZZZ Copy For Feature");

                    using (var builder = renderGraph.AddRasterRenderPass<FeatureCompositeData>("ZZZ Feature Composite", out var data))
                    {
                        data.source = copy;
                        data.featureColor = featureColor;
                        data.auxMasks = auxMasks;
                        data.material = _featureCompositeMat;
                        data.intensity = _volume.eyeThroughIntensity.value;

                        builder.UseTexture(copy, AccessFlags.Read);
                        builder.UseTexture(featureColor, AccessFlags.Read);
                        builder.UseTexture(auxMasks, AccessFlags.Read);
                        builder.SetRenderAttachment(resourceData.activeColorTexture, 0, AccessFlags.Write);
                        builder.SetRenderFunc((FeatureCompositeData d, RasterGraphContext ctx) =>
                        {
                            d.material.SetTexture(FeatureColorTexId, d.featureColor);
                            d.material.SetTexture(AuxMasksTexId, d.auxMasks);
                            d.material.SetFloat(FeatureIntensityId, d.intensity);
                            Blitter.BlitTexture(ctx.cmd, d.source, new Vector4(1, 1, 0, 0), d.material, 0);
                        });
                    }
                }

                // 3. Deferred Character 32^3 Log2 LUT (native_color.py)
                if (_volume.enableCharacterLut.value && _volume.lutIntensity.value > 0.001f && _lut != null && _characterLutMat != null)
                {
                    scratchDesc.name = "_ZZZPreLutCopy";
                    TextureHandle copy = renderGraph.CreateTexture(scratchDesc);
                    renderGraph.AddBlitPass(resourceData.activeColorTexture, copy, Vector2.one, Vector2.zero, passName: "ZZZ Copy For LUT");

                    using (var builder = renderGraph.AddRasterRenderPass<LutPassData>("ZZZ Character 3D LUT", out var data))
                    {
                        data.source = copy;
                        data.auxRimLut = auxRimLut;
                        data.auxMasks = auxMasks;
                        data.lut = _lut;
                        data.material = _characterLutMat;
                        data.intensity = _volume.lutIntensity.value;
                        data.exposure = _volume.lutExposure.value;
                        data.charOnly = _volume.lutCharacterOnly.value ? 1f : 0f;

                        builder.UseTexture(copy, AccessFlags.Read);
                        builder.UseTexture(auxRimLut, AccessFlags.Read);
                        builder.UseTexture(auxMasks, AccessFlags.Read);
                        builder.SetRenderAttachment(resourceData.activeColorTexture, 0, AccessFlags.Write);
                        builder.SetRenderFunc((LutPassData d, RasterGraphContext ctx) =>
                        {
                            d.material.SetTexture(AuxRimLutTexId, d.auxRimLut);
                            d.material.SetTexture(AuxMasksTexId, d.auxMasks);
                            d.material.SetTexture(CharacterLutTexId, d.lut);
                            d.material.SetFloat(CharacterLutIntensityId, d.intensity);
                            d.material.SetFloat(CharacterLutExposureId, d.exposure);
                            d.material.SetFloat(CharacterLutSizeId, d.lut.width);
                            d.material.SetFloat(LutCharacterOnlyId, d.charOnly);
                            Blitter.BlitTexture(ctx.cmd, d.source, new Vector4(1, 1, 0, 0), d.material, 0);
                        });
                    }
                }

                // 4. Screen-Space Depth Rim Resolve (native_resolve.py PS26)
                if (_volume.enableScreenSpaceRim.value && _volume.rimIntensity.value > 0.001f && _screenSpaceRimMat != null && resourceData.cameraDepthTexture.IsValid())
                {
                    scratchDesc.name = "_ZZZPreRimCopy";
                    TextureHandle copy = renderGraph.CreateTexture(scratchDesc);
                    renderGraph.AddBlitPass(resourceData.activeColorTexture, copy, Vector2.one, Vector2.zero, passName: "ZZZ Copy For Rim");

                    float projM11 = cameraData.camera != null ? Mathf.Abs(cameraData.camera.projectionMatrix.m11) : 1.732f;

                    using (var builder = renderGraph.AddRasterRenderPass<RimPassData>("ZZZ Screen-Space Depth Rim", out var data))
                    {
                        data.source = copy;
                        data.auxRimLut = auxRimLut;
                        data.auxRimGeo = auxRimGeo;
                        data.auxMasks = auxMasks;
                        data.depthTex = resourceData.cameraDepthTexture;
                        data.material = _screenSpaceRimMat;
                        data.rimWidth = _volume.rimWidth.value;
                        data.rimIntensity = _volume.rimIntensity.value;
                        data.projectionM11 = projM11;

                        builder.UseTexture(copy, AccessFlags.Read);
                        builder.UseTexture(auxRimLut, AccessFlags.Read);
                        builder.UseTexture(auxRimGeo, AccessFlags.Read);
                        builder.UseTexture(auxMasks, AccessFlags.Read);
                        builder.UseTexture(resourceData.cameraDepthTexture, AccessFlags.Read);
                        builder.SetRenderAttachment(resourceData.activeColorTexture, 0, AccessFlags.Write);
                        builder.SetRenderFunc((RimPassData d, RasterGraphContext ctx) =>
                        {
                            d.material.SetTexture(AuxRimLutTexId, d.auxRimLut);
                            d.material.SetTexture(AuxRimGeoTexId, d.auxRimGeo);
                            d.material.SetTexture(AuxMasksTexId, d.auxMasks);
                            d.material.SetFloat(RimWidthId, d.rimWidth);
                            d.material.SetFloat(RimIntensityId, d.rimIntensity);
                            d.material.SetFloat(ProjectionM11Id, d.projectionM11);
                            Blitter.BlitTexture(ctx.cmd, d.source, new Vector4(1, 1, 0, 0), d.material, 0);
                        });
                    }
                }

                // 5. Late Transparent Cloth Layer (transparent_layers.py: after LUT/Rim, before Bloom)
                if (_volume.enableTransparentPass.value)
                {
                    using (var builder = renderGraph.AddRasterRenderPass<RendererPassData>("ZZZ Late Transparent Cloth", out var data))
                    {
                        var rlDesc = new RendererListDesc(TransparentTag, renderingData.cullResults, cameraData.camera)
                        {
                            sortingCriteria = SortingCriteria.CommonTransparent,
                            renderQueueRange = RenderQueueRange.transparent,
                            layerMask = _layerMask
                        };
                        data.rendererList = renderGraph.CreateRendererList(rlDesc);
                        builder.UseRendererList(data.rendererList);
                        builder.SetRenderAttachment(resourceData.activeColorTexture, 0, AccessFlags.Write);
                        builder.SetRenderAttachmentDepth(resourceData.activeDepthTexture, AccessFlags.Read);
                        builder.SetRenderFunc((RendererPassData d, RasterGraphContext ctx) =>
                        {
                            ctx.cmd.DrawRendererList(d.rendererList);
                        });
                    }
                }

                // 6. Optional Debug Overlay View
                int debugMode = (int)_volume.debugView.value;
                if (debugMode > 0 && _featureCompositeMat != null)
                {
                    scratchDesc.name = "_ZZZDebugCopy";
                    TextureHandle copy = renderGraph.CreateTexture(scratchDesc);
                    renderGraph.AddBlitPass(resourceData.activeColorTexture, copy, Vector2.one, Vector2.zero, passName: "ZZZ Copy For Debug");

                    using (var builder = renderGraph.AddRasterRenderPass<DebugPassData>("ZZZ Debug View", out var data))
                    {
                        data.source = copy;
                        data.auxRimLut = auxRimLut;
                        data.auxRimGeo = auxRimGeo;
                        data.auxMasks = auxMasks;
                        data.material = _featureCompositeMat;
                        data.debugMode = debugMode;

                        builder.UseTexture(copy, AccessFlags.Read);
                        builder.UseTexture(auxRimLut, AccessFlags.Read);
                        builder.UseTexture(auxRimGeo, AccessFlags.Read);
                        builder.UseTexture(auxMasks, AccessFlags.Read);
                        builder.SetRenderAttachment(resourceData.activeColorTexture, 0, AccessFlags.Write);
                        builder.SetRenderFunc((DebugPassData d, RasterGraphContext ctx) =>
                        {
                            d.material.SetTexture(AuxRimLutTexId, d.auxRimLut);
                            d.material.SetTexture(AuxRimGeoTexId, d.auxRimGeo);
                            d.material.SetTexture(AuxMasksTexId, d.auxMasks);
                            d.material.SetInt(DebugModeId, d.debugMode);
                            Blitter.BlitTexture(ctx.cmd, d.source, new Vector4(1, 1, 0, 0), d.material, 1);
                        });
                    }
                }
            }
        }

        // ====================================================================
        // Pass 3: Native NAP Multi-Level Separable Gaussian Bloom (R11G11B10)
        // ====================================================================
        private sealed class NapBloomPass : ScriptableRenderPass
        {
            private WWZZZPipelineVolume _volume;
            private Material _mat;

            public void Setup(WWZZZPipelineVolume volume, Material mat)
            {
                _volume = volume;
                _mat = mat;
            }

            private sealed class StepData
            {
                public TextureHandle source;
                public Material material;
                public int passIndex;
                public Vector4 bloomParams;
                public Vector4 texel;
            }

            private sealed class ComposeData
            {
                public TextureHandle baseTex;
                public TextureHandle l1Tex;
                public TextureHandle l2Tex;
                public TextureHandle l3Tex;
                public Material material;
                public Vector4 weights;
            }

            private sealed class FinalData
            {
                public TextureHandle source;
                public TextureHandle glow;
                public Material material;
                public Vector4 bloomParams;
            }

            public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
            {
                var cameraData = frameData.Get<UniversalCameraData>();
                var resourceData = frameData.Get<UniversalResourceData>();

                if (!resourceData.activeColorTexture.IsValid() || resourceData.isActiveTargetBackBuffer || _mat == null)
                    return;

                var desc = cameraData.cameraTargetDescriptor;
                int w = Mathf.Max(desc.width, 4);
                int h = Mathf.Max(desc.height, 4);
                GraphicsFormat colorFmt = desc.graphicsFormat != GraphicsFormat.None
                    ? desc.graphicsFormat
                    : GraphicsFormat.R16G16B16A16_SFloat;

                // Exact normalized-height pyramid matching native_bloom.py line 115 & preview_data/index.json:
                // Fixed working heights (192, 85, 50, 20) with aspect-matched widths keep blur radius
                // identical in normalized screen-height units at every resolution (360p, 1080p, 4K).
                float aspect = (float)w / h;
                int bh = 192;
                int bw = Mathf.Max(2, Mathf.RoundToInt(bh * aspect));
                int h1 = 85;
                int w1 = Mathf.Max(2, Mathf.RoundToInt(h1 * aspect));
                int h2 = 50;
                int w2 = Mathf.Max(2, Mathf.RoundToInt(h2 * aspect));
                int h3 = 28;
                int w3 = Mathf.Max(2, Mathf.RoundToInt(h3 * aspect));

                // Use hardware B10G11R11_UFloatPack32 (matches R11G11B10 intermediate precision in native_bloom.py)
                GraphicsFormat bloomFmt = SystemInfo.IsFormatSupported(GraphicsFormat.B10G11R11_UFloatPack32, GraphicsFormatUsage.Render)
                    ? GraphicsFormat.B10G11R11_UFloatPack32
                    : GraphicsFormat.R16G16B16A16_SFloat;

                TextureHandle Alloc(string name, int tw, int th) => renderGraph.CreateTexture(new TextureDesc(tw, th)
                {
                    name = name,
                    colorFormat = bloomFmt,
                    clearBuffer = false,
                    filterMode = FilterMode.Bilinear,
                    wrapMode = TextureWrapMode.Clamp
                });

                Vector4 bParams = new Vector4(
                    _volume.bloomThreshold.value,
                    _volume.bloomPrefilterGain.value,
                    _volume.bloomIntensity.value,
                    0f);

                // Copy activeColor to non-MSAA scratch for reading
                TextureDesc srcCopyDesc = new TextureDesc(w, h)
                {
                    name = "_ZZZPreBloomCopy",
                    colorFormat = colorFmt,
                    clearBuffer = false,
                    filterMode = FilterMode.Bilinear,
                    wrapMode = TextureWrapMode.Clamp,
                    msaaSamples = MSAASamples.None
                };
                TextureHandle srcCopy = renderGraph.CreateTexture(srcCopyDesc);
                renderGraph.AddBlitPass(resourceData.activeColorTexture, srcCopy, Vector2.one, Vector2.zero, passName: "ZZZ Copy For Bloom");

                // Base prefilter (normalized reference-height texel offsets) + 6-tap separable Gaussian
                float refDy = 1f / 1368f;
                float refDx = refDy / Mathf.Max(aspect, 0.1f);
                TextureHandle bright = Alloc("_ZZZBloomBright", bw, bh);
                TextureHandle baseH = Alloc("_ZZZBloomBaseH", bw, bh);
                TextureHandle baseV = Alloc("_ZZZBloomBaseV", bw, bh);

                AddStep(renderGraph, "ZZZ Bloom Prefilter", srcCopy, bright, 0, bParams, new Vector4(refDx, refDy, 0, 0));
                AddStep(renderGraph, "ZZZ Bloom Base H6", bright, baseH, 2, bParams, new Vector4(0, 0, 1f / bw, 0));
                AddStep(renderGraph, "ZZZ Bloom Base V6", baseH, baseV, 2, bParams, new Vector4(0, 0, 0, 1f / bh));

                // All three wider layers downsample directly from baseV (native_bloom.py lines 157-158)
                Vector4 downFromBase = new Vector4(0.959999979f / bw, 0.25f / bh, 0, 0);

                // Level 1 (85px normalized height): downsample from base + 9-tap separable Gaussian
                TextureHandle d1 = Alloc("_ZZZBloomD1", w1, h1);
                TextureHandle h1t = Alloc("_ZZZBloomH1", w1, h1);
                TextureHandle v1t = Alloc("_ZZZBloomV1", w1, h1);
                AddStep(renderGraph, "ZZZ Bloom Down1", baseV, d1, 1, bParams, downFromBase);
                AddStep(renderGraph, "ZZZ Bloom H1 (9)", d1, h1t, 3, bParams, new Vector4(0, 0, 1f / w1, 0));
                AddStep(renderGraph, "ZZZ Bloom V1 (9)", h1t, v1t, 3, bParams, new Vector4(0, 0, 0, 1f / h1));

                // Level 2 (50px normalized height): downsample from base + 16-tap separable Gaussian
                TextureHandle d2 = Alloc("_ZZZBloomD2", w2, h2);
                TextureHandle h2t = Alloc("_ZZZBloomH2", w2, h2);
                TextureHandle v2t = Alloc("_ZZZBloomV2", w2, h2);
                AddStep(renderGraph, "ZZZ Bloom Down2", baseV, d2, 1, bParams, downFromBase);
                AddStep(renderGraph, "ZZZ Bloom H2 (16)", d2, h2t, 4, bParams, new Vector4(0, 0, 1f / w2, 0));
                AddStep(renderGraph, "ZZZ Bloom V2 (16)", h2t, v2t, 4, bParams, new Vector4(0, 0, 0, 1f / h2));

                // Level 3 (20px normalized height): downsample from base + 20-tap separable Gaussian
                TextureHandle d3 = Alloc("_ZZZBloomD3", w3, h3);
                TextureHandle h3t = Alloc("_ZZZBloomH3", w3, h3);
                TextureHandle v3t = Alloc("_ZZZBloomV3", w3, h3);
                AddStep(renderGraph, "ZZZ Bloom Down3", baseV, d3, 1, bParams, downFromBase);
                AddStep(renderGraph, "ZZZ Bloom H3 (20)", d3, h3t, 7, bParams, new Vector4(0, 0, 1f / w3, 0));
                AddStep(renderGraph, "ZZZ Bloom V3 (20)", h3t, v3t, 7, bParams, new Vector4(0, 0, 0, 1f / h3));

                // Compose 4 levels
                TextureHandle composed = Alloc("_ZZZBloomComposed", bw, bh);
                using (var builder = renderGraph.AddRasterRenderPass<ComposeData>("ZZZ Bloom Compose", out var data))
                {
                    data.baseTex = baseV;
                    data.l1Tex = v1t;
                    data.l2Tex = v2t;
                    data.l3Tex = v3t;
                    data.material = _mat;
                    data.weights = _volume.bloomLevelWeights.value;

                    builder.UseTexture(baseV, AccessFlags.Read);
                    builder.UseTexture(v1t, AccessFlags.Read);
                    builder.UseTexture(v2t, AccessFlags.Read);
                    builder.UseTexture(v3t, AccessFlags.Read);
                    builder.SetRenderAttachment(composed, 0, AccessFlags.Write);
                    builder.SetRenderFunc((ComposeData d, RasterGraphContext ctx) =>
                    {
                        d.material.SetTexture(BloomBaseTexId, d.baseTex);
                        d.material.SetTexture(BloomL1TexId, d.l1Tex);
                        d.material.SetTexture(BloomL2TexId, d.l2Tex);
                        d.material.SetTexture(BloomL3TexId, d.l3Tex);
                        d.material.SetVector(BloomWeightsId, d.weights);
                        Blitter.BlitTexture(ctx.cmd, d.baseTex, new Vector4(1, 1, 0, 0), d.material, 5);
                    });
                }

                // Final nonlinear additive resolve back to activeColorTexture
                using (var builder = renderGraph.AddRasterRenderPass<FinalData>("ZZZ Bloom Final Apply", out var data))
                {
                    data.source = srcCopy;
                    data.glow = composed;
                    data.material = _mat;
                    data.bloomParams = bParams;

                    builder.UseTexture(srcCopy, AccessFlags.Read);
                    builder.UseTexture(composed, AccessFlags.Read);
                    builder.SetRenderAttachment(resourceData.activeColorTexture, 0, AccessFlags.Write);
                    builder.SetRenderFunc((FinalData d, RasterGraphContext ctx) =>
                    {
                        d.material.SetTexture(BloomGlowTexId, d.glow);
                        d.material.SetVector(BloomParamsId, d.bloomParams);
                        Blitter.BlitTexture(ctx.cmd, d.source, new Vector4(1, 1, 0, 0), d.material, 6);
                    });
                }
            }

            private void AddStep(
                RenderGraph rg,
                string passName,
                TextureHandle src,
                TextureHandle dst,
                int passIndex,
                Vector4 bloomParams,
                Vector4 texel)
            {
                using (var builder = rg.AddRasterRenderPass<StepData>(passName, out var data))
                {
                    data.source = src;
                    data.material = _mat;
                    data.passIndex = passIndex;
                    data.bloomParams = bloomParams;
                    data.texel = texel;

                    builder.UseTexture(src, AccessFlags.Read);
                    builder.SetRenderAttachment(dst, 0, AccessFlags.Write);
                    builder.SetRenderFunc((StepData d, RasterGraphContext ctx) =>
                    {
                        d.material.SetVector(BloomParamsId, d.bloomParams);
                        d.material.SetVector(BloomTexelId, d.texel);
                        Blitter.BlitTexture(ctx.cmd, d.source, new Vector4(1, 1, 0, 0), d.material, d.passIndex);
                    });
                }
            }
        }
    }
}

using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering.HighDefinition;

namespace ForestExpedition.Editor
{
    /// <summary>Retains the exact runtime blood material variants in native builds.</summary>
    public static class ImpactAssetPreparation
    {
        public static void Prepare()
        {
            const string folder = "Assets/Resources/ForestEffects";
            Directory.CreateDirectory(folder);
            foreach (string name in new[] { "Blood", "Wound", "BloodStain", "BloodCloud" })
            {
                bool decal = name == "Wound" || name == "BloodStain";
                Shader shader = Shader.Find(decal ? "HDRP/Decal" : "HDRP/Lit");
                string path = folder + "/" + name + ".mat";
                Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (material == null)
                {
                    material = new Material(shader) { name = name };
                    AssetDatabase.CreateAsset(material, path);
                }
                else material.shader = shader;
                if (decal)
                {
                    // Mesh decals stain the receiver while preserving its real fur/soil normal map.
                    material.SetTexture("_BaseColorMap", Texture2D.whiteTexture);
                    material.SetTexture("_NormalMap", null); material.SetTexture("_MaskMap", null);
                    material.SetFloat("_AffectAlbedo", 1); material.SetFloat("_AffectNormal", 0);
                    material.SetFloat("_AffectMetal", 0); material.SetFloat("_AffectAO", 0);
                    material.SetFloat("_AffectSmoothness", 1); material.SetFloat("_MaskBlendSrc", 0);
                    material.SetFloat("_DecalBlend", 1);
                    HDMaterial.ValidateMaterial(material);
                    EditorUtility.SetDirty(material);
                    continue;
                }
                material.SetFloat("_SurfaceType", name == "BloodCloud" ? 1 : 0);
                material.SetFloat("_BlendMode", 0);
                material.SetFloat("_AlphaCutoffEnable", 0);
                material.SetFloat("_AlphaCutoff", 0.25f);
                material.SetFloat("_DoubleSidedEnable", 1);
                material.SetFloat("_DoubleSidedNormalMode", 1);
                material.SetFloat("_CullMode", 0); material.SetFloat("_CullModeForward", 0);
                material.SetFloat("_TransparentZWrite", 0);
                material.SetFloat("_EnableFogOnTransparent", 1);
                // A diffuse suspended cloud has no glossy air/surface interface. Preserving
                // specular here illuminates even alpha-zero texels as a white rectangle.
                material.SetFloat("_EnableBlendModePreserveSpecularLighting", 0);
                material.SetFloat("_MaterialID", name == "BloodCloud" ? (float)MaterialId.LitSpecular : (float)MaterialId.LitStandard);
                material.SetColor("_SpecularColor", Color.black);
                material.enableInstancing = name == "Blood";
                HDMaterial.ValidateMaterial(material);
                EditorUtility.SetDirty(material);
            }
        }
    }
}

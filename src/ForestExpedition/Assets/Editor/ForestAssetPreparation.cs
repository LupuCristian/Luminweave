using System;
using System.IO;
using ForestExpedition.World;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering.HighDefinition;

namespace ForestExpedition.Editor
{
    public static class ForestAssetPreparation
    {
        private const string Textures = "Assets/Art/Textures/";
        private const string Materials = "Assets/Art/Materials/";

        public static void Prepare()
        {
            Directory.CreateDirectory(Materials);
            Directory.CreateDirectory("Assets/Art/Packed");
            Directory.CreateDirectory("Assets/Resources");
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            PrepareSky();
            ImpactAssetPreparation.Prepare();
            foreach (string filename in Directory.GetFiles(Textures))
            {
                if (filename.EndsWith(".meta", StringComparison.OrdinalIgnoreCase)) continue;
                string path = filename.Replace('\\', '/');
                var importer = AssetImporter.GetAtPath(path) as TextureImporter;
                if (importer == null) continue;
                bool normal = filename.Contains("_normal");
                bool linear = normal || filename.Contains("_roughness") || filename.Contains("_mask") || filename.Contains("_alpha");
                importer.textureType = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
                importer.sRGBTexture = !linear;
                importer.alphaIsTransparency = filename.Contains("_albedo") && filename.EndsWith(".png");
                importer.mipmapEnabled = true;
                importer.anisoLevel = 8;
                importer.maxTextureSize = 2048;
                importer.textureCompression = TextureImporterCompression.CompressedHQ;
                importer.SaveAndReimport();
            }
            foreach (string filename in Directory.GetFiles("Assets/Art/Models", "*.fbx"))
            {
                var importer = AssetImporter.GetAtPath(filename.Replace('\\', '/')) as ModelImporter;
                if (importer == null) continue;
                importer.globalScale = 1;
                importer.useFileScale = true;
                bool articulated = filename.Contains("trout") || filename.Contains("raven") || filename.Contains("deer")
                    || filename.Contains("explorer_body") || filename.Contains("trail_rifle");
                importer.materialImportMode = articulated ? ModelImporterMaterialImportMode.ImportStandard : ModelImporterMaterialImportMode.None;
                importer.importAnimation = false;
                if (filename.Contains("deer") || filename.Contains("trout") || filename.Contains("explorer_body"))
                    importer.optimizeGameObjects = false;
                // Runtime static collision cooks these three shared meshes once; foliage needs no CPU copy.
                importer.isReadable = filename.Contains("rock_") || filename.Contains("fallen_log")
                    || filename.Contains("deer") || filename.Contains("trout") || filename.Contains("raven");
                importer.SaveAndReimport();
            }
            ForestAssets library = LoadOrCreate<ForestAssets>("Assets/Resources/ForestAssets.asset");
            library.PineA = Model("pine_a"); library.PineB = Model("pine_b");
            library.PineALod = Model("pine_a_lod"); library.PineBLod = Model("pine_b_lod");
            library.Birch = Model("birch"); library.BirchLod = Model("birch_lod");
            library.RockA = Model("rock_a"); library.RockB = Model("rock_b");
            library.Fern = Model("fern"); library.Grass = Model("grass_clump");
            library.Stick = Model("stick"); library.FallenLog = Model("fallen_log");
            PrepareWildlife(library);
            library.BarkMaterial = Lit("Bark", "bark", false, new Color(0.74f, 0.73f, 0.69f), 0.43f);
            library.NeedleMaterial = Lit("Needles", "pine_needles", true, new Color(0.8f, 0.89f, 0.68f), 0.2f);
            library.BirchBarkMaterial = Lit("Birch bark", "birch_bark", false, new Color(0.88f, 0.9f, 0.87f), 0.22f);
            library.BirchLeafMaterial = Lit("Birch leaves", "birch_leaves", true, new Color(0.78f, 0.91f, 0.68f), 0.25f);
            library.RockMaterial = Lit("Mossy rock", "rock", false, new Color(0.82f, 0.85f, 0.84f), 0.62f);
            library.FernMaterial = Lit("Fern", "fern", true, new Color(0.84f, 0.96f, 0.79f), 0.3f);
            library.GrassMaterial = Lit("Grass", "grass", true, new Color(0.85f, 0.94f, 0.77f), 0.25f);
            library.TerrainMaterial = MaterialAsset("Forest terrain", "HDRP/TerrainLit");
            library.TerrainMaterial.SetFloat("_EnableInstancedPerPixelNormal", 1);
            library.TerrainMaterial.enableInstancing = true;
            HDMaterial.ValidateMaterial(library.TerrainMaterial);
            // Terrain is generated at runtime, so retain the layer features explicitly at build time.
            library.TerrainMaterial.EnableKeyword("_NORMALMAP");
            library.TerrainMaterial.EnableKeyword("_MASKMAP");
            EditorUtility.SetDirty(library.TerrainMaterial);
            library.ForestFloor = Layer("Forest soil", "forest_floor", 2f, new Color(0.72f, 0.62f, 0.46f), 0.16f);
            library.Moss = Layer("Forest moss", "forest_floor", 2.2f, new Color(0.7f, 0.85f, 0.62f), 0.22f);
            library.ForestLitter = Layer("Damp forest litter", "forest_litter", 2.5f, new Color(0.78f, 0.76f, 0.69f), 0.22f);
            // The rock model uses a UV atlas. Terrain must use this separate seamless ground scan.
            library.Stone = Layer("Shore stones", "shore", 3.0f, new Color(0.88f, 0.87f, 0.8f), 0.3f);
            library.RippleMaterial = MaterialAsset("Water disturbance", "HDRP/Unlit");
            library.RippleMaterial.SetFloat("_SurfaceType", 1);
            library.RippleMaterial.SetColor("_UnlitColor", new Color(0.66f, 0.82f, 0.73f, 0.28f));
            library.RippleMaterial.SetFloat("_BlendMode", 0);
            HDMaterial.ValidateMaterial(library.RippleMaterial);
            EditorUtility.SetDirty(library.RippleMaterial);
            EditorUtility.SetDirty(library);
            AssetDatabase.SaveAssets();
            Debug.Log("FOREST_ASSETS_READY trees=" + (library.PineA != null && library.PineB != null));
        }

        private static void PrepareSky()
        {
            const string path = "Assets/Resources/ForestSky/overcast_sky.hdr";
            var importer = AssetImporter.GetAtPath(path) as TextureImporter;
            if (importer == null) throw new InvalidOperationException("Missing overcast sky HDR source.");
            importer.textureType = TextureImporterType.Default;
            importer.textureShape = TextureImporterShape.TextureCube;
            importer.generateCubemap = TextureImporterGenerateCubemap.Cylindrical;
            importer.sRGBTexture = false;
            importer.mipmapEnabled = true;
            importer.maxTextureSize = 1024;
            importer.textureCompression = TextureImporterCompression.CompressedHQ;
            importer.isReadable = false;
            importer.SaveAndReimport();
            if (AssetDatabase.LoadAssetAtPath<Cubemap>(path) == null)
                throw new InvalidOperationException("Overcast sky did not import as an HDR cubemap.");
        }

        private static Material Lit(string name, string texture, bool cutout, Color tint, float smoothness)
        {
            Material material = MaterialAsset(name, "HDRP/Lit");
            material.SetTexture("_BaseColorMap", Texture(texture + "_albedo"));
            material.SetTexture("_NormalMap", Texture(texture + "_normal"));
            material.SetTexture("_MaskMap", PackMask(texture));
            material.SetColor("_BaseColor", tint);
            material.SetFloat("_Smoothness", smoothness);
            material.SetFloat("_SmoothnessRemapMin", 0.04f);
            material.SetFloat("_SmoothnessRemapMax", cutout ? 0.5f : 0.72f);
            material.SetFloat("_NormalScale", cutout ? 0.65f : 0.9f);
            material.SetFloat("_AlphaCutoffEnable", cutout ? 1 : 0);
            material.SetFloat("_AlphaCutoff", cutout ? 0.38f : 0.5f);
            material.SetFloat("_UseShadowThreshold", cutout ? 1 : 0);
            material.SetFloat("_AlphaCutoffShadow", 0.45f);
            material.SetFloat("_DoubleSidedEnable", cutout ? 1 : 0);
            material.SetFloat("_DoubleSidedNormalMode", 1);
            material.SetFloat("_CullMode", cutout ? 0 : 2);
            material.SetFloat("_CullModeForward", cutout ? 0 : 2);
            material.enableInstancing = true;
            HDMaterial.ValidateMaterial(material);
            EditorUtility.SetDirty(material);
            return material;
        }

        private static TerrainLayer Layer(string name, string texture, float tileSize, Color tint, float smoothness)
        {
            string path = Materials + name + ".terrainlayer";
            TerrainLayer layer = AssetDatabase.LoadAssetAtPath<TerrainLayer>(path);
            if (layer == null) { layer = new TerrainLayer(); AssetDatabase.CreateAsset(layer, path); }
            layer.diffuseTexture = Texture(texture + "_albedo");
            layer.normalMapTexture = Texture(texture + "_normal");
            layer.maskMapTexture = PackMask(texture);
            layer.tileSize = Vector2.one * tileSize;
            layer.normalScale = 0.85f;
            layer.metallic = 0;
            layer.smoothness = smoothness;
            layer.diffuseRemapMin = Vector4.zero;
            layer.diffuseRemapMax = new Vector4(tint.r, tint.g, tint.b, 1);
            layer.maskMapRemapMin = new Vector4(0, 0.55f, 0, 0.15f);
            layer.maskMapRemapMax = new Vector4(0, 1, 1, 0.78f);
            EditorUtility.SetDirty(layer);
            return layer;
        }

        // HDRP's mask convention is metallic/AO/detail/smoothness. Sources contain roughness.
        // Packing is deterministic asset conversion, done once in the editor, never at runtime.
        private static Texture2D PackMask(string texture)
        {
            string output = "Assets/Art/Packed/" + texture + "_mask.png";
            Texture2D roughness = Texture(texture + "_roughness");
            if (roughness == null) return null;
            string sourcePath = AssetDatabase.GetAssetPath(roughness);
            Texture2D existing = AssetDatabase.LoadAssetAtPath<Texture2D>(output);
            if (existing != null && File.GetLastWriteTimeUtc(output) >= File.GetLastWriteTimeUtc(sourcePath)) return existing;
            var sourceImporter = (TextureImporter)AssetImporter.GetAtPath(sourcePath);
            sourceImporter.isReadable = true;
            sourceImporter.textureCompression = TextureImporterCompression.Uncompressed;
            sourceImporter.SaveAndReimport();
            roughness = AssetDatabase.LoadAssetAtPath<Texture2D>(sourcePath);
            Color32[] pixels = roughness.GetPixels32();
            for (int i = 0; i < pixels.Length; i++) pixels[i] = new Color32(0, 255, 255, (byte)(255 - pixels[i].r));
            var packed = new Texture2D(roughness.width, roughness.height, TextureFormat.RGBA32, false, true);
            packed.SetPixels32(pixels);
            packed.Apply();
            File.WriteAllBytes(output, packed.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(packed);
            sourceImporter.isReadable = false;
            sourceImporter.textureCompression = TextureImporterCompression.CompressedHQ;
            sourceImporter.SaveAndReimport();
            AssetDatabase.ImportAsset(output, ImportAssetOptions.ForceSynchronousImport);
            var importer = (TextureImporter)AssetImporter.GetAtPath(output);
            importer.sRGBTexture = false;
            importer.alphaSource = TextureImporterAlphaSource.FromInput;
            importer.alphaIsTransparency = false;
            importer.mipmapEnabled = true;
            importer.anisoLevel = 8;
            importer.maxTextureSize = 2048;
            importer.textureCompression = TextureImporterCompression.CompressedHQ;
            importer.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(output);
        }

        private static Material MaterialAsset(string name, string shaderName)
        {
            string path = Materials + name + ".mat";
            Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
            Shader shader = Shader.Find(shaderName);
            if (shader == null) throw new InvalidOperationException("Required shader unavailable: " + shaderName);
            if (material == null) { material = new Material(shader) { name = name }; AssetDatabase.CreateAsset(material, path); }
            else material.shader = shader;
            return material;
        }

        private static void PrepareWildlife(ForestAssets library)
        {
            string[] names = { "TroutSkin", "TroutFin", "RavenFeather", "RavenBeak", "DeerFur", "DeerDark", "DeerPale",
                "ExplorerJacket", "ExplorerTrousers", "ExplorerBoots", "ExplorerGloves", "Eye", "RifleMetal", "RifleWood", "DeerCoat", "DeerFace", "RiverFish",
                "ExplorerFabric", "ExplorerLeather" };
            string[] textures = { "trout_skin", "trout_fin", "raven_feather", "raven_beak", "deer_fur", "deer_dark", "deer_pale",
                "explorer_jacket", "explorer_trousers", "explorer_boots", "explorer_gloves", "wildlife_eye", "rifle_metal", "rifle_wood", "deer_coat", "deer_face", "river_fish",
                "explorer_fabric", "explorer_leather" };
            library.WildlifeMaterials = new Material[names.Length];
            for (int i = 0; i < names.Length; i++)
            {
                bool glossy = names[i].Contains("Trout") || names[i] == "Eye";
                Material material = Lit(names[i], textures[i], false, Color.white, glossy ? 0.8f : 0.38f);
                material.SetFloat("_SmoothnessRemapMin", glossy ? 0.45f : 0.08f);
                material.SetFloat("_SmoothnessRemapMax", glossy ? 0.96f : 0.67f);
                if (names[i] == "DeerCoat" || names[i] == "DeerFace")
                {
                    material.SetFloat("_SmoothnessRemapMin", 0.04f);
                    material.SetFloat("_SmoothnessRemapMax", 0.38f);
                    material.SetFloat("_NormalScale", 0.45f);
                }
                if (names[i] == "RifleMetal")
                {
                    material.SetFloat("_Metallic", 0.85f);
                    material.SetFloat("_MetallicRemapMin", 0.85f);
                    material.SetFloat("_MetallicRemapMax", 0.85f);
                }
                if (names[i] == "RiverFish")
                {
                    // Preserve source surface response and render both sides of the thin, opaque fins.
                    material.SetTexture("_MaskMap", Texture("river_fish_mask"));
                    material.SetFloat("_SmoothnessRemapMin", 0);
                    material.SetFloat("_SmoothnessRemapMax", 1);
                    material.SetFloat("_MetallicRemapMin", 0);
                    material.SetFloat("_MetallicRemapMax", 1);
                    material.SetFloat("_NormalScale", 1);
                    material.SetFloat("_DoubleSidedEnable", 1);
                    material.SetFloat("_DoubleSidedNormalMode", 1);
                    material.SetFloat("_CullMode", 0);
                    material.SetFloat("_CullModeForward", 0);
                }
                if (names[i] == "ExplorerFabric" || names[i] == "ExplorerLeather")
                {
                    material.SetColor("_BaseColor", names[i] == "ExplorerFabric"
                        ? new Color(0.28f, 0.31f, 0.45f) : Color.white);
                    material.SetFloat("_SmoothnessRemapMin", 0.02f);
                    material.SetFloat("_SmoothnessRemapMax", names[i] == "ExplorerFabric" ? 0.35f : 0.62f);
                    material.SetFloat("_NormalScale", names[i] == "ExplorerFabric" ? 0.5f : 0.75f);
                }
                HDMaterial.ValidateMaterial(material);
                EditorUtility.SetDirty(material);
                library.WildlifeMaterials[i] = material;
            }
            foreach (string model in new[] { "trout", "raven", "deer", "explorer_body", "trail_rifle" })
            {
                string path = "Assets/Art/Models/" + model + ".fbx";
                var importer = AssetImporter.GetAtPath(path) as ModelImporter;
                if (importer == null) continue;
                foreach (var material in library.WildlifeMaterials)
                    importer.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), material.name), material);
                importer.SaveAndReimport();
            }
            library.Trout = Model("trout"); library.Raven = Model("raven"); library.Deer = Model("deer");
            library.ExplorerBody = Model("explorer_body"); library.Rifle = Model("trail_rifle");
        }

        private static T LoadOrCreate<T>(string path) where T : ScriptableObject
        {
            T asset = AssetDatabase.LoadAssetAtPath<T>(path);
            if (asset != null) return asset;
            asset = ScriptableObject.CreateInstance<T>();
            AssetDatabase.CreateAsset(asset, path);
            return asset;
        }

        private static GameObject Model(string name) { return AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Art/Models/" + name + ".fbx"); }
        private static Texture2D Texture(string name)
        {
            return AssetDatabase.LoadAssetAtPath<Texture2D>(Textures + name + ".png")
                ?? AssetDatabase.LoadAssetAtPath<Texture2D>(Textures + name + ".jpg");
        }
    }
}

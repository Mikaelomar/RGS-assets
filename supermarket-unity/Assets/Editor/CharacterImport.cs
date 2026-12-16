// Import settings for the Rocketbox characters in Resources/Characters/: the models keep every bone transform
// and their material names (HumanAnimator and CharacterLibrary drive them from code, so no Unity animation,
// avatar, lights or cameras are imported), and the converted textures get their types (normal maps, linear
// specular maps, alpha-tested hair and eyelashes that keep their coverage in the mipmaps).
using System.IO;
using UnityEditor;
using UnityEngine;

namespace Supermarket.EditorTools
{
    public class CharacterImport : AssetPostprocessor
    {
        const string Folder = "/Resources/Characters/";

        // bump to reimport the characters after changing these settings
        public override uint GetVersion() => 1;

        void OnPreprocessModel()
        {
            if (!assetPath.Contains(Folder)) return;
            var mi = (ModelImporter)assetImporter;
            mi.globalScale = 1;
            mi.useFileScale = true; // the files are in centimetres: Unity scales them to metres
            mi.importBlendShapes = false;
            mi.importVisibility = false;
            mi.importCameras = false;
            mi.importLights = false;
            mi.isReadable = false;
            mi.meshCompression = ModelImporterMeshCompression.Off;
            mi.optimizeMeshPolygons = true;
            mi.optimizeMeshVertices = true;
            mi.weldVertices = true;
            mi.importNormals = ModelImporterNormals.Import;
            mi.importTangents = ModelImporterTangents.CalculateMikk;
            mi.skinWeights = ModelImporterSkinWeights.Standard;
            // a plain transform hierarchy: the bones are posed by HumanAnimator
            mi.animationType = ModelImporterAnimationType.Generic;
            mi.avatarSetup = ModelImporterAvatarSetup.NoAvatar;
            mi.optimizeGameObjects = false;
            mi.importAnimation = false;
            // the material names (e.g. "f001_body") pick the converted textures; the textures named in the FBX are not shipped
            mi.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
            mi.materialLocation = ModelImporterMaterialLocation.InPrefab;
        }

        void OnPreprocessTexture()
        {
            if (!assetPath.Contains(Folder)) return;
            var ti = (TextureImporter)assetImporter;
            string name = Path.GetFileNameWithoutExtension(assetPath);
            ti.mipmapEnabled = true;
            ti.anisoLevel = 2;
            ti.wrapMode = TextureWrapMode.Clamp;
            ti.maxTextureSize = 1024;
            ti.textureCompression = TextureImporterCompression.Compressed;
            if (name.EndsWith("_n"))
            {
                ti.textureType = TextureImporterType.NormalMap;
                return;
            }
            ti.textureType = TextureImporterType.Default;
            ti.sRGBTexture = !name.EndsWith("_s"); // specular masks are data
            if (name.EndsWith("_c") && Path.GetExtension(assetPath).ToLowerInvariant() == ".png")
            {
                // hair, eyelashes, glasses: alpha tested in Supermarket/CharacterHair
                ti.alphaSource = TextureImporterAlphaSource.FromInput;
                ti.alphaIsTransparency = true;
                ti.mipMapsPreserveCoverage = true;
                ti.alphaTestReferenceValue = name.StartsWith("glasses") ? 0.2f : 0.35f;
            }
        }
    }
}

using UnityEditor;

/// <summary>
/// Import settings for stage art: placeholder art (Assets/Resources/Art) and the private illustrations and backgrounds
/// (Assets/Resources/ArtPrivate). Loaded as plain textures by the IMGUI painter, so no sprite mesh, no mipmaps, no
/// power-of-two rescale, and high-quality compression so outlines stay crisp.
/// ArtPrivate was missed before: the first APKs (2026-12-06) carried her 70 illustrations as uncompressed RGBA32
/// (802×1400, 4.5 MB each in memory); game data was 63 MB of the 96.8 MB APK, mostly those textures.
/// </summary>
public sealed class ArtImportSettings : AssetPostprocessor
{
    /// <summary>
    /// Bumped whenever the rules change so Unity re-imports the affected textures by itself
    /// (2: ArtPrivate added — without the bump the already-imported illustrations stayed uncompressed).
    /// </summary>
    public override uint GetVersion() { return 2; }

    void OnPreprocessTexture()
    {
        string path = assetPath.Replace('\\', '/');
        if (!path.Contains("/Resources/Art/") && !path.Contains("/Resources/ArtPrivate/")) return;
        var ti = (TextureImporter)assetImporter;
        ti.textureType = TextureImporterType.Default;
        ti.alphaSource = TextureImporterAlphaSource.FromInput;
        ti.alphaIsTransparency = true;
        ti.mipmapEnabled = false;
        ti.npotScale = TextureImporterNPOTScale.None;
        ti.wrapMode = UnityEngine.TextureWrapMode.Clamp;
        ti.filterMode = UnityEngine.FilterMode.Bilinear;
        ti.maxTextureSize = 2048;
        ti.textureCompression = TextureImporterCompression.CompressedHQ;
        ti.isReadable = false;
    }
}

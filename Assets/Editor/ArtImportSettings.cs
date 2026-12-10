using UnityEditor;

/// <summary>
/// Assets/Resources/Art 의 화면용 그림(타이틀 키아트·문파 문장 등) 가져오기 설정.
/// 투명 가장자리가 검게 번지지 않게 하고, 2의 거듭제곱으로 늘이거나 밉맵을 만들지 않는다.
/// 그림은 Tools/Art/process_incoming.py 가 Art/Incoming 에서 다듬어 넣는다.
/// </summary>
public class ArtImportSettings : AssetPostprocessor
{
    void OnPreprocessTexture()
    {
        if (!assetPath.Replace('\\', '/').StartsWith("Assets/Resources/Art/")) return;
        var ti = (TextureImporter)assetImporter;
        ti.textureType = TextureImporterType.Sprite;
        ti.spriteImportMode = SpriteImportMode.Single;
        ti.alphaIsTransparency = true;
        ti.mipmapEnabled = false;
        ti.npotScale = TextureImporterNPOTScale.None;
        ti.wrapMode = UnityEngine.TextureWrapMode.Clamp;
        ti.filterMode = UnityEngine.FilterMode.Bilinear;
        ti.maxTextureSize = 2048;
        ti.textureCompression = TextureImporterCompression.CompressedHQ;
    }
}

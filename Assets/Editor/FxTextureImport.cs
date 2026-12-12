using UnityEditor;
using UnityEngine;

/// <summary>
/// 검기·타격 이펙트 텍스처(Assets/Resources/Fx, Kenney 파티클 팩 CC0) 가져오기 설정:
/// 검은 바탕 흑백 그림을 빛을 더하는 재질로 그리므로 가장자리가 번지지 않게 묶고(Clamp), 크기는 512로 둔다.
/// </summary>
public class FxTextureImport : AssetPostprocessor
{
    void OnPreprocessTexture()
    {
        if (!assetPath.Replace('\\', '/').StartsWith("Assets/Resources/Fx/")) return;
        var ti = (TextureImporter)assetImporter;
        ti.textureType = TextureImporterType.Default;
        ti.wrapMode = TextureWrapMode.Clamp;
        ti.sRGBTexture = true;
        ti.alphaSource = TextureImporterAlphaSource.FromGrayScale;
        ti.maxTextureSize = 512;
        ti.mipmapEnabled = true;
    }
}

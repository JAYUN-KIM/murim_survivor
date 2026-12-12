using UnityEditor;

/// <summary>
/// 단계 맵 모델(Assets/Models/Stage) 가져오기 설정: 실행 중에 내비메시를 구울 때 바위·돌기둥의 메시 충돌체를 읽어야 하므로
/// 메시를 읽을 수 있게 둔다.
/// </summary>
public class StageModelImport : AssetPostprocessor
{
    void OnPreprocessModel()
    {
        string path = assetPath.Replace('\\', '/');
        if (path == "Assets/Models/Rock.fbx") { ((ModelImporter)assetImporter).isReadable = true; return; }   // 바위도 메시 충돌체로 내비메시에 들어간다
        if (!path.StartsWith("Assets/Models/Stage/")) return;
        var mi = (ModelImporter)assetImporter;
        mi.isReadable = true;
        mi.importAnimation = false;
        mi.importCameras = false;
        mi.importLights = false;
    }
}

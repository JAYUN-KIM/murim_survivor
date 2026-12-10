using UnityEngine;

namespace Murim
{
    /// <summary>레이어 번호와 지형 감지용 마스크. Enemy(8)·SeeThrough(9) 레이어는 씬 빌더가 TagManager에 등록한다.</summary>
    public static class GameLayers
    {
        public const int Player = 2; // Ignore Raycast
        public const int Enemy = 8;
        /// <summary>높은 담: 이동·내비메시에는 벽이지만 카메라는 뚫고 지나가며 반투명하게 비춘다.</summary>
        public const int SeeThrough = 9;

        /// <summary>벽·바닥·카메라 충돌 감지용: 플레이어와 적은 제외.</summary>
        public const int World = Physics.DefaultRaycastLayers & ~(1 << Enemy);

        /// <summary>카메라 충돌용: 높은 담은 빼고 부딪힌다.</summary>
        public const int CameraBlock = World & ~(1 << SeeThrough);
    }

    /// <summary>레벨업·패배 창처럼 게임을 멈추는 화면이 열려 있는지.</summary>
    public static class GameUi
    {
        public static bool Modal;
        /// <summary>F1 설정 패널이 열려 있는지.</summary>
        public static bool PanelOpen;
    }
}

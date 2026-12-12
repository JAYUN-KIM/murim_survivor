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
        /// <summary>H 조작 도움말이 열려 있는지 (보상 방향 표시를 가린다)</summary>
        public static bool HelpOpen;
    }

    /// <summary>
    /// 개발 모드: 에디터, 또는 실행 파일을 -dev 로 켰을 때만. 개발용 단축키(F9·F10)·이동 수치 표시가 켜지고,
    /// 진행은 실제 저장이 아닌 시험 저장에 남는다. 그냥 실행한 배포판에서는 모두 꺼진다.
    /// </summary>
    public static class DevMode
    {
        static int on = -1;
        public static bool On
        {
            get
            {
                if (on < 0) on = Application.isEditor || System.Environment.CommandLine.Contains("-dev") ? 1 : 0;
                return on == 1;
            }
        }
    }
}

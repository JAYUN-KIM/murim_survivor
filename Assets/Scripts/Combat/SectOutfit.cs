using UnityEngine;

namespace Murim.Combat
{
    /// <summary>
    /// 문파마다 다른 옷차림: Player.fbx에는 같은 뼈대를 쓰는 몸 메시가 셋 있다 (Body_Hwasan · Body_Jongnam · Body_Mudang).
    /// 판을 시작하기 전에는 문파 고르는 화면에서 고른 문파, 판 중에는 고른 검법의 옷만 켠다.
    /// 옷차림은 Blender Tools/Blender/player_outfit.py의 STYLES가 만든다.
    /// </summary>
    public class SectOutfit : MonoBehaviour
    {
        PlayerCombat combat;
        GameFlow flow;
        SkinnedMeshRenderer hwasan, jongnam, mudang;
        SwordPath shown = (SwordPath)(-1);

        /// <summary>지금 보이는 옷의 문파 (자동 점검용)</summary>
        public SwordPath Shown => shown;
        public int BodyCount => (hwasan != null ? 1 : 0) + (jongnam != null ? 1 : 0) + (mudang != null ? 1 : 0);

        void Awake()
        {
            foreach (var r in GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (r.name == "Body_Hwasan") hwasan = r;
                else if (r.name == "Body_Jongnam") jongnam = r;
                else if (r.name == "Body_Mudang") mudang = r;
            }
            combat = GetComponentInParent<PlayerCombat>();
            Show(SwordPath.Hwasan);
        }

        void LateUpdate()
        {
            if (combat == null) combat = GetComponentInParent<PlayerCombat>();
            if (flow == null) flow = FindAnyObjectByType<GameFlow>();
            SwordPath want = combat != null && combat.Path != SwordPath.None ? combat.Path
                           : flow != null ? flow.SelectedSect : SwordPath.Hwasan;
            if (want != shown) Show(want);
        }

        public void Show(SwordPath p)
        {
            if (p == SwordPath.None) p = SwordPath.Hwasan;
            shown = p;
            if (hwasan != null) hwasan.enabled = p == SwordPath.Hwasan;
            if (jongnam != null) jongnam.enabled = p == SwordPath.Jongnam;
            if (mudang != null) mudang.enabled = p == SwordPath.Mudang;
        }
    }
}

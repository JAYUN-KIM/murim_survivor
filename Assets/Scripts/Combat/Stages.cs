namespace Murim.Combat
{
    /// <summary>단계 하나: 10분 버티면 잔챙이가 사라지고 보스가 나온다. 보스를 잡으면 단계 끝.</summary>
    public class StageDef
    {
        public int number;
        public string name;      // 맵 이름 (StageMap과 짝)
        public string boss;      // 보스 이름
        public float hp, damage, rate, merit;   // 1단계 대비 배율: 적 체력, 적 공격력, 등장 빈도, 공적
    }

    public static class Stages
    {
        public const int Count = 6;

        public static readonly StageDef[] All =
        {
            new StageDef { number = 1, name = "산 아래 객잔", boss = "혈랑대 향주", hp = 1f, damage = 1f, rate = 1f, merit = 1f },
            new StageDef { number = 2, name = "출렁다리 계곡", boss = "흑풍대 당주", hp = 1.8f, damage = 1.3f, rate = 1.15f, merit = 1.4f },
            new StageDef { number = 3, name = "녹림 산채", boss = "혈의 장로", hp = 3f, damage = 1.7f, rate = 1.3f, merit = 1.8f },
            new StageDef { number = 4, name = "흑암 관문", boss = "독수 마녀", hp = 4.8f, damage = 2.2f, rate = 1.45f, merit = 2.2f },
            new StageDef { number = 5, name = "쇠사슬 잔도", boss = "마교 좌호법", hp = 7.5f, damage = 2.8f, rate = 1.6f, merit = 2.6f },
            new StageDef { number = 6, name = "천마 본전", boss = "천마 신교주", hp = 11f, damage = 3.5f, rate = 1.8f, merit = 3f },
        };

        public static StageDef Get(int n) => All[UnityEngine.Mathf.Clamp(n, 1, Count) - 1];
    }
}

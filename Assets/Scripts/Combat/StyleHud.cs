using System.Collections.Generic;
using Murim.Movement;
using UnityEngine;

namespace Murim.Combat
{
    /// <summary>
    /// 기세·스타일 등급 표시 (화면 오른쪽 위): 등급 이름, 기세 게이지, 연계 수, 방금 한 경공 동작과 오른 양.
    /// 등급이 오르면 크게 번쩍인다.
    /// </summary>
    public class StyleHud : MonoBehaviour
    {
        public Momentum momentum;
        public GameFlow flow;

        /// <summary>등급별 색: 삼류 회색 → 이류 하늘 → 일류 청록 → 절정 금색 → 화경 붉은 금</summary>
        public static readonly Color[] RankColors =
        {
            new Color(0.75f, 0.75f, 0.75f),
            new Color(0.55f, 0.8f, 1f),
            new Color(0.4f, 1f, 0.8f),
            new Color(1f, 0.82f, 0.3f),
            new Color(1f, 0.45f, 0.25f),
        };

        public static Color RankColor(int rank) => RankColors[Mathf.Clamp(rank, 0, RankColors.Length - 1)];

        class Popup { public string text; public float age; public Color color; }
        readonly List<Popup> popups = new List<Popup>();
        float rankFlash;
        bool rankUp;
        float shownValue;

        Font font;
        GUIStyle rankStyle, smallStyle, popupStyle, flashStyle;
        Texture2D white;

        void Start()
        {
            momentum.Gained += OnGained;
            momentum.RankChanged += OnRankChanged;
            white = Texture2D.whiteTexture;
        }

        void OnDestroy()
        {
            if (momentum == null) return;
            momentum.Gained -= OnGained;
            momentum.RankChanged -= OnRankChanged;
        }

        void OnGained(string label, float amount)
        {
            popups.Insert(0, new Popup { text = $"{label}  +{amount:0}", age = 0f, color = RankColor(momentum.Rank) });
            if (popups.Count > 5) popups.RemoveAt(popups.Count - 1);
        }

        void OnRankChanged(int prev, int next)
        {
            rankUp = next > prev;
            rankFlash = rankUp ? 1f : 0f;
        }

        void Update()
        {
            float dt = Time.unscaledDeltaTime;
            for (int i = popups.Count - 1; i >= 0; i--)
            {
                popups[i].age += dt;
                if (popups[i].age > 1.6f) popups.RemoveAt(i);
            }
            rankFlash = Mathf.Max(0f, rankFlash - dt * 1.4f);
            shownValue = Mathf.Lerp(shownValue, momentum.Value, 1f - Mathf.Exp(-12f * dt));
        }

        void Styles()
        {
            if (rankStyle != null) return;
            font = Font.CreateDynamicFontFromOSFont(new[] { "Malgun Gothic", "맑은 고딕", "Segoe UI", "Arial" }, 16);
            rankStyle = new GUIStyle(GUI.skin.label) { font = font, fontSize = 44, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleRight, richText = true };
            smallStyle = new GUIStyle(rankStyle) { fontSize = 16, fontStyle = FontStyle.Normal };
            popupStyle = new GUIStyle(smallStyle) { fontSize = 18 };
            flashStyle = new GUIStyle(rankStyle) { fontSize = 72, alignment = TextAnchor.MiddleCenter };
        }

        void Box(Rect r, Color c)
        {
            var old = GUI.color;
            GUI.color = c;
            GUI.DrawTexture(r, white);
            GUI.color = old;
        }

        void Shadowed(Rect r, string text, GUIStyle style, Color color)
        {
            var old = GUI.color;
            GUI.color = new Color(0f, 0f, 0f, color.a * 0.7f);
            GUI.Label(new Rect(r.x + 2, r.y + 2, r.width, r.height), text, style);
            GUI.color = color;
            GUI.Label(r, text, style);
            GUI.color = old;
        }

        void OnGUI()
        {
            if (momentum == null) return;
            if (flow != null && flow.State != GameFlow.Phase.Playing && flow.State != GameFlow.Phase.Paused) return;
            if (GameUi.Modal && flow != null && flow.State != GameFlow.Phase.Paused) return;
            Styles();
            GUI.depth = 1;

            float W = Screen.width;
            float right = W - 24f, top = 78f, width = 300f;
            Color rc = RankColor(momentum.Rank);

            // 등급 이름 (오를 때 커졌다가 돌아옴)
            float pulse = 1f + rankFlash * 0.35f;
            var rs = new GUIStyle(rankStyle) { fontSize = Mathf.RoundToInt(44 * pulse) };
            Shadowed(new Rect(right - width, top, width, 56), momentum.RankName, rs, rc);
            Shadowed(new Rect(right - width, top + 52, width, 22), "기세", smallStyle, new Color(1f, 1f, 1f, 0.8f));

            // 게이지: 다음 등급까지 눈금
            float gx = right - 220f, gy = top + 78f, gw = 220f;
            Box(new Rect(gx - 2, gy - 2, gw + 4, 14), new Color(0f, 0f, 0f, 0.6f));
            Box(new Rect(gx, gy, gw * Mathf.Clamp01(shownValue / 100f), 10), rc);
            foreach (float t in momentum.settings.rankThresholds)
                if (t > 0f) Box(new Rect(gx + gw * t / 100f - 1, gy - 2, 2, 14), new Color(1f, 1f, 1f, 0.5f));

            if (momentum.Chain >= 2)
                Shadowed(new Rect(right - width, gy + 14, width, 24), $"경공 연계 <b>×{momentum.Chain}</b>", smallStyle, Color.white);

            // 방금 한 동작들
            float py = gy + 40f;
            for (int i = 0; i < popups.Count; i++)
            {
                var p = popups[i];
                float a = Mathf.Clamp01(1.6f - p.age) * (i == 0 ? 1f : 0.75f);
                float slide = Mathf.Clamp01(p.age * 8f);
                var c = p.color; c.a = a;
                Shadowed(new Rect(right - width - (1f - slide) * 40f, py + i * 24f, width, 24), p.text, popupStyle, c);
            }

            // 등급이 오르면 화면 가운데 오른쪽에 크게
            if (rankFlash > 0f && rankUp)
            {
                var c = rc; c.a = Mathf.Clamp01(rankFlash * 1.5f);
                Shadowed(new Rect(W * 0.5f, Screen.height * 0.32f, W * 0.45f, 90), momentum.RankName, flashStyle, c);
            }
        }
    }
}

using UnityEngine;

namespace Murim.Combat
{
    /// <summary>
    /// 무기 등급이 칼에 보이게: 노말은 맨 칼, 레어부터 칼날을 따라 등급 색 빛이 감돌고,
    /// 에픽부터 칼날에서 빛 가루가 흩날리며(휘두르면 궤적처럼 남는다), 전설은 금빛이 짙게, 신화는 붉은 불꽃처럼 솟는다.
    /// 칼날 표시(BladeBase·BladeTip)는 Blender가 오른손 뼈에 붙여 내보낸다.
    /// </summary>
    public class WeaponFx : MonoBehaviour
    {
        public PlayerCombat combat;

        Transform bladeBase, bladeTip;
        Transform glow;
        MeshFilter glowMf;
        ParticleSystem aura;
        Grade shown = (Grade)(-1);
        float pulse;

        /// <summary>지금 보이는 등급 (자동 점검용)</summary>
        public Grade Shown => shown;
        public bool GlowOn => glow != null && glow.gameObject.activeSelf;
        public bool AuraOn => aura != null && aura.isPlaying;

        void LateUpdate()
        {
            if (combat == null) combat = GetComponent<PlayerCombat>();
            if (bladeTip == null)
            {
                foreach (var t in GetComponentsInChildren<Transform>(true))
                {
                    if (t.name == "BladeBase") bladeBase = t;
                    else if (t.name == "BladeTip") bladeTip = t;
                }
                if (bladeTip == null || bladeBase == null) return;
            }
            if (combat.Weapon != shown) Apply(combat.Weapon);
            if (glow != null && glow.gameObject.activeSelf)
            {
                // 칼날 위치에 맞춘다 (손뼈 아래 표시를 따라간다)
                Vector3 a = bladeBase.position, b = bladeTip.position;
                glow.position = (a + b) * 0.5f;
                Vector3 along = b - a;
                if (along.sqrMagnitude > 1e-6f)
                {
                    var cam = Camera.main;
                    Vector3 toCam = cam != null ? cam.transform.position - glow.position : Vector3.up;
                    Vector3 up = toCam - along.normalized * Vector3.Dot(toCam, along.normalized);
                    if (up.sqrMagnitude < 1e-6f) up = Vector3.up;
                    glow.rotation = Quaternion.LookRotation(along, up);
                    pulse += Time.deltaTime * (shown == Grade.Myth ? 9f : 4f);
                    float k = 1f + 0.12f * Mathf.Sin(pulse) * ((int)shown >= 3 ? 1f : 0.5f);
                    glow.localScale = new Vector3(Width(shown) * k, 1f, along.magnitude * 1.08f);
                }
                if (aura != null)
                {
                    aura.transform.position = (a + b) * 0.5f;
                    if (along.sqrMagnitude > 1e-6f) aura.transform.rotation = Quaternion.LookRotation(along);
                    var sh = aura.shape;
                    sh.scale = new Vector3(0.03f, 0.03f, along.magnitude);
                }
            }
        }

        static float Width(Grade g) => g switch { Grade.Rare => 0.09f, Grade.Epic => 0.12f, Grade.Legend => 0.16f, Grade.Myth => 0.2f, _ => 0f };

        void Apply(Grade g)
        {
            shown = g;
            if (g == Grade.Normal)
            {
                if (glow != null) glow.gameObject.SetActive(false);
                if (aura != null) aura.Stop(true, ParticleSystemStopBehavior.StopEmitting);
                return;
            }
            Color c = Gear.GradeColor(g);
            if (glow == null)
            {
                var go = new GameObject("BladeGlow");
                go.layer = gameObject.layer;
                glow = go.transform;
                glowMf = go.AddComponent<MeshFilter>();
                var mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = combat.Glow;
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                mr.receiveShadows = false;
            }
            if (glowMf.sharedMesh != null) Destroy(glowMf.sharedMesh);
            glowMf.sharedMesh = GlowMesh(c, 0.35f + 0.12f * (int)g);
            glow.gameObject.SetActive(true);

            if (g >= Grade.Epic)
            {
                if (aura == null) aura = MakeAura();
                var main = aura.main;
                main.startColor = new ParticleSystem.MinMaxGradient(c, Color.Lerp(c, Color.white, 0.5f));
                main.startSize = new ParticleSystem.MinMaxCurve(g == Grade.Myth ? 0.07f : 0.04f, g == Grade.Myth ? 0.13f : 0.08f);
                main.gravityModifier = g == Grade.Myth ? -0.35f : -0.05f;   // 신화는 불꽃처럼 위로 솟는다
                var em = aura.emission;
                em.rateOverTime = g == Grade.Epic ? 14f : g == Grade.Legend ? 26f : 48f;
                if (!aura.isPlaying) aura.Play();
            }
            else if (aura != null) aura.Stop(true, ParticleSystemStopBehavior.StopEmitting);
        }

        /// <summary>칼날을 감싸는 빛: 가운데가 짙고 가장자리·끝으로 옅어지는 길쭉한 마름모 (길이 1, +Z)</summary>
        static Mesh GlowMesh(Color c, float alpha)
        {
            Color mid = new Color(c.r, c.g, c.b, alpha), edge = new Color(c.r, c.g, c.b, 0f), core = new Color(1f, 1f, 1f, alpha * 0.6f);
            var vs = new[]
            {
                new Vector3(0f, 0f, -0.55f), new Vector3(-1f, 0f, -0.2f), new Vector3(0f, 0f, -0.2f), new Vector3(1f, 0f, -0.2f),
                new Vector3(-1f, 0f, 0.35f), new Vector3(0f, 0f, 0.35f), new Vector3(1f, 0f, 0.35f), new Vector3(0f, 0f, 0.58f),
            };
            var cs = new[] { edge, edge, core, edge, edge, mid, edge, edge };
            var ts = new[] { 0, 1, 2, 0, 2, 3, 1, 4, 5, 1, 5, 2, 2, 5, 6, 2, 6, 3, 4, 7, 5, 5, 7, 6 };
            var m = new Mesh { name = "BladeGlow", vertices = vs, colors = cs, triangles = ts };
            m.RecalculateBounds();
            return m;
        }

        ParticleSystem MakeAura()
        {
            var go = new GameObject("BladeAura");
            go.layer = gameObject.layer;
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.playOnAwake = false;
            main.loop = true;
            main.maxParticles = 200;
            main.simulationSpace = ParticleSystemSimulationSpace.World;   // 휘두르면 빛 가루가 궤적처럼 남는다
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.35f, 0.7f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.05f, 0.35f);
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            var shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(0.03f, 0.03f, 0.8f);
            var col = ps.colorOverLifetime;
            col.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                      new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.15f), new GradientAlphaKey(0f, 1f) });
            col.color = g;
            var size = ps.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0.2f));
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.renderMode = ParticleSystemRenderMode.Mesh;
            r.mesh = SparkMesh();
            r.alignment = ParticleSystemRenderSpace.View;
            r.sharedMaterial = combat.Glow;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            return ps;
        }

        /// <summary>네 갈래로 반짝이는 빛 가루 (가운데 하얗고 끝이 투명)</summary>
        static Mesh SparkMesh()
        {
            Color w = new Color(1f, 1f, 1f, 1f), e = new Color(1f, 1f, 1f, 0f);
            var vs = new[]
            {
                Vector3.zero, new Vector3(0f, 1f, 0f), new Vector3(0.18f, 0.18f, 0f), new Vector3(1f, 0f, 0f), new Vector3(0.18f, -0.18f, 0f),
                new Vector3(0f, -1f, 0f), new Vector3(-0.18f, -0.18f, 0f), new Vector3(-1f, 0f, 0f), new Vector3(-0.18f, 0.18f, 0f),
            };
            var cs = new[] { w, e, e, e, e, e, e, e, e };
            var ts = new[] { 0, 8, 1, 0, 1, 2, 0, 2, 3, 0, 3, 4, 0, 4, 5, 0, 5, 6, 0, 6, 7, 0, 7, 8 };
            var m = new Mesh { name = "Spark", vertices = vs, colors = cs, triangles = ts };
            m.RecalculateBounds();
            return m;
        }
    }
}

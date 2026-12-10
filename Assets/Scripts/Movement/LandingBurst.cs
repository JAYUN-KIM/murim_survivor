using UnityEngine;

namespace Murim.Movement
{
    /// <summary>바닥에 퍼지는 링 하나.</summary>
    public class LandingBurst : MonoBehaviour
    {
        LineRenderer lr;
        float t, radius, duration;
        Color color;
        const int Segments = 64;

        public static void Spawn(Vector3 pos, float radius, Color color, Material mat, float duration)
        {
            var go = new GameObject("LandingBurst");
            go.transform.SetPositionAndRotation(pos + Vector3.up * 0.06f, Quaternion.Euler(90f, 0f, 0f));
            var b = go.AddComponent<LandingBurst>();
            b.radius = radius;
            b.color = color;
            b.duration = duration;
            b.lr = go.AddComponent<LineRenderer>();
            b.lr.sharedMaterial = mat;
            b.lr.useWorldSpace = false;
            b.lr.loop = true;
            b.lr.positionCount = Segments;
            b.lr.alignment = LineAlignment.TransformZ;
            b.lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            b.lr.receiveShadows = false;
            b.Apply(0f);
        }

        void Update()
        {
            t += Time.deltaTime / duration;
            if (t >= 1f) { Destroy(gameObject); return; }
            Apply(t);
        }

        void Apply(float x)
        {
            float e = 1f - (1f - x) * (1f - x) * (1f - x);
            float r = Mathf.Lerp(0.4f, radius, e);
            for (int i = 0; i < Segments; i++)
            {
                float a = i / (float)Segments * Mathf.PI * 2f;
                lr.SetPosition(i, new Vector3(Mathf.Cos(a) * r, Mathf.Sin(a) * r, 0f));
            }
            Color c = color;
            c.a = color.a * (1f - x);
            lr.startColor = lr.endColor = c;
            lr.widthMultiplier = Mathf.Lerp(0.5f, 0.12f, x);
        }
    }
}

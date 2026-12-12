using System;
using System.Collections.Generic;
using UnityEngine;

namespace Murim.Combat
{
    /// <summary>경험치 구슬(옥구슬)과 레벨. 레벨이 오르면 LevelUp 이벤트를 낸다.</summary>
    public class Experience : MonoBehaviour
    {
        public CombatSettings settings;
        public Material orbMaterial;

        public int Level { get; private set; } = 1;
        public int Xp { get; private set; }
        public int XpToNext => settings.xpBase + (Level - 1) * settings.xpGrowth;
        public float MagnetMultiplier { get; set; } = 1f;
        public int PendingLevelUps { get; private set; }

        public event Action LevelUp;

        class Orb { public Transform t; public int value; public float speed; public float phase; }
        readonly List<Orb> orbs = new List<Orb>();
        readonly Stack<Transform> orbPool = new Stack<Transform>();

        public void SpawnOrb(Vector3 pos, int value)
        {
            Transform t;
            if (orbPool.Count > 0) { t = orbPool.Pop(); t.gameObject.SetActive(true); }
            else
            {
                var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                go.name = "XpOrb";
                Destroy(go.GetComponent<Collider>());
                go.GetComponent<Renderer>().sharedMaterial = orbMaterial;
                go.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                t = go.transform;
            }
            t.position = pos;
            t.localScale = Vector3.one * (value > 1 ? 0.36f : 0.28f);
            orbs.Add(new Orb { t = t, value = value, phase = UnityEngine.Random.value * 6f });
        }

        void Update()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f) return;
            Vector3 center = transform.position + Vector3.up * 0.9f;
            float magnet = settings.magnetRadius * MagnetMultiplier;
            for (int i = orbs.Count - 1; i >= 0; i--)
            {
                var o = orbs[i];
                Vector3 to = center - o.t.position;
                float d = to.magnitude;
                if (d < 0.7f) { Collect(i); continue; }
                if (o.speed > 0f || d < magnet)
                {
                    o.speed = Mathf.Max(o.speed, 4f) + 40f * dt;
                    o.t.position += to / d * Mathf.Min(d, o.speed * dt);
                }
                else
                {
                    o.phase += dt * 3f;
                    Vector3 p = o.t.position;
                    p.y = Mathf.Lerp(p.y, 0.45f + Mathf.Sin(o.phase) * 0.1f, 1f - Mathf.Exp(-6f * dt));
                    o.t.position = p;
                }
            }
        }

        void Collect(int index)
        {
            var o = orbs[index];
            orbs.RemoveAt(index);
            o.t.gameObject.SetActive(false);
            orbPool.Push(o.t);
            AddXp(o.value);
        }

        public void AddXp(int amount)
        {
            Xp += amount;
            while (Xp >= XpToNext)
            {
                Xp -= XpToNext;
                Level++;
                PendingLevelUps++;
            }
            if (PendingLevelUps > 0) LevelUp?.Invoke();
        }

        /// <summary>레벨업 선택 하나를 처리했을 때.</summary>
        public void ConsumeLevelUp()
        {
            if (PendingLevelUps > 0) PendingLevelUps--;
        }

        public int OrbCount => orbs.Count;

        /// <summary>c에서 r 안의 구슬을 모두 끌어온다 (탐험 보상: 취선의 술내기). 끌어온 개수</summary>
        public int PullOrbs(Vector3 c, float r)
        {
            int n = 0;
            foreach (var o in orbs)
            {
                Vector3 d = o.t.position - c; d.y = 0f;
                if (d.sqrMagnitude <= r * r && o.speed <= 0f) { o.speed = 6f; n++; }
            }
            return n;
        }
    }
}

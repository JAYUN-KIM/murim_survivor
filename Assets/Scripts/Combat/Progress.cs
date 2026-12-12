using System;
using System.Collections.Generic;
using UnityEngine;

namespace Murim.Combat
{
    /// <summary>판이 끝나도 남는 것: 공적, 돌파한 단계, 스킬트리, 배운 검법, (돌파했을 때만) 들고 가는 무기·기연.</summary>
    [Serializable]
    public class SaveData
    {
        public int version = 3;
        public int merit;                              // 공적 (스킬트리 재화)
        public int cleared;                            // 돌파한 가장 높은 단계 (0~6)
        public int stage = 1;                          // 다음에 출전할 단계
        public int sect = (int)SwordPath.Hwasan;
        public List<string> nodes = new List<string>();      // 산 스킬트리 노드
        public List<string> arts = new List<string>();       // 배운 검법 "Hwasan:2"
        public List<string> equipped = new List<string>();   // 출전 검법 "Hwasan:2"
        public int weapon;                             // 들고 가는 무기 등급
        public List<int> boons = new List<int> { -1, -1 };   // 들고 가는 기연 2칸
        public int totalKills;
        public int runs;
        public int hintsDone;                          // 첫 출전 조작 안내 중 이미 해 본 것 (비트)
    }

    public static class Progress
    {
        const string RealKey = "murim.save.v3";
        const string DevKey = "murim.save.v3.dev";
        /// <summary>개발 모드는 시험 저장을 쓴다 (실제 저장은 읽지도 쓰지도 않는다. 처음 한 번만 실제 저장을 복사해 와서 시작)</summary>
        static string Key => DevMode.On ? DevKey : RealKey;
        public static string KeyInUse => Key;
        public static string RealKeyName => RealKey;
        public static string DevKeyName => DevKey;
        static SaveData data;

        /// <summary>자동 점검은 저장을 건드리지 않는다 (메모리에서만)</summary>
        public static bool Volatile;

        public static SaveData Data
        {
            get
            {
                if (data == null) Load();
                return data;
            }
        }

        public static void Load()
        {
            if (Volatile && data != null) return;   // 자동 점검: 씬을 다시 불러도 메모리의 진행을 이어 간다
            data = null;
            if (!Volatile)
            {
                if (DevMode.On && !PlayerPrefs.HasKey(DevKey) && PlayerPrefs.HasKey(RealKey))
                {
                    PlayerPrefs.SetString(DevKey, PlayerPrefs.GetString(RealKey));
                    PlayerPrefs.Save();
                }
                string json = PlayerPrefs.GetString(Key, "");
                if (!string.IsNullOrEmpty(json))
                {
                    try { data = JsonUtility.FromJson<SaveData>(json); } catch { data = null; }
                }
            }
            if (data == null) data = new SaveData();
            while (data.boons.Count < 2) data.boons.Add(-1);
        }

        public static void Save()
        {
            if (Volatile || data == null) return;
            PlayerPrefs.SetString(Key, JsonUtility.ToJson(data));
            PlayerPrefs.Save();
        }

        public static void ResetAll()
        {
            data = new SaveData();
            Save();
        }

        // ------------------------------------------------------------------ 검법
        public static bool Knows(SwordPath p, int index) => index <= 1 || Data.arts.Contains($"{p}:{index}");

        public static void LearnArt(SwordPath p, int index)
        {
            if (!Knows(p, index)) Data.arts.Add($"{p}:{index}");
        }

        /// <summary>출전 검법 (1~5). 비기는 따로: 배웠으면 마무리에서 저절로 나간다</summary>
        public static int Equipped(SwordPath p)
        {
            string pre = p + ":";
            foreach (var s in Data.equipped)
                if (s.StartsWith(pre) && int.TryParse(s.Substring(pre.Length), out int i) && Knows(p, i)) return i;
            return 1;
        }

        public static void Equip(SwordPath p, int index)
        {
            if (index < 1 || index > 5 || !Knows(p, index)) return;
            Data.equipped.RemoveAll(s => s.StartsWith(p + ":"));
            Data.equipped.Add($"{p}:{index}");
        }

        // ------------------------------------------------------------------ 스킬트리
        public static bool Owns(string node) => node == SkillTree.Core || Data.nodes.Contains(node);

        // ------------------------------------------------------------------ 들고 다니는 장비
        public static Grade Weapon { get => (Grade)Mathf.Clamp(Data.weapon, 0, 4); set => Data.weapon = (int)value; }
        public static Boon BoonAt(int slot) => slot >= 0 && slot < Data.boons.Count ? (Boon)Data.boons[slot] : Boon.None;
        public static void SetBoon(int slot, Boon b) { while (Data.boons.Count < 2) Data.boons.Add(-1); Data.boons[slot] = (int)b; }

        /// <summary>패배: 무기·기연을 잃는다 (공적·스킬트리·검법은 남는다)</summary>
        public static void LoseGear()
        {
            Data.weapon = 0;
            Data.boons = new List<int> { -1, -1 };
        }
    }
}

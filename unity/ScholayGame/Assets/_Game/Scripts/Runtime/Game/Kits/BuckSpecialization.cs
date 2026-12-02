using System;
using UnityEngine;

namespace ScholayGame
{
    internal static class BuckSpecialization
    {
        [Serializable] internal sealed class Entry
        {
            public string id, routeName, name, description;
        }
        [Serializable] sealed class Catalog { public Entry[] skills; }
        static Entry[] entries;
        static string Preference => "buck.specialization.v1." + Hash128.Compute(LanProgress.DataPath);
        internal static bool HasChoice => PlayerPrefs.HasKey(Preference);
        internal static int Preferred => Mathf.Clamp(PlayerPrefs.GetInt(Preference, 0), 0, RhinoSpecialization.MaxChoice);
        internal static void Save(int choice) { PlayerPrefs.SetInt(Preference, choice); PlayerPrefs.Save(); }
        internal static Entry Get(int route, int stage)
        {
            entries ??= JsonUtility.FromJson<Catalog>(Resources.Load<TextAsset>("BuckSkills/skills").text).skills;
            return entries[route * 4 + stage];
        }
        internal static string Instructions(Entry entry) => entry.description + (entry.id switch
        {
            "flamethrower" => " 选用后按住 J 喷火，松开停火。",
            "ts-12" => " 选用后按住或轻点 J 射击。",
            "arm-counter" => " 按住技能键或 J 格挡，精准格挡后按 K 反击。",
            _ => ""
        });
    }
}

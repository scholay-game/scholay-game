using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;

namespace ScholayGame
{
    public static partial class LanProgress
    {
        [Serializable]
        public sealed class Member
        {
            public int seat, character;
            public string playerId, name;
            public int currency, selected, deaths, lostTotal, lastLost;
            public string[] treasures = Array.Empty<string>();
            public string[] reagents = new string[RunState.ReagentSlots];
            public int[] counts = new int[RunState.ReagentSlots];
            public DroppedCurrency soul;
            public List<string> receipts = new List<string>();
            public StudyProof studyCredit, chainRoll;
            public List<CharacterReceipts> previousCharacters = new List<CharacterReceipts>();
            public List<int> paidEnemies = new List<int>();
            public bool roomPrize;
            /// HP carried from maze room to maze room (主创: 血量跨房间保留); -1 = full. Back to full at camp, on a new run or a
            /// fall (CarriesHealth false there, or TeamWipe), and by food or the hookah, which heal the hero it is read from.
            public int hp = -1;
            /// Left the run that is going on by its own choice: the run is lost for it, and the seat waits for camp (LanProgress.Resume).
            public bool left;
            public RunSkillGrowth growth;
            /// The seat's run gear (LanProgress.Gear.cs); gearRun: the campaign's gearRun it belongs to.
            public GearBag gear;
            public int gearRun;
            [NonSerialized] public RunState run;

            public void Capture()
            {
                if (run == null) return;
                if (!LanProgress.CarriesHealth) hp = -1;
                else if (run.Player) hp = Mathf.Max(1, run.Player.Hp);   // a hero still down when the party moves on wakes with 1
                var data = run.Data;
                currency = data.Currency; selected = data.SelectedReagent;
                deaths = data.Deaths; lastLost = data.LastLost; lostTotal = data.LostTotal;
                treasures = data.Treasures.ConvertAll(t => t.id).ToArray();
                soul = data.Dropped;
                for (int i = 0; i < reagents.Length; i++)
                {
                    var slot = data.Reagents[i];
                    reagents[i] = slot.def?.id;
                    counts[i] = slot.count;
                }
            }

            public RunData Restore()
            {
                var data = new RunData { Currency = currency, SelectedReagent = Mathf.Clamp(selected, 0, RunState.ReagentSlots - 1),
                    Deaths = deaths, LastLost = lastLost, LostTotal = lostTotal, Dropped = soul };
                foreach (string id in treasures)
                {
                    var item = ItemCatalog.Find(id);
                    if (item != null) data.Treasures.Add(item);
                }
                for (int i = 0; i < data.Reagents.Length; i++)
                {
                    var item = ItemCatalog.Find(reagents[i]);
                    if (item != null && counts[i] > 0) data.Reagents[i] = (item, counts[i]);
                }
                return data;
            }
        }

        [Serializable] public sealed class CharacterReceipts
        {
            public int character;
            public List<string> receipts;
            public RunSkillGrowth growth;
            public StudyProof studyCredit, chainRoll;
        }
        [Serializable] public sealed class StudyProof { public string reward, issuer, signature, ownerKey, endorsement; }
        [Serializable] sealed class Voyage
        {
            public int version = 1;
            public string slot;
            public CampaignState campaign = new CampaignState();
            public Member[] members = Array.Empty<Member>();
            public bool rewardFinalized;
            public List<ResourceDrop> drops = new List<ResourceDrop>();
            public int nextDrop = 1;
            /// On disk only: the voyage at its room's start (LanProgress.Resume).
            public string roomStart = "";
        }

        [Serializable] sealed class PersonalSkills
        {
            public int version = 1, points;
            public List<string> earned = new List<string>();
            public List<string> unlocks = new List<string>();
            public StudyProof studyCredit, chainRoll;
        }

        internal static string CommandValue(string flag)
        {
            string[] args = LaunchArgs.Get();
            for (int i = 0; i < args.Length - 1; i++)
                if (string.Equals(args[i], flag, StringComparison.OrdinalIgnoreCase)) return args[i + 1];
            return null;
        }

        static bool ValidName(string name)
        {
            if (string.IsNullOrWhiteSpace(name) || name.Length > 100 || name == "." || name == "..") return false;
            foreach (char c in name) if (!(char.IsLetterOrDigit(c) || c == '-' || c == '_')) return false;
            return true;
        }

        static string dataPath;
        internal static string DefaultDataPath
        {
            get
            {
                var current = Application.persistentDataPath;
                var parent = Path.GetDirectoryName(current);
                if (string.IsNullOrEmpty(parent)) return current;
                // Unity names the save directory after the product on desktop. Keep existing
                // campaigns, identities and signed skill unlocks together after the title change.
                var previous = Path.Combine(parent, "Scholay Game");
                return Directory.Exists(previous) ? previous : current;
            }
        }
        public static string DataPath
        {
            get
            {
                if (dataPath != null) return dataPath;
                string path = CommandValue("-scholayDataPath") ?? DefaultDataPath;
                string profile = CommandValue("-lanProfile");
                dataPath = ValidName(profile) ? Path.Combine(path, "profiles", profile) : path;
                return dataPath;
            }
        }

        static string VoyageDir => Path.Combine(DataPath, "coop");
        static string VoyagePath(string slot) => Path.Combine(VoyageDir, slot + ".json");
        static string SkillsPath(int character)
        {
            using var sha = System.Security.Cryptography.SHA256.Create();
            string id = BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(LanSession.LocalPlayerId))).Replace("-", "");
            return Path.Combine(DataPath, "skills", id + "-" + character + ".json");
        }

        public static string[] ListSlots()
        {
            if (!Directory.Exists(VoyageDir)) return Array.Empty<string>();
            var paths = new List<string>(Directory.GetFiles(VoyageDir, "*.json"));
            paths.Sort((a,b) => File.GetLastWriteTimeUtc(b).CompareTo(File.GetLastWriteTimeUtc(a)));
            return paths.ConvertAll(p => Path.GetFileNameWithoutExtension(p)).ToArray();
        }

        // Replace in the same directory so a killed process leaves an entire old or new checkpoint.
        internal static void SaveAtomic(string path, object value)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string temporary = path + ".tmp";
            byte[] bytes = new UTF8Encoding(false).GetBytes(JsonUtility.ToJson(value));
            using (var file = new FileStream(temporary, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                file.Write(bytes, 0, bytes.Length);
                file.Flush(true);
            }
            if (File.Exists(path)) File.Replace(temporary, path, path + ".bak");
            else File.Move(temporary, path);
        }

        static T Read<T>(string path, Func<T,bool> valid) where T : class
        {
            Exception error = null;
            foreach (var candidate in new[] { path, path + ".bak" })
            {
                if (!File.Exists(candidate)) continue;
                try
                {
                    var value = JsonUtility.FromJson<T>(File.ReadAllText(candidate, Encoding.UTF8));
                    if (value != null && valid(value)) return value;
                    throw new InvalidDataException("存档内容无效");
                }
                catch(Exception ex) { error = ex; }
            }
            if (error != null) throw new IOException("无法恢复存档 " + Path.GetFileName(path), error);
            return null;
        }
    }
}

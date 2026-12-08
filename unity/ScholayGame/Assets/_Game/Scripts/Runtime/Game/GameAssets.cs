using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    /// Scene-level lookup of imported data (filled by the level builder; nothing here is hand-edited).
    public class GameAssets : MonoBehaviour
    {
        public LayeredClip[] clips = new LayeredClip[0];
        public WeaponData[] weapons = new WeaponData[0];
        public Sprite[] portraits = new Sprite[0];
        public HoldTable holds;
        public Material flashMaterial;
        public SceneArt room;   // painted Level01 room (null -> procedural placeholder room)
        public SceneArt[] rooms = new SceneArt[0];   // every imported painted room, by asset name (= room id)

        public SceneArt Room(string id)
        {
            foreach (var r in rooms) if (r && r.name == id && r.HasArt) return r;
            return null;
        }

        Dictionary<string, LayeredClip> clipMap;

        public LayeredClip Clip(params string[] ids)
        {
            if (clipMap == null)
            {
                clipMap = new Dictionary<string, LayeredClip>();
                foreach (var c in clips) if (c) clipMap[c.id] = c;
            }
            foreach (var id in ids)
            {
                if (clipMap.TryGetValue(id, out var c) && c.FrameCount > 0) return c;
                if (id == SkillCastPresentation.RhinoDizzyId)
                {
                    var dizzy = SkillCastPresentation.RhinoDizzyClip();
                    if (dizzy) return clipMap[id] = dizzy;
                }
                if (id.StartsWith("rhino-strike-", System.StringComparison.Ordinal))
                {
                    var strike = Resources.Load<LayeredClip>("RhinoStrikes/" + id);
                    if (strike && strike.FrameCount > 0) return clipMap[id] = strike;
                }
                var buck = BuckSkillCombat.ResolveSkillClip(id);
                if (buck && buck.FrameCount > 0) return clipMap[id] = buck;
            }
            return null;
        }

        Dictionary<string, Sprite> frameMap;

        /// A body frame of any clip, by the frame's own sprite name. Co-op guests are sent the name of the frame a
        /// summon, a pet or a captured enemy shows (LanVisual), and take the same frame from their own copy of the clip.
        public Sprite BodyFrame(string name)
        {
            if (frameMap == null)
            {
                frameMap = new Dictionary<string, Sprite>();
                foreach (var c in clips)
                    if (c) foreach (var frame in c.body) if (frame) frameMap.TryAdd(frame.name, frame);
            }
            return name != null && frameMap.TryGetValue(name, out var found) ? found : null;
        }

        public WeaponData Weapon(string id)
        {
            foreach (var w in weapons) if (w && w.id == id) return w;
            return null;
        }

        public Sprite Portrait(string id)
        {
            foreach (var p in portraits) if (p && p.name == id) return p;
            return null;
        }
    }
}

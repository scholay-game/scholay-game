using UnityEngine;

namespace ScholayGame
{
    /// How 巴克 is drawn with a 速射 gun in his hands (主创 12-25 「动作缺失严重」): taken out, kicking with every shot whether he stands, walks or jumps,
    /// shaken when Origin-12 is empty, put away. Drawn only: nothing here holds a shot back or him in place.
    public sealed partial class BuckSkillCombat
    {
        LayeredClip gunDraw, gunEmpty, gunDown, gunKick;
        float takenOutAt, shotAt, kickAt, stowAt = float.PositiveInfinity;
        int stowShots;
        bool shotDown, uziPair;

        static readonly int[] UziForwardA = { 2, 3, 6, 7 }, UziForwardB = { 2, 3, 4, 6 }, UziBothA = { 1, 2, 4, 5 }, UziBothB = { 1, 2, 3, 4 };

        static string GunName(string id) => id switch { "origin-12" => "gorilla-origin", "ts-12" => "gorilla-ts12", _ => "gorilla-uzi" };

        void TakeOut(string id)
        {
            string gun = GunName(id);
            gunDraw = p.assets.Clip(gun + "-draw"); gunDown = p.assets.Clip(gun + "-air-down"); gunKick = p.assets.Clip(gun + "-kick-walk");
            gunEmpty = id == "origin-12" ? p.assets.Clip(gun + "-empty") : null;
            shotActor = SegmentMotions.ArtClip(p, RangedGuide(id), 0);
            GameAudio.Action(GameAudio.Cue.GunDraw, p.X);
            takenOutAt = Time.time; shotAt = kickAt = -10f; shotDown = false;
        }

        void CloseUziPair()
        {
            if (!uziPair) return;
            uziPair = false;
            if (p) p.CloseSkillVolley();
        }

        bool GunPose(out LayeredClip clip, out int frame)
        {
            clip = shotActor ? shotActor : rangedActor; frame = 0;
            if (!clip) return false;
            float since = Time.time - shotAt, kicked = Time.time - kickAt;
            bool air = p.State == PlayerState.Air;
            if (air && shotDown && since < .4f && gunDown)
            {   // held down at what he shoots at
                clip = gunDown;
                frame = RangedSkillId == "twin-uzi" ? (int)(kicked / .025f) is var u && u < 4 ? u : 0 : Kick(kicked, RangedSkillId == "ts-12" ? .06f : .045f);
                return true;
            }
            // Moving is not set yet when a shot leaves, before he is drawn: as he was drawn last
            if (shotActor && SegmentMotions.Moving(p, shotActor, out int step, p.Moving || Time.frameCount - gunLoopDrawn <= 1) is LayeredClip loop)
            {
                clip = loop; frame = step;
                if (!air) gunLoopDrawn = p.Moving ? Time.frameCount : gunLoopDrawn;
                float kick = RangedSkillId switch { "origin-12" => .1f, "ts-12" => .13f, _ => .055f };
                if (!air && gunKick && gunKick.FrameCount == loop.FrameCount && kicked > 0f && kicked < kick) clip = gunKick;
                return true;
            }
            if (RangedRounds == 0 && shotAt < takenOutAt)
            {
                if (!gunDraw) return true;
                clip = gunDraw; frame = gunDraw.FrameAt(Time.time - takenOutAt);
                return true;
            }
            if (OriginRecoveryLeft is var left && left > 0f && since > .36f)
            {   // empty: a look at it, a shake, a slap on the drum, and away with it
                float away = gunDraw ? gunDraw.FrameStart(gunDraw.FrameCount) : 0f;
                if (left < away + .04f && gunDraw) { clip = gunDraw; frame = Mathf.Clamp(gunDraw.FrameAt(left), 0, gunDraw.FrameCount - 1); return true; }
                if (gunEmpty) { clip = gunEmpty; frame = gunEmpty.FrameAt(since - .36f); return true; }
            }
            frame = Recoil(clip, since, kicked);
            return true;
        }

        /// aim, thrown up, coming down, nearly there; then aimed again.
        static int Kick(float since, float each) => (int)(since / each) is var k && k is > 0 and < 4 ? k : 0;

        int Recoil(LayeredClip clip, float since, float kicked)
        {
            int last = clip.FrameCount - 1;
            if (RangedSkillId == "twin-uzi" || clip.id.StartsWith("gorilla-uzi", System.StringComparison.Ordinal))
            {   // each kick of the upper gun runs into the next, one in three throws it higher
                bool both = clip.id == "gorilla-uzi-both", high = RangedFarRounds % 3 == 0;
                var beat = both ? high ? UziBothB : UziBothA : high ? UziForwardB : UziForwardA;
                int k = (int)(kicked / .026f);
                return Mathf.Min(last, k < beat.Length ? beat[k] : beat[^1] + (k - beat.Length) / 2 + 1);
            }
            // from the shot on, by the clock; the last shot takes its time
            float each = RangedSkillId == "origin-12" ? RangedRounds >= gunRounds ? .05f : .032f : .048f;
            return Mathf.Min(last, shotFire + (int)(since / each));
        }

        /// Emptied, or its time is up, and he stands there with nothing else to do: what is left of the kick, then the gun goes where it came from.
        void PutAway()
        {
            if (!gunDraw || shotAt < takenOutAt && Time.time - takenOutAt < .3f) return;
            stowAt = Mathf.Max(Time.time, shotAt + .3f); stowShots = p.ShotsFired;
            GameAudio.Action(GameAudio.Cue.GunStow, p.X, delay: stowAt - Time.time + .1f);
            stowRounds = RangedFarRounds; stowGun = RangedSkillId;
        }
        int stowRounds; string stowGun;

        /// It ends for good with the first thing he does.
        bool PuttingAway(out LayeredClip clip, out int frame)
        {
            clip = null; frame = 0;
            if (stowAt > 1e9f) return false;
            float t = Time.time - stowAt, all = gunDraw ? gunDraw.FrameStart(gunDraw.FrameCount) : 0f;
            if (!gunDraw || t >= all || p.State != PlayerState.Free || Busy(stowShots)) { stowAt = float.PositiveInfinity; return false; }
            if (t < 0f && shotActor)
            {
                clip = shotActor;
                frame = Mathf.Min(clip.FrameCount - 1, stowGun == "twin-uzi" ? shotFire + 4 + (int)((Time.time - kickAt) / .05f) : shotFire + (int)((Time.time - shotAt) / .048f));
                return true;
            }
            clip = gunDraw; frame = gunDraw.FrameAt(Mathf.Max(0f, all - Mathf.Max(0f, t) - .001f));
            return true;
        }
    }
}

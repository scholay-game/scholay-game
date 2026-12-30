using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    public enum MeleeStyle { None, Horn, Fist, LeafBow, PrismWand, ApeFist, MantisClaw, CraneLeg }

    // Small pixel marks beside the limb. Hits and misses use the same authoritative swing;
    // a separate contact mark sits on each struck target.
    internal sealed partial class MeleeFx : MonoBehaviour
    {
        [System.Serializable] internal struct Swing
        {
            public int epoch, order, stage;
            public MeleeStyle style;
            public Vector3 point, origin;
            public float facing, reach;
            public bool air, slam, finisher, overhead;
            public float growth;        // reach over the ungrown reach (0 from punches and older hosts: drawn as 1)
            public Element element;     // the bullet element of the hero's form, for a light effect on the swing
            public Color tint;          // the round a finisher spent (3b): the swing light takes its colour; alpha 0 = none
        }

        /// Raised on every machine as a swing is drawn: where a light effect for the K melee attaches.
        internal static event System.Action<Swing> Swung;

        enum Shape { Horn, Dust, Knuckle, Bow, Leaf, Prism, Facet, Earth }
        internal enum Path { Cuff, Cross, LowSweep, Shoulder, Downstroke, Upswing }
        static readonly Sprite[] sprites = new Sprite[8];
        static MeleeFx scene;
        sealed class Mark
        {
            public SpriteRenderer image;
            public Vector3 velocity;
            public float age, life, alpha, size;
            public Sprite[] wind;   // frames run over the life: a fist-wind arc or a library mark
            public Color tint = Color.white;
        }
        readonly List<Mark> marks = new();

        internal static MeleeStyle Style(PlayerController player) => player.Brawler ? MeleeStyle.ApeFist :
            player.Kit is YamiKit { Practice: { TwoLegged: true } card } ? card.CraneForm ? MeleeStyle.CraneLeg : MeleeStyle.MantisClaw : player.Def.id switch
        {
            "rhino" => MeleeStyle.Horn, "gorilla" => MeleeStyle.Fist,
            "giraffe" => MeleeStyle.LeafBow, "zebra" => MeleeStyle.PrismWand, _ => MeleeStyle.None
        };

        internal static void Strike(PlayerController player, Vector3 point, int stage, bool air = false, bool slam = false,
            float reach = 0f, bool finisher = false, bool overhead = false)
        {
            Send(new Swing { epoch = LanSession.RoomEpoch, style = Style(player), point = point, facing = player.Facing,
                order = player.Body.SortingOrder + 7, stage = stage, air = air, slam = slam, reach = reach,
                origin = player.Body.FeetPoint + Vector3.up * player.Body.height, finisher = finisher, overhead = overhead });
        }

        /// A K swing, from its MeleeStrike.
        internal static void Strike(PlayerController player, Vector3 point, in MeleeStrike strike, float reach, bool overhead)
        {
            Send(new Swing { epoch = LanSession.RoomEpoch, style = strike.style, point = point, facing = player.Facing,
                order = player.Body.SortingOrder + 7, stage = strike.stage, air = strike.airborne, reach = reach,
                origin = player.Body.FeetPoint + Vector3.up * player.Body.height, finisher = strike.finisher,
                overhead = overhead, growth = strike.growth, element = strike.element, tint = strike.tint });
        }

        static void Send(Swing swing)
        {
            DrawSwing(swing);
            if (LanWorld.HostWorld) LanSession.Broadcast("world.meleeswing", JsonUtility.ToJson(swing));
        }

        /// The colour the marks of the swing being drawn take (Swing.tint), white otherwise.
        static Color swingTint = Color.white;
        /// For the checks: the colour of the last swing drawn.
        internal static Color LastSwingTint = Color.white;

        internal static void DrawSwing(Swing s)
        {
            swingTint = s.tint.a > 0f ? s.tint : Color.white;
            LastSwingTint = swingTint;
            try { DrawSwingMarks(s); }
            finally { swingTint = Color.white; }
        }

        static void DrawSwingMarks(Swing s)
        {
            Swung?.Invoke(s);
            if (s.style is MeleeStyle.MantisClaw or MeleeStyle.CraneLeg) { TwoLegged(s); return; }
            float f = s.facing < 0 ? -1f : 1f;
            bool heavy = s.finisher || s.slam;
            // marks beside the limb grow with the reach (an arc is already drawn to the reach)
            float strength = (heavy ? 1.22f : 1f) * (s.growth > 0f ? s.growth : 1f);
            float tilt = s.air ? -26f : s.stage == 1 ? 14f : -5f;
            var p = s.point;
            if (s.reach > 0f && (s.style == MeleeStyle.Fist || s.style == MeleeStyle.ApeFist || (s.style == MeleeStyle.Horn && heavy)))
            {
                bool gold = s.style == MeleeStyle.ApeFist;
                Path path = s.style == MeleeStyle.Horn ? Path.Upswing : s.overhead ? Path.Downstroke :
                    heavy ? (gold ? Path.Upswing : Path.Shoulder) : s.air || s.stage == 1 ? Path.Cross :
                    s.stage == 2 ? Path.LowSweep : Path.Cuff;
                float width = Mathf.Max(.2f, s.reach - .25f);
                float centerY = path == Path.LowSweep ? .53f : path == Path.Upswing ? 1.2f :
                    path == Path.Downstroke ? 1.3f : gold ? 1.40f : .97f;
                var center = s.origin + new Vector3(f * (s.reach - width * .5f), centerY);
                var mark = Acquire();
                var arc = FxClip.Get(WindClip(path));   // the library's pixel arc for this path, warm gold for the ape rig
                mark.wind = arc != null ? arc.frames : FistWind.Frames(path, gold);
                mark.tint = gold && arc != null ? new Color(1f, .84f, .5f) : swingTint;
                mark.alpha = 1f; mark.velocity = Vector3.zero;
                var height = path == Path.Upswing || path == Path.Downstroke ? 1.85f : path == Path.Shoulder ? 1.03f : .74f;
                var sr = mark.image;
                sr.sprite = mark.wind[0]; sr.flipX = f < 0; sr.sortingOrder = s.order;
                sr.transform.SetPositionAndRotation(center, Quaternion.identity);
                sr.transform.localScale = new Vector3(width / sr.sprite.bounds.size.x, height / sr.sprite.bounds.size.y, 1f);
                sr.color = Color.white; sr.enabled = true; mark.age = 0; mark.life = (heavy ? .23f : .17f) * (arc != null ? 1.4f : 1f);
                if (heavy && !s.air)
                    Stamp(Shape.Dust, s.origin + new Vector3(f * .2f, .12f), f, 0, .80f, .9f, .20f, new Vector2(-f * 1.25f,.38f),s.order-2);
                return;
            }
            switch (s.style)
            {
                case MeleeStyle.Horn:
                    Stamp(Shape.Horn, p + new Vector3(.06f*f, heavy ? .19f : .06f), f, tilt + 14f,
                        .48f*strength, .58f, .085f, new Vector2(.6f*f, .12f), s.order);
                    if (!s.air) Stamp(Shape.Dust, p + new Vector3(-.65f*f,-.65f), f, 0, .29f*strength, .44f,
                        .14f, new Vector2(-.55f*f,.33f), s.order-2);
                    break;
                case MeleeStyle.Fist:
                    Stamp(Shape.Knuckle, p + new Vector3(.09f*f,.06f), f, tilt*.55f, .52f*strength, .62f,
                        .085f, new Vector2(.95f*f,.04f), s.order);
                    break;
                case MeleeStyle.LeafBow:
                    Stamp(Shape.Bow, p + new Vector3(.10f*f,.09f), f, tilt, .70f*strength, .67f, .115f,
                        new Vector2(.26f*f,.22f), s.order);
                    if (heavy) Stamp(Shape.Leaf,p + new Vector3(.28f*f,.25f),f,24,.18f,.72f,.15f,
                        new Vector2(.53f*f,.52f),s.order);
                    break;
                case MeleeStyle.PrismWand:
                    Stamp(Shape.Prism, p + new Vector3(.13f*f,.13f), f, tilt + 9f, .61f*strength, .70f, .105f,
                        new Vector2(.38f*f,.20f), s.order);
                    if (heavy) Stamp(Shape.Facet,p + new Vector3(.36f*f,.22f),f,12,.13f,.72f,.10f,
                        new Vector2(.55f*f,.30f),s.order);
                    break;
                case MeleeStyle.ApeFist:
                    if (s.slam)
                    {
                        Stamp(Shape.Earth,p + Vector3.up*.09f,f,0,1.48f,.72f,.19f,Vector2.zero,s.order);
                        for (int side=-1; side<=1; side+=2)
                            Stamp(Shape.Dust,p + new Vector3(.38f*side,.15f),side,8,.42f,.60f,.19f,
                                new Vector2(1.65f*side,.65f),s.order+1);
                    }
                    else
                        Stamp(Shape.Earth,p,f,tilt + (heavy ? 45f : 8f),.71f*strength,.76f,.115f,
                            new Vector2(.68f*f,heavy ? .45f : .04f),s.order);
                    break;
            }
        }

        internal static void Contact(MeleeStyle style, Vector3 point, float facing, bool heavy, int order, float grow = 1f, float linger = 1f)
        {
            if (style is MeleeStyle.MantisClaw or MeleeStyle.CraneLeg) { TwoLeggedContact(style, point, facing, heavy, order, grow); return; }
            Shape shape = style switch { MeleeStyle.Horn => Shape.Dust, MeleeStyle.Fist => Shape.Knuckle,
                MeleeStyle.LeafBow => Shape.Leaf, MeleeStyle.PrismWand => Shape.Facet, _ => Shape.Earth };
            float size = style == MeleeStyle.ApeFist ? .46f : style == MeleeStyle.Fist ? .34f : .26f;
            size *= grow;
            float f = facing < 0 ? -1f : 1f;
            // on a boss (grow > 1) every blow has the bright flash: dust or a leaf alone is lost on it
            if (grow > 1f || style == MeleeStyle.Fist || style == MeleeStyle.ApeFist || (style == MeleeStyle.Horn && heavy))
            {
                var flash = style == MeleeStyle.ApeFist ? Fx.Cream : (Color)new Color32(240,245,237,255);
                if (!FxClip.Play("punch-flash",point,order+2,width:(heavy ? .95f : .7f)*grow,flip:f < 0,seconds:(heavy ? .3f : .22f)*linger))
                    Fx.Spawn(SpriteFactory.Kind.Star,point,flash,(heavy ? .13f : .09f)*linger,(heavy ? .51f : .33f)*grow,
                        growTo:.08f,angle:21f*f,order:order+2);
            }
            Stamp(shape,point,f,style == MeleeStyle.LeafBow ? 32f : -16f,size*(heavy ? 1.34f : 1f),
                heavy ? .83f : .65f,(heavy ? .135f : .095f)*linger,new Vector2(.60f*f,.35f),order);
            if (heavy)
                Stamp(shape,point + new Vector3(.12f*f,.10f)*grow,f,42,size*.42f,.60f,.14f*linger,new Vector2(1.15f*f,.80f),order+1);
        }

        static Mark Acquire()
        {
            if (!scene) scene = new GameObject("Melee feedback").AddComponent<MeleeFx>();
            var mark = scene.marks.Find(m => !m.image.enabled);
            if (mark == null)
            {
                var go = new GameObject("Melee mark"); go.transform.SetParent(scene.transform,false);
                mark = new Mark { image = go.AddComponent<SpriteRenderer>() }; scene.marks.Add(mark);
            }
            return mark;
        }

        static string StampClip(Shape shape) => shape switch
        {
            Shape.Horn => "melee-horn", Shape.Dust => "melee-dust", Shape.Knuckle => "punch-flash", Shape.Bow => "melee-bow",
            Shape.Leaf => "melee-leaf", Shape.Prism => "melee-prism", Shape.Facet => "melee-facet", _ => "melee-earth"
        };

        static string WindClip(Path path) => path switch
        {
            Path.Cuff => "wind-cuff", Path.Cross => "wind-cross", Path.LowSweep => "wind-sweep",
            Path.Shoulder => "wind-shoulder", Path.Downstroke => "wind-down", _ => "wind-up"
        };

        static void Stamp(Shape shape,Vector3 p,float face,float angle,float width,float alpha,float life,Vector2 drift,int order)
        {
            var mark = Acquire();
            // the library's animated pixel mark, played over a slightly longer life; the drawn rows are the fallback
            var clip = FxClip.Get(StampClip(shape));
            mark.wind = clip?.frames;
            mark.tint = swingTint;
            var sr = mark.image;
            if (clip != null)
            {
                sr.sprite = clip.frames[0];
                width *= 1.5f; life = Mathf.Max(life * 2.2f, .2f);
            }
            else
            {
                int index = (int)shape;
                if (!sprites[index]) sprites[index] = MakeSprite(shape);
                sr.sprite = sprites[index];
            }
            sr.flipX = face < 0; sr.sortingOrder = order;
            sr.color = new Color(1,1,1,alpha);
            sr.transform.SetPositionAndRotation(p,Quaternion.Euler(0,0,face*angle));
            mark.size = width/sr.sprite.bounds.size.x; sr.transform.localScale = Vector3.one*mark.size;
            mark.age = 0; mark.life = life; mark.alpha = alpha; mark.velocity = drift; sr.enabled = true;
        }

        void Update()
        {
            foreach (var m in marks)
            {
                if (!m.image.enabled) continue;
                m.age += Time.deltaTime;
                float t = m.age/m.life;
                if (t>=1) { m.image.enabled=false; continue; }
                if (m.wind != null)
                {
                    m.image.sprite = m.wind[Mathf.Min((int)(t * m.wind.Length), m.wind.Length - 1)];
                    var c = m.tint; c.a = m.alpha * (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.56f, 1f, t)));
                    m.image.color = c;
                    m.image.transform.position += m.velocity*Time.deltaTime;
                    continue;
                }
                m.image.transform.position += m.velocity*Time.deltaTime;
                m.image.transform.localScale = Vector3.one*(m.size*(1f-.18f*t));
                m.image.color = new Color(1,1,1,m.alpha*(1f-t*t));
            }
        }

        // Rows are drawn top to bottom. Transparent gaps keep the animated limb visible through each mark.
        static Sprite MakeSprite(Shape shape)
        {
            (string[] rows, Color32 ink, Color32 edge, Color32 accent) = shape switch
            {
                Shape.Horn => (new[]{"             cc","          cbbc","       bbbaa","    baaa"," aa","a"},
                    new Color32(143,111,78,255),new Color32(209,172,119,255),new Color32(240,211,163,255)),
                Shape.Dust => (new[]{"      c     ","  b  aa   b "," ba cba  ba ","aab  aa aa  "," a       a  "},
                    new Color32(157,116,79,255),new Color32(194,148,101,255),new Color32(225,189,136,255)),
                Shape.Knuckle => (new[]{"      aaab","   aaab  bb"," aab      bc","           bc","     aab   bc","  aaab    bb","        bb"},
                    new Color32(116,127,132,255),new Color32(177,177,164,255),new Color32(218,193,149,255)),
                Shape.Bow => (new[]{"                 c","             bbcc","          bbb","       aaa","     aa","   aa","  a"," a","a"},
                    new Color32(120,149,83,255),new Color32(168,194,111,255),new Color32(213,211,135,255)),
                Shape.Leaf => (new[]{"       bbb","    bbbcca","  bbccbbb"," abbbbaa"," aaa","a"},
                    new Color32(103,140,75,255),new Color32(143,180,94,255),new Color32(200,207,128,255)),
                Shape.Prism => (new[]{"               cc","             ccc","          bb","       bbb","    aa","  aa"," a"},
                    new Color32(214,138,167,255),new Color32(148,156,204,255),new Color32(124,196,195,255)),
                Shape.Facet => (new[]{"   b","  bcc"," bbcca","  baa","   a"},
                    new Color32(193,132,172,255),new Color32(157,162,205,255),new Color32(132,209,199,255)),
                _ => (new[]{"   a              b","  ab    c        ba ","          b     ca"," aaaa     abbbaaa","    abbbbaa   a","      a        bb","     a          a"},
                    new Color32(110,76,62,255),new Color32(185,117,76,255),new Color32(223,164,103,255))
            };
            int w=0; foreach(var row in rows) w=Mathf.Max(w,row.Length);
            int h=rows.Length;
            var tex=new Texture2D(w,h,TextureFormat.RGBA32,false){filterMode=FilterMode.Point,wrapMode=TextureWrapMode.Clamp};
            var pixels=new Color32[w*h];
            for(int y=0;y<h;y++) for(int x=0;x<rows[y].Length;x++)
                pixels[(h-1-y)*w+x]=rows[y][x] switch { 'a'=>ink,'b'=>edge,'c'=>accent,_=>default };
            tex.SetPixels32(pixels); tex.Apply(false,true);
            var sprite=Sprite.Create(tex,new Rect(0,0,w,h),new Vector2(.5f,.5f),GameConst.PPU,0,SpriteMeshType.FullRect);
            sprite.name="melee-"+shape;
            return sprite;
        }
    }
}


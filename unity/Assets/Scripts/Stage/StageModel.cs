using System;
using System.Collections.Generic;
using LoveSurvival.Core;

namespace LoveSurvival.Stage
{
    /// <summary>
    /// The "theatre" above the choices. Layout (art guide): the CARD is her world — the place illustration with her
    /// standing in it (HerCard: illustrated presets or placeholder parts); the HERO is the player, a pen stick figure
    /// standing outside the frame in front of it (StickHero). The gap in drawing quality is the joke: in his eyes she
    /// is a photo shoot and he is a doodle. Side characters appear as a phone chat inside the card; dating endings
    /// become a couple photo.
    /// Engine-free: Unity calls OnEvent/Tick/Paint with an IMGUI painter; the simulator renders it to SVG.
    ///
    /// Reads game state only (never mutates the session). Reactions come from GameEvents:
    ///   affection deltas → her mood (pout / angry / smile / cheer, hearts or a cracked heart)
    ///   mine / love-language hits → anger mark / sparkles
    ///   rolls → the hero celebrates or sweats
    ///   actions → the hero does the thing (box, book, phone, squats, haircut, drink, nap)
    ///   affection level → how close she stands
    /// </summary>
    public sealed class StageModel
    {
        sealed class Actor
        {
            public string Act = "idle";
            public float ActTime;
            /// <summary>Seconds left; negative = until replaced.</summary>
            public float ActLeft = -1;
            public string NextAct;
            public float NextLeft;
            public Face FaceOverride;
            public float FaceLeft;
            public float X, TargetX;
            public float Alpha = 1f, TargetAlpha = 1f;
            public Pose Pose;
            public bool PoseInit;

            public void Do(string act, float seconds, string next = null, float nextSeconds = 0)
            {
                Act = act; ActTime = 0; ActLeft = seconds; NextAct = next; NextLeft = nextSeconds;
            }

            public void Mood(Face face, float seconds)
            {
                FaceOverride = face; FaceLeft = seconds;
            }
        }

        sealed class Particle
        {
            public string Kind;
            public V2 Pos, Vel;   // stage units: x = fraction of width, y = fraction of height
            public float Life, MaxLife, Size, Rot, Spin;
            public Rgba Color;
        }

        /// <summary>Hero's feet, as a fraction of the stage width (he stands in front of the card's lower-left corner).</summary>
        public const float HeroX = 0.17f;
        /// <summary>Card height as a fraction of the stage; the rest is the hero's ground below the frame.</summary>
        public const float CardFrac = 0.86f;
        /// <summary>Hero height (feet to cap) as a fraction of the stage height.</summary>
        public const float HeroFill = 0.56f;
        const float FigureFill = 0.74f;    // standing figure height as a fraction of the stage height
        const float GroundAt = 0.90f;      // preferred floor line (fraction of stage height)

        readonly GameSession _s;
        readonly ArtAtlas _art;
        readonly Actor _hero = new Actor();
        readonly Actor _her = new Actor();
        readonly List<Particle> _particles = new List<Particle>();
        readonly Random _rand = new Random(12345);

        public float Time { get; private set; }
        string _place;
        string _cardScene;
        string _ending;
        bool _settling;
        bool _sideCard;
        bool _cueFace;   // her face is showing a perspective cue (cleared when she answers)
        string _sideName;
        string _observed;
        bool _observeHint;

        int _pendAff;
        bool _pendMine, _pendLove, _pending;

        string _mgKind, _mgContext;
        float _mgValue, _rep;
        string _heroHair = "basic", _pendingHair;
        float _ambient;

        public StageModel(GameSession session, ArtAtlas art)
        {
            _s = session;
            _art = art ?? throw new ArgumentNullException(nameof(art));
            _hero.X = _hero.TargetX = HeroX;
            _her.Alpha = 0f;   // fades in with the first card
            _her.TargetAlpha = 1f;
        }

        public string Place { get { return _cardScene ?? _place; } }

        // ------------------------------------------------------------------ input

        public void OnEvent(GameEvent e)
        {
            var st = _s.State;
            switch (e.Type)
            {
                case GameEventType.RunStarted:
                    break;
                case GameEventType.WeekStarted:
                    _place = null;
                    if (_ending == null) { _hero.Do("idle", -1); }
                    break;
                case GameEventType.WeekEnding:
                    _settling = true;
                    break;
                case GameEventType.WeekEnded:
                    _settling = false;
                    _pendAff = 0;
                    break;

                case GameEventType.ActionDone:
                    OnAction(e.Id, e.Extra);
                    break;

                case GameEventType.Date:
                    _place = e.Id;
                    _hero.Do("walk", 1.6f);
                    if (e.Extra == "liked") _her.Do("walk", 1.6f, "cheer", 1.3f);
                    else if (e.Extra == "disliked") _her.Do("walk", 1.6f, "lookaway", 1.6f);
                    else _her.Do("walk", 1.6f);
                    if (e.Extra == "liked") Burst("heart", HerHead(), 3, Palette.Heart);
                    break;

                case GameEventType.CardShown:
                {
                    CardDef c;
                    if (!_s.Data.CardMap.TryGetValue(e.Id, out c)) break;
                    _cardScene = string.IsNullOrEmpty(c.Scene) ? null : c.Scene;
                    _sideCard = !(c.Speaker == "her" || c.Speaker == "me");
                    if (_sideCard)
                    {
                        _hero.Do("phone", -1);
                        _her.TargetAlpha = 0f;
                        _sideName = _s.SpeakerName(c.Speaker);
                    }
                    else if (c.Speaker == "her")
                    {
                        _her.Do("talk", 1.8f);
                    }
                    // Perspective cards (기획서 0-3): her expression is the only cue to the day's perspective. It stays
                    // until she answers; several perspectives share a face, so it hints without telling.
                    if (!_sideCard && e.Face != null && e.Face != "neutral")
                    {
                        _her.Mood(FaceCue(e.Face), 999f);
                        _cueFace = true;
                    }
                    _observed = e.Extra;
                    _observeHint = st.Current != null && st.Current.ObserveHint;
                    break;
                }

                case GameEventType.Reply:
                    EndCardScope();
                    break;

                case GameEventType.Roll:
                    switch (e.Roll.Outcome)
                    {
                        case RollOutcome.Crit:
                            _hero.Do("cheer", 1.3f);
                            Burst("sparkle", HeroHead(), 3, Palette.Gold);
                            break;
                        case RollOutcome.Fail:
                            _hero.Mood(new Face { Eyes = Eyes.Wide, Mouth = Mouth.Wavy, Sweat = true }, 1.4f);
                            break;
                        case RollOutcome.CritFail:
                            _hero.Do("slump", 1.8f);
                            _hero.Mood(new Face { Eyes = Eyes.Wide, Mouth = Mouth.Wavy, Sweat = true }, 1.8f);
                            break;
                    }
                    break;

                case GameEventType.StatChanged:
                    if (e.Id == "affection" && !_settling) { _pendAff += e.Delta; _pending = true; }
                    else if (e.Id == "stress" && e.Delta >= 5 && !_settling) Burst("sweat", HeroHead() + new V2(-0.04f, 0), 1, Palette.Sweat);
                    else if (e.Id == "looks" && e.Delta > 0) Burst("sparkle", HeroHead(), 2, Palette.Gold);
                    break;

                case GameEventType.MineHit:
                    _pendMine = true; _pending = true;
                    break;
                case GameEventType.LoveHit:
                    _pendLove = true; _pending = true;
                    break;

                case GameEventType.MinigameRequested:
                    _mgKind = e.Id;
                    _mgContext = e.Extra;
                    _mgValue = 0; _rep = 0;
                    if (_mgKind == "tap") _hero.Do("exercise", -1);
                    else if (_mgKind == "cut") _hero.Do("haircut", -1);
                    else if (_mgKind == "hold")
                    {
                        if (_mgContext == "c08_night_call_hangup") { _hero.Do("phone", -1); _her.Do("phone", -1); }
                        else _hero.Do("carry", -1);
                    }
                    break;

                case GameEventType.MinigameResult:
                {
                    bool ok = e.Extra == "ok";
                    if (_mgKind == "cut")
                    {
                        if (ok && _pendingHair != null) _heroHair = _pendingHair;
                        if (ok) { _hero.Do("cheer", 1.4f); Burst("sparkle", HeroHead(), 4, Palette.Gold); }
                        else { _hero.Do("slump", 2.2f); _hero.Mood(new Face { Eyes = Eyes.Wide, Mouth = Mouth.Wavy, Sweat = true }, 2.2f); }
                    }
                    else if (_mgKind == "tap")
                    {
                        if (e.Score >= 0.6) _hero.Do("cheer", 1.2f);
                        else _hero.Do("slump", 1.2f);
                    }
                    else
                    {
                        if (ok) _hero.Do("cheer", 1.2f); else _hero.Do("slump", 1.4f);
                        if (_her.Act == "phone") _her.Do("idle", -1);
                    }
                    _mgKind = null; _mgContext = null;
                    break;
                }

                case GameEventType.Ending:
                    OnEnding(e.Id);
                    break;
            }
        }

        void OnAction(string id, string option)
        {
            switch (id)
            {
                case "parttime": _hero.Do("box", 2.6f); _hero.Mood(new Face { Eyes = Eyes.Dot, Mouth = Mouth.Grit, Sweat = true }, 2.6f); break;
                case "study": _hero.Do("book", 2.6f); break;
                case "rest": _hero.Do("rest", 2.8f); break;
                case "contact": _hero.Do("text", 2.2f); _her.Do("phone", 2.2f); break;
                case "drink_with_friend": _hero.Do("drink", 2.6f); _her.TargetAlpha = 0.3f; _herAwayLeft = 2.6f; break;
                case "haircut": _pendingHair = option; break;
            }
        }

        float _herAwayLeft;

        static Face FaceCue(string id)
        {
            switch (id)
            {
                case "happy": return Face.Make(Eyes.Happy, Mouth.Smile, 0.4f);
                case "shy": return Face.Make(Eyes.Love, Mouth.Smile, 0.9f);
                case "sad": return Face.Make(Eyes.Sad, Mouth.Flat);
                case "pout": return Face.Make(Eyes.Dot, Mouth.Pout);
                case "cold": return Face.Make(Eyes.Away, Mouth.Flat);
                case "angry": return Face.Make(Eyes.Angry, Mouth.Frown);
                case "surprised": return Face.Make(Eyes.Wide, Mouth.O);
                default: return Face.Make(Eyes.Dot, Mouth.Smile);
            }
        }

        void EndCardScope()
        {
            if (_cueFace)
            {
                _cueFace = false;
                // Still the cue (a reaction such as a love hit would have replaced the long timer): back to her own face.
                if (_her.FaceLeft > 100f) { _her.FaceOverride = null; _her.FaceLeft = 0; }
            }
            if (_sideCard)
            {
                _sideCard = false;
                if (_hero.Act == "phone") _hero.Do("idle", -1);
            }
            _her.TargetAlpha = 1f;
            _observed = null;
            _observeHint = false;
        }

        void OnEnding(string id)
        {
            _ending = id;
            _cardScene = _cardScene ?? _place;
            _her.TargetAlpha = 1f;
            switch (id)
            {
                case "dating_start":
                case "dating_perfect":
                    _hero.Do("cheer", -1);
                    _hero.Mood(Face.Make(Eyes.Happy, Mouth.BigSmile, 0.6f), 999); // a leftover card mood must not override the win
                    _her.Do("photo", -1);
                    Burst("heart", (HeroHead() + HerHead()) * 0.5f, id == "dating_perfect" ? 8 : 5, Palette.Heart);
                    break;
                case "maybe_later":
                    _hero.Do("idle", -1);
                    _hero.Mood(new Face { Eyes = Eyes.Wide, Mouth = Mouth.Wavy, Sweat = true }, 999);
                    _her.Do("lookaway", -1);
                    break;
                case "friend_zone":
                    _hero.Do("slump", -1);
                    _hero.Mood(new Face { Eyes = Eyes.Sad, Mouth = Mouth.Frown, Tear = true }, 999);
                    _her.Do("wave", -1);
                    break;
                case "ghosted":
                    _hero.Do("slump", -1);
                    _hero.Mood(new Face { Eyes = Eyes.Sad, Mouth = Mouth.Frown, Tear = true }, 999);
                    _her.TargetAlpha = 0f;
                    break;
                case "burnout":
                    _hero.Do("burnout", -1);
                    _her.Do("idle", -1);
                    _her.Mood(new Face { Eyes = Eyes.Sad, Mouth = Mouth.O, Sweat = true }, 999);
                    break;
                case "broke":
                    _hero.Do("pockets", -1);
                    _hero.Mood(new Face { Eyes = Eyes.Sad, Mouth = Mouth.Frown, Tear = true }, 999);
                    _her.Do("lookaway", -1);
                    break;
            }
        }

        // ------------------------------------------------------------------ minigame hooks (view → stage)

        /// <summary>Exercise tap: one squat rep.</summary>
        public void MinigameTap() { _rep = 1f; }

        /// <summary>Hold gauge 0..1 (bags strain / sleepy call).</summary>
        public void MinigameHold(float value) { _mgValue = Draw.Clamp01(value); }

        /// <summary>One haircut snip; accuracy 0..1.</summary>
        public void MinigameSnip(float accuracy)
        {
            var head = HeroHead();
            var col = HeroLook().HairColor;
            int n = accuracy > 0.7f ? 2 : 4;
            for (int i = 0; i < n; i++)
            {
                _particles.Add(new Particle
                {
                    Kind = "tuft", Pos = head + new V2(Rnd(-0.05f, 0.05f), Rnd(-0.08f, 0.02f)), Vel = new V2(Rnd(-0.05f, 0.05f), 0.25f),
                    Life = 1.2f, MaxLife = 1.2f, Size = Rnd(0.5f, 1f), Rot = Rnd(0, 180), Spin = Rnd(-200, 200), Color = col,
                });
            }
        }

        // ------------------------------------------------------------------ update

        public void Tick(float dt)
        {
            Time += dt;
            if (_pending) React();

            Advance(_hero, dt);
            Advance(_her, dt);

            if (_herAwayLeft > 0)
            {
                _herAwayLeft -= dt;
                if (_herAwayLeft <= 0 && !_sideCard) _her.TargetAlpha = 1f;
            }

            _her.Alpha += (_her.TargetAlpha - _her.Alpha) * Math.Min(1f, dt * 4f);
            _hero.Alpha += (_hero.TargetAlpha - _hero.Alpha) * Math.Min(1f, dt * 4f);

            _rep = Math.Max(0f, _rep - dt * 2.6f);

            // Ambient life
            _ambient += dt;
            if (_ambient > 1.6f)
            {
                _ambient = 0;
                int aff = _s.State.Stat("affection");
                if (aff >= 75 && _her.Alpha > 0.8f && _rand.NextDouble() < 0.45) Burst("heart", HerHead(), 1, Palette.Heart);
                if (_s.State.Stat("stress") >= 70 && _rand.NextDouble() < 0.5) Burst("sweat", HeroHead() + new V2(-0.04f, 0), 1, Palette.Sweat);
                if (_hero.Act == "rest" || _hero.Act == "burnout") Burst("zzz", HeroHead(), 1, Rgba.Hex("#7C8AA5"));
                if (_ending == "dating_start" || _ending == "dating_perfect") Burst("heart", (HeroHead() + HerHead()) * 0.5f, 1, Palette.Heart);
            }

            for (int i = _particles.Count - 1; i >= 0; i--)
            {
                var p = _particles[i];
                p.Life -= dt;
                if (p.Life <= 0) { _particles.RemoveAt(i); continue; }
                p.Pos += p.Vel * dt;
                p.Rot += p.Spin * dt;
                if (p.Kind == "tuft" || p.Kind == "sweat") p.Vel = p.Vel + new V2(0, 0.6f * dt);
            }
        }

        void Advance(Actor a, float dt)
        {
            a.ActTime += dt;
            if (a.ActLeft > 0)
            {
                a.ActLeft -= dt;
                if (a.ActLeft <= 0)
                {
                    if (a.NextAct != null) { a.Do(a.NextAct, a.NextLeft); }
                    else a.Do(IdleFor(a), -1);
                }
            }
            if (a.FaceLeft > 0)
            {
                a.FaceLeft -= dt;
                if (a.FaceLeft <= 0) a.FaceOverride = null;
            }
        }

        string IdleFor(Actor a)
        {
            return "idle";
        }

        void React()
        {
            _pending = false;
            int d = _pendAff;
            _pendAff = 0;
            bool mine = _pendMine, love = _pendLove;
            _pendMine = _pendLove = false;
            if (_ending != null)
            {
                // The ending owns the actors; late deltas from the last card only add particles.
                if (d >= 2 || love) Burst("heart", HerHead(), 2, Palette.Heart);
                return;
            }

            if (mine)
            {
                _her.Do("angry", 2.2f);
                Burst("bang", HerHead() + new V2(0.05f, -0.12f), 1, Palette.Anger);
                if (d <= -4) Burst("crack", HerHead() + new V2(0, -0.2f), 1, Palette.Heart);
                _hero.Mood(new Face { Eyes = Eyes.Wide, Mouth = Mouth.Wavy, Sweat = true }, 2.0f);
                return;
            }
            if (love)
            {
                _her.Do("cheer", 1.5f);
                _her.Mood(Face.Make(Eyes.Love, Mouth.BigSmile, 1f), 2.0f);
                Burst("heart", HerHead(), 3, Palette.Heart);
                Burst("sparkle", HerHead(), 2, Palette.Gold);
                return;
            }
            if (d >= 6)
            {
                _her.Do("cheer", 1.4f);
                _her.Mood(Face.Make(Eyes.Happy, Mouth.BigSmile, 0.9f), 1.8f);
                Burst("heart", HerHead(), 4, Palette.Heart);
                _hero.Mood(Face.Make(Eyes.Happy, Mouth.BigSmile, 0.6f), 1.6f);
            }
            else if (d >= 2)
            {
                _her.Mood(Face.Make(Eyes.Happy, Mouth.Smile, 0.7f), 1.6f);
                Burst("heart", HerHead(), 1, Palette.Heart);
            }
            else if (d <= -6)
            {
                _her.Do("angry", 2.0f);
                _her.Mood(new Face { Eyes = Eyes.Angry, Mouth = Mouth.Frown, Anger = true }, 2.0f);
                Burst("crack", HerHead() + new V2(0, -0.2f), 1, Palette.Heart);
                _hero.Mood(new Face { Eyes = Eyes.Wide, Mouth = Mouth.Wavy, Sweat = true }, 1.8f);
            }
            else if (d <= -2)
            {
                _her.Do("pout", 1.6f);
            }
        }

        // ------------------------------------------------------------------ layout helpers (stage units: fractions of the stage rect)

        float _lastScale, _lastW = 0, _lastH = 0;
        // Last painted head centers, as stage fractions (particles spawn there).
        V2? _heroHeadAt, _herHeadAt;

        V2 HeroHead() { return _heroHeadAt ?? new V2(HeroX, 0.62f); }
        V2 HerHead() { return _herHeadAt ?? new V2(0.60f, 0.25f); }

        float Rnd(float a, float b) { return a + (float)_rand.NextDouble() * (b - a); }

        void Burst(string kind, V2 at, int n, Rgba color)
        {
            for (int i = 0; i < n; i++)
            {
                var p = new Particle { Kind = kind, Pos = at + new V2(Rnd(-0.03f, 0.03f), Rnd(-0.02f, 0.02f)), Color = color, Size = 1f };
                switch (kind)
                {
                    case "heart": p.Pos = at + new V2(Rnd(-0.07f, 0.07f), -0.13f + Rnd(-0.02f, 0.02f)); p.Vel = new V2(Rnd(-0.05f, 0.05f), Rnd(-0.32f, -0.2f)); p.Life = p.MaxLife = Rnd(1.2f, 1.8f); p.Size = Rnd(0.8f, 1.2f); break;
                    case "sparkle": p.Pos = at + new V2(Rnd(-0.07f, 0.07f), Rnd(-0.1f, 0.05f)); p.Life = p.MaxLife = Rnd(0.6f, 1.0f); break;
                    case "sweat": p.Vel = new V2(Rnd(-0.08f, -0.02f), -0.1f); p.Life = p.MaxLife = 0.9f; break;
                    case "zzz": p.Pos = at + new V2(0.03f, -0.1f); p.Vel = new V2(0.04f, -0.12f); p.Life = p.MaxLife = 2.2f; break;
                    case "bang": p.Life = p.MaxLife = 1.2f; break;
                    case "crack": p.Life = p.MaxLife = 1.4f; break;
                    default: p.Life = p.MaxLife = 1f; break;
                }
                _particles.Add(p);
            }
        }

        // ------------------------------------------------------------------ looks & poses

        FigureLook HeroLook()
        {
            var st = _s.State;
            bool failed = st.Flags.Contains("hair_failed");
            string hair = failed ? "disaster" : _heroHair;
            bool cap = _hero.Act != "haircut" && !(failed && !st.Flags.Contains("cap_on"));
            float build = Draw.Clamp01((st.Stat("looks") - 35) / 45f);
            return new FigureLook { Her = false, Hair = hair, Cap = cap, Build = build, HairColor = _art.HairColor("hero") };
        }

        FigureLook HerLook()
        {
            var her = _s.State.Her;
            string L(string k, string d) { string v; return her != null && her.Look.TryGetValue(k, out v) ? v : d; }
            return new FigureLook
            {
                Her = true,
                Preset = L("preset", null),
                Hair = L("hair", "long_straight"),
                HairColor = _art.HairColor(L("hairColor", "black")),
                Style = L("style", "casual"),
                Accessory = L("accessory", "none"),
                Changed = _observed,
                Hint = _observeHint,
            };
        }

        Face HeroBaseFace()
        {
            var st = _s.State;
            if (st.Stat("stress") >= 70) return new Face { Eyes = Eyes.Dot, Mouth = Mouth.Wavy, Sweat = true };
            if (st.Stat("stamina") <= 25) return Face.Make(Eyes.Half, Mouth.Flat);
            return Face.Make(Eyes.Dot, Mouth.Smile);
        }

        Face HerBaseFace()
        {
            int aff = _s.State.Stat("affection");
            if (aff < 25) return Face.Make(Eyes.Dot, Mouth.Flat);
            if (aff < 50) return Face.Make(Eyes.Dot, Mouth.Smile);
            if (aff < 75) return Face.Make(Eyes.Dot, Mouth.Smile, 0.35f);
            return Face.Make(Eyes.Happy, Mouth.Smile, 0.75f);
        }

        void HeroPose(out Pose pose, out Prop prop, ref Face face)
        {
            float t = Time;
            prop = Prop.None;
            switch (_hero.Act)
            {
                case "cheer": pose = Poses.Cheer(_hero.ActTime); face = Face.Make(Eyes.Happy, Mouth.BigSmile, 0.4f); break;
                case "slump": pose = Poses.Slump(t); if (_hero.FaceOverride == null) face = new Face { Eyes = Eyes.Half, Mouth = Mouth.Frown }; break;
                case "phone": pose = Poses.Phone(t); prop = Prop.Phone; face = Face.Make(Eyes.Dot, _sideCard ? Mouth.Flat : Mouth.Talk); break;
                case "text": pose = Poses.HoldFront(t); prop = Prop.PhoneText; face = Face.Make(Eyes.Dot, Mouth.Smile); break;
                case "book": pose = Poses.HoldFront(t); prop = Prop.Book; face = Face.Make(Eyes.Half, Mouth.Flat); break;
                case "box": pose = Poses.BoxCarry(t); prop = Prop.Box; break;
                case "rest": pose = Poses.LieDown(t); face = Face.Make(Eyes.Closed, Mouth.O); break;
                case "burnout": pose = Poses.LieDown(t); face = Face.Make(Eyes.Dizzy, Mouth.Wavy); break;
                case "drink": pose = Poses.Toast(t); prop = Prop.Glass; face = Face.Make(Eyes.Happy, Mouth.BigSmile, 0.9f); break;
                case "walk": pose = Poses.Walk(t); break;
                case "exercise":
                    pose = Poses.Squat(Draw.Smooth(_rep));
                    face = _rep > 0.3f ? new Face { Eyes = Eyes.Closed, Mouth = Mouth.Grit, Sweat = true } : Face.Make(Eyes.Dot, Mouth.Grit);
                    break;
                case "haircut": pose = Poses.Idle(t, 0); face = Face.Make(Eyes.Closed, Mouth.Wavy); break;
                case "carry":
                    pose = Poses.Carry(t, _mgValue); prop = Prop.Bags;
                    face = _mgValue > 0.65f ? new Face { Eyes = Eyes.Closed, Mouth = Mouth.Grit, Sweat = true } : Face.Make(Eyes.Dot, Mouth.Smile);
                    break;
                case "holdhands": pose = Poses.Reach(t, +1); face = Face.Make(Eyes.Happy, Mouth.BigSmile, 0.9f); break;
                case "pockets": pose = Poses.Pockets(t); prop = Prop.Pockets; break;
                default:
                    pose = Poses.Idle(t, 0);
                    if (_s.State.Stat("stamina") <= 25) pose = Pose.Lerp(pose, Poses.Slump(t), 0.5f);
                    break;
            }
        }

        void HerPose(out Pose pose, out Prop prop, ref Face face)
        {
            float t = Time;
            prop = Prop.None;
            switch (_her.Act)
            {
                case "talk": pose = Poses.Idle(t, 1.3f); face = Face.Make(Eyes.Dot, Mouth.Talk, face.Blush); break;
                case "cheer": pose = Poses.Cheer(_her.ActTime); face = Face.Make(Eyes.Happy, Mouth.BigSmile, 0.8f); break;
                case "pout": pose = Poses.HandsOnHips(t); face = Face.Make(Eyes.Away, Mouth.Pout); break;
                case "angry": pose = Poses.HandsOnHips(t); face = new Face { Eyes = Eyes.Angry, Mouth = Mouth.Frown, Anger = true }; break;
                case "wave": pose = Poses.Wave(t, false); face = Face.Make(Eyes.Happy, Mouth.Smile); break;
                case "walk": pose = Poses.Walk(t + 0.5f); break;
                case "lookaway": pose = Poses.Idle(t, 1.3f); face = Face.Make(Eyes.Away, Mouth.Flat); break;
                case "phone": pose = Poses.Phone(t); prop = Prop.Phone; face = Face.Make(Eyes.Dot, Mouth.Talk, face.Blush); break;
                case "holdhands": pose = Poses.Reach(t, -1); face = Face.Make(Eyes.Happy, Mouth.BigSmile, 1f); break;
                default: pose = Poses.Idle(t, 1.3f); break;
            }
        }

        // ------------------------------------------------------------------ draw

        /// <summary>
        /// Paints the stage into (x, y, w, h): the card (top <see cref="CardFrac"/>), then <paramref name="frame"/> (the view
        /// draws the card's frame over its edges), then the hero in front of the frame and the particles.
        /// </summary>
        public void Paint(IPainter p, float x, float y, float w, float h, Action<RectF> frame = null)
        {
            _lastW = w; _lastH = h;
            var card = new RectF(x, y, w, h * CardFrac);
            float scale = h * HeroFill / Rig.StandingHeight;
            _lastScale = scale;

            // ---- the card: place + her (or a phone / the couple photo)
            Background(p, card);
            var st = _s.State;
            var herLook = HerLook();
            if (st.Her != null)
            {
                if (_her.Act == "photo")
                {
                    string expr = _ending == "dating_perfect" ? "shy" : "happy";
                    HerCard.CouplePhoto(p, _art, card, herLook, expr, _ending == "dating_perfect" ? "D+1 ♥ 완벽한 고백" : "D+1 ♥", Time, _art.Line);
                    _herHeadAt = Frac(new V2(card.X + card.W * 0.6f, card.Y + card.H * 0.3f), x, y, w, h);
                }
                else if (_ending == "ghosted")
                {
                    HerCard.PhoneChat(p, card, st.Her.Name, true, Time, _art.Line);
                }
                else
                {
                    if (_her.Alpha > 0.02f)
                    {
                        var herFace = HerBaseFace();
                        Pose unused; Prop uprop;
                        HerPose(out unused, out uprop, ref herFace);
                        if (_her.FaceOverride != null) herFace = _her.FaceOverride.Clone();
                        float close = Draw.Clamp01(st.Stat("affection") / 100f);
                        var head = HerCard.Paint(p, _art, card, herLook, herFace, _her.Act, Time + 0.7f, _her.Alpha, close);
                        _herHeadAt = Frac(head, x, y, w, h);
                    }
                    if (_sideCard) HerCard.PhoneChat(p, card, _sideName ?? "", false, Time, _art.Line);
                }
            }
            if (frame != null) frame(card);

            // ---- the hero, in front of the frame
            var heroFace = HeroBaseFace();
            Pose hp; Prop hprop;
            HeroPose(out hp, out hprop, ref heroFace);
            if (_hero.FaceOverride != null) heroFace = _hero.FaceOverride.Clone();
            var heroLook = HeroLook();
            var hj = Rig.Solve(Smooth(_hero, hp), heroLook.Build);
            var heroOrigin = new V2(x + HeroX * w, y + h * 0.985f);
            // Lying down (rest, burnout) the body extends sideways from the feet: keep the whole figure on screen.
            float minX = Math.Min(Math.Min(Math.Min(hj.FootL.X, hj.FootR.X), Math.Min(hj.HandL.X, hj.HandR.X)), hj.Head.X - hj.HeadR * 1.6f);
            float left = heroOrigin.X + minX * scale;
            if (left < x + w * 0.03f) heroOrigin = new V2(heroOrigin.X + (x + w * 0.03f - left), heroOrigin.Y);
            StickHero.Paint(p, _art, hj, heroOrigin, scale, +1, heroLook, heroFace, hprop, Time, _hero.Alpha);
            _heroHeadAt = Frac(heroOrigin + new V2(hj.Head.X * scale, -hj.Head.Y * scale), x, y, w, h);
            if (_hero.Act == "haircut")
            {
                var at = heroOrigin + new V2((hj.Head.X + hj.HeadR * 1.3f) * scale, -(hj.Head.Y + hj.HeadR * 0.6f) * scale);
                var sc = _art.Get("prop_scissors");
                float k = scale / _art.Ppu;
                if (sc != null) p.Image(sc, at, k, k, -20f + 14f * (float)Math.Sin(Time * 9f), Rgba.White);
            }

            Particles(p, x, y, w, h, scale);
        }

        static V2 Frac(V2 screen, float x, float y, float w, float h)
        {
            return new V2((screen.X - x) / w, (screen.Y - y) / h);
        }

        /// <summary>Cover-fits the place illustration into the card (anchored low: floors and tables stay in view).</summary>
        void Background(IPainter p, RectF card)
        {
            var bg = _art.Find("bg_" + (Place ?? "default")) ?? _art.Get("bg_default");
            if (bg == null)
            {
                p.Box(new V2(card.X + card.W / 2, card.Y + card.H / 2), card.W, card.H, 0, 0, Rgba.Hex("#F6F1E7"));
                return;
            }
            float s = Math.Max(card.W / bg.W, card.H / bg.H);
            float vw = card.W / s, vh = card.H / s;
            float left = (bg.W - vw) * 0.5f;
            float top = (bg.H - vh) * 0.85f;
            p.ImageRect(bg, card.X, card.Y, card.W, card.H, left / bg.W, top / bg.H, (left + vw) / bg.W, (top + vh) / bg.H, Rgba.White);
        }

        static Pose Smooth(Actor a, Pose target)
        {
            if (!a.PoseInit) { a.Pose = target; a.PoseInit = true; return target; }
            a.Pose = Pose.Lerp(a.Pose, target, 0.35f);
            return a.Pose;
        }

        void Particles(IPainter p, float x, float y, float w, float h, float scale)
        {
            float k = scale / _art.Ppu;
            foreach (var q in _particles)
            {
                float life = Draw.Clamp01(q.Life / q.MaxLife);
                // Stay inside the stage band: fade out toward the top edge, cull outside.
                if (q.Pos.Y < 0.03f || q.Pos.Y > 0.99f || q.Pos.X < 0.01f || q.Pos.X > 0.99f) continue;
                float edge = Draw.Clamp01((q.Pos.Y - 0.03f) / 0.12f);
                var pos = new V2(x + q.Pos.X * w, y + q.Pos.Y * h);
                float fade = Math.Min(1f, life * 2f) * edge;
                string id = null;
                float size = q.Size, rot = 0;
                switch (q.Kind)
                {
                    case "heart": id = "fx_heart"; rot = (float)Math.Sin(q.Life * 6f) * 10f; break;
                    case "crack": id = "fx_heart_crack"; size *= 1.3f; fade = Math.Min(1f, life * 1.5f) * edge; break;
                    case "sparkle": id = "fx_sparkle"; size *= 0.6f + 0.6f * (float)Math.Sin(life * Math.PI); fade = life * edge; break;
                    case "sweat": id = "fx_sweat"; size *= 0.8f; fade = life * edge; break;
                    case "zzz": id = "fx_zzz"; size *= 1.4f - life * 0.6f; fade = life * edge; break;
                    case "bang": id = "fx_bang"; size *= 1.2f - 0.2f * life; break;
                    case "tuft":
                    {
                        var d = V2.Polar(q.Rot, scale * 0.045f * q.Size);
                        p.Line(pos - d, pos + d, scale * 0.028f, q.Color.Fade(life));
                        continue;
                    }
                }
                var s = _art.Get(id);
                if (s != null) p.Image(s, pos, k * size, k * size, rot, Rgba.White.Fade(fade));
            }
        }
    }
}

using System;
using System.Collections.Generic;
using LoveSurvival.Core;

namespace LoveSurvival.Stage
{
    /// <summary>
    /// The "theatre" above the cards: the hero, her, the place, and their reactions to what the rules decide.
    /// Engine-free: Unity calls OnEvent/Tick/Draw with an IMGUI painter; the simulator renders it to SVG.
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

        public const float HeroX = 0.30f;
        public const float HerFarX = 0.86f;
        public const float HerNearX = 0.56f;
        const float FigureUnits = 1.95f;   // head top to feet incl. hair/cap
        const float FigureFill = 0.74f;    // of stage height

        readonly GameSession _s;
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
        string _observed;
        bool _observeHint;

        int _pendAff;
        bool _pendMine, _pendLove, _pending;

        string _mgKind, _mgContext;
        float _mgValue, _rep;
        string _heroHair = "basic", _pendingHair;
        float _ambient;

        public StageModel(GameSession session)
        {
            _s = session;
            _hero.X = _hero.TargetX = HeroX;
            _her.X = 1.15f; // walks in
            _her.TargetX = HerTargetX();
            _her.Do("walk", 1.4f);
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
                        _her.TargetAlpha = 0.3f;
                    }
                    else if (c.Speaker == "her")
                    {
                        _her.Do("talk", 1.8f);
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

        void EndCardScope()
        {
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
                    _hero.Do("holdhands", -1);
                    _her.Do("holdhands", -1);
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

            _her.TargetX = _her.Act == "holdhands" ? HeroX + HoldHandsGap() : HerTargetX();
            _her.X += (_her.TargetX - _her.X) * Math.Min(1f, dt * 2.2f);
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
                _her.Mood(Face.Make(Eyes.Happy, Mouth.BigSmile, 1f), 2.0f);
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

        float HerTargetX()
        {
            float aff = _s.State != null ? _s.State.Stat("affection") : 30;
            return Draw.Lerp(HerFarX, HerNearX, Draw.Clamp01(aff / 100f));
        }

        float HoldHandsGap()
        {
            // Two reaching arms (≈0.48 units each) at the current scale, expressed as a fraction of the stage width.
            return _lastScale > 0 && _lastW > 0 ? 0.95f * _lastScale / _lastW : 0.2f;
        }

        float _lastScale, _lastW = 0, _lastH = 0;

        V2 HeroHead()
        {
            // Lying down puts the head near the floor, to the right of the hip.
            if (_hero.Act == "rest" || _hero.Act == "burnout") return new V2(_hero.X + 0.12f, 0.66f);
            return new V2(_hero.X, 0.22f);
        }
        V2 HerHead() { return new V2(_her.X, 0.22f); }

        float Rnd(float a, float b) { return a + (float)_rand.NextDouble() * (b - a); }

        void Burst(string kind, V2 at, int n, Rgba color)
        {
            for (int i = 0; i < n; i++)
            {
                var p = new Particle { Kind = kind, Pos = at + new V2(Rnd(-0.03f, 0.03f), Rnd(-0.02f, 0.02f)), Color = color, Size = 1f };
                switch (kind)
                {
                    case "heart": p.Vel = new V2(Rnd(-0.05f, 0.05f), Rnd(-0.32f, -0.2f)); p.Life = p.MaxLife = Rnd(1.2f, 1.8f); p.Size = Rnd(0.8f, 1.2f); break;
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
            return new FigureLook { Her = false, Hair = hair, Cap = cap, Build = build, HairColor = Palette.HeroHair };
        }

        FigureLook HerLook()
        {
            var her = _s.State.Her;
            string L(string k, string d) { string v; return her != null && her.Look.TryGetValue(k, out v) ? v : d; }
            return new FigureLook
            {
                Her = true,
                Hair = L("hair", "long_straight"),
                HairColor = Palette.HairColor(L("hairColor", "black")),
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
                case "pout": pose = Poses.HandsOnHips(t); face = Face.Make(Eyes.Dot, Mouth.Frown); break;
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

        public void Paint(IPainter p, float x, float y, float w, float h)
        {
            _lastW = w; _lastH = h;
            float scale = h * FigureFill / FigureUnits;
            _lastScale = scale;
            float groundY = y + h * 0.90f;

            Background(p, x, y, w, h, groundY);

            // Hero
            var heroFace = HeroBaseFace();
            Pose hp; Prop hprop;
            HeroPose(out hp, out hprop, ref heroFace);
            if (_hero.FaceOverride != null) heroFace = _hero.FaceOverride.Clone();
            var hj = Rig.Solve(Smooth(_hero, hp), HeroLook().Build);
            var heroLook = HeroLook();
            var heroOrigin = new V2(x + _hero.X * w, groundY);
            FigurePainter.Paint(p, hj, heroOrigin, scale, +1, heroLook, heroFace, hprop, Time, _hero.Alpha);
            if (_hero.Act == "haircut") Scissors(p, heroOrigin + new V2((hj.Head.X + hj.HeadR * 1.3f) * scale, -(hj.Head.Y + hj.HeadR * 0.6f) * scale), scale);

            // Her
            if (_her.Alpha > 0.02f && _s.State.Her != null)
            {
                var herFace = HerBaseFace();
                Pose sp; Prop sprop;
                HerPose(out sp, out sprop, ref herFace);
                if (_her.FaceOverride != null) herFace = _her.FaceOverride.Clone();
                var sj = Rig.Solve(Smooth(_her, sp), 0.15f);
                FigurePainter.Paint(p, sj, new V2(x + _her.X * w, groundY), scale, -1, HerLook(), herFace, sprop, Time + 0.7f, _her.Alpha);
            }

            Particles(p, x, y, w, h, scale);
        }

        static Pose Smooth(Actor a, Pose target)
        {
            if (!a.PoseInit) { a.Pose = target; a.PoseInit = true; return target; }
            a.Pose = Pose.Lerp(a.Pose, target, 0.35f);
            return a.Pose;
        }

        void Background(IPainter p, float x, float y, float w, float h, float groundY)
        {
            string place = Place;
            Rgba wall, floor;
            switch (place)
            {
                case "cafe": wall = Rgba.Hex("#EFDCC5"); floor = Rgba.Hex("#D9BFA0"); break;
                case "restaurant": wall = Rgba.Hex("#F3D5BE"); floor = Rgba.Hex("#D8AE8E"); break;
                case "movie": wall = Rgba.Hex("#8C82A8"); floor = Rgba.Hex("#6E6589"); break;
                case "hangang": wall = Rgba.Hex("#C9DAF2"); floor = Rgba.Hex("#A9C08C"); break;
                default: wall = Rgba.Hex("#F6F1E7"); floor = Rgba.Hex("#E7DCCB"); break;
            }
            float r = Math.Min(w, h) * 0.06f;
            p.Box(new V2(x + w / 2, y + h / 2), w, h, r, 0, wall);
            float fh = y + h - groundY;
            p.Box(new V2(x + w / 2, groundY + fh / 2), w, fh, r * 0.6f, 0, floor);
            var line = Palette.Line.WithAlpha(0.25f);

            switch (place)
            {
                case "cafe":
                    // Window + table with two cups
                    p.Box(new V2(x + w * 0.16f, y + h * 0.26f), w * 0.18f, h * 0.28f, r * 0.4f, 0, Rgba.Hex("#FFF8EC"));
                    p.Line(new V2(x + w * 0.16f, y + h * 0.13f), new V2(x + w * 0.16f, y + h * 0.39f), 2, line);
                    Table(p, x + w * 0.5f * (_hero.X + _her.X), groundY, h);
                    break;
                case "restaurant":
                {
                    float cx = x + w * 0.5f * (_hero.X + _her.X);
                    p.Line(new V2(cx, y), new V2(cx, y + h * 0.16f), 2, line);
                    p.Box(new V2(cx, y + h * 0.19f), w * 0.09f, h * 0.07f, h * 0.035f, 0, Rgba.Hex("#F2C14E"));
                    Table(p, cx, groundY, h);
                    break;
                }
                case "movie":
                    p.Box(new V2(x + w * 0.5f, y + h * 0.2f), w * 0.7f, h * 0.24f, r * 0.3f, 0, Rgba.Hex("#EEEAF8"));
                    for (int i = 0; i < 7; i++)
                        p.Box(new V2(x + w * (0.08f + i * 0.14f), groundY - h * 0.05f), w * 0.11f, h * 0.12f, r * 0.5f, 0, Rgba.Hex("#5A5274"));
                    break;
                case "hangang":
                    p.Circle(new V2(x + w * 0.85f, y + h * 0.16f), h * 0.06f, Rgba.Hex("#FFF6D6"));
                    p.Box(new V2(x + w / 2, groundY - h * 0.16f), w, h * 0.12f, 0, 0, Rgba.Hex("#8CB2DE"));
                    // Far bridge
                    var bridge = Rgba.Hex("#7D8FB0");
                    p.Line(new V2(x, groundY - h * 0.30f), new V2(x + w, groundY - h * 0.30f), 3, bridge);
                    for (int i = 1; i < 6; i++)
                        p.Line(new V2(x + w * i / 6f, groundY - h * 0.30f), new V2(x + w * i / 6f, groundY - h * 0.22f), 3, bridge);
                    break;
            }
            p.Line(new V2(x + r, groundY), new V2(x + w - r, groundY), 2, line);
        }

        void Table(IPainter p, float cx, float groundY, float h)
        {
            var ink = Palette.Line.WithAlpha(0.7f);
            float top = groundY - h * 0.30f;
            p.Line(new V2(cx, top), new V2(cx, groundY), 3, ink);
            p.Box(new V2(cx, top), h * 0.34f, h * 0.035f, h * 0.017f, 0, Rgba.Hex("#8A6448"));
            p.Box(new V2(cx - h * 0.08f, top - h * 0.04f), h * 0.05f, h * 0.06f, h * 0.012f, 0, Palette.Paper);
            p.Box(new V2(cx + h * 0.08f, top - h * 0.04f), h * 0.05f, h * 0.06f, h * 0.012f, 0, Palette.Paper);
        }

        void Scissors(IPainter p, V2 c, float scale)
        {
            float open = 14f + 14f * (float)Math.Abs(Math.Sin(Time * 9f));
            var blade = Rgba.Hex("#9AA3AD");
            var handle = Rgba.Hex("#E5483B");
            float L = scale * 0.22f;
            for (int s = -1; s <= 1; s += 2)
            {
                var dir = V2.Polar(200f + s * open, 1f);
                p.Line(c, c + dir * L, scale * 0.03f, blade);
                p.Ring(c - dir * (L * 0.35f), scale * 0.045f, scale * 0.018f, handle);
            }
        }

        void Particles(IPainter p, float x, float y, float w, float h, float scale)
        {
            foreach (var q in _particles)
            {
                float k = Draw.Clamp01(q.Life / q.MaxLife);
                var pos = new V2(x + q.Pos.X * w, y + q.Pos.Y * h);
                float s = scale * 0.07f * q.Size;
                switch (q.Kind)
                {
                    case "heart": Draw.Heart(p, pos, s, q.Color.Fade(Math.Min(1f, k * 2f))); break;
                    case "crack":
                        Draw.CrackedHeart(p, pos, s * 1.5f, q.Color.Fade(Math.Min(1f, k * 1.5f)), Palette.Line.Fade(Math.Min(1f, k * 1.5f)));
                        break;
                    case "sparkle": Draw.Sparkle(p, pos, s * (0.6f + 0.6f * (float)Math.Sin(k * Math.PI)), q.Color.Fade(k)); break;
                    case "sweat": Draw.Drop(p, pos, s * 0.55f, q.Color.Fade(k)); break;
                    case "zzz": p.Text(pos, "z", scale * 0.16f * (1.4f - k * 0.6f), q.Color.Fade(k)); break;
                    case "bang": p.Text(pos, "!", scale * 0.32f * (1.2f - 0.2f * k), q.Color.Fade(Math.Min(1f, k * 2f))); break;
                    case "tuft":
                    {
                        var d = V2.Polar(q.Rot, s * 0.9f);
                        p.Line(pos - d, pos + d, scale * 0.025f, q.Color.Fade(k));
                        break;
                    }
                }
            }
        }
    }
}

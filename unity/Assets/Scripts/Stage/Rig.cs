using System;

namespace LoveSurvival.Stage
{
    /// <summary>
    /// Frontal pose. Limb angles are degrees from "hanging straight down", positive = outward
    /// (away from the body's center line); the forearm/shin angle is relative to the upper limb.
    /// Distances are rig units (an SD figure is ~1.5 units tall including hair; art is 300 px per unit).
    /// </summary>
    public struct Pose
    {
        public float ArmLU, ArmLF, ArmRU, ArmRF;
        public float LegLT, LegLS, LegRT, LegRS;
        /// <summary>Whole-torso tilt, degrees, positive = toward the figure's right (screen right).</summary>
        public float Lean;
        public float HeadTilt;
        /// <summary>Head and shoulders sink (slump), units.</summary>
        public float Slump;
        /// <summary>Lift off the ground, units.</summary>
        public float Jump;
        /// <summary>Whole body rotation around the hip, degrees (90 = lying down).</summary>
        public float Rotate;

        public static Pose Lerp(Pose a, Pose b, float t)
        {
            return new Pose
            {
                ArmLU = Draw.Lerp(a.ArmLU, b.ArmLU, t), ArmLF = Draw.Lerp(a.ArmLF, b.ArmLF, t),
                ArmRU = Draw.Lerp(a.ArmRU, b.ArmRU, t), ArmRF = Draw.Lerp(a.ArmRF, b.ArmRF, t),
                LegLT = Draw.Lerp(a.LegLT, b.LegLT, t), LegLS = Draw.Lerp(a.LegLS, b.LegLS, t),
                LegRT = Draw.Lerp(a.LegRT, b.LegRT, t), LegRS = Draw.Lerp(a.LegRS, b.LegRS, t),
                Lean = Draw.Lerp(a.Lean, b.Lean, t), HeadTilt = Draw.Lerp(a.HeadTilt, b.HeadTilt, t),
                Slump = Draw.Lerp(a.Slump, b.Slump, t), Jump = Draw.Lerp(a.Jump, b.Jump, t),
                Rotate = Draw.Lerp(a.Rotate, b.Rotate, t),
            };
        }
    }

    /// <summary>Joint positions in figure space (y UP, feet on y = 0 after grounding).</summary>
    public struct Joints
    {
        public V2 Hip, HipL, HipR, KneeL, KneeR, FootL, FootR;
        public V2 Neck, ShoulderL, ShoulderR, ElbowL, ElbowR, HandL, HandR;
        public V2 Head;
        public float HeadR;
        /// <summary>Total rotation applied to the head (lean + tilt + body rotation), degrees.</summary>
        public float HeadAngle;
    }

    /// <summary>
    /// SD (super-deformed) proportions, about 2.3 heads tall, matching the sprite canvases in tools/art/build_art.py:
    /// torso sprite hip→neck = 108 px, head radius ≈ 100 px, at 300 px per unit.
    /// </summary>
    public static class Rig
    {
        public const float Torso = 0.36f;
        public const float NeckLen = 0.30f;      // neck joint → head center
        public const float UpperArm = 0.16f;
        public const float ForeArm = 0.15f;
        public const float Thigh = 0.22f;
        public const float Shin = 0.20f;
        public const float HeadRadius = 0.33f;
        /// <summary>Ground to the top of the hair/cap for a standing figure.</summary>
        public const float StandingHeight = Thigh + Shin + Torso + NeckLen + 0.45f;

        /// <param name="build">0 = skinny … 1 = fit (shoulder spread).</param>
        public static Joints Solve(Pose p, float build)
        {
            var j = new Joints();
            float shoulderHalf = 0.10f + 0.03f * Draw.Clamp01(build);
            float hipHalf = 0.055f;

            V2 hip = new V2(0, 0);
            V2 up = Dir(0, p.Lean);                     // torso direction (y-up), tilted by lean
            V2 neck = hip + up * Torso - new V2(0, p.Slump * 0.5f);
            V2 side = new V2(up.Y, -up.X);              // perpendicular, pointing to the figure's right
            V2 shoulderC = neck - up * 0.05f;

            j.Hip = hip;
            j.HipL = hip - side * hipHalf;
            j.HipR = hip + side * hipHalf;
            j.Neck = neck;
            j.ShoulderL = shoulderC - side * shoulderHalf;
            j.ShoulderR = shoulderC + side * shoulderHalf;

            // Arms: angle measured from "down" (−up), rotating outward.
            j.ElbowL = j.ShoulderL + Limb(-1, p.Lean, p.ArmLU) * UpperArm;
            j.HandL = j.ElbowL + Limb(-1, p.Lean, p.ArmLU + p.ArmLF) * ForeArm;
            j.ElbowR = j.ShoulderR + Limb(+1, p.Lean, p.ArmRU) * UpperArm;
            j.HandR = j.ElbowR + Limb(+1, p.Lean, p.ArmRU + p.ArmRF) * ForeArm;

            // Legs hang from the hip in world-down direction (legs do not lean with the torso).
            j.KneeL = j.HipL + Limb(-1, 0, p.LegLT) * Thigh;
            j.FootL = j.KneeL + Limb(-1, 0, p.LegLT + p.LegLS) * Shin;
            j.KneeR = j.HipR + Limb(+1, 0, p.LegRT) * Thigh;
            j.FootR = j.KneeR + Limb(+1, 0, p.LegRT + p.LegRS) * Shin;

            float headAngle = p.Lean + p.HeadTilt;
            j.Head = neck + Dir(0, headAngle) * NeckLen - new V2(0, p.Slump * 0.5f);
            j.HeadR = HeadRadius;
            j.HeadAngle = headAngle + p.Rotate;

            if (Math.Abs(p.Rotate) > 0.01f) RotateAll(ref j, p.Rotate);

            // Ground: lowest point (feet, or the whole body when lying down) sits on y = 0, then jump.
            float minY = Math.Min(j.FootL.Y, j.FootR.Y);
            if (Math.Abs(p.Rotate) > 20f)
            {
                minY = Math.Min(minY, j.Head.Y - j.HeadR);
                minY = Math.Min(minY, Math.Min(j.HandL.Y, j.HandR.Y));
                minY = Math.Min(minY, Math.Min(j.KneeL.Y, j.KneeR.Y));
            }
            Shift(ref j, new V2(0, -minY + p.Jump));
            return j;
        }

        /// <summary>Direction of a limb: side −1 = left, +1 = right; outward angle from straight down.</summary>
        static V2 Limb(int side, float lean, float outwardDeg)
        {
            // Straight down is −90° (y-up frame); lean tilts it clockwise like the torso.
            // Outward for the right side rotates counter-clockwise (toward +x), mirrored for the left.
            float a = -90f - lean + side * outwardDeg;
            return V2.Polar(a, 1f);
        }

        /// <summary>Unit vector "up" tilted by lean degrees toward +x.</summary>
        static V2 Dir(float baseDeg, float lean)
        {
            return V2.Polar(90f - lean + baseDeg, 1f);
        }

        static void RotateAll(ref Joints j, float deg)
        {
            // Positive Rotate tips the figure toward screen right (clockwise in y-up = negative angle).
            float a = -deg;
            j.HipL = j.HipL.Rotate(a); j.HipR = j.HipR.Rotate(a);
            j.KneeL = j.KneeL.Rotate(a); j.KneeR = j.KneeR.Rotate(a);
            j.FootL = j.FootL.Rotate(a); j.FootR = j.FootR.Rotate(a);
            j.Neck = j.Neck.Rotate(a);
            j.ShoulderL = j.ShoulderL.Rotate(a); j.ShoulderR = j.ShoulderR.Rotate(a);
            j.ElbowL = j.ElbowL.Rotate(a); j.ElbowR = j.ElbowR.Rotate(a);
            j.HandL = j.HandL.Rotate(a); j.HandR = j.HandR.Rotate(a);
            j.Head = j.Head.Rotate(a);
            j.Hip = j.Hip.Rotate(a);
        }

        static void Shift(ref Joints j, V2 d)
        {
            j.Hip += d; j.HipL += d; j.HipR += d; j.KneeL += d; j.KneeR += d; j.FootL += d; j.FootR += d;
            j.Neck += d; j.ShoulderL += d; j.ShoulderR += d; j.ElbowL += d; j.ElbowR += d; j.HandL += d; j.HandR += d;
            j.Head += d;
        }
    }

    /// <summary>Pose library. Procedural: functions of time where it matters.</summary>
    public static class Poses
    {
        public static Pose Idle(float t, float phase)
        {
            float b = (float)Math.Sin(t * 2.1f + phase);
            return new Pose
            {
                ArmLU = 24 + b * 2, ArmLF = -10, ArmRU = 24 - b * 2, ArmRF = -10,
                LegLT = 7, LegLS = -3, LegRT = 7, LegRS = -3,
                Jump = 0.006f + b * 0.006f,
            };
        }

        public static Pose Cheer(float t)
        {
            float b = (float)Math.Abs(Math.Sin(t * 9f));
            return new Pose
            {
                ArmLU = 128, ArmLF = 24, ArmRU = 128, ArmRF = 24,
                LegLT = 12, LegLS = -6, LegRT = 12, LegRS = -6,
                Jump = b * 0.12f,
            };
        }

        public static Pose Slump(float t)
        {
            return new Pose
            {
                ArmLU = 12, ArmLF = 0, ArmRU = 12, ArmRF = 0,
                LegLT = 10, LegLS = -14, LegRT = 10, LegRS = -14,
                Slump = 0.10f, HeadTilt = (float)Math.Sin(t * 1.3f) * 3f,
            };
        }

        /// <summary>Hands on hips — annoyed.</summary>
        public static Pose HandsOnHips(float t)
        {
            return new Pose
            {
                ArmLU = 55, ArmLF = -90, ArmRU = 55, ArmRF = -90,
                LegLT = 9, LegLS = -3, LegRT = 9, LegRS = -3,
                HeadTilt = 8f + (float)Math.Sin(t * 3f) * 2f,
            };
        }

        public static Pose Wave(float t, bool rightArm)
        {
            var p = Idle(t, 0);
            float w = (float)Math.Sin(t * 10f) * 22f;
            if (rightArm) { p.ArmRU = 140; p.ArmRF = 25 + w; }
            else { p.ArmLU = 140; p.ArmLF = 25 + w; }
            return p;
        }

        /// <summary>Squat, depth 0..1.</summary>
        public static Pose Squat(float depth)
        {
            float d = Draw.Clamp01(depth);
            var stand = new Pose { ArmLU = 30, ArmLF = -145, ArmRU = 30, ArmRF = -145, LegLT = 12, LegLS = -3, LegRT = 12, LegRS = -3 };
            var down = new Pose { ArmLU = 55, ArmLF = -150, ArmRU = 55, ArmRF = -150, LegLT = 62, LegLS = -105, LegRT = 62, LegRS = -105 };
            return Pose.Lerp(stand, down, d);
        }

        /// <summary>Phone at the ear (right hand).</summary>
        public static Pose Phone(float t)
        {
            var p = Idle(t, 0);
            p.ArmRU = 120; p.ArmRF = 70;
            p.HeadTilt = 6;
            return p;
        }

        /// <summary>Both hands in front of the chest (texting, reading).</summary>
        public static Pose HoldFront(float t)
        {
            var p = Idle(t, 0);
            p.ArmLU = 30; p.ArmLF = -145; p.ArmRU = 30; p.ArmRF = -145;
            p.HeadTilt = 0; p.Slump = 0.03f;
            return p;
        }

        /// <summary>Carrying bags, strain 0..1 bends knees and shakes arms.</summary>
        public static Pose Carry(float t, float strain)
        {
            float s = Draw.Clamp01(strain);
            float shake = (float)Math.Sin(t * 38f) * 3f * s;
            return new Pose
            {
                ArmLU = 16 + shake, ArmLF = 4, ArmRU = 16 - shake, ArmRF = 4,
                LegLT = 12 + 18 * s, LegLS = -6 - 34 * s, LegRT = 12 + 18 * s, LegRS = -6 - 34 * s,
                Slump = 0.04f * s,
            };
        }

        /// <summary>Hauling a box at chest height (part-time work).</summary>
        public static Pose BoxCarry(float t)
        {
            float b = (float)Math.Sin(t * 6f);
            return new Pose
            {
                ArmLU = 34, ArmLF = -138, ArmRU = 34, ArmRF = -138,
                LegLT = 16 + b * 2, LegLS = -18, LegRT = 16 - b * 2, LegRS = -18,
                Slump = 0.05f,
            };
        }

        public static Pose Walk(float t)
        {
            float s = (float)Math.Sin(t * 7f);
            float l = Math.Max(0f, s), r = Math.Max(0f, -s);
            return new Pose
            {
                ArmLU = 22 + s * 10, ArmLF = -12, ArmRU = 22 - s * 10, ArmRF = -12,
                LegLT = 8 + l * 22, LegLS = -6 - l * 40, LegRT = 8 + r * 22, LegRS = -6 - r * 40,
                Jump = (float)Math.Abs(s) * 0.02f,
            };
        }

        public static Pose LieDown(float t)
        {
            return new Pose
            {
                ArmLU = 22, ArmLF = -8, ArmRU = 22, ArmRF = -8, LegLT = 6, LegLS = 0, LegRT = 16, LegRS = -26,
                Rotate = 90f, Jump = 0.02f + (float)Math.Sin(t * 1.5f) * 0.008f,
            };
        }

        /// <summary>Raising a glass (right hand).</summary>
        public static Pose Toast(float t)
        {
            var p = Idle(t, 0);
            p.ArmRU = 70; p.ArmRF = 95 + (float)Math.Sin(t * 4f) * 6f;
            p.Lean = (float)Math.Sin(t * 2.2f) * 4f;
            return p;
        }

        /// <summary>Arm reaching toward the partner (holding hands). side: +1 right arm, −1 left arm.</summary>
        public static Pose Reach(float t, int side)
        {
            var p = Idle(t, 0);
            if (side > 0) { p.ArmRU = 62; p.ArmRF = -8; }
            else { p.ArmLU = 62; p.ArmLF = -8; }
            return p;
        }

        /// <summary>Pockets turned out — broke.</summary>
        public static Pose Pockets(float t)
        {
            var p = Slump(t);
            p.ArmLU = 26; p.ArmLF = -40; p.ArmRU = 26; p.ArmRF = -40;
            return p;
        }
    }
}

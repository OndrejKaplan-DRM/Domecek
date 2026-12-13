using System.Numerics;

namespace Domecek.Voxel;

/// <summary>
/// Procedural animation: the state the game is in (walking, firing, in pain, dying, gibbed,
/// rising) and how far through it is become bone rotations. Poses blend continuously between
/// the game's 35 Hz states, so movement is smooth instead of flipping between four pictures.
/// </summary>
public static class CreatureAnim
{
    private static float Ease(float t) { t = Math.Clamp(t, 0, 1); return t * t * (3 - 2 * t); }
    private static float EaseIn(float t) { t = Math.Clamp(t, 0, 1); return t * t; }
    private static float Bump(float t) => MathF.Sin(Math.Clamp(t, 0, 1) * MathF.PI);

    public static void Apply(CreatureDef d, Pose p, AnimInput a)
    {
        p.Reset();
        switch (a.Cat)
        {
            case AnimCat.XDeath: Gibs(d, p, a); return;
            case AnimCat.Raise: a.Phase = 1 - a.Phase; a.Cat = AnimCat.Death; break;
        }
        switch (d.Rig)
        {
            case RigKind.Humanoid: Humanoid(d, p, a); break;
            case RigKind.Worm: Worm(d, p, a); break;
            case RigKind.Floater: Floater(d, p, a); break;
            case RigKind.Orb: Orb(d, p, a); break;
            case RigKind.Blob: Blob(d, p, a); break;
            case RigKind.Spider: Spider(d, p, a); break;
        }
        p.Solve(d);
    }

    // ------------------------------------------------------------------ people and person-shaped demons

    private static void Humanoid(CreatureDef d, Pose p, AnimInput a)
    {
        int pelvis = d.B("pelvis"), chest = d.B("chest"), head = d.B("head");
        int thL = d.B("thighL"), thR = d.B("thighR"), shL = d.B("shinL"), shR = d.B("shinR"), ftL = d.B("footL"), ftR = d.B("footR");
        int upL = d.B("upperL"), upR = d.B("upperR"), foL = d.B("foreL"), foR = d.B("foreR"), haL = d.B("handL"), haR = d.B("handR");
        int tail = d.B("tail");
        float k = d.Height / 56f;
        float breathe = MathF.Sin(a.Time * 2.1f + a.Seed % 7);
        p.Add(chest, Pose.Euler(0.025f * breathe));
        p.Add(head, Pose.Euler(-0.02f * breathe, 0, 0.12f * MathF.Sin(a.Time * 0.7f + a.Seed % 5)));
        // Arms at rest: slightly out, elbows soft; gunmen hold the gun low and forward.
        p.Add(upL, Pose.Euler(0, -0.12f)); p.Add(upR, Pose.Euler(0, 0.12f));
        p.Add(foL, Pose.Euler(-0.15f)); p.Add(foR, Pose.Euler(-0.15f));
        if (d.TwoHanded)
        {
            p.Add(upR, Pose.Euler(-0.35f, 0.05f)); p.Add(foR, Pose.Euler(-0.75f));
            p.Add(upL, Pose.Euler(-0.55f, 0.25f, -0.35f)); p.Add(foL, Pose.Euler(-0.9f, 0, -0.3f));
        }
        if (tail >= 0) p.Add(tail, Pose.Euler(0, 0, 0.18f * MathF.Sin(a.Time * 1.3f)));

        switch (a.Cat)
        {
            case AnimCat.Idle:
                p.Add(pelvis, Pose.Euler(0, 0, 0.05f * MathF.Sin(a.Time * 0.5f + a.Seed)));
                break;
            case AnimCat.Walk:
            {
                float ph = a.Phase * MathF.Tau;
                float sw = MathF.Sin(ph), cw = MathF.Cos(ph);
                float st = 0.5f * d.Stride;
                p.Add(thL, Pose.Euler(-st * sw)); p.Add(thR, Pose.Euler(st * sw));
                p.Add(shL, Pose.Euler(0.75f * Math.Max(0, cw))); p.Add(shR, Pose.Euler(0.75f * Math.Max(0, -cw)));
                p.Add(ftL, Pose.Euler(0.25f * sw * st)); p.Add(ftR, Pose.Euler(-0.25f * sw * st));
                p.Move(pelvis, 0, 0, -1.1f * k * (1 - MathF.Abs(sw)) + 0.3f * k);
                p.Add(pelvis, Pose.Euler(0.05f / d.Bulk, 0, 0.08f * sw));
                p.Add(chest, Pose.Euler(0.04f, 0, -0.13f * sw));
                if (!d.TwoHanded)
                {
                    p.Add(upL, Pose.Euler(0.4f * sw)); p.Add(upR, Pose.Euler(-0.4f * sw));
                    p.Add(foL, Pose.Euler(-0.3f - 0.2f * Math.Max(0, sw))); p.Add(foR, Pose.Euler(-0.3f - 0.2f * Math.Max(0, -sw)));
                }
                else p.Add(chest, Pose.Euler(0.02f * cw));
                break;
            }
            case AnimCat.Attack:
            case AnimCat.Heal:
                if (d.TwoHanded)
                {
                    // Raise the gun to the shoulder and fire; recoil on the bright frames.
                    float up = Ease(a.Phase * 3);
                    var aim = p.Rot;
                    p.Rot[upR] = Quaternion.Slerp(aim[upR], Pose.Euler(-1.45f, 0.1f, 0.15f), up);
                    p.Rot[foR] = Quaternion.Slerp(aim[foR], Pose.Euler(-0.1f), up);
                    p.Rot[upL] = Quaternion.Slerp(aim[upL], Pose.Euler(-1.25f, 0.2f, -0.55f), up);
                    p.Rot[foL] = Quaternion.Slerp(aim[foL], Pose.Euler(-0.35f, 0, -0.6f), up);
                    if (a.Bright) { p.Add(chest, Pose.Euler(-0.07f)); p.Add(upR, Pose.Euler(0.12f)); p.Move(pelvis, -0.4f, 0, 0); }
                    p.Add(thL, Pose.Euler(-0.15f)); p.Add(thR, Pose.Euler(0.2f)); p.Add(shR, Pose.Euler(0.15f));
                }
                else if (a.Cat == AnimCat.Heal || d.Name == "Archvile")
                {
                    float up = Bump(a.Phase);
                    p.Add(upL, Pose.Euler(-2.6f * up, -0.4f * up)); p.Add(upR, Pose.Euler(-2.6f * up, 0.4f * up));
                    p.Add(foL, Pose.Euler(-0.3f * up)); p.Add(foR, Pose.Euler(-0.3f * up));
                    p.Add(chest, Pose.Euler(-0.15f * up)); p.Add(head, Pose.Euler(-0.3f * up));
                }
                else Throw(d, p, a, pelvis, chest, upR, foR, upL, thL, thR);
                break;
            case AnimCat.Melee:
            {
                // Claw swipe with the right, then the left.
                float t = a.Phase;
                float r = Bump(t * 1.6f), l = Bump(t * 1.6f - 0.6f);
                p.Add(upR, Pose.Euler(-1.7f * r + 0.8f * Ease(0.3f - t), 0.3f * r)); p.Add(foR, Pose.Euler(-0.6f * r));
                p.Add(upL, Pose.Euler(-1.7f * l, -0.3f * l)); p.Add(foL, Pose.Euler(-0.6f * l));
                p.Add(chest, Pose.Euler(0.25f * (r + l), 0, 0.3f * (r - l)));
                p.Add(thL, Pose.Euler(-0.3f)); p.Add(thR, Pose.Euler(0.25f)); p.Add(shR, Pose.Euler(0.3f));
                break;
            }
            case AnimCat.Pain:
            {
                float h = Bump(a.Phase);
                p.Add(chest, Pose.Euler(-0.32f * h, 0.12f * h));
                p.Add(head, Pose.Euler(-0.4f * h));
                p.Add(upL, Pose.Euler(0.4f * h, -0.5f * h)); p.Add(upR, Pose.Euler(0.4f * h, 0.5f * h));
                p.Move(pelvis, -1.2f * h * k, 0, 0);
                break;
            }
            case AnimCat.Death:
            {
                // Fall backwards (or forwards for some), knees give way first, then lie on the floor.
                float e = EaseIn(Math.Clamp(a.Phase * 1.15f, 0, 1));
                float knees = Ease(a.Phase * 2.5f) * (1 - e);
                bool forward = (a.Seed & 3) == 1;
                float dir = forward ? 1 : -1;
                float twist = ((a.Seed >> 3) % 7 - 3) * 0.08f;
                float hip = d.Bones[pelvis].Pivot.Z;
                float lie = 4.9f * k * d.Bulk;
                p.Add(pelvis, Pose.Euler(dir * 1.5f * e, twist * e, twist * 2 * e));
                p.Move(pelvis, dir * 4 * k * e, 0, -(hip - lie) * e - 4 * k * knees);
                // Knees end slightly raised (lying on the back) or bent down (face down).
                p.Add(thL, Pose.Euler(-0.9f * knees + dir * 0.28f * e)); p.Add(thR, Pose.Euler(-0.7f * knees + dir * 0.1f * e));
                p.Add(shL, Pose.Euler(1.5f * knees - dir * 0.4f * e)); p.Add(shR, Pose.Euler(1.2f * knees - dir * 0.15f * e));
                p.Add(chest, Pose.Euler(-dir * 0.06f * e, 0.08f * e));
                p.Add(head, Pose.Euler(-dir * 0.2f * e, 0.3f * e * Math.Sign(twist + 0.01f)));
                // Arms fall open beside the body (in the floor plane): the standing pose of the arms fades out.
                void ArmTo(int b, Quaternion target) { if (b >= 0) p.Rot[b] = Quaternion.Slerp(p.Rot[b], target, e); }
                ArmTo(upL, Pose.Euler(dir * 0.08f, -0.9f)); ArmTo(upR, Pose.Euler(dir * 0.05f, 1.2f));
                ArmTo(foL, Pose.Euler(-0.25f)); ArmTo(foR, Pose.Euler(-0.1f));
                if (tail >= 0 && !forward) p.Add(tail, Pose.Euler(-0.8f * e));
                p.Blood = 0.25f * e;
                break;
            }
        }
    }

    private static void Throw(CreatureDef d, Pose p, AnimInput a, int pelvis, int chest, int upR, int foR, int upL, int thL, int thR)
    {
        // Wind up behind the shoulder, then hurl forwards.
        float t = a.Phase;
        float wind = Ease(t / 0.55f) * (1 - Ease((t - 0.55f) / 0.15f));
        float hurl = Ease((t - 0.55f) / 0.2f);
        p.Add(upR, Pose.Euler(2.3f * wind - 1.5f * hurl, 0.35f * wind));
        p.Add(foR, Pose.Euler(-1.3f * wind - 0.2f * hurl));
        p.Add(upL, Pose.Euler(-0.7f * wind + 0.3f * hurl, -0.3f * wind));
        p.Add(chest, Pose.Euler(-0.12f * wind + 0.25f * hurl, 0, -0.35f * wind + 0.3f * hurl));
        p.Add(thL, Pose.Euler(-0.3f * (wind + hurl))); p.Add(thR, Pose.Euler(0.25f * (wind + hurl)));
    }

    // ------------------------------------------------------------------ other body plans

    private static void Worm(CreatureDef d, Pose p, AnimInput a)
    {
        int mid = d.B("mid"), top = d.B("top"), b0 = d.B("base");
        float breathe = MathF.Sin(a.Time * 2.4f + a.Seed);
        float open = 0.15f + 0.08f * breathe;
        // The mouth leans forward, towards its prey.
        p.Add(mid, Pose.Euler(0.12f));
        p.Add(top, Pose.Euler(0.42f + 0.04f * breathe));
        switch (a.Cat)
        {
            case AnimCat.Walk:
            {
                float ph = a.Phase * MathF.Tau;
                p.Add(mid, Pose.Euler(0.16f * MathF.Sin(ph), 0, 0.06f * MathF.Cos(ph)));
                p.Add(top, Pose.Euler(-0.22f * MathF.Sin(ph + 0.8f)));
                p.Scale[b0] = new Vector3(1 + 0.05f * MathF.Sin(ph), 1 - 0.06f * MathF.Sin(ph), 1);
                break;
            }
            case AnimCat.Melee:
            case AnimCat.Attack:
            {
                float l = Bump(a.Phase);
                p.Add(mid, Pose.Euler(0.35f * l));
                p.Add(top, Pose.Euler(0.55f * l));
                open = 0.2f + 0.9f * l;
                break;
            }
            case AnimCat.Pain:
            {
                float h = Bump(a.Phase);
                p.Add(mid, Pose.Euler(-0.25f * h, 0.15f * h));
                p.Add(top, Pose.Euler(-0.3f * h));
                open = 0.6f * h;
                break;
            }
            case AnimCat.Death:
            {
                float e = EaseIn(a.Phase);
                // Topples over backwards and slumps.
                p.Add(b0, Pose.Euler(-1.25f * e, 0.15f * e));
                p.Move(b0, -6 * e, 0, 4 * e);
                p.Add(mid, Pose.Euler(-0.35f * e, 0.2f * e));
                p.Add(top, Pose.Euler(-0.5f * e));
                p.Scale[b0] = new Vector3(1 + 0.15f * e, 1 - 0.25f * e, 1 + 0.1f * e);   // render axes: Y is up
                open = 0.6f * e;
                p.Blood = 0.3f * e;
                break;
            }
        }
        for (int i = 0; i < 5; i++)
        {
            int b = d.B("petal" + i);
            if (b < 0) continue;
            float an = i * MathF.Tau / 5;
            var axis = new Vector3(-MathF.Sin(an), MathF.Cos(an), 0);
            p.Add(b, Pose.Q(axis, open));
        }
        foreach (var t in new[] { "tentL", "tentR" })
        {
            int b = d.B(t);
            if (b >= 0) p.Add(b, Pose.Euler(0.3f * MathF.Sin(a.Time * 3.1f + t.Length), 0.25f * MathF.Sin(a.Time * 2.3f + (t == "tentL" ? 0 : 2))));
        }
    }

    private static void Floater(CreatureDef d, Pose p, AnimInput a)
    {
        int body = d.B("body"), jaw = d.B("jaw");
        float bob = MathF.Sin(a.Time * 1.9f + a.Seed % 11);
        p.Move(body, 0, 0, 1.6f * bob);
        p.Add(body, Pose.Euler(0.04f * MathF.Sin(a.Time * 1.3f), 0.05f * MathF.Sin(a.Time * 0.9f + 1)));
        float jawOpen = 0.08f + 0.05f * bob;
        float wave = 1, tentFall = 0;
        switch (a.Cat)
        {
            case AnimCat.Attack:
            case AnimCat.Melee:
                jawOpen = 0.12f + 0.55f * Bump(a.Phase);
                p.Add(body, Pose.Euler(0.15f * Bump(a.Phase)));
                break;
            case AnimCat.Pain:
            {
                float h = Bump(a.Phase);
                p.Add(body, Pose.Euler(-0.3f * h, 0.2f * h));
                jawOpen = 0.45f * h;
                wave = 2;
                break;
            }
            case AnimCat.Death:
            {
                float e = EaseIn(a.Phase);
                float rest = d.Bones[body].Pivot.Z;
                p.Shift[body] = Vector3.Zero;
                p.Move(body, 0, 0, -(rest - 15.5f) * e);
                p.Add(body, Pose.Euler(-0.35f * e, 0.45f * e));
                jawOpen = 0.7f * e;
                tentFall = e;
                wave = 1 - e;
                p.Blood = 0.35f * e;
                break;
            }
        }
        if (jaw >= 0) p.Add(jaw, Pose.Euler(jawOpen));
        int tents = 0;
        while (d.B("tent" + tents) >= 0) tents++;
        for (int i = 0; i < tents; i++)
        {
            int t = d.B("tent" + i), tip = d.B("tip" + i);
            float ph = a.Time * 2.6f + i * 1.3f;
            float an = (i + 0.5f) * MathF.Tau / tents;
            // Dead: each tentacle swings outwards until it lies flat (tip pointing away from the body).
            p.Add(t, Pose.Euler(0.25f * wave * MathF.Sin(ph) - 1.45f * tentFall * MathF.Cos(an), 0.25f * wave * MathF.Cos(ph * 0.8f) - 1.45f * tentFall * MathF.Sin(an)));
            p.Add(tip, Pose.Euler(0.35f * wave * MathF.Sin(ph - 0.9f)));
        }
    }

    private static void Orb(CreatureDef d, Pose p, AnimInput a)
    {
        int body = d.B("body");
        p.Move(body, 0, 0, 1.2f * MathF.Sin(a.Time * 3.3f + a.Seed % 5));
        p.Add(body, Pose.Euler(0.08f * MathF.Sin(a.Time * 2.1f), 0.1f * MathF.Sin(a.Time * 1.7f)));
        switch (a.Cat)
        {
            case AnimCat.Attack:
            case AnimCat.Melee:
                p.Add(body, Pose.Euler(0.35f * Ease(a.Phase * 2)));
                break;
            case AnimCat.Pain:
                p.Add(body, Pose.Euler(-0.4f * Bump(a.Phase), 0.3f * Bump(a.Phase)));
                break;
            case AnimCat.Death:
            {
                // Bursts: swells, then is gone (the explosion sprite takes over).
                float e = a.Phase;
                float s = e < 0.35f ? 1 + e * 1.2f : Math.Max(0.01f, (1 - e) * 2f);
                p.Scale[body] = new Vector3(s);
                break;
            }
        }
        foreach (var t in new[] { "legL", "legR" })
        {
            int b = d.B(t);
            if (b >= 0) p.Add(b, Pose.Euler(0.35f * MathF.Sin(a.Time * 4 + t.Length * 2), 0.2f * MathF.Cos(a.Time * 3)));
        }
    }

    private static void Blob(CreatureDef d, Pose p, AnimInput a)
    {
        int body = d.B("body"), jaw = d.B("jaw"), gL = d.B("gunL"), gR = d.B("gunR");
        float breathe = MathF.Sin(a.Time * 1.6f + a.Seed);
        p.Scale[body] = new Vector3(1 + 0.012f * breathe, 1 - 0.01f * breathe, 1 + 0.012f * breathe);
        float jawOpen = 0.06f, guns = 0;
        switch (a.Cat)
        {
            case AnimCat.Walk:
            {
                float ph = a.Phase * MathF.Tau;
                p.Add(body, Pose.Euler(0.03f * MathF.Cos(ph * 2), 0.07f * MathF.Sin(ph)));
                p.Move(body, 0, 0, 1.2f * MathF.Abs(MathF.Sin(ph)));
                break;
            }
            case AnimCat.Attack:
            {
                guns = Ease(a.Phase * 3);
                jawOpen = 0.15f + 0.35f * Bump(a.Phase);
                if (a.Bright) { p.Move(body, -1.2f, 0, 0); guns -= 0.1f; }
                break;
            }
            case AnimCat.Pain:
                p.Add(body, Pose.Euler(-0.15f * Bump(a.Phase), 0.1f * Bump(a.Phase)));
                jawOpen = 0.5f * Bump(a.Phase);
                break;
            case AnimCat.Death:
            {
                float e = EaseIn(a.Phase);
                p.Scale[body] = new Vector3(1 + 0.15f * e, 1 - 0.38f * e, 1 + 0.12f * e);   // render axes: Y is up
                p.Add(body, Pose.Euler(-0.12f * e, 0.15f * e));
                guns = 0;
                jawOpen = 0.6f * e;
                p.Blood = 0.35f * e;
                break;
            }
        }
        if (jaw >= 0) p.Add(jaw, Pose.Euler(jawOpen));
        float dead = a.Cat == AnimCat.Death ? EaseIn(a.Phase) : 0;
        if (gL >= 0) { p.Add(gL, Pose.Euler(0.4f * guns + 0.3f * dead, -0.1f * guns - 1.1f * dead)); p.Move(gL, 0, 6 * dead, -24 * dead); }
        if (gR >= 0) { p.Add(gR, Pose.Euler(0.4f * guns + 0.3f * dead, 0.1f * guns + 1.1f * dead)); p.Move(gR, 0, -6 * dead, -24 * dead); }
    }

    private static void Spider(CreatureDef d, Pose p, AnimInput a)
    {
        int body = d.B("body");
        float k = d.Height / 64f;
        float walk = a.Cat == AnimCat.Walk ? 1 : 0;
        float ph = a.Phase * MathF.Tau;
        float dead = a.Cat == AnimCat.Death ? EaseIn(a.Phase) : 0;
        p.Move(body, 0, 0, (0.8f * MathF.Abs(MathF.Sin(ph)) * walk + 0.5f * MathF.Sin(a.Time * 1.4f)) * k);
        p.Add(body, Pose.Euler(0.03f * MathF.Sin(ph * 2) * walk, 0.04f * MathF.Sin(ph) * walk));
        if (a.Cat == AnimCat.Attack && a.Bright) p.Move(body, -1.5f * k, 0, 0);
        if (a.Cat == AnimCat.Pain) p.Add(body, Pose.Euler(-0.12f * Bump(a.Phase), 0.1f * Bump(a.Phase)));
        if (dead > 0)
        {
            float rest = d.Bones[body].Pivot.Z;
            p.Move(body, 0, 0, -(rest * 0.5f) * dead);
            p.Add(body, Pose.Euler(-0.08f * dead, 0.03f * dead));
            p.Blood = 0.3f * dead;
        }
        for (int i = 0; i < 4; i++)
        {
            int hip = d.B("hip" + i), knee = d.B("knee" + i);
            if (hip < 0) continue;
            int side = i < 2 ? 1 : -1;
            // Diagonal pairs step together.
            float legPh = ph + ((i == 0 || i == 3) ? 0 : MathF.PI);
            float swing = 0.32f * MathF.Sin(legPh) * walk;
            float lift = Math.Max(0, MathF.Cos(legPh)) * 0.35f * walk;
            // Roll about the forward axis: negative = the outer end of a left leg rises.
            // Dead legs splay flat: the thigh sinks a little, the shin swings out level.
            p.Add(hip, Pose.Euler(0, -side * (lift * 0.6f - 0.25f * dead), swing));
            p.Add(knee, Pose.Euler(0, -side * (lift * 0.5f + 1.25f * dead)));
        }
    }

    // ------------------------------------------------------------------ gibs

    /// <summary>Torn apart: every part flies off on its own arc and comes to rest on the floor.</summary>
    private static void Gibs(CreatureDef d, Pose p, AnimInput a)
    {
        // Rest pose first, so every part starts where it was.
        Humanlike(d, p);
        p.Solve(d);
        float t = Math.Clamp(a.Phase * 1.25f, 0, 1);
        int n = d.Bones.Count;
        var rng = new Random(a.Seed);
        for (int b = 0; b < n; b++)
        {
            var w = p.World[b];
            var start = w.Translation;
            float ang = (float)(rng.NextDouble() * MathF.Tau);
            float sp = (float)(5 + rng.NextDouble() * 12) * MathF.Sqrt(d.Height / 56f);
            float up = (float)(4 + rng.NextDouble() * 10);
            var horiz = new Vector3(MathF.Cos(ang), 0, MathF.Sin(ang)) * sp;
            float restY = (float)(1.5 + rng.NextDouble() * 3) * MathF.Sqrt(d.Height / 56f);
            // Parabola from start (height y0) up and down to the rest height.
            float y0 = start.Y;
            float y = t < 1 ? y0 + up * 4 * t * (1 - t) + (restY - y0) * t * t : restY;
            var pos = new Vector3(start.X, 0, start.Z) + horiz * t + new Vector3(0, y, 0);
            var axis = Vector3.Normalize(new Vector3((float)rng.NextDouble() - 0.5f, (float)rng.NextDouble() - 0.5f, (float)rng.NextDouble() - 0.5f) + new Vector3(0.01f));
            float spin = (float)(1.2 + rng.NextDouble() * 2.5) * t;
            // Lying parts end turned onto a side.
            var rot = Quaternion.CreateFromAxisAngle(axis, spin);
            var basis = w; basis.Translation = Vector3.Zero;
            p.World[b] = basis * Matrix4x4.CreateFromQuaternion(rot) * Matrix4x4.CreateTranslation(pos);
        }
        p.Detached = true;
        p.Blood = 0.55f * Ease(a.Phase * 2);
    }

    private static void Humanlike(CreatureDef d, Pose p) { p.Reset(); }
}

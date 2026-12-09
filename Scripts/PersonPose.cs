// Copyright (c) 2026 Navin Ratnayake (@navinrtnk). All rights reserved.
using Godot;

namespace BoomingStore;

public static class PersonPose
{
    public readonly record struct Idle(Vector3 Body, Vector3 Torso, Vector3 LeftHand, Vector3 RightHand, Vector3 Head, float Smile);
    public readonly record struct Arm(Quaternion Upper, Quaternion Lower, Quaternion Forearm, Vector3 ForearmDirection);
    public static Idle Relaxed(float time, int personality, PersonTemperament temperament)
    {
        var t = time + personality * 2.37f;
        var side = personality % 2 == 0 ? 1 : -1;
        var energy = temperament switch { PersonTemperament.Reserved => .55f, PersonTemperament.Exuberant => 1.3f, _ => 1 };
        var shift = (side * .011f + Mathf.Sin(t * .54f) * .013f) * energy;
        var breath = Mathf.Sin(t * (1.05f + personality % 3 * .07f));
        return new(new(shift, breath * .0015f, 0), new(.016f + breath * .003f, Mathf.Sin(t * .23f) * .018f, -shift * 1.1f),
            new(-.005f, .002f + Mathf.Sin(t * .57f) * .003f, .008f),
            new(.004f, .006f + Mathf.Sin(t * .43f + 1) * .003f, .012f),
            new(.015f + Mathf.Sin(t * .41f) * .018f, Mathf.Sin(t * .27f) * .10f, side * .022f + Mathf.Sin(t * .19f) * .015f),
            (.12f + personality % 3 * .025f + Mathf.Sin(t * .17f) * .025f) * energy);
    }

    // The exported hands point down, with the thumbs inward and fingers curling toward -Z.
    public static readonly Vector3 RestPalm = Vector3.Forward;
    public static Quaternion OpenHand(Vector3 fingers, Vector3 palm)
    {
        var restFingers = new Vector3(0, -1, .08f).Normalized();
        return (HandFrame(fingers, palm) * HandFrame(restFingers, RestPalm).Transposed()).GetRotationQuaternion();
    }

    private static Basis HandFrame(Vector3 fingers, Vector3 palm)
    {
        var y = fingers.Normalized();
        var z = y.Cross(palm).Normalized();
        return new(z.Cross(y), y, z);
    }

    public static Vector3 KeepHandClear(Vector3 wrist, float side, float hipWidth, float scale)
    {
        // Protect hips, torso and thighs. Let deliberate reaches pass in front of the body.
        var torso = 1 - Mathf.SmoothStep(1.07f, 1.40f, wrist.Y / scale);
        var depth = Mathf.Lerp(.18f, .24f, torso) * scale;
        var overlap = 1 - Mathf.SmoothStep(depth - .035f * scale, depth + .055f * scale, Mathf.Abs(wrist.Z - .024f * scale));
        wrist.X += side * Mathf.Max(0, hipWidth + .025f * scale - wrist.X * side) * overlap;
        return wrist;
    }

    internal static Vector3 ClearArmTarget(Vector3 wrist, Vector3 shoulder, float side, float hipWidth, float scale, float task)
    {
        var safe = KeepHandClear(wrist, side, hipWidth, scale);
        if (wrist.IsEqualApprox(safe)) return wrist;
        // Preserve the hanging arm's length when pushing the hand away from the hips.
        var clearance = safe.X - shoulder.X;
        var depth = wrist.Z - shoulder.Z;
        var span = (wrist - shoulder).LengthSquared() - clearance * clearance - depth * depth;
        var hangingY = shoulder.Y - Mathf.Sqrt(Mathf.Max(0, span));
        safe.Y = Mathf.Lerp(hangingY, safe.Y, Mathf.SmoothStep(.02f, .35f, task));
        return safe;
    }
    public static Arm SolveArm(Vector3 shoulder, Vector3 elbow, Vector3 wrist, Vector3 target)
    {
        var ab = elbow - shoulder;
        var bc = wrist - elbow;
        var upperLength = ab.Length();
        var lowerLength = bc.Length();
        var offset = target - shoulder;
        var direction = offset.LengthSquared() > .00001f ? offset.Normalized() : Vector3.Down;
        // Limit deep flexion even when a gesture targets a spot close to the shoulder.
        const float maxFlexion = 2.50f;
        var foldedLength = Mathf.Sqrt(upperLength * upperLength + lowerLength * lowerLength +
            2 * upperLength * lowerLength * Mathf.Cos(maxFlexion));
        var distance = Mathf.Clamp(offset.Length(), foldedLength, upperLength + lowerLength - .001f);
        var side = Mathf.Sign(shoulder.X);
        // Characters face +Z. Carry the rearward elbow pole with the shoulder-to-hand
        // direction so a forward reach bends underneath, with a little outward clearance.
        var raised = Mathf.SmoothStep(.58f, .98f, direction.Y);
        var outwards = Vector3.Right * side;
        var reference = (new Quaternion(Vector3.Down, direction) * Vector3.Forward).Lerp(outwards, raised);
        var hint = reference + outwards * .36f;
        var pole = (hint - direction * hint.Dot(direction)).Normalized();
        var along = (upperLength * upperLength - lowerLength * lowerLength + distance * distance) / (2 * distance);
        var joint = direction * along + pole * Mathf.Sqrt(Mathf.Max(0, upperLength * upperLength - along * along));
        var lowerDirection = (direction * distance - joint).Normalized();
        var upperDirection = joint.Normalized();
        var restNormal = ab.Cross(bc).Normalized();
        var bendNormal = upperDirection.Cross(lowerDirection).Normalized();
        var upper = AlignLimb(ab, restNormal, upperDirection, bendNormal);
        var forearm = AlignLimb(bc, restNormal, lowerDirection, bendNormal);
        return new(upper, (upper.Inverse() * forearm).Normalized(), forearm, lowerDirection);
    }

    private static Quaternion AlignLimb(Vector3 rest, Vector3 restNormal, Vector3 direction, Vector3 normal) =>
        (HandFrame(direction, normal) * HandFrame(rest, restNormal).Transposed()).GetRotationQuaternion();

    public static Quaternion AlignWrist(Arm arm, Quaternion desired)
    {
        var restFingers = new Vector3(0, -1, .08f).Normalized();
        var fingers = desired * restFingers;
        var angle = arm.ForearmDirection.AngleTo(fingers);
        if (angle > .50f)
        {
            var toward = fingers.Slide(arm.ForearmDirection);
            if (toward.LengthSquared() < .00001f) toward = (arm.Forearm * RestPalm).Slide(arm.ForearmDirection);
            fingers = arm.ForearmDirection * Mathf.Cos(.50f) + toward.Normalized() * Mathf.Sin(.50f);
        }
        var palm = desired * RestPalm;
        if (Mathf.Abs(palm.Dot(fingers)) > .97f) palm = (arm.Forearm * RestPalm).Slide(fingers).Normalized();
        return (arm.Forearm.Inverse() * OpenHand(fingers, palm)).Normalized();
    }
}

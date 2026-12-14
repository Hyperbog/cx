using System;
using System.Numerics;

namespace CX.Services.Camera;

/// <summary>Resolves one blocked ground wish using only native sweep verdicts.</summary>
internal static partial class GroundSlide
{
    internal interface ISweep
    {
        GroundProbe Probe(Vector2 delta);
    }

    private const float MinStep = 0.003f;
    private const float AngleStep = MathF.PI / 12f;
    private const float TieAngle = MathF.PI / 60f;

    // Each side is bracketed independently. Equal angles give no evidence
    // for choosing a side (for example, facing the centre of a creature).
    internal static Vector2 ResolveBlocked<T>(Vector2 wish, T sweep, bool allowTangent = true)
        where T : struct, ISweep
        => TryResolveBlocked(wish,sweep,out var move,allowTangent)?move:Vector2.Zero;

    // Unknown never supplies a reason to alter a native path.
    internal static bool TryResolveBlocked<T>(Vector2 wish,T sweep,out Vector2 move,bool allowTangent=true)
        where T:struct,ISweep
    {
        move=Vector2.Zero;
        float length=wish.Length();
        if(!float.IsFinite(length))return false;
        if(length<=MinStep)return true;

        // One native waypoint can represent one straight segment. Spend
        // the first step approaching contact and solve the tangent from the
        // new origin, so a nearby wall cannot cause premature sidestepping.
        float low = 0f, high = 1f;
        for (int i = 0; i < 6; i++)
        {
            float middle = (low + high) * 0.5f;
            var verdict=sweep.Probe(wish*middle);
            if(verdict==GroundProbe.Unknown)return false;
            if(verdict==GroundProbe.Clear)low=middle;
            else high=middle;
        }
        if(length*low>MinStep){move=wish*low;return true;}
        if(!allowTangent)return true;
        if(!FirstClearAngle(wish,1,sweep,out float left)||
            !FirstClearAngle(wish,-1,sweep,out float right))return false;
        if(MathF.Abs(left-right)<=TieAngle)return true;
        float angle=left<right?left:-right;
        Vector2 tangent=Rotate(wish,angle)*MathF.Cos(angle);
        if(tangent.LengthSquared()<=MinStep*MinStep)return true;
        var final=sweep.Probe(tangent);
        if(final==GroundProbe.Unknown)return false;
        if(final==GroundProbe.Clear)move=tangent;
        return true;
    }

    private static bool FirstClearAngle<T>(Vector2 wish,int side,T sweep,out float angle) where T:struct,ISweep
    {
        angle=MathF.PI*.5f;
        float outside = 0f;
        // Probe the same length on either side so shortening alone cannot
        // make one heading look like a valid tangent.
        for (int i = 1; i <= 6; i++)
        {
            float inside = i * AngleStep;
            var verdict=sweep.Probe(Rotate(wish,side*inside));
            if(verdict==GroundProbe.Unknown)return false;
            if(verdict==GroundProbe.Clear)
            {
                for (int j = 0; j < 4; j++)
                {
                    float middle = (outside + inside) * 0.5f;
                    verdict=sweep.Probe(Rotate(wish,side*middle));
                    if(verdict==GroundProbe.Unknown)return false;
                    if(verdict==GroundProbe.Clear)inside=middle;
                    else outside=middle;
                }
                angle=inside;return true;
            }
            outside = inside;
        }
        return true;
    }

    private static Vector2 Rotate(Vector2 v, float angle)
    {
        (float sin, float cos) = MathF.SinCos(angle);
        return new(cos * v.X - sin * v.Y, sin * v.X + cos * v.Y);
    }
}

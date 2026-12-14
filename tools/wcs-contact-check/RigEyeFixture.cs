using System;
using System.Numerics;
using CX.Services.Camera;

internal static class RigEyeFixture
{
    internal static void Check()
    {
        int checks = 0;
        void Expect(bool ok, string name)
        {
            checks++;
            if (!ok) throw new InvalidOperationException("Rig eye: " + name);
        }
        static bool Near(Vector3 a, Vector3 b) => Vector3.Distance(a, b) < 0.00003f;
        Quaternion north = Quaternion.CreateFromAxisAngle(Vector3.UnitX, MathF.PI / 2);
        Vector3 head = new(10, 20, 5.75f);
        Expect(RigEyeMath.TryDirect(head, Quaternion.Identity, north, .13f, .03f, out var eye)
            && Near(eye, new(10, 20.13f, 5.78f)), "direct north");
        Expect(RigEyeMath.TryDirect(head, Quaternion.Identity, Quaternion.Identity, .13f, .03f, out var vertical)
            && Near(vertical, eye), "vertical aim uses horizontal root forward");
        Expect(!RigEyeMath.TryDirect(new(float.NaN, 0, 0), Quaternion.Identity, north, .13f, .03f, out _),
            "invalid head");
        Expect(!RigEyeMath.TryAdvance(head, head, Quaternion.Identity, .13f, out _), "vertical advance bypass");
        Expect(!RigEyeMath.TryAdvance(head + new Vector3(0, 2, 0), head, north, .13f, out _), "stale head");
        Expect(RigEyeMath.TryAdvance(head - Vector3.UnitY, head, north, .13f, out var capped)
            && Near(capped, head - Vector3.UnitY * .65f), "advance cap");
        Expect(!RigEyeMath.TryAdvance(head + Vector3.UnitY * .2f, head, north, .13f, out _), "already clear");

        // Different rig heights, body yaw, view yaw and pitch; head positions are
        // synthetic inputs, not measured bounds or proof of a live rig.
        foreach (float h in new[] { 1.1f, 1.7531f, 2.15f })
        foreach (int body in new[] { 0, 37, 123 })
        foreach (int yaw in new[] { 0, 49, 180, 311 })
        foreach (int pitch in new[] { 20, 90, 160 })
        {
            Quaternion root = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, body * MathF.PI / 180);
            Quaternion aim = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, yaw * MathF.PI / 180)
                           * Quaternion.CreateFromAxisAngle(Vector3.UnitX, pitch * MathF.PI / 180);
            Vector3 p = Vector3.Transform(new Vector3(.07f, -.03f, h), root);
            float y = yaw * MathF.PI / 180;
            Vector3 forward = new(-MathF.Sin(y), MathF.Cos(y), 0);
            Expect(RigEyeMath.TryDirect(p, root, aim, .13f, .03f, out var result)
                && Near(result, p + forward * .13f + Vector3.UnitZ * .03f), "aim-relative eye");
            Vector3 delta = new(30, -20, 4);
            Expect(RigEyeMath.TryDirect(p + delta, root, aim, .13f, .03f, out var moved)
                && Near(moved, result + delta), "world translation applied once");
            Vector3 original = result;
            Quaternion q = aim;
            Vector3 local = new(.026f, .065f, .032f);
            Vector3 look = Vector3.Transform(-Vector3.UnitZ, aim);
            RigEyeMath.ApplyCombat(ref result, ref q, local, root, .05f, .022f, true);
            Expect(Near(result, original + Vector3.Transform(local, root) + look * .05f), "combat displacement");
            Expect(Near(Vector3.Transform(-Vector3.UnitZ, q), look), "roll preserves aim");
            q = aim;
            RigEyeMath.ApplyCombat(ref result, ref q, Vector3.Zero, root, 0, .022f, false);
            Expect(q == aim, "roll disabled");
        }

        var jump = new JumpEyeHeight();
        Expect(MathF.Abs(jump.Resolve(4, 5.75f, false, .016f) - 5.75f) < 1e-6f, "ground eye");
        Expect(MathF.Abs(jump.Resolve(5, 6.2f, true, .016f) - 6.75f) < 1e-6f, "airborne root height once");
        Expect(MathF.Abs(jump.Resolve(4, 5.5f, false, .016f) - 5.75f) < 1e-6f, "landing starts continuous");
        Expect(MathF.Abs(jump.Resolve(4, 5.5f, false, .22f) - 5.5f) < 1e-6f, "landing settles");
        var common=new JumpEyeHeight();
        Expect(MathF.Abs(common.Resolve(4,5.75f,false,.016f)-5.75f)<1e-6f,"shared ground anchor");
        Expect(MathF.Abs(common.Resolve(4,5.75f,true,.016f)-5.75f)<1e-6f,"native lead does not move camera ahead of body");
        Expect(MathF.Abs(common.Resolve(4.8f,6.1f,true,.016f)-6.55f)<1e-6f,"body catchup moves eye exactly once");
        Expect(MathF.Abs(common.Resolve(4,5.6f,false,.016f)-5.75f)<1e-6f,"landing shares root");
        // RC1 frame 1063: the valid head eye was 6.28574, then the
        // old jump height stage replaced it with 7.22981.
        var liveJumpEye=new JumpEyeHeight();
        liveJumpEye.Resolve(4.2f,6.05067f,false,.016f);
        Expect(liveJumpEye.Resolve(5.37914f,6.28574f,true,.012496f,true)==6.28574f,"RC1 head eye not overwritten");
        Expect(liveJumpEye.Resolve(4.2f,5.93f,false,.016f,true)==5.93f,"landing follows live head");
        Expect(liveJumpEye.Resolve(5f,6.65f,true,.016f,false)==6.65f,"missing rig fallback does not inherit head history");
        var slow=NativeAirProfile.Read(1500,3000);
        var fast=NativeAirProfile.Read(2500,4500);
        Expect(MathF.Abs(slow.Walk-1.5f)<1e-6f&&MathF.Abs(slow.Run-3f)<1e-6f,"native gait conversion");
        Expect(slow.Select(true,true,false,false)==slow.Run&&slow.Select(false,true,false,true)==slow.Walk,
            "native run priority and walk selection");
        Expect(slow.Select(false,false,true,false)==slow.Walk&&slow.Select(false,false,false,false)==0,"back and release");
        Expect(NativeAirProfile.Read(float.NaN,20000).Ceiling==AirMomentumMotor.MaxSpeed,"invalid rate fallback");
        var who=new AirMovementIdentity(1,2,3,4,5);
        var intent=new AirDriveIntent(who,100,Vector2.UnitX,slow.Walk);
        Expect(intent.Current(who,101)&&!intent.Current(who with {AreaId=6},101)&&
            !intent.Current(who,350)&&!intent.Current(who,99),"air input scope and expiry");
        var slowMotor=new AirMomentumMotor();var fastMotor=new AirMomentumMotor();
        slowMotor.Launch(Vector2.Zero,Vector2.UnitX*8,slow.Ceiling);
        fastMotor.Launch(Vector2.Zero,Vector2.Zero,fast.Ceiling);
        Expect(MathF.Abs(slowMotor.Velocity.Length()-slow.Ceiling)<1e-5f,"carry capped to native gait");
        for(int i=0;i<40;i++){slowMotor.Step(.025f,Vector2.UnitX,slow.Walk);fastMotor.Step(.025f,Vector2.UnitX,fast.Run);}
        Expect(MathF.Abs(slowMotor.Velocity.X-slow.Walk)<1e-5f&&MathF.Abs(fastMotor.Velocity.X-fast.Run)<1e-5f,
            "air target follows selected native gait");
        slowMotor.Resolve(slowMotor.Position-Vector2.UnitX*.1f);
        Expect(slowMotor.Velocity.X==0,"native obstruction stops blocked component");
        var human=new CbmsProfile(6,10,10,10,0,0,1);
        var dwarf=human with {Race=0};
        var strong=human with {Str=18,Dex=16,Con=14};
        var monk=human with {Monk=12,Levels=12};
        var barb=human with {Barbarian=1};
        Expect(human.Valid&&human.GroundScale(false)==1&&human.GroundScale(true)==1&&human.JumpImpulse==5,
            "neutral CBMS");
        Expect(MathF.Abs(dwarf.ApplyRate(2000,false)-2000f*2/3)<.001f&&dwarf.JumpImpulse<human.JumpImpulse,"race profile");
        Expect(strong.ApplyRate(4000,true)>4000&&strong.ApplyRate(2000,false)>2000&&strong.JumpImpulse>5,"physical ability profile");
        Expect(monk.GroundScale(true)==1&&barb.GroundScale(true)==1&&monk.JumpImpulse>barb.JumpImpulse&&barb.JumpImpulse>5,
            "preserve native ground class bonus, deterministic jump training");
        Expect(human.ApplyRate(0,true)==0&&float.IsNaN(human.ApplyRate(float.NaN,true)),"native immobility and invalid rate preserved");
        Expect((human with {Race=99}).GroundScale(true)==1&&(human with {Str=0}).JumpImpulse==5,"unsupported profile native fallback");
        Span<byte> stats=stackalloc byte[CbmsProfile.StatsBytes];stats.Clear();
        System.Buffers.Binary.BinaryPrimitives.WriteUInt64LittleEndian(stats[0x30..],123);
        stats[0xd8]=2;stats[0x25c]=0;stats[0x25d]=2;
        stats[0x25c+0x188]=5;stats[0x25d+0x188]=3;
        stats[0xd20]=6;stats[0xd38]=18;stats[0xd3a]=14;stats[0xd3c]=16;
        Expect(CbmsProfile.TryDecode(stats,123,out var decoded)&&decoded==new CbmsProfile(6,18,14,16,2,3,5),"base stat and multiclass decode");
        Expect(!CbmsProfile.TryDecode(stats,124,out _)&&!CbmsProfile.TryDecode(stats[..100],123,out _),"invalid owner and truncated copy");
        stats[0x25c+0x188]=0;
        Expect(!CbmsProfile.TryDecode(stats,123,out _),"duplicate class");
        stats[0xd8]=9;
        Expect(!CbmsProfile.TryDecode(stats,123,out _),"unsupported class count");
        Console.WriteLine($"EFP_RIG_EYE_SELFCHECK_PASS ({checks} assertions)");
    }
}

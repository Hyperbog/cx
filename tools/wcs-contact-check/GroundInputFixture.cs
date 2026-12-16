using System;
using System.Numerics;
using CX.Services.Camera;
using CX.Services.WorldCollision;

internal static class GroundInputFixture
{
    private readonly record struct VerdictProbe(GroundProbe Full,GroundProbe Forward,GroundProbe Side):GroundInputPolicy.IProbe
    {
        public GroundProbe Probe(float f,float s)=>f!=0&&s!=0?Full:f!=0?Forward:Side;
    }
    private record struct OrderedProbe(VerdictProbe Verdict,System.Collections.Generic.List<Vector2> Calls)
        :GroundInputPolicy.IProbe
    {
        private GroundProbeScope? _scope;
        public GroundProbe Probe(float f,float s)
        {
            var state=new GroundProbeScope(1,2,3,4,5,default,default,.3f,2);
            if(Calls.Count!=0&&_scope==null)throw new InvalidOperationException("lost probe state");
            if(!state.Bind(ref _scope))return GroundProbe.Unknown;
            Calls.Add(new(f,s));
            return Verdict.Probe(f,s);
        }
    }
    private readonly record struct Wall(Vector2 Inward,bool Corner=false):GroundInputPolicy.IProbe
    {
        public GroundProbe Probe(float f,float s)=>Vector2.Dot(new(f,s),Inward)>0||(Corner&&s>0)
            ?GroundProbe.Blocked:GroundProbe.Clear;
    }
    internal static void Check()
    {
        int n=0;
        void Expect(bool ok,string why){n++;if(!ok)throw new InvalidOperationException("Ground input: "+why);}
        // Distinct outer and inner addresses model the real wrapper chain.
        nint outer=0x1000,inner=0x2000,replacement=0x3000;
        Expect(GroundInputPolicy.DriveContextMatches(inner,inner,inner),"live internal hook identity");
        Expect(!GroundInputPolicy.DriveContextMatches(inner,inner,outer),"outer pointer is not the internal client");
        Expect(!GroundInputPolicy.DriveContextMatches(inner,inner,replacement),"replaced internal client");
        Expect(!GroundInputPolicy.DriveContextMatches(inner,outer,inner),"wrong captured client");
        Expect(!GroundInputPolicy.DriveContextMatches(inner,inner,0),"missing current client");
        Expect(!GroundInputPolicy.DriveContextMatches(0,0,0),"null identity");
        Console.WriteLine("EFP_DRIVE_CONTEXT_IDENTITY_SELFCHECK_PASS (internal callback identity, distinct outer wrapper, replacement and null refusal)");
        var clear=GroundProbe.Clear;var blocked=GroundProbe.Blocked;var unknown=GroundProbe.Unknown;
        foreach(var a in new[]{-1,0,1,2})
        foreach(var b in new[]{-1,0,1,2})
            Expect(GroundInputPolicy.Combine(a,b)==(a is not(0 or 1)||b is not(0 or 1)?unknown:
                a==1&&b==1?clear:blocked),"native result matrix");
        var wall=new Wall(Vector2.UnitX);
        var stop=GroundInputPolicy.Select(1,0,wall);
        Expect(stop==new GroundInputChoice(0,0,GroundInputKind.Stopped),"head-on stop");
        for(int i=0;i<100;i++)
        {
            Expect(GroundInputPolicy.Select(1,0,wall)==stop,"repeat stable stop");
            Expect(GroundInputPolicy.Select(1,1,wall)==new GroundInputChoice(0,1,GroundInputKind.Axis),"requested tangent");
            Expect(GroundInputPolicy.Select(-1,0,wall)==new GroundInputChoice(-1,0,GroundInputKind.Requested),"retreat without latch");
        }
        Expect(GroundInputPolicy.Select(1,1,new Wall(Vector2.UnitX,true)).Kind==GroundInputKind.Stopped,"corner");
        Expect(GroundInputPolicy.Select(1,1,new VerdictProbe(unknown,clear,clear)).Kind==GroundInputKind.NativeFallback,"unknown full");
        Expect(GroundInputPolicy.Select(1,1,new VerdictProbe(blocked,blocked,unknown)).Kind==GroundInputKind.NativeFallback,"unknown axis");
        Expect(GroundInputPolicy.Select(1,-1,new VerdictProbe(blocked,blocked,clear))==new GroundInputChoice(0,-1,GroundInputKind.Axis),"negative requested axis");
        Expect(GroundInputPolicy.Select(-1,-1,new VerdictProbe(clear,blocked,blocked)).Kind==GroundInputKind.Requested,"clear full preferred");
        Expect(GroundInputPolicy.Select(float.NaN,1,wall).Kind==GroundInputKind.NativeFallback,"invalid input");
        Expect(GroundInputPolicy.ValidOrigins(Vector3.Zero,new(.01f,0,0))&&!GroundInputPolicy.ValidOrigins(Vector3.Zero,new(.03f,0,0)),"dual root gate");
        Expect(!GroundInputPolicy.ValidOrigins(new(float.NaN),Vector3.Zero),"invalid origin");
        Expect(GroundInputPolicy.OwnsDrain(true,100,100)&&GroundInputPolicy.OwnsDrain(true,100,1600)&&
            !GroundInputPolicy.OwnsDrain(true,100,1601)&&!GroundInputPolicy.OwnsDrain(true,100,99),"bounded stop drain");
        var continuity=new GroundInputContinuity();
        var axis=continuity.Select(1,1,Vector2.UnitY,100,wall);
        Expect(axis.Kind==GroundInputKind.Axis,"continuity enters tangent");
        Expect(continuity.Select(1,1,Vector2.UnitY,120,new VerdictProbe(blocked,clear,clear))==axis,
            "retain side only while full request is blocked");
        Expect(continuity.Select(1,1,Vector2.UnitY,181,new VerdictProbe(blocked,clear,clear))==
            new GroundInputChoice(1,0,GroundInputKind.Axis),"bounded tangent preference");
        GroundProbeScope? bound=null;
        var start=new GroundProbeScope(1,2,3,4,5,Vector3.Zero,Vector3.Zero,.4f,2);
        Expect(start.Bind(ref bound)&&start.Bind(ref bound),"consistent decision");
        foreach(var changed in new[]{start with {Module=8},start with {Area=8},start with {AreaId=8},
            start with {ActorId=8},start with {Path=8},start with {Actual=Vector3.UnitX},
            start with {Desired=Vector3.UnitX},start with {Radius=.5f},start with {Height=3}})
            Expect(!changed.Bind(ref bound)&&bound==start,"changed input scope refused");
        var outcomes=new[]{clear,blocked,unknown};
        foreach(float f in new[]{-1f,1f})
        foreach(float s in new[]{-1f,1f})
        foreach(bool preferSide in new[]{true,false})
        foreach(var full in outcomes)
        foreach(var forward in outcomes)
        foreach(var side in outcomes)
        {
            continuity.Reset();
            continuity.Select(f,s,Vector2.UnitY,100,preferSide?new VerdictProbe(blocked,blocked,clear):
                new VerdictProbe(blocked,clear,blocked));
            var calls=new System.Collections.Generic.List<Vector2>();
            var next=continuity.Select(f,s,Vector2.UnitY,110,new OrderedProbe(new(full,forward,side),calls));
            var first=preferSide?side:forward;
            var second=preferSide?forward:side;
            int count=first!=blocked?1:full!=blocked?2:3;
            var firstAxis=preferSide?new Vector2(0,s):new Vector2(f,0);
            var secondAxis=new Vector2(f,s)-firstAxis;
            Expect(calls.Count==count&&calls[0]==firstAxis,"fresh retained component");
            if(count>=2)Expect(calls[1]==new Vector2(f,s),"blocked axis rechecks request");
            if(count==3)Expect(calls[2]==secondAxis,"no duplicate blocked axis");
            var expected=first==clear?GroundInputKind.Axis:first==unknown?GroundInputKind.NativeFallback:
                full==clear?GroundInputKind.Requested:full==unknown?GroundInputKind.NativeFallback:
                second==clear?GroundInputKind.Axis:
                second==blocked?GroundInputKind.Stopped:GroundInputKind.NativeFallback;
            var output=expected==GroundInputKind.Axis?(first==clear?firstAxis:secondAxis):
                expected==GroundInputKind.Stopped?Vector2.Zero:new Vector2(f,s);
            Expect(next==new GroundInputChoice(output.X,output.Y,expected),"held diagonal decision");
        }
        continuity.Reset();
        Expect(continuity.Select(1,0,Vector2.UnitY,200,wall).Kind==GroundInputKind.Stopped,"continuity blocked");
        Expect(continuity.Select(1,0,Vector2.UnitY,210,new VerdictProbe(clear,clear,clear)).Kind==GroundInputKind.Stopped,"single clear does not chatter");
        Expect(continuity.Select(1,0,Vector2.UnitY,220,new VerdictProbe(clear,clear,clear)).Kind==GroundInputKind.Requested,"confirmed clear resumes");
        continuity.Reset();
        for(int frame=0;frame<10;frame++)
        {
            var verdict=new VerdictProbe(frame%2==0?blocked:clear,blocked,clear);
            Expect(continuity.Select(1,1,Vector2.UnitY,1000+frame*8,verdict)==axis,"alternating full verdict");
        }
        Expect(continuity.Select(1,1,Vector2.UnitY,1080,new VerdictProbe(clear,clear,clear)).Kind==
            GroundInputKind.Requested,"open edge releases at deadline");
        continuity.Select(1,1,Vector2.UnitY,1090,wall);
        Expect(continuity.Select(-1,-1,Vector2.UnitY,1091,wall).Kind==GroundInputKind.Requested,"no retained reverse");
        continuity.Reset();
        continuity.Select(1,0,Vector2.UnitY,230,wall);
        Expect(continuity.Select(-1,0,Vector2.UnitY,240,wall).Kind==GroundInputKind.Requested,"reverse immediate");
        continuity.Reset();
        continuity.Select(1,0,Vector2.UnitY,250,wall);
        Expect(continuity.Select(1,0,Vector2.UnitY,260,new VerdictProbe(unknown,unknown,unknown)).Kind==GroundInputKind.NativeFallback,"unknown never cached");
        ReleaseMovementChecks();
        Console.WriteLine($"EFP_GROUND_INPUT_POLICY_SELFCHECK_PASS ({n} assertions, exact requested axes, native fallback, no recovery latch)");
    }

    private readonly record struct UnknownSweep(int At):GroundSlide.ISweep
    {
        public GroundProbe Probe(Vector2 d)=>At==0?GroundProbe.Unknown:
            At==1&&d.Y!=0?GroundProbe.Unknown:
            d.X<=0?GroundProbe.Clear:GroundProbe.Blocked;
    }
    private static void ReleaseMovementChecks()
    {
        int n=0;
        void Expect(bool ok,string why){n++;if(!ok)throw new InvalidOperationException("Release movement: "+why);}
        Expect(!GroundSlide.TryResolveBlocked(new(.1f,0),new UnknownSweep(0),out var a)&&a==Vector2.Zero,"unknown prefix");
        Expect(!GroundSlide.TryResolveBlocked(new(.1f,0),new UnknownSweep(1),out a)&&a==Vector2.Zero,"unknown tangent");
        Expect(GroundSlide.TryResolveBlocked(new(.1f,0),new UnknownSweep(2),out a)&&a==Vector2.Zero,"known symmetric stop");
        var good=new ReleaseGroundStopEvidence(true,10,10,100,101,4,4,0,0,7,7,2,true,true,true);
        Expect(ReleaseGroundStopPolicy.Refuse(good),"scoped cancelled continuation");
        foreach(var bad in new[]{good with {FilteredStop=false},good with {Request=11},good with {Epoch=0},
            good with {CurrentEpoch=5},good with {Now=99},good with {Now=350},good with {Remaining=1},
            good with {Rebuild=1},good with {PathSequence=8},good with {Sequence=256},good with {Components=3},
            good with {PathStable=false},good with {RootStable=false},good with {AbortMatched=false}})
            Expect(!ReleaseGroundStopPolicy.Refuse(bad),"unsupported cancellation");
        var before=new ReleaseAbortStamp(1,4,8,100,1,2,3,4,5,Vector3.Zero,new(6,7,8,9,2,0));
        var after=before with {Tick=101,Head=before.Head with {Remaining=0}};
        Expect(ReleaseAbortStamp.Observed(before,after,1),"observed native abort count transition");
        Expect(!ReleaseAbortStamp.Observed(before,after,0),"native failure");
        Expect(!ReleaseAbortStamp.Observed(after,after,1),"already zero not a receipt");
        Expect(!ReleaseAbortStamp.Observed(before,after with {Head=after.Head with {Action=99}},1),"changed head");
        Expect(!ReleaseAbortStamp.Observed(before,after with {Mutation=9},1),"new drive");
        Expect(!ReleaseAbortStamp.Observed(before,after with {Root=Vector3.One},1),"moved during abort");
        Expect(!ReleaseAbortStamp.Observed(before,after with {StopToken=2},1),"new stop");
        Expect(after.Matches(1,4,8,102,1,2,3,4,5,8,9,Vector3.Zero),"exact host continuation");
        Expect(!after.Matches(2,4,8,102,1,2,3,4,5,8,9,Vector3.Zero),"stale stop");
        Expect(!after.Matches(1,5,8,102,1,2,3,4,5,8,9,Vector3.Zero),"controller changed");
        Expect(!after.Matches(1,4,9,102,1,2,3,4,5,8,9,Vector3.Zero),"new host command");
        Expect(!after.Matches(1,4,8,351,1,2,3,4,5,8,9,Vector3.Zero),"expired receipt");
        Expect(!after.Matches(1,4,8,102,1,2,3,4,5,9,9,Vector3.Zero),"different action");
        Expect(!after.Matches(1,4,8,102,1,2,3,4,5,8,10,Vector3.Zero),"different sequence");
        Expect(!after.Matches(1,4,8,102,1,2,3,4,6,8,9,Vector3.Zero),"different buffer");
        Expect(!after.Matches(1,4,8,102,1,2,3,4,5,8,9,Vector3.One),"different root");
        var completion=new ReleaseHostCompletion(10,4,8,100,12,13,1);
        Expect(completion.Matches(10,4,8,101,12,13),"native completion match");
        Expect(!completion.Matches(10,4,9,101,12,13),"new host mutation");
        Expect(!completion.Matches(11,4,8,101,12,13),"new stop");
        Expect(!completion.Matches(10,4,8,350,12,13),"completion expires");
        Expect(!completion.Matches(10,4,8,101,14,13),"other actor");
        var predicted=new ReleaseLocalPrediction(1,2,3,4,5,1000,2,new(.25f,0,0),new(.5f,0,0));
        var fence=new NativePathFence(3,4,5,false);
        bool Match(ReleaseLocalPrediction live,NativePathFence current,int cursor=1000,
            Vector3 actual=default,Vector3 desired=default,bool local=true,bool stop=true,bool host=true)
            =>predicted.Matches(live,current,cursor,actual,desired,local,stop,host);
        Expect(Match(predicted,fence),"two-point local cancellation");
        Expect(Match(predicted,fence with {Mutation=6},1012),"advanced cursor on observed generation");
        Expect(!Match(predicted,fence,1004),"invalid cursor");
        Expect(!Match(predicted with {Generation=6},fence),"same buffer new generation");
        Expect(!Match(predicted with {Second=Vector3.One},fence),"changed waypoint");
        Expect(!Match(predicted,fence with {Busy=true}),"in-flight writer");
        Expect(!Match(predicted,fence with {Epoch=5}),"controller change");
        Expect(!Match(predicted,fence,actual:new(.01f,0,0)),"different roots");
        Expect(!Match(predicted,fence,local:false),"server correction");
        Expect(!Match(predicted,fence,stop:false),"resumed input");
        Expect(!Match(predicted,fence,host:false),"unconfirmed host");
        var one=predicted with {Count=1,Second=default};
        Expect(one.Matches(one,fence,1000,default,default,true,true,true),"single-point local cancellation");
        var slope=predicted with {Second=new(.5f,0,.01f)};
        Expect(!slope.Matches(slope,fence,1000,default,default,true,true,true),"slope delegated to native");
        Vector3 wallRoot=new(0,.5f,1);
        var wallBox=new SampleBodyBox(new(-.1f,.07f,1),new(.1f,.4f,1.2f),true);
        var face=new MotionTriangle(new(-5,0,-2),new(5,0,-2),new(0,0,5));
        bool Approach(Vector2 wish,SampleBodyBox box,MotionTriangle wall,Vector3? desired=null,float distance=.1f)
            =>ReleaseWallPolicy.TryFind(new[]{box},new[]{wall},wallRoot,desired??wallRoot,wish,distance,2,out _);
        Expect(ReleaseWallPolicy.TryFind(new[]{wallBox},new[]{face},wallRoot,wallRoot,-Vector2.UnitY,.1f,2,
            out var bracket)&&bracket.Face==0&&MathF.Abs(bracket.Near.Y-.22f)<.00001f&&
            MathF.Abs(bracket.Beyond.Y+.05f)<.00001f,"appearance-specific approach bracket");
        var closeRoot=new Vector3(0,.15f,1);
        Expect(ReleaseWallPolicy.TryFind(new[]{wallBox},new[]{face},closeRoot,closeRoot,-Vector2.UnitY,.1f,2,
            out var close)&&close.Near.Y>0&&close.Near.Y<closeRoot.Y,"positive bracket close to wall");
        // Rotated vertical wall (x+y=0). The actual body interval reaches it.
        var diagonal=new MotionTriangle(new(-5,5,-2),new(5,-5,-2),new(0,0,5));
        var diagonalRoot=new Vector3(.35f,.35f,1);
        var diagonalBox=new SampleBodyBox(new(.02f,.02f,1),new(.4f,.4f,1.2f),true);
        var inward=Vector2.Normalize(new Vector2(-1,-1));
        Expect(ReleaseWallPolicy.TryFind(new[]{diagonalBox},new[]{diagonal},diagonalRoot,diagonalRoot,
            inward,.1f,2,out _),"rotated vertical wall");
        Expect(!ReleaseWallPolicy.TryFind(new[]{diagonalBox},new[]{diagonal},diagonalRoot,diagonalRoot,
            -inward,.1f,2,out _),"rotated wall retreat");
        var unrelated=new MotionTriangle(new(-5,.2f,-2),new(5,.2f,-2),new(0,.2f,5));
        Expect(ReleaseWallPolicy.TryFind(new[]{wallBox},new[]{unrelated,face},wallRoot,wallRoot,
            -Vector2.UnitY,.1f,2,out var separate)&&separate.Face==1,"unrelated overlap cannot suppress new impact");
        // A real view pyramid can establish a positive wall witness even
        // when the body inventory contributes no usable boxes.
        var corners=new[]{new Vector3(-.02f,.03f,1.6f),new Vector3(.02f,.03f,1.6f),
            new Vector3(.02f,.03f,1.64f),new Vector3(-.02f,.03f,1.64f)};
        Expect(CameraEnvelope.TryCreate(new(0,.08f,1.62f),corners,out var eye),"finite eye witness");
        Expect(ReleaseWallPolicy.TryFind(Array.Empty<SampleBodyBox>(),new[]{face},wallRoot,wallRoot,
            -Vector2.UnitY,.1f,2,out _,eye),"eye-only positive impact");
        Expect(eye.TryTranslate(new(0,-.05f,0),out var overlappingEye),"eye overlap fixture");
        Expect(!ReleaseWallPolicy.TryFind(Array.Empty<SampleBodyBox>(),new[]{face},wallRoot,wallRoot,
            -Vector2.UnitY,.1f,2,out _,overlappingEye),"unknown eye overlap side");
        Expect(ReleaseWallPolicy.TryFind(Array.Empty<SampleBodyBox>(),new[]{face},wallRoot,wallRoot,
            -Vector2.UnitY,.1f,2,out _,overlappingEye,eye),"known-side inward overlap veto");
        Expect(!ReleaseWallPolicy.TryFind(Array.Empty<SampleBodyBox>(),new[]{face},wallRoot,wallRoot,
            Vector2.UnitY,.1f,2,out _,overlappingEye,eye),"known-side retreat left to native");
        Expect(!Approach(Vector2.UnitY,wallBox,face),"retreat never gets new veto");
        Expect(!Approach(Vector2.UnitX,wallBox,face),"parallel movement never gets new veto");
        Expect(!Approach(-Vector2.UnitY,wallBox with {Lo=new(-.1f,-.01f,1)},face),"initial overlap delegated to native");
        Expect(!Approach(-Vector2.UnitY,wallBox with {Lo=new(-.1f,.2f,1)},face),"smaller body does not reach wall");
        var shortWall=new MotionTriangle(new(2,0,-2),new(5,0,-2),new(3,0,5));
        Expect(!Approach(-Vector2.UnitY,wallBox,shortWall),"finite wall endpoint");
        Expect(!Approach(-Vector2.UnitY,wallBox,face,wallRoot+new Vector3(.03f,0,0)),"divergent desired root");
        Expect(!Approach(-Vector2.UnitY,wallBox,face,wallRoot+new Vector3(0,0,.01f)),"different floor");
        Expect(!Approach(-Vector2.UnitY,wallBox,face,distance:.5f),"unsupported lookahead");
        var distantBox=new SampleBodyBox(new(-.1f,.35f,1),new(.1f,.6f,1.2f),true);
        Expect(!Approach(-Vector2.UnitY,distantBox,face,distance:.1f),"short input remains clear");
        Expect(ReleaseWallPolicy.TryFind(new[]{distantBox},new[]{face},wallRoot,wallRoot,-Vector2.UnitY,
            .5f,2,out _,routeSelection:true),"positive collision on native selected route");
        Expect(!ReleaseWallPolicy.TryFind(new[]{distantBox},new[]{face},wallRoot,wallRoot,-Vector2.UnitY,
            1.26f,2,out _,routeSelection:true),"native route work remains bounded");
        Expect(ReleaseWallPolicy.Corroborated(1,0,1,0),"both native brackets must agree");
        foreach(var invalid in new[]{(-1,0,1,0),(1,1,1,0),(1,0,0,0),(1,0,1,-1)})
            Expect(!ReleaseWallPolicy.Corroborated(invalid.Item1,invalid.Item2,invalid.Item3,invalid.Item4),
                "indeterminate or conflicting native bracket");
        var rc3=new Rc3ContactReceipt(1,2,3,4,5,100,wallRoot,Vector3.UnitY,2,bracket);
        bool Rc3Match(Rc3ContactReceipt r,long now=101,int thread=2,long epoch=5,Vector3? root=null,Vector3? facing=null)
            =>r.Matches(3,4,epoch,thread,now,root??wallRoot,facing??Vector3.UnitY);
        Expect(Rc3Match(rc3),"RC3 current numeric contact");
        Expect(!Rc3Match(rc3,now:99)&&!Rc3Match(rc3,now:200),"RC3 receipt age");
        Expect(!Rc3Match(rc3,thread:3)&&!Rc3Match(rc3,epoch:6),"RC3 thread and epoch");
        Expect(!Rc3Match(rc3,root:wallRoot+new Vector3(.001f,0,0))&&
            !Rc3Match(rc3,facing:Vector3.UnitX),"RC3 root and facing");
        Expect(!Rc3Match(rc3 with {Actor=9})&&!Rc3Match(rc3 with {Area=9})&&
            !Rc3Match(rc3 with {Height=float.NaN}),"RC3 actor area height");
        Expect(!Rc3Match(rc3 with {Bracket=bracket with {DesiredNear=Vector3.Zero}}),"RC3 divergent origin");
        Expect(Rc3HostStepPolicy.Chord(wallRoot,wallRoot.X,wallRoot.Y,wallRoot.X,wallRoot.Y-.1f,out _),"RC3 bounded chord");
        Expect(!Rc3HostStepPolicy.Chord(wallRoot,1,wallRoot.Y,1,wallRoot.Y-.1f,out _)&&
            !Rc3HostStepPolicy.Chord(wallRoot,0,wallRoot.Y,0,wallRoot.Y-1,out _),"RC3 wrong origin or long step");
        Expect(Rc3HostStepPolicy.Refuse(1,wallRoot,1,1,true,true),"RC3 positive same-floor veto");
        Expect(!Rc3HostStepPolicy.Refuse(0,wallRoot,1,1,true,true)&&
            !Rc3HostStepPolicy.Refuse(-1,wallRoot,1,1,true,true),"RC3 native refusal and unknown unchanged");
        Expect(!Rc3HostStepPolicy.Refuse(1,wallRoot,1,1,false,true)&&
            !Rc3HostStepPolicy.Refuse(1,wallRoot,1,1,true,false),"RC3 ownership and contact mandatory");
        Expect(!Rc3HostStepPolicy.Refuse(1,wallRoot,1,1.01f,true,true)&&
            !Rc3HostStepPolicy.Refuse(1,new(0,0,-6),-6,-6,true,true),"RC3 slope and missing floor delegated");
        var copiedBoxes=new[]{wallBox};
        var window=new Rc3ContactWindow(rc3,21,copiedBoxes,face,null,null);
        copiedBoxes[0]=distantBox;
        Expect(window.Impact(new(0,-.1f),true)&&!window.Impact(new(0,.1f),true),
            "RC3 immutable geometry copy and positive impact");
        Expect(!window.Impact(new(0,-.3f),true)&&window.Impact(new(0,-.3f),false),"RC3 host vs route bound");
        Expect(window.Matches(3,4,5,21,101,wallRoot,Vector3.UnitY)&&
            !window.Matches(3,4,5,22,101,wallRoot,Vector3.UnitY),"RC3 exact input association");
        var exchange=new Rc3ContactExchange();
        var ticket=exchange.Read();exchange.Revoke();
        Expect(!exchange.Publish(ticket,window),"RC3 revocation defeats in-flight publication");
        ticket=exchange.Read();
        Expect(exchange.Publish(ticket,window)&&!exchange.Current(ticket),"RC3 publication consumes ticket");
        var published=exchange.Read();
        Expect(ReferenceEquals(published.Window,window)&&exchange.Current(published),"RC3 immutable publication visible");
        exchange.Revoke();
        Expect(!exchange.Current(published)&&exchange.Read().Window==null,"RC3 stale reader rejected");
        var predictedRc3=new Rc3PredictionStamp(21,5,1,7,3,4,wallRoot,wallRoot+new Vector3(0,-.1f,0),default,1);
        var pendingRc3=new Rc3RefusalReceipt(21,5,8,9,100,3,4,wallRoot,new(0,-.1f),window);
        Expect(!pendingRc3.Matches(predictedRc3,predictedRc3,8,101)&&!pendingRc3.CanReconcile(predictedRc3),"RC3 nested veto not completion");
        Expect(pendingRc3.ConfirmUpdate(10,3,3,wallRoot,wallRoot)==null&&
            pendingRc3.ConfirmUpdate(9,1,3,wallRoot,wallRoot)==null&&
            pendingRc3.ConfirmUpdate(9,3,3,wallRoot,wallRoot+Vector3.UnitX)==null,"RC3 wrong call result or displacement");
        var refusal=pendingRc3.ConfirmUpdate(9,3,3,wallRoot,wallRoot)!;
        Expect(refusal!=null&&refusal.UpdateConfirmed&&refusal.ConfirmUpdate(9,3,3,wallRoot,wallRoot)==null,"RC3 one confirmed native update");
        Expect(refusal.Matches(predictedRc3,predictedRc3,8,101)&&refusal.PredictionConflicts(predictedRc3),
            "RC3 exact confirmed host refusal conflicts with inward prediction");
        Expect(!refusal.Matches(predictedRc3,predictedRc3 with {Generation=8},8,101)&&
            !refusal.Matches(predictedRc3,predictedRc3,9,101)&&
            !refusal.Matches(predictedRc3,predictedRc3,8,200),"RC3 generation mutation and age fences");
        Expect(!refusal.PredictionConflicts(predictedRc3 with {First=wallRoot+Vector3.UnitX*.1f}),
            "RC3 tangent is not a prediction conflict");
        Expect(refusal.CanReconcile(predictedRc3),"RC3 single inward endpoint");
        Expect(refusal.CanReconcile(predictedRc3 with {Count=2,First=wallRoot,Second=predictedRc3.First})&&
            refusal.CanReconcile(predictedRc3 with {Count=2,Second=predictedRc3.First}),"RC3 origin-prefixed or duplicated endpoint");
        Expect(!refusal.CanReconcile(predictedRc3 with {Count=2,Second=wallRoot+Vector3.UnitX*.1f})&&
            !refusal.CanReconcile(predictedRc3 with {Count=2,Second=predictedRc3.First+Vector3.UnitZ*.01f}),"RC3 distinct tangent and different floor preserved");
        Expect(!refusal.CanReconcile(predictedRc3 with {First=wallRoot+Vector3.UnitY*.1f})&&
            !refusal.CanReconcile(predictedRc3 with {First=wallRoot}),"RC3 retreat and already stopped unchanged");
        foreach(var foreign in new[]{predictedRc3 with {Input=22},predictedRc3 with {Actor=5},
            predictedRc3 with {Area=6},predictedRc3 with {Epoch=6},predictedRc3 with {Root=wallRoot+Vector3.UnitX}})
            Expect(!refusal.PredictionConflicts(foreign)&&!refusal.CanReconcile(foreign),"foreign prediction ignored");
        var plan=predictedRc3 with {Root=Vector3.Zero,First=Vector3.UnitX};
        var lease=new NativePathFence(1,5,7,false);
        PredictionOutcome Compare(Rc3PredictionStamp p,Vector3 end,bool refused=false)=>
            Rc3PredictionReview.Compare(p,p,lease,lease,21,5,3,4,Vector3.Zero,end,refused);
        foreach(var p in new[]{plan,plan with {Count=2,Second=plan.First},
            plan with {Count=2,First=plan.Root,Second=plan.First}})
        {
            Expect(Compare(p,plan.First)==PredictionOutcome.Endpoint,"exact endpoint");
            Expect(Compare(p,plan.First*.5f)==PredictionOutcome.Partial,"short host step");
            Expect(Compare(p,plan.First*2)==PredictionOutcome.Beyond,"host beyond waypoint");
            Expect(Compare(p,Vector3.UnitY)==PredictionOutcome.Redirected,"turned");
            Expect(Compare(p,-plan.First)==PredictionOutcome.Redirected,"opposite");
            Expect(Compare(p,Vector3.Zero)==PredictionOutcome.NoTravel,"stationary host");
            Expect(Compare(p,Vector3.Zero,true)==PredictionOutcome.Refused,"native refusal");
            Expect(Compare(p,plan.First,true)==PredictionOutcome.MovedOnRefusal,"moved despite refusal");
        }
        Expect(Compare(plan with {Count=2,Second=Vector3.UnitY},plan.First)==PredictionOutcome.MultipleLegs,"keep tangent");
        Expect(Compare(plan with {First=plan.Root},plan.Root)==PredictionOutcome.StationaryPlan,"zero intent");
        Expect(Compare(plan with {Root=new(float.Epsilon,0,0)},plan.First)==PredictionOutcome.DifferentRoot,"no snapping");
        Expect(Compare(plan,Vector3.UnitZ)==PredictionOutcome.DifferentFloor,"host floor changed");
        Expect(Compare(plan,new(float.NaN))==PredictionOutcome.Invalid,"bad host readback");
        Expect(Compare(default,plan.First)==PredictionOutcome.Missing,"no captured plan");
        foreach(var changed in new[]{lease with {Watch=2},lease with {Epoch=6},lease with {Mutation=8},lease with {Busy=true}})
            Expect(Rc3PredictionReview.Compare(plan,plan,lease,changed,21,5,3,4,plan.Root,plan.First,false)==
                PredictionOutcome.Stale,"invalidated while native ran");
        Expect(Rc3PredictionReview.Compare(plan,plan with {Generation=8},lease,lease,21,5,3,4,plan.Root,plan.First,false)==
            PredictionOutcome.Stale,"replaced prediction");
        var schedule=new Rc3ScheduleState();
        schedule.Begin(10);
        Expect(!schedule.Current(10,10,1,false)&&schedule.Enter(true)&&schedule.Current(10,10,1,true),"RC3 client before host");
        Expect(!schedule.Current(10,10,1,false)&&!schedule.Current(10,11,1,true)&&!schedule.Current(10,10,2,true),"RC3 phase epoch overlap fences");
        schedule.Leave(true);
        Expect(schedule.Enter(false)&&schedule.Current(10,10,1,false)&&!schedule.Current(9,10,1,false),"RC3 exact host interval");
        schedule.Leave(false);
        Expect(!schedule.Current(10,10,1,false)&&!schedule.Enter(false),"RC3 repeated server phase rejected");
        schedule.Begin(11);
        Expect(!schedule.Enter(false)&&!schedule.Enter(true),"RC3 reversed phase poisons update");
        schedule.Begin(12);schedule.Enter(true);
        Expect(!schedule.Enter(true)&&!schedule.Current(12,12,1,true),"RC3 nested client rejected");
        schedule.Begin(13);schedule.Enter(true);schedule.Leave(true);schedule.Enter(false);schedule.Poison();
        Expect(!schedule.Current(13,13,1,false),"RC3 invalidated host interval");
        var tileRoot=new Vector3(14,44.3f,4.2f);
        var tileNear=new Vector3(14,44.15f,4.2f);
        var tileFar=new Vector3(14,43.95f,4.2f);
        var tileBracket=new ReleaseWallBracket(0,tileNear,tileFar,tileNear,tileFar);
        Expect(Rc3HostStepPolicy.TileBracket(tileRoot,new(0,-.1f),tileBracket,out int tx,out int ty)&&tx==1&&ty==4,
            "RC3 same interior tile bracket");
        Expect(!Rc3HostStepPolicy.TileBracket(tileRoot,new(0,-.1f),tileBracket with {Beyond=new(14,39.95f,4.2f),DesiredBeyond=new(14,39.95f,4.2f)},out _,out _),
            "RC3 cross tile rejected");
        Expect(!Rc3HostStepPolicy.TileBracket(tileRoot,new(0,-.1f),tileBracket with {Beyond=new(14,40.01f,4.2f),DesiredBeyond=new(14,40.01f,4.2f)},out _,out _),
            "RC3 seam rejected");
        Expect(!Rc3HostStepPolicy.TileBracket(tileRoot,new(0,-.1f),tileBracket with {Beyond=tileFar+Vector3.UnitZ,DesiredBeyond=tileFar+Vector3.UnitZ},out _,out _),
            "RC3 changed floor rejected");
        Expect(Rc3HostStepPolicy.TileCorroborated(1,0,1,true,4.2f,4.2f),"RC3 positive native tile bracket");
        Expect(!Rc3HostStepPolicy.TileCorroborated(1,0,0,true,4.2f,4.2f)&&
            !Rc3HostStepPolicy.TileCorroborated(1,0,1,false,4.2f,4.2f)&&
            !Rc3HostStepPolicy.TileCorroborated(1,-1,1,true,4.2f,4.2f)&&
            !Rc3HostStepPolicy.TileCorroborated(1,0,1,true,4.2f,4.3f),"RC3 ambiguous or stale native tile result");
        // Original TCN01_C02_01 WOK face 38, saved tile (14,4),
        // orientation 3, height 1. The box and chord are controlled test
        // inputs, not reconstructed live actor geometry or a native replay.
        var incidentRoot=new Vector3(141.5623779296875f,44.114688873291016f,4.199999809265137f);
        var incidentFace=new MotionTriangle(new(143.2237f,44,4.2f),new(140,44,4.2f),new(140,44,7.2f));
        var incidentBox=new SampleBodyBox(new(141.48f,44.04f,4.9f),new(141.65f,44.18f,5.1f),true);
        Vector2 incidentDelta=new(0,-.08f);
        Expect(ReleaseWallPolicy.TryFind(new[]{incidentBox},new[]{incidentFace},incidentRoot,incidentRoot,
            -Vector2.UnitY,.08f,2,out var incidentBracket,routeSelection:true),
            "RC3 original Peninsula finite face and controlled inward impact");
        Expect(Rc3HostStepPolicy.TileBracket(incidentRoot,incidentDelta,incidentBracket,out int ix,out int iy)&&ix==14&&iy==4,
            "RC3 original incident inside one tile");
        Expect(Rc3HostStepPolicy.Refuse(1,incidentRoot,incidentRoot.Z,incidentRoot.Z,true,
            Rc3HostStepPolicy.TileCorroborated(1,0,1,true,incidentRoot.Z,incidentRoot.Z)),
            "RC3 integrated positive contract with simulated native bracket");
        Expect(!ReleaseWallPolicy.TryFind(new[]{incidentBox},new[]{incidentFace},incidentRoot,incidentRoot,
            Vector2.UnitY,.08f,2,out _,routeSelection:true)&&
            !ReleaseWallPolicy.TryFind(new[]{incidentBox},new[]{incidentFace},incidentRoot,incidentRoot,
            Vector2.UnitX,.08f,2,out _,routeSelection:true),"RC3 original face retreat and tangent delegated");
        var penetrated=incidentBox with {Lo=new(141.48f,43.99f,4.9f)};
        Expect(!ReleaseWallPolicy.TryFind(new[]{penetrated},new[]{incidentFace},incidentRoot,incidentRoot,
            -Vector2.UnitY,.08f,2,out _,routeSelection:true),"RC3 existing body overlap needs recovery, not a new-impact veto");
        Expect(Rc3OverlapPolicy.TryFind(new[]{penetrated},new[]{incidentFace},incidentRoot,incidentDelta,2,out var overlapBracket)&&
            overlapBracket.ReliefWitness is Vector3 relief&&relief.Y>incidentRoot.Y&&
            Rc3HostStepPolicy.TileBracket(incidentRoot,incidentDelta,overlapBracket,out _,out _),
            "RC3C original incident initial overlap inward with bounded outward witness");
        Expect(!Rc3OverlapPolicy.TryFind(new[]{penetrated},new[]{incidentFace},incidentRoot,-incidentDelta,2,out _)&&
            !Rc3OverlapPolicy.TryFind(new[]{penetrated},new[]{incidentFace},incidentRoot,new(.08f,0),2,out _),
            "RC3C retreat and tangent remain native");
        Expect(!Rc3OverlapPolicy.TryFind(new[]{incidentBox},new[]{incidentFace},incidentRoot,incidentDelta,2,out _),
            "RC3C no overlap is not recovery");
        var reverseIncident=new MotionTriangle(incidentFace.C,incidentFace.B,incidentFace.A);
        Expect(Rc3OverlapPolicy.TryFind(new[]{penetrated},new[]{reverseIncident},incidentRoot,incidentDelta,2,out var reversedOverlap)&&
            reversedOverlap==overlapBracket,"RC3C winding-independent corroboration direction");
        var opposed=new MotionTriangle(new(140,44.16f,4.2f),new(143,44.16f,4.2f),new(140,44.16f,7.2f));
        Expect(!Rc3OverlapPolicy.TryFind(new[]{penetrated},new[]{incidentFace,opposed},incidentRoot,incidentDelta,2,out _),
            "RC3C opposed wall prevents hypothetical escape proof");
        Expect(!Rc3OverlapPolicy.TryFind(new[]{penetrated with {Lo=new(141.48f,43.1f,4.9f)}},new[]{incidentFace},
            incidentRoot,incidentDelta,2,out _),"RC3C bounded witness not arbitrary push");
        var overlapReceipt=rc3 with {Root=incidentRoot,Bracket=overlapBracket,HostTile=true};
        var overlapCopy=new Rc3ContactWindow(overlapReceipt,21,new[]{penetrated},incidentFace,null,null);
        Expect(!overlapCopy.Impact(incidentDelta,true),"RC3C partial face copy cannot authorize reconciliation");
        var overlapConfirmed=new Rc3RefusalReceipt(21,5,8,9,100,3,4,incidentRoot,incidentDelta,overlapCopy)
            .ConfirmUpdate(9,3,3,incidentRoot,incidentRoot)!;
        var overlapPrediction=predictedRc3 with {Root=incidentRoot,First=incidentRoot+new Vector3(incidentDelta,0)};
        Expect(overlapConfirmed.UpdateConfirmed&&!overlapConfirmed.Matches(overlapPrediction,overlapPrediction,8,101)&&
            !overlapConfirmed.CanReconcile(overlapPrediction),"RC3C confirmed refusal still cannot edit prediction");
        Expect(Rc3OverlapPolicy.ClientVeto(1,1,1,0,1,1,true),"RC3C.2 confirmed native-clear inward input stops");
        Expect(!Rc3OverlapPolicy.ClientVeto(0,1,1,0,1,1,true)&&
            !Rc3OverlapPolicy.ClientVeto(1,-1,1,0,1,1,true)&&
            !Rc3OverlapPolicy.ClientVeto(1,1,1,0,0,1,true)&&
            !Rc3OverlapPolicy.ClientVeto(1,1,1,0,-1,1,true)&&
            !Rc3OverlapPolicy.ClientVeto(1,1,1,0,1,0,true)&&
            !Rc3OverlapPolicy.ClientVeto(1,1,1,1,1,1,true)&&
            !Rc3OverlapPolicy.ClientVeto(1,1,1,0,1,1,false),"RC3C.2 native refusal unknown outward and stale proof never promoted");
        var recoveryWall=new Wall(-Vector2.UnitX);
        var recoveryInput=new GroundInputContinuity();
        Expect(recoveryInput.Select(-1,0,Vector2.UnitX,100,recoveryWall).Kind==GroundInputKind.Stopped,
            "RC3C.2 inward input enters existing stop pipeline");
        Expect(recoveryInput.Select(1,0,Vector2.UnitX,101,recoveryWall)==new GroundInputChoice(1,0,GroundInputKind.Requested),
            "RC3C.2 fresh requested retreat is not latched by inward stop");
        var diagonalWish=Vector2.Normalize(new Vector2(1,-1));
        Expect(ReleaseWallPolicy.TryFind(new[]{incidentBox},new[]{incidentFace},incidentRoot,incidentRoot,
            diagonalWish,.1f,2,out var slideBracket),"RC3D original finite diagonal impact");
        Expect(Rc3SlidePolicy.TrySelect(new[]{incidentBox},new[]{incidentFace},null,null,incidentRoot,
            Vector2.UnitX,Vector2.UnitX,-1,1,.1f,2,slideBracket,out var contactSlide,out var tangentDirection)&&
            contactSlide==new GroundInputChoice(0,1,GroundInputKind.ContactTangent)&&tangentDirection==Vector2.UnitX,
            "RC3D supported requested tangent selected");
        Expect(!Rc3SlidePolicy.TrySelect(new[]{penetrated},new[]{incidentFace},null,null,incidentRoot,
            Vector2.UnitX,Vector2.UnitX,-1,1,.1f,2,slideBracket,out _,out _),"RC3D initial overlap not a slide permit");
        var skewRight=Vector2.Normalize(new Vector2(1,-.2f));
        Expect(!Rc3SlidePolicy.TrySelect(new[]{incidentBox},new[]{incidentFace},null,null,incidentRoot,
            Vector2.UnitX,skewRight,-1,1,.1f,2,slideBracket,out _,out _),"RC3D direction into wall rejected");
        var sideWall=new MotionTriangle(new(141.70f,43,4.2f),new(141.70f,46,4.2f),new(141.70f,43,7.2f));
        Expect(!Rc3SlidePolicy.TrySelect(new[]{incidentBox},new[]{incidentFace,sideWall},null,null,incidentRoot,
            Vector2.UnitX,Vector2.UnitX,-1,1,.1f,2,slideBracket,out _,out _),"RC3D new contact along tangent rejected");
        Expect(Rc3SlidePolicy.NativeBlockedBracket(0,0,1,0,true)&&
            !Rc3SlidePolicy.NativeBlockedBracket(1,0,1,0,true)&&
            !Rc3SlidePolicy.NativeBlockedBracket(0,0,1,-1,true)&&
            !Rc3SlidePolicy.NativeBlockedBracket(0,0,1,0,false),"RC3D.2 native refusal alternate candidate only");
        Expect(Rc3NativeTangentPolicy.TryProject(diagonalWish*.1f,0,1,out var projectedStep)&&
            MathF.Abs(projectedStep.X-.07071068f)<1e-6f&&projectedStep.Y==0,
            "RC3D.2 preserve projected length rather than normalize");
        float[] nativeLengths={.1f,.1f,.1f,.1f,.1f,.1f,.1f,.1f};
        Expect(Rc3NativeTangentPolicy.Assess(projectedStep,900,nativeLengths)==Rc3VectorFit.DirectionOnly,
            "RC3D.2 matching direction does not prove matching speed");
        nativeLengths[2]=projectedStep.Length();
        Expect(Rc3NativeTangentPolicy.Assess(projectedStep,900,nativeLengths)==Rc3VectorFit.ExactWithinTolerance,
            "RC3D.2 supplied matching native length and direction");
        Expect(Rc3NativeTangentPolicy.Assess(projectedStep,600,nativeLengths)==Rc3VectorFit.Unrepresentable,
            "RC3D.2 arbitrary wall angle not representable with fixed facing");
        Expect(Rc3NativeTangentPolicy.Assess(Vector2.Zero,900,nativeLengths)==Rc3VectorFit.Hold&&
            Rc3NativeTangentPolicy.Assess(projectedStep,3600,nativeLengths)==Rc3VectorFit.Invalid&&
            !Rc3NativeTangentPolicy.TryProject(Vector2.UnitY,0,1,out _),
            "RC3D.2 head-on hold and invalid heading");
        Expect(Rc3NativeTangentPolicy.TryProject(diagonalWish*.1f,0,-1,out var reversedProjection)&&
            reversedProjection==projectedStep,"RC3D.2 winding-independent projected length");
        var tooManyBoxes=new SampleBodyBox[ReleaseWallPolicy.MaxBoxes+1];
        Expect(!ReleaseWallPolicy.TryFind(tooManyBoxes,new[]{face},wallRoot,wallRoot,-Vector2.UnitY,.1f,2,out _),
            "bounded positive query");
        Console.WriteLine($"EFP_RELEASE_MOVEMENT_PASS ({n} assertions; local unknown preservation and restricted host stop predicate)");
    }

}

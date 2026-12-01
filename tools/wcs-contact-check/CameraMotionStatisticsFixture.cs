using System;
using System.Numerics;
using CX.Services.WorldCollision;

internal static class CameraMotionStatisticsFixture
{
    internal static void Check()
    {
        var stats=new CameraMotionStatistics();
        string? summary=null;
        int emitted=0;
        var a=new Vector3(0,.05f,0); var b=new Vector3(0,1,0);
        for(int i=0;i<40000;i++)
            if(stats.Record(100+i/100,1,1,1,a,a,b,new(MotionDecision.Clear,b),2) is { } line)
            { emitted++; summary=line; }
        Expect(emitted<=5,"repetitive logging bounded");
        summary=stats.Record(600,2,2,1,a,a,b,new(MotionDecision.ContactEscape,b,"retreat"),3);
        Expect(summary!=null && summary.Contains("total=40001") && summary.Contains("ContactEscape=1") &&
            summary.Contains("first_retreat="),"first retreat and lifetime count retained");
        stats.Record(601,3,3,0,a,a,a,new(MotionDecision.InitialContact,a,"inward_contact"),4);
        stats.Record(602,4,4,0,a,a,b,new(MotionDecision.Pending,a,"history_unverified"),1);
        stats.Record(603,5,5,1,a,a,b,new(MotionDecision.ContactEscape,b,"retreat"),3);
        summary=stats.Flush(1600);
        Expect(summary!=null && summary.Contains("total=40004") && summary.Contains("reason_retreat=2") &&
            summary.Contains("reason_history_unverified=1") && summary.Contains("last_retreat=[tick:603"),
            "flush retains tail and pending cause");
        Expect(stats.Flush(1700)==null,"no redundant flush");
        Console.WriteLine("WCS_CAMERA_MOTION_STATISTICS_SELFCHECK_PASS");
    }
    private static void Expect(bool ok,string label)
    {
        if(!ok) throw new InvalidOperationException("Motion statistics: "+label);
    }
}

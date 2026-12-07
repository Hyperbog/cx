using System;
using CX.Services.WorldCollision;

internal static class NativeDriveOrderFixture
{
    internal static void Check()
    {
        int n=0;
        void Expect(bool ok,string label){n++;if(!ok)throw new InvalidOperationException("Native order: "+label);}
        Expect(new DriveInputAssociation(1,true,false).Active,"effective held");
        Expect(!new DriveInputAssociation(1,true,true).Active,"release grace");
        Expect(!new DriveInputAssociation(1,false,false).Active,"zero input");
        Expect(!new DriveInputAssociation(0,true,false).Active,"missing association");
        var scope=new NativeDriveCallScope { HostSerial=3,ClientSerial=5,Area=7,Path=9 };
        Expect(scope.Begin(8)==0&&scope.Calls==0,"other area");
        for(int i=1;i<=NativeDriveCallScope.DetailLimit;i++)Expect(scope.Begin(7)==i,"ordered nested call");
        Expect(scope.Begin(7)==0&&scope.Calls==17,"bounded detail");
        var saved=scope;scope=default;
        Expect(scope.Begin(7)==0,"inactive scope");
        scope=saved;Expect(scope.Begin(7)==0&&scope.Calls==18,"restore outer counter");
        scope.Calls=int.MaxValue;
        Expect(scope.Begin(7)==0&&scope.Calls==int.MaxValue,"counter saturation");
        Console.WriteLine($"EFP_NATIVE_DRIVE_ORDER_SELFCHECK_PASS ({n} assertions, association only, no native authorization)");
    }
}

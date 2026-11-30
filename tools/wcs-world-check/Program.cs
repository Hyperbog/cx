using System;
using CX.Alloy.Db;

if (!HitTestCheck.RunCameraGeometryReview())
    throw new InvalidOperationException("WCS full scene geometry integration failed");
Console.WriteLine("WCS_FULL_SCENE_REVIEW_PASS");

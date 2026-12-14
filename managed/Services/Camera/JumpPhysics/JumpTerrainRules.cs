using System;
using CX.Alloy.Db;
using CX.Engine;
using CX.Framework;

namespace CX.Services.Camera;

// Existing engine table API (see RigMap); no guessed offsets or stock material allowlist.
internal static unsafe class JumpTerrainRules
{
    private static IntPtr _rules;
    private static bool _ready;
    internal static void Init(ExtenderLog log)
    {
        _ready = false;
        if (!EngineLayout.Require(log, "JumpTerrainRules", "CNWRules", "CTwoDimArrays", "C2DA",
            "CNWCObject", "CNWCCreature", "CNWCModule", "CNWCArea") ||
            !SymbolMap.Require(log, "JumpTerrainRules", SymbolMap.Rules, SymbolMap.TwoDimGetCached2DA,
            SymbolMap.C2DAGetINTEntry, SymbolMap.ExoStringInit, SymbolMap.ExoStringDtor)) return;
        _rules = Native.Sym(SymbolMap.Rules);
        _ready = _rules != IntPtr.Zero && EngineFn.TwoDimGetCached2DA != null &&
            EngineFn.C2DAGetINTEntry != null && EngineFn.ExoStringInit != null && EngineFn.ExoStringDtor != null;
    }

    internal static (IntPtr Area, uint Scene) Scope(IntPtr module, IntPtr creature)
    {
        if (!_ready || !CX.Alloy.Renderer.On || module == IntPtr.Zero || creature == IntPtr.Zero ||
            CameraService.Module() != module || CameraService.PlayerCreature() != creature) return default;
        var area = new CNWCModule(module).CurrentArea;
        if (area.IsNull || new CNWCObject(creature).AreaPtr != area.Ptr ||
            new CNWCCreature(creature).Area != area.Id) return default;
        var scene = DbScene.World();
        return !scene.IsNull && SceneDb.Scenes.Valid(scene) && SceneDb.SceneIsWorld[scene.Index]
            ? (area.Ptr, scene.Value) : default;
    }

    internal static bool Local(IntPtr module, IntPtr creature, (IntPtr Area, uint Scene) scope)
    {
        if (scope.Area == IntPtr.Zero || scope.Scene == 0 || Scope(module, creature) != scope) return false;
        var c = new CNWCCreature(creature);
        return c.CorrectionMs == 0 && c.PathFromServer == 0;
    }

    internal static bool Walkable(int surface) => TryWalkable(surface, out bool walkable) && walkable;

#if CX_CLEARANCE_PREVIEW || CX_CAMERA_MOTION_REVIEW
    internal
#else
    private
#endif
    static bool TryWalkable(int surface, out bool walkable)
    {
        walkable = false;
        if (!_ready || surface < 0 || surface >= 64 || surface == HitQuery.TriggerSurface) return false;
        IntPtr rules = *(IntPtr*)_rules;
        IntPtr arrays = rules == IntPtr.Zero ? IntPtr.Zero : new CNWRules(rules).TwoDimArrays;
        if (arrays == IntPtr.Zero) return false;
        ExoStringRec name = default;
        fixed (byte* n = "surfacemat\0"u8) EngineFn.ExoStringInit((IntPtr)(&name), n, uint.MaxValue);
        IntPtr table = EngineFn.TwoDimGetCached2DA(arrays, (IntPtr)(&name), 0);
#if WINDOWS
        name = default; // Win64 callee consumes the by-value string, as in RigMap.
#endif
        EngineFn.ExoStringDtor((IntPtr)(&name));
        if (table == IntPtr.Zero || surface >= new C2DA(table).Rows) return false;
        ExoStringRec col = default;
        fixed (byte* n = "Walk\0"u8) EngineFn.ExoStringInit((IntPtr)(&col), n, uint.MaxValue);
        try
        {
            int value = 0;
            if (EngineFn.C2DAGetINTEntry(table, surface, (IntPtr)(&col), &value) == 0 || value is not (0 or 1))
                return false;
            walkable = value == 1;
            return true;
        }
        finally { EngineFn.ExoStringDtor((IntPtr)(&col)); }
    }
}

using System;
using System.Collections.Generic;
using System.Numerics;

namespace CX.Alloy.Db;

/// <summary>The arena read back on the HOST, for consumers that want triangles rather than a draw -- today the
/// acoustic scene and the lightmap charter. It reads the arena's own mirrors, so it costs no GL call and no
/// readback, which the driver would answer by waiting out the whole queued frame.</summary>
public static unsafe partial class MeshArena
{
    /// <summary>Append <paramref name="range"/>'s finest triangle list to <paramref name="verts"/> (xyz triples,
    /// MESH space -- the instance matrix is the caller's business) and its triangles to <paramref name="tris"/>,
    /// each index biased by where this range's vertices landed. False = gone or no triangles, nothing appended.
    /// Cold, off the render thread, so it takes the live table under the lock rather than the draw snapshot.</summary>
#if CX_CONTACT_CAPTURE
    internal static bool HostRangeMatches(int range,int generation)
    {
        lock(_gate)return Alive(range)&&_ranges[range].Gen==generation&&_ranges[range].Refs>0;
    }

    // Read positive influences from the effective arena, including stitched weights.
    // L1 radius in each bone's bind space; mathematical/sample reference only.
    internal static bool HostSkinInfluenceRadii(int range,ReadOnlySpan<Matrix4x4> binds,
        ulong resolved,Span<double> radii,ref int work,int budget,out ulong used,out int generation,out double weightUpper)
    {
        used=0;generation=0;weightUpper=0;radii.Clear();
        if(binds.Length!=64||radii.Length!=64)return false;
        lock(_gate)
        {
            if(!Alive(range))return false;
            ref Range r=ref _ranges[range];
            if(!IsSkinned(r.Format)||r.NV<=0||r.Cnt0<3||r.Cnt0%3!=0)return false;
            int stride=StrideOf[(int)r.Format];var mirror=_sect[(int)r.Format].Mirror;
            long at=(long)r.Off0/2;
            if(r.Base<0||((long)r.Base+r.NV)*stride>mirror.Length||at<0||
                at+r.Cnt0>_idx.High||at+r.Cnt0>_idx.Mirror.Length)return false;
            if((long)work+4L*r.NV+r.Cnt0>budget){work=budget;return false;}
            for(long k=0;k<r.Cnt0;k++){work++;if(_idx.Mirror[at+k]>=r.NV)return false;}
            for(int v=0;v<r.NV;v++)
            {
                int o=(r.Base+v)*stride;uint packed=BitConverter.SingleToUInt32Bits(mirror[o+10]);
                var p=new Vector3(mirror[o],mirror[o+1],mirror[o+2]);
                if(!float.IsFinite(p.X)||!float.IsFinite(p.Y)||!float.IsFinite(p.Z))return false;
                double total=0,upper=0;
                for(int j=0;j<4;j++)
                {
                    work++;float w=mirror[o+11+j];if(!float.IsFinite(w)||w<0)return false;
                    total+=w;if(w==0)continue;
                    upper=Math.BitIncrement(upper+w);
                    int b=(int)((packed>>(8*j))&255);
                    if(b>=64||(resolved&(1UL<<b))==0)return false;
                    if(!CX.Services.WorldCollision.PosedIntervalReference.BindRadius(p,binds[b],out double radius))return false;
                    radii[b]=Math.Max(radii[b],radius);used|=1UL<<b;
                }
                if(Math.Abs(total-1)>1e-5)return false;
                weightUpper=Math.Max(weightUpper,upper);
            }
            generation=r.Gen;return used!=0;
        }
    }

    // Numeric CPU sample about the actor origin, from effective arena
    // bytes. No future palette or GPU arithmetic assumption.
    internal static bool HostNumericRadius(int range,bool skin,ReadOnlySpan<Matrix4x4> palette,
        Matrix4x4 world,Vector3 origin,ref int work,int budget,out double radius,out int generation)
        =>HostNumericBounds(range,skin,palette,world,origin,ref work,budget,out radius,out generation,out _,out _);

    internal static bool HostNumericBounds(int range,bool skin,ReadOnlySpan<Matrix4x4> palette,
        Matrix4x4 world,Vector3 origin,ref int work,int budget,out double radius,out int generation,out Vector3 lo,out Vector3 hi,
        bool skipOversized=false)
    {
        radius=0;generation=0;lo=new(float.MaxValue);hi=new(float.MinValue);
        lock(_gate)
        {
            if(!Alive(range))return false;
            ref Range r=ref _ranges[range];
            if(IsSkinned(r.Format)!=skin||r.NV<=0||r.Cnt0<3||r.Cnt0%3!=0)return false;
            int stride=StrideOf[(int)r.Format];var mirror=_sect[(int)r.Format].Mirror;
            long at=(long)r.Off0/2;
            if(r.Base<0||((long)r.Base+r.NV)*stride>mirror.Length||at<0||
                at+r.Cnt0>_idx.High||at+r.Cnt0>_idx.Mirror.Length)return false;
            // Charge conservatively for all dot products and interval ops.
            long cost=(skin?512L:96L)*r.NV+r.Cnt0;
            // A positive-only caller can skip an oversized mesh without
            // spending a budget on vertices that were never read.
            if(cost>budget-(long)work){if(!skipOversized)work=budget;return false;}
            work+=(int)cost;
            for(long k=0;k<r.Cnt0;k++)if(_idx.Mirror[at+k]>=r.NV)return false;
            for(int v=0;v<r.NV;v++)
            {
                int o=(r.Base+v)*stride;Vector3 p=new(mirror[o],mirror[o+1],mirror[o+2]);
                uint slots=skin?BitConverter.SingleToUInt32Bits(mirror[o+10]):0;
                Vector4 weights=skin?new(mirror[o+11],mirror[o+12],mirror[o+13],mirror[o+14]):default;
                if(!CX.Services.WorldCollision.FloatContainment.SampleBounds(p,skin,slots,weights,
                    palette,world,origin,out double bound,out var vLo,out var vHi))return false;
                radius=Math.Max(radius,bound);lo=Vector3.Min(lo,vLo);hi=Vector3.Max(hi,vHi);
            }
            generation=r.Gen;return true;
        }
    }

    // Effective rigid range, all vertices (including lower LOD subsets).
    // Do not infer rigid geometry from the model's authored bounding box.
    internal static bool HostRigidRadius(int range,ref int work,int budget,out double radius,out int generation)
    {
        radius=0;generation=0;
        lock(_gate)
        {
            if(!Alive(range))return false;
            ref Range r=ref _ranges[range];
            if(IsSkinned(r.Format)||r.NV<=0||r.Cnt0<3||r.Cnt0%3!=0)return false;
            int stride=StrideOf[(int)r.Format];var mirror=_sect[(int)r.Format].Mirror;
            long at=(long)r.Off0/2;
            if(r.Base<0||((long)r.Base+r.NV)*stride>mirror.Length||at<0||
                at+r.Cnt0>_idx.High||at+r.Cnt0>_idx.Mirror.Length)return false;
            if((long)work+r.NV+r.Cnt0>budget){work=budget;return false;}
            for(long k=0;k<r.Cnt0;k++){work++;if(_idx.Mirror[at+k]>=r.NV)return false;}
            double max=0;
            for(int v=0;v<r.NV;v++)
            {
                work++;int o=(r.Base+v)*stride;
                if(!CX.Services.WorldCollision.PosedIntervalReference.BindRadius(
                    new Vector3(mirror[o],mirror[o+1],mirror[o+2]),Matrix4x4.Identity,out double d))return false;
                max=Math.Max(max,d);
            }
            radius=max;generation=r.Gen;return true;
        }
    }

    // Read the effective interleave, not ModelDef.Skin weights (stitching
    // may have replaced them). All vertices enclose every LOD subset.
    internal static bool HostPosedSkinBounds(int range,ReadOnlySpan<Matrix4x4> palette,
        Matrix4x4 world,ref int work,int budget,out Vector3 lo,out Vector3 hi,out int generation)
    {
        lo=new(float.MaxValue);hi=new(float.MinValue);generation=0;
        lock(_gate)
        {
            if(!Alive(range))return false;
            ref Range r=ref _ranges[range];
            if(!IsSkinned(r.Format)||r.NV<=0||r.Cnt0<3||r.Cnt0%3!=0)return false;
            int stride=StrideOf[(int)r.Format];var mirror=_sect[(int)r.Format].Mirror;
            long at=(long)r.Off0/2;
            if(r.Base<0||((long)r.Base+r.NV)*stride>mirror.Length||
                at<0||at+r.Cnt0>_idx.High||at+r.Cnt0>_idx.Mirror.Length)return false;
            if((long)work+r.NV+r.Cnt0>budget){work=budget;return false;}
            for(long k=0;k<r.Cnt0;k++)
            {
                work++;
                if(_idx.Mirror[at+k]>=r.NV)return false;
            }
            for(int v=0;v<r.NV;v++)
            {
                work++;int o=(r.Base+v)*stride;
                Vector3 p=new(mirror[o],mirror[o+1],mirror[o+2]);
                Vector4 w=new(mirror[o+11],mirror[o+12],mirror[o+13],mirror[o+14]);
                if(!CX.Services.WorldCollision.PosedSkinMath.Transform(p,
                    BitConverter.SingleToUInt32Bits(mirror[o+10]),w,palette,world,out var posed))return false;
                lo=Vector3.Min(lo,posed);hi=Vector3.Max(hi,posed);
            }
            generation=r.Gen;return true;
        }
    }
#endif

    internal static bool HostTriangles(int range, List<float> verts, List<int> tris)
    {
        lock (_gate)
        {
            if (!Alive(range)) return false;
            ref Range r = ref _ranges[range];
            if (r.Cnt0 < 3 || r.NV <= 0) return false;
            Section s = _sect[(int)r.Format];
            int stride = StrideOf[(int)r.Format];
            long at = (long)r.Off0 / 2;
            if ((long)(r.Base + r.NV) * stride > s.Mirror.Length || at + r.Cnt0 > _idx.High) return false;

            int first = verts.Count / 3;
            for (int v = 0; v < r.NV; v++)
            {
                int o = (r.Base + v) * stride;
                verts.Add(s.Mirror[o]); verts.Add(s.Mirror[o + 1]); verts.Add(s.Mirror[o + 2]);
            }
            for (long k = 0; k + 2 < r.Cnt0; k += 3)
            {
                int a = _idx.Mirror[at + k], b = _idx.Mirror[at + k + 1], c = _idx.Mirror[at + k + 2];
                if ((uint)a >= (uint)r.NV || (uint)b >= (uint)r.NV || (uint)c >= (uint)r.NV) continue;
                tris.Add(first + a); tris.Add(first + b); tris.Add(first + c);
            }
            return true;
        }
    }

    /// <summary>The shape of <paramref name="range"/>'s finest run, for a consumer that must size its
    /// own buffers before it copies -- <see cref="CX.Alloy.MeshChart"/>'s DB offer. False = nothing to chart
    /// (gone, charted already, skinned, or under a triangle).</summary>
    internal static bool HostMeshSize(int range, out int nv, out int ni, out ulong content, out uint gen, out Fmt fmt)
    {
        nv = ni = 0; content = 0; gen = 0; fmt = Fmt.Static;
        lock (_gate)
        {
            if (!Alive(range)) return false;
            ref Range r = ref _ranges[range];
            // A charted range is the chart's OWN output: charting it again would key a chart on a chart.
            if (r.Charted || r.Offered || IsSkinned(r.Format) || r.Cnt0 < 3 || r.NV <= 0) return false;
            nv = r.NV; ni = (int)r.Cnt0; content = r.Content; gen = (uint)r.Gen; fmt = r.Format;
            return true;
        }
    }

    /// <summary>Copy that run's attributes out, densely: the arena's vertices are already range-local, so the
    /// indices come back as they are and the caller needs no remap. Spans must be at least the sizes
    /// <see cref="HostMeshSize"/> gave (<paramref name="uvSets"/> six floats a vertex, for a format that carries
    /// UV sets 1..3), nothing freed in between; a range that died between the calls answers false. Cold.</summary>
    internal static bool HostMeshCopy(int range, Span<float> pos, Span<float> nrm, Span<float> uv,
                                      Span<uint> tangent, Span<uint> paint, Span<ushort> idx, Span<float> uvSets)
    {
        lock (_gate)
        {
            if (!Alive(range)) return false;
            ref Range r = ref _ranges[range];
            if (r.Charted || IsSkinned(r.Format) || r.Cnt0 < 3 || r.NV <= 0) return false;
            Section s = _sect[(int)r.Format];
            int stride = StrideOf[(int)r.Format];
            int tanWord = TanWord(r.Format), paintWord = PaintWord(r.Format);
            int setWord = CarriesUvSets(r.Format) ? UvSetWord(r.Format) : -1;
            if (setWord >= 0 && uvSets.Length < r.NV * 6) return false;
            long at = (long)r.Off0 / 2;
            if ((long)(r.Base + r.NV) * stride > s.Mirror.Length || at + r.Cnt0 > _idx.High) return false;
            if (pos.Length < r.NV * 3 || nrm.Length < r.NV * 3 || uv.Length < r.NV * 2 || idx.Length < r.Cnt0) return false;
            if (tangent.Length < r.NV || paint.Length < r.NV) return false;
            for (int v = 0; v < r.NV; v++)
            {
                int o = (r.Base + v) * stride;
                pos[v * 3] = s.Mirror[o]; pos[v * 3 + 1] = s.Mirror[o + 1]; pos[v * 3 + 2] = s.Mirror[o + 2];
                nrm[v * 3] = s.Mirror[o + 3]; nrm[v * 3 + 1] = s.Mirror[o + 4]; nrm[v * 3 + 2] = s.Mirror[o + 5];
                uv[v * 2] = s.Mirror[o + 6]; uv[v * 2 + 1] = s.Mirror[o + 7];
                // The packed words ride through the chart untouched: a chart SPLITS vertices and adds a UV
                // set, so a charted vertex's tangent and paint are its source vertex's.
                tangent[v] = BitConverter.SingleToUInt32Bits(s.Mirror[o + tanWord]);
                paint[v] = BitConverter.SingleToUInt32Bits(s.Mirror[o + paintWord]);
                if (setWord >= 0) s.Mirror.AsSpan(o + setWord, 6).CopyTo(uvSets.Slice(v * 6, 6));
            }
            for (long k = 0; k < r.Cnt0; k++)
            {
                ushort v = _idx.Mirror[at + k];
                if (v >= r.NV) return false;
                idx[(int)k] = v;
            }
            return true;
        }
    }

    /// <summary>A bakeable part was seated on this range; <see cref="NextOfferable"/> hands it to the charter.</summary>
    internal static void WantBake(int range)
    {
        lock (_gate) { if (Alive(range)) _ranges[range].Bake = true; }
    }

    /// <summary>The offer was made: this range is the charter's now, and no later frame re-offers it.
    /// <see cref="HostMeshSize"/> refuses a marked range, which is what keeps the DB offer once per mesh.</summary>
    internal static void MarkOffered(int range)
    {
        lock (_gate) { if (Alive(range)) _ranges[range].Offered = true; }
    }

    /// <summary>Every offer mark goes back. The mark means "this range is the charter's already", which a world
    /// edge undoes: <see cref="CX.Alloy.MeshChart.Revoke"/> drops every chart entry, so a range that kept its mark
    /// would never be offered again and the next area would never chart. A CHARTED range keeps its mark -- it is
    /// the charter's own output, not an input to anything.</summary>
    internal static void ClearOfferMarks()
    {
        lock (_gate)
            for (int i = 0; i < _ranges.Length; i++)
                if (_ranges[i].Live && !_ranges[i].Charted) _ranges[i].Offered = false;
    }

    /// <summary>The next range the charter has not been offered, from <paramref name="cursor"/> onwards (the
    /// cursor advances past it and wraps to 0 when it runs out). -1 = none left this sweep. Offers run on the
    /// arena's creation edge, not the first draw: an area's geometry is in the arena while the loading screen is
    /// up, and the bake's hold is waiting for exactly those charts.</summary>
    internal static int NextOfferable(ref int cursor)
    {
        lock (_gate)
        {
            int n = _ranges.Length;
            if (cursor >= n) cursor = 0;
            for (int k = 0; k < n; k++)
            {
                int i = cursor + k;
                if (i >= n) i -= n;
                ref Range r = ref _ranges[i];
                if (r.Live && r.Bake && !r.Charted && !r.Offered && !IsSkinned(r.Format) && r.Cnt0 >= 3 && r.NV > 0)
                { cursor = i + 1; return i; }
            }
            cursor = 0;
            return -1;
        }
    }

    /// <summary>Transform the vertices from <paramref name="from"/> (a vertex index, not a float index) to the
    /// end of <paramref name="verts"/> in place by <paramref name="m"/>: what turns a just-appended mesh-space
    /// run into world space.</summary>
    internal static void WorldizeFrom(List<float> verts, int from, in Matrix4x4 m)
    {
        for (int v = from; v * 3 + 2 < verts.Count; v++)
        {
            var p = Vector3.Transform(new Vector3(verts[v * 3], verts[v * 3 + 1], verts[v * 3 + 2]), m);
            verts[v * 3] = p.X; verts[v * 3 + 1] = p.Y; verts[v * 3 + 2] = p.Z;
        }
    }
}

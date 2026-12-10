#if CX_CONTACT_CAPTURE
using System;
using System.Numerics;
using CX.Framework;

namespace CX.Alloy.Db;

public static unsafe partial class DbAnim
{
    // Use the animation suite's real synthetic model definitions and
    // actual stitch/palette producers, not hand-filled bone matrices.
    internal static bool NamedStitchedInfluenceCheck(ExtenderLog log)
    {
        var check=new Checker(log,"NamedStitchedInfluenceCheck");
        DbId scene=SceneDb.Scenes.Alloc(),body=default,piece=default;
        int lone=-1,recipe=-1,range=-1;
        try
        {
            SceneDb.SceneIsWorld[scene.Index]=true;
            body=Subject(StitchBody(true),scene,out int bf);
            piece=Subject(StitchPiece(1f),scene,out int pf);
            if(body.IsNull||piece.IsNull)return false;
            foreach(var obj in new[]{body,piece})
            {
                int i=obj.Index;
                SceneDb.ObjKindOf[i]=ObjKind.Model;
                SceneDb.ObjSeamFlags[i]=0;
                SceneDb.TextOffsetBehavior[i]=0;
                SceneDb.SetAttachTo(i,default);
                SceneDb.SetAttachPart(i,-1);
                for(int p=SceneDb.ObjPartFirst[i];p<SceneDb.ObjPartFirst[i]+3;p++)
                    SceneDb.PartRecipe[p]=-1;
            }
            int a=bf+2,b=pf+2;lone=pf+1;
            SceneDb.PartParent[a]=bf;
            SceneDb.PartParent[b]=SceneDb.PartParent[lone]=pf;
            ScanTree(body.Index);ScanTree(piece.Index);
            SceneDb.ObjSeamFlags[piece.Index]|=(uint)SeamFlag.Composed;
            if(!SceneDb.PieceLink(body,piece))return false;
            SceneDb.SetAttachTo(piece.Index,body);SceneDb.SetAttachPart(piece.Index,bf);
            SceneDb.PartPos[bf+1]=new Vector3(0,2,1);
            Moved(body.Index);ComposeObject(body);
            Moved(piece.Index);ComposeObject(piece);

            // The unpartnered piece skin resolves the body's mid bone
            // and derives its bind through the actual graft rest anchor.
            range=MeshArena.Acquire(ModelMesh(lone)!,ModelSkin(lone));
            recipe=DrawRecipe.FlagsForCheck(RecipeFlag.Skinned);
            if(range<0||recipe<0)return false;
            DrawRecipe.RangeForCheck(recipe,range);
            DrawRecipe.Assign(lone,recipe);
            SkinObject(piece);
            var loneId=SceneDb.Parts.IdAt(lone);
            uint mid=SceneDb.Parts.IdAt(bf+1).Value,root=SceneDb.Parts.IdAt(bf).Value;
            int work=0;
            if(!TrySkinInfluenceChains(loneId,ref work,65536,out var named))return false;
            check.Expect(!named.Stitched&&named.Chains.Length==1,"unstitched named skin");
            if(named.Chains.Length!=1)return false;
            var n=named.Chains[0];
            check.Expect(n.Owner==body.Value&&n.Parts.Length==2&&n.Parts[0]==mid&&n.Parts[1]==root,
                "named graft resolves full body bone chain");
            check.Expect(n.Bind==Matrix4x4.CreateTranslation(10,0,-1),"assembled rest inverse bind");

            Stitch(body);
            SkinObject(body);SkinObject(piece);
            check.Expect(StitchSkin(lone)==null,"unpartnered named skin remains authored");
            foreach(int p in new[]{a,b})
            {
                work=0;
                if(!TrySkinInfluenceChains(SceneDb.Parts.IdAt(p),ref work,65536,out var stitched))
                    return false;
                // HealGroup copies the fullest vertex's influence set;
                // equal counts choose the first (body) vertex. The body's
                // root is used everywhere; the piece's unshared corner
                // retains its own mid. Do not expect a union of the inputs.
                check.Expect(stitched.Stitched&&stitched.Chains.Length==(p==a?1:2)&&stitched.WeightUpper>=1,
                    $"actual stitched arena influence count part={p} count={stitched.Chains.Length}");
                bool foundRoot=false,foundMid=false;
                foreach(var chain in stitched.Chains)
                {
                    check.Expect(chain.Owner==body.Value&&chain.Parts.Length>0,"stitched bone owner");
                    if(chain.Parts.Length==0)continue;
                    if(chain.Parts[0]==root)
                    {
                        foundRoot=true;
                        if(p==a)check.Expect(chain.Bind==Matrix4x4.CreateTranslation(0,0,.5f),
                            "compiled authored bind survives stitched table");
                    }
                    if(chain.Parts[0]==mid)
                    {
                        foundMid=true;
                        check.Expect(chain.Parts.Length==2&&chain.Parts[1]==root,"stitched mid chain");
                    }
                }
                check.Expect(foundRoot&&foundMid==(p==b),"representative and unshared bone identities");
            }

            // Explicit positive two-weight representative. The two shared
            // body vertices now have root and mid; the other body vertex
            // remains root. The graft has a derived mid slot for its own
            // corner and a distinct stated mid slot copied at the seam.
            var source=ModelSkin(a)!;
            source.BoneNodes=new[]{0,1,-1};
            source.BindTranslation[1]=new Vector3(0,0,-1);
            for(int v=0;v<2;v++)
            {
                source.Weights[v]=new Vector4(.5f,.5f,0,0);
                source.BoneIndices[v*4+1]=1;
                source.Bones[v]=0x100u;
                source.Influences[v]=2;
            }
            Stitch(body);
            SkinObject(body);SkinObject(piece);
            foreach(int p in new[]{a,b})
            {
                work=0;
                if(!TrySkinInfluenceChains(SceneDb.Parts.IdAt(p),ref work,65536,out var rich))
                {
                    check.Expect(false,$"two-weight effective arena readback part={p}");
                    return false;
                }
                check.Expect(rich.Stitched&&rich.Chains.Length==(p==a?2:3)&&rich.WeightUpper>=1,
                    $"two-weight representative slots part={p} count={rich.Chains.Length}");
                var effective=StitchSkin(p)!;
                check.Expect(effective.Weights[0]==new Vector4(.5f,.5f,0,0)&&
                    effective.Weights[1]==new Vector4(.5f,.5f,0,0),"two shared weights retained");
                int roots=0,mids=0;
                foreach(var chain in rich.Chains)
                {
                    check.Expect(chain.Owner==body.Value&&chain.Parts.Length>0,"two-weight owner");
                    if(chain.Parts.Length==0)continue;
                    if(chain.Parts[0]==root)
                    {
                        roots++;
                        check.Expect(chain.Bind==Matrix4x4.CreateTranslation(0,0,.5f),"stated root bind");
                    }
                    if(chain.Parts[0]==mid)
                    {
                        mids++;
                        check.Expect(chain.Parts.Length==2&&chain.Parts[1]==root&&
                            chain.Bind==Matrix4x4.CreateTranslation(0,0,-1),"stated or derived mid bind");
                    }
                }
                check.Expect(roots==1&&mids==(p==a?1:2),"two-weight bone and slot identities");
            }
            AlloyRenderer.DbBonePublish();
            foreach(int p in new[]{a,b,lone})
            {
                work=0;
                if(!TrySkinInfluenceChains(SceneDb.Parts.IdAt(p),ref work,65536,out var published)||
                    !published.Published||!published.Palette.CurrentPublished)
                {
                    check.Expect(false,$"actual named/stitched CPU publication part={p}");
                    return false;
                }
            }
            // Same matrix and same slot index are insufficient after a
            // tree revision; the old named cache must be rejected.
            TreeBumped(body);
            work=0;
            check.Expect(!TrySkinInfluenceChains(loneId,ref work,65536,out _),"stale root tree refused");
            SkinObject(piece);
            work=0;
            check.Expect(TrySkinInfluenceChains(loneId,ref work,65536,out _),"resolved tree recapture");
            // Corrupt only observation provenance (not renderer matrix) to
            // model a reused bone slot; restore after the negative test.
            var cache=_named.Bind[lone]!;
            uint saved=cache.BoneHandles[0];
            cache.BoneHandles[0]=saved^0x80000000u;
            work=0;
            check.Expect(!TrySkinInfluenceChains(loneId,ref work,65536,out _),"stale bone handle refused");
            cache.BoneHandles[0]=saved;
            // Actual same-anchor setter increments the owner revision.
            SceneDb.SetAttachPart(piece.Index,bf);
            work=0;
            check.Expect(!TrySkinInfluenceChains(loneId,ref work,65536,out _),"same anchor replay refused");
            if(check.Ok)log.Info("EFP_NAMED_STITCHED_INFLUENCE_SELFCHECK_PASS (actual named graft, stitched arena, authored bind, stale tree and handle refusal)");
            return check.Ok;
        }
        finally
        {
            if(lone>=0&&SceneDb.Parts.LiveAt(lone)&&SceneDb.PartRecipe[lone]==recipe)
                DrawRecipe.Assign(lone,-1);
            if(recipe>=0){DrawRecipe.RangeForCheck(recipe,-1);DrawRecipe.ReleaseForCheck(recipe);}
            if(range>=0)MeshArena.Release(range);
            if(SceneDb.Objects.Valid(body))SceneDb.PieceDropAll(body);
            if(SceneDb.Objects.Valid(piece))
            {
                SceneDb.ObjSeamFlags[piece.Index]&=~(uint)SeamFlag.Composed;
                SceneDb.SetAttachTo(piece.Index,default);
                Drop(piece);
            }
            if(SceneDb.Objects.Valid(body))Drop(body);
            if(SceneDb.Scenes.Valid(scene))SceneDb.Scenes.Free(scene);
        }
    }
}
#endif

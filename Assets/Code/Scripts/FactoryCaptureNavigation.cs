using System.Collections.Generic;
using UnityEngine;

namespace Cardboard
{
    // Shared floor grid for capture and lunch routes through the canteen doorway.
    public sealed class FactoryCaptureNavigation
    {
        const int WorldMask = (1 << 8) | 1;
        readonly float step, minX, minZ;
        readonly bool elevated;
        readonly int width, depth;
        readonly Vector3[] points;
        readonly bool[] walkable;
        static readonly Collider[] overlaps=new Collider[48];
        public FactoryCaptureNavigation(float clearance=.30f,Vector3[] occupied=null,
            Collider galleryFloor=null,FactoryCraneJob crane=null)
        {
            elevated=galleryFloor && crane;
            step=elevated ? .5f : .6f;
            minX=elevated ? Mathf.Min(galleryFloor.bounds.min.x-1f,crane.WestLimit) :
                CardboardFactoryWorld.CanteenWest-.6f;
            minZ=galleryFloor?galleryFloor.bounds.min.z-.5f:CardboardFactoryWorld.CanteenSouth-.6f;
            width=Mathf.CeilToInt((CardboardFactoryWorld.WorkshopEast-minX+1)/step);
            depth=Mathf.CeilToInt((CardboardFactoryWorld.WorkshopNorth+.5f-minZ)/step)+1;
            points=new Vector3[width*depth];
            float hallRayHeight=galleryFloor?galleryFloor.bounds.max.y+.25f:0;
            Physics.SyncTransforms();walkable=new bool[width*depth];
            for(int z=0;z<depth;z++) for(int x=0;x<width;x++)
            {
                int id=z*width+x;
                Vector3 p=new Vector3(minX+x*step,0,minZ+z*step);
                Vector3 ground=p;
                bool floor;
                if(elevated && crane.CanWalkThrough(p))
                {
                    floor=Physics.Raycast(p+Vector3.up*hallRayHeight,Vector3.down,out var hit,
                        hallRayHeight+.5f,WorldMask,QueryTriggerInteraction.Ignore);
                    if(floor) {ground.y=p.y=hit.point.y;floor=hit.normal.y>=.75f;}
                }
                else
                {
                    floor=Physics.Raycast(p+Vector3.up*.3f,Vector3.down,out var hit,.8f,1<<8,QueryTriggerInteraction.Ignore);
                    if(elevated && floor)ground.y=hit.point.y;
                }
                points[id]=p;
                if(!floor)continue;
                bool blocked=Blocked(ground+Vector3.up*(clearance+.08f),ground+Vector3.up*1.65f,clearance);
                if(occupied!=null) foreach(var diner in occupied)
                    if((p-diner).sqrMagnitude<(clearance+.3f)*(clearance+.3f)) {blocked=true;break;}
                walkable[id]=!blocked;
            }
        }
        FactoryCaptureNavigation(FactoryCaptureNavigation source)
        {
            step=source.step;minX=source.minX;minZ=source.minZ;width=source.width;depth=source.depth;elevated=source.elevated;
            points=source.points;walkable=(bool[])source.walkable.Clone();
        }
        public FactoryCaptureNavigation Avoiding(Vector3[] occupied,float clearance=.38f)
        {
            var route=new FactoryCaptureNavigation(this);
            for(int id=0;id<route.walkable.Length;id++)
            {
                if(!route.walkable[id]) continue;
                var point=route.Point(id);
                foreach(var person in occupied) if((point-person).sqrMagnitude<(clearance+.3f)*(clearance+.3f))
                {route.walkable[id]=false;break;}
            }
            return route;
        }
        static bool Blocked(Vector3 bottom,Vector3 top,float radius)
        {
            // Plan around the parked leaf, while allowing workers to open the closed leaf.
            if(FactoryDoor.ParkedLeafBlocks(bottom,top,radius))return true;
            int count=Physics.OverlapCapsuleNonAlloc(bottom,top,radius,overlaps,WorldMask,QueryTriggerInteraction.Ignore);
            for(int i=0;i<count;i++) if(!overlaps[i].GetComponentInParent<CardboardRunner>() && !FactoryDoor.IsLeaf(overlaps[i])) return true;
            return false;
        }
        public static bool LineBlocked(Vector3 from,Vector3 to)
        {
            Vector3 delta=to-from;
            foreach(var hit in Physics.RaycastAll(from,delta.normalized,delta.magnitude,WorldMask,QueryTriggerInteraction.Ignore))
                if(!hit.collider.GetComponentInParent<CardboardRunner>()) return true;
            return false;
        }
        Vector3 Point(int id) => points[id];
        int Cell(Vector3 p)
        {
            int x=Mathf.Clamp(Mathf.RoundToInt((p.x-minX)/step),0,width-1);
            int z=Mathf.Clamp(Mathf.RoundToInt((p.z-minZ)/step),0,depth-1);
            int best=-1;float score=float.MaxValue;
            for(int radius=0;radius<14;radius++)
            {
                for(int dz=-radius;dz<=radius;dz++) for(int dx=-radius;dx<=radius;dx++)
                {
                    if(radius>0 && Mathf.Abs(dx)!=radius && Mathf.Abs(dz)!=radius) continue;
                    int nx=x+dx,nz=z+dz;if(nx<0 || nx>=width || nz<0 || nz>=depth) continue;
                    int id=nz*width+nx;if(!walkable[id]) continue;
                    float d=(Point(id)-p).sqrMagnitude;if(d<score){score=d;best=id;}
                }
                if(best>=0) return best;
            }
            return -1;
        }
        public List<Vector3> Path(Vector3 from,Vector3 to)
        {
            var result=new List<Vector3>();int start=Cell(from),goal=Cell(to);
            if(start<0 || goal<0) return result;
            var cost=new float[walkable.Length];var parent=new int[walkable.Length];var closed=new bool[walkable.Length];
            var queued=new bool[walkable.Length];var open=new List<int>{start};
            for(int i=0;i<cost.Length;i++){cost[i]=float.MaxValue;parent[i]=-1;}cost[start]=0;queued[start]=true;
            while(open.Count>0)
            {
                int best=0;float value=float.MaxValue;
                for(int i=0;i<open.Count;i++)
                {float f=cost[open[i]]+Vector3.Distance(Point(open[i]),Point(goal));if(f<value){value=f;best=i;}}
                int current=open[best];open.RemoveAt(best);queued[current]=false;
                if(current==goal)
                {
                    for(int p=goal;p!=start && p>=0;p=parent[p]) result.Add(Point(p));
                    result.Reverse();
                    // Keep the exact target when its capsule is in the same navigable cell.
                    if((Point(goal)-to).sqrMagnitude<.25f) result.Add(elevated?to:new Vector3(to.x,0,to.z));
                    return result;
                }
                closed[current]=true;int x=current%width,z=current/width;
                for(int dz=-1;dz<=1;dz++) for(int dx=-1;dx<=1;dx++)
                {
                    if(dx==0 && dz==0) continue;
                    int nx=x+dx,nz=z+dz;if(nx<0 || nx>=width || nz<0 || nz>=depth)continue;
                    int next=nz*width+nx;if(!walkable[next] || closed[next])continue;
                    if(dx!=0 && dz!=0 && (!walkable[z*width+nx] || !walkable[nz*width+x]))continue;
                    float distance=Vector3.Distance(Point(current),Point(next));
                    if(Mathf.Abs(Point(current).y-Point(next).y)>.38f)continue;
                    distance+=cost[current];
                    if(distance>=cost[next])continue;cost[next]=distance;parent[next]=current;
                    if(!queued[next]){open.Add(next);queued[next]=true;}
                }
            }
            return result;
        }
    }
}

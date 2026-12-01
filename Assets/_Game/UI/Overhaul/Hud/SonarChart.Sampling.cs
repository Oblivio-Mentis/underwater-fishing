using Unity.Collections;
using Unity.Jobs;
using UnityEngine;

namespace Raid.UI
{
    public sealed partial class SonarChart
    {
        const int PreviewStride=4, MaxBatch=1024, HitsPerRay=6;
        readonly Vector2Int[] queue=new Vector2Int[Cells*Cells];
        readonly Vector2Int[] sent=new Vector2Int[MaxBatch];
        NativeArray<RaycastCommand> rays;
        NativeArray<RaycastHit> results;
        JobHandle worker;
        Vector2Int scanCenter;
        int cellCount, nextCell, previewCount, sentCount, scanVersion, sentVersion;
        bool inFlight, planned, hasSamples;
        float nextRefresh;

        void Plan(Vector2Int center,bool refresh)
        {
            scanCenter=center;
            scanVersion++; planned=true;
            nextCell=cellCount=0;
            var low=center-new Vector2Int(Cells/2,Cells/2);
            // Coarse soundings span the entire dial before any small area receives extra detail.
            for(int y=0;y<Cells;y+=PreviewStride)
                for(int x=0;x<Cells;x+=PreviewStride)
                    Enqueue(low+new Vector2Int(x,y),refresh);
            previewCount=cellCount;
            for(int y=0;y<Cells;y++) for(int x=0;x<Cells;x++)
                if ((x%PreviewStride)!=0 || (y%PreviewStride)!=0)
                    Enqueue(low+new Vector2Int(x,y),refresh);
            nextRefresh=Time.unscaledTime+Mathf.Max(.25f,terrainRefreshSeconds);
            if(!refresh) dirty=true;
        }

        void Enqueue(Vector2Int cell,bool refresh)
        {
            int id=Index(cell);
            if(refresh || !measured[id] || keys[id]!=cell) queue[cellCount++]=cell;
        }

        void SendBatch()
        {
            if (!rays.IsCreated)
            {
                rays=new NativeArray<RaycastCommand>(MaxBatch,Allocator.Persistent);
                results=new NativeArray<RaycastHit>(MaxBatch*HitsPerRay,Allocator.Persistent);
            }
            int limit=nextCell<previewCount ? previewCount : cellCount;
            sentCount=Mathf.Min(limit-nextCell,Mathf.Clamp(batchSize,128,MaxBatch));
            sentVersion=scanVersion;
            var query=new QueryParameters(seabedLayers,false,QueryTriggerInteraction.Ignore,false);
            var scene=gameObject.scene.GetPhysicsScene();
            for(int i=0;i<sentCount;i++)
            {
                var p=queue[nextCell++];
                sent[i]=p;
                var origin=new Vector3(p.x*metresPerCell,playerY+soundingHeight,p.y*metresPerCell);
                rays[i]=new RaycastCommand(scene,origin,Vector3.down,query,soundingHeight*3);
            }
            worker=RaycastCommand.ScheduleBatch(rays.GetSubArray(0,sentCount),
                results.GetSubArray(0,sentCount*HitsPerRay),32,HitsPerRay,default);
            inFlight=true;
        }

        bool ReceiveBatch()
        {
            if (!inFlight || !worker.IsCompleted) return false;
            worker.Complete();
            inFlight=false;
            if (sentVersion!=scanVersion) return false;
            for(int i=0;i<sentCount;i++)
            {
                float best=float.NegativeInfinity;
                int first=i*HitsPerRay, count=0;
                for(;count<HitsPerRay;count++)
                {
                    var hit=results[first+count];
                    if(hit.colliderEntityId==default)break;
                    if(IsTerrain(hit))best=Mathf.Max(best,hit.point.y);
                }
                // Several pieces of equipment above one sounding can exhaust the hit buffer.
                if (count==HitsPerRay && float.IsNegativeInfinity(best))
                {
                    var cmd=rays[i];
                    int n=gameObject.scene.GetPhysicsScene().Raycast(cmd.from,Vector3.down,hits,cmd.distance,seabedLayers,QueryTriggerInteraction.Ignore);
                    for(int j=0;j<n;j++)if(IsTerrain(hits[j]))best=Mathf.Max(best,hits[j].point.y);
                }
                var cell=sent[i]; int id=Index(cell);
                if (!measured[id] || keys[id]!=cell || heights[id]!=best) dirty=true;
                keys[id]=cell; heights[id]=best; measured[id]=true;
            }
            hasSamples=true;
            return nextCell==previewCount || nextCell==cellCount;
        }

        bool IsTerrain(RaycastHit hit)
        {
            if(hit.normal.y<.24f)return false;
            var collider=hit.collider;
            if(!collider || collider.attachedRigidbody)return false;
            if(!chartable.TryGetValue(collider,out bool valid))
            {
                valid=!collider.GetComponentInParent<Raid.Nereid.NereidVessel>() &&
                    !collider.GetComponentInParent<FishActor>() && !collider.GetComponentInParent<DiverMotor>();
                chartable[collider]=valid;
            }
            return valid;
        }

        float PreviewHeight(Vector2Int low,int x,int y)
        {
            int x0=x-x%PreviewStride,y0=y-y%PreviewStride;
            int x1=Mathf.Min(Cells-PreviewStride,x0+PreviewStride),y1=Mathf.Min(Cells-PreviewStride,y0+PreviewStride);
            float fx=(x-x0)/(float)PreviewStride,fy=(y-y0)/(float)PreviewStride,sum=0,weight=0;
            void Add(int cx,int cy,float w)
            {
                if(w>0 && Height(low+new Vector2Int(cx,cy),out float h)){sum+=w*h;weight+=w;}
            }
            Add(x0,y0,(1-fx)*(1-fy)); Add(x1,y0,fx*(1-fy));
            Add(x0,y1,(1-fx)*fy); Add(x1,y1,fx*fy);
            return weight>.49f ? sum/weight : float.NegativeInfinity;
        }
        void ReleaseBatches()
        {
            if(inFlight)worker.Complete();
            if(rays.IsCreated)rays.Dispose();
            if(results.IsCreated)results.Dispose();
            inFlight=false;
        }
    }
}

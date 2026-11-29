using System.Collections.Generic;
using Raid.Vfx;
using UnityEngine;

namespace Raid
{
    public sealed class IndustryFeed : MonoBehaviour
    {
        readonly Dictionary<int,LineRenderer> rigLines=new();
        readonly Dictionary<int,float> nextCurtain=new();
        readonly HashSet<int> active=new();
        readonly List<int> stale=new();
        Material lineMaterial;
        Camera feedCamera;
        RenderTexture output;
        TechRig pilot,cable;
        readonly Vector3[] linePoints=new Vector3[17];

        internal void Draw(TeamProgress view,int depth,TechRig robot,TechRig nearbyCable)
        {
            pilot=robot;cable=nearbyCable;
            if(robot==null && feedCamera)feedCamera.enabled=false;
            if(robot!=null)
            {
                if(!feedCamera)
                {
                    var go=new GameObject("ROV / nose camera");go.transform.SetParent(transform);
                    feedCamera=go.AddComponent<Camera>();
                    output=new RenderTexture(640,360,16){name="NEREID robot video"};
                    feedCamera.targetTexture=output;feedCamera.fieldOfView=67;feedCamera.nearClipPlane=.08f;
                    feedCamera.farClipPlane=110;feedCamera.clearFlags=CameraClearFlags.SolidColor;
                    feedCamera.backgroundColor=new Color(.015f,.07f,.10f);
                }
                feedCamera.enabled=true;
                // Forward view looks down across the gripper, with controls aligned to world North.
                feedCamera.transform.SetPositionAndRotation(robot.position+new Vector3(0,.5f,-.18f),Quaternion.Euler(23,0,0));
            }
            active.Clear();
            foreach(var rig in view.rigs)
            {
                if(rig.depth!=depth || rig.mode=="carried")continue;
                Vector3 end=default;
                bool bubbles=rig.kind=="bubbles" && rig.mode=="running",mail=rig.kind=="mail" && rig.flight=="transit";
                if(bubbles || rig.kind=="winch" || rig.kind=="robot")
                {
                    var target=rig.targetSerial>0 ? view.rigs.Find(x=>x.serial==rig.targetSerial):null;
                    if(bubbles)
                    {
                        if(target!=null && target.kind=="bubbles" && target.depth==depth &&
                            (target.mode!="running" || target.targetSerial!=rig.serial || rig.serial<target.serial))
                        {
                            active.Add(rig.serial);
                            DrawBubbleCurtain(rig.serial,rig.position,target.position);
                        }
                        continue;
                    }
                    if(target!=null)end=target.position+Vector3.up*.25f;
                    else if(rig.kind=="winch" && rig.towDiver>=0 && RaidWorld.Instance.ClientManager.Objects.Spawned!=null)
                    {
                        bool found=false;
                        foreach(var entry in RaidWorld.Instance.ClientManager.Objects.Spawned.Values)
                            if(entry && entry.OwnerId==rig.towDiver && entry.GetComponent<DiverMotor>()!=null) {end=entry.transform.position;found=true;break;}
                        if(!found)continue;
                    }
                    else if(rig.kind=="winch" && rig.towCargo>0)
                    {
                        bool found=false;var world=RaidWorld.Instance;
                        for(int i=0;i<world.DroppedCount;i++) {var item=world.DroppedAt(i);if(item.id==rig.towCargo){end=item.position;found=true;break;}}
                        if(!found)continue;
                    }
                    else continue;
                }
                else if(mail)
                {
                    float interval=Mathf.Max(.5f,TechCatalog.Find("mail").interval/view.TechValue("mail","speed",1));
                    float progress=1-Mathf.Clamp01(rig.timer/interval);
                    end=Vector3.Lerp(rig.position,RaidWorld.Instance.CargoLoadingPosition,progress)+Vector3.up*(.45f+Mathf.Sin(Mathf.PI*progress)*1.5f);
                }
                else continue;
                active.Add(rig.serial);
                if(!rigLines.TryGetValue(rig.serial,out var line))
                {
                    var go=new GameObject("Field line "+rig.serial);go.transform.SetParent(transform);
                    line=go.AddComponent<LineRenderer>();line.positionCount=linePoints.Length;
                    line.numCornerVertices=2;line.textureMode=LineTextureMode.Tile;
                    if(!lineMaterial)
                    {
                        var shader=Shader.Find("Sprites/Default")??Shader.Find("Universal Render Pipeline/Unlit");
                        if(shader)lineMaterial=new Material(shader);
                    }
                    if(lineMaterial)line.sharedMaterial=lineMaterial;
                    if(mail)
                    {
                        var pod=GameObject.CreatePrimitive(PrimitiveType.Capsule);
                        pod.name="Pneumatic cargo capsule";
                        var col=pod.GetComponent<Collider>();col.enabled=false;Destroy(col);
                        pod.transform.SetParent(go.transform,false);
                        pod.transform.localScale=new Vector3(.22f,.34f,.22f);
                    }
                    rigLines.Add(rig.serial,line);
                }
                Vector3 start=rig.position+Vector3.up*.35f;
                if(mail)
                {
                    var heading=(RaidWorld.Instance.CargoLoadingPosition-rig.position).normalized;
                    start=end-heading*.8f;
                    line.transform.GetChild(0).SetPositionAndRotation(end,Quaternion.FromToRotation(Vector3.up,heading));
                }
                line.startWidth=line.endWidth=mail?.12f:.035f;
                line.startColor=line.endColor=mail?new Color(1,.69f,.18f):new Color(.8f,.6f,.22f);
                for(int i=0;i<linePoints.Length;i++)
                {
                    float t=(float)i/(linePoints.Length-1);
                    float offset=-.16f*Mathf.Sin(Mathf.PI*t);
                    linePoints[i]=Vector3.Lerp(start,end,t)+Vector3.up*offset;
                }
                line.SetPositions(linePoints);
            }
            stale.Clear();
            foreach(var pair in rigLines)if(!active.Contains(pair.Key))stale.Add(pair.Key);
            foreach(int key in stale){Destroy(rigLines[key].gameObject);rigLines.Remove(key);}
            stale.Clear();
            foreach(var pair in nextCurtain)if(!active.Contains(pair.Key))stale.Add(pair.Key);
            foreach(int key in stale)nextCurtain.Remove(key);
        }

        void DrawBubbleCurtain(int serial,Vector3 start,Vector3 end)
        {
            var span=end-start;
            if(span.sqrMagnitude<.10f || !WaterFx.PresentationEnabled)return;
            if(nextCurtain.TryGetValue(serial,out float ready) && Time.time<ready)return;
            var ports=DeviceWaterPorts.Find("bubbles");
            if(ports==null)return;
            float interval=Mathf.Max(.20f,ports.interval*2);
            nextCurtain[serial]=Time.time+interval;
            if(ports.intensity<=0)return;

            // Leave the endpoints to their four authored nozzles. Individual bubbles rise across the gap.
            int columns=Mathf.Clamp(Mathf.CeilToInt(span.magnitude/2.4f),2,5);
            float beat=Time.time*.79f+serial*.53f;
            var lateral=Vector3.Cross(span.normalized,Vector3.up);
            for(int i=0;i<columns;i++)
            {
                float sample=(i+.5f+.22f*Mathf.Sin(beat+i*2.4f))/columns;
                var source=Vector3.Lerp(start,end,sample)+Vector3.up*.16f;
                var direction=Vector3.up+lateral*(.11f*Mathf.Sin(beat*1.23f+i));
                WaterFx.Emit(WaterFxKind.BubbleStream,source,direction,.64f*ports.intensity,
                    Vector3.up*.7f,1.2f,.06f);
            }
        }

        void OnGUI()
        {
            if(pilot!=null && output)
            {
                float width=Mathf.Min(Screen.width*.56f,640),height=width*9/16;
                Rect rect=new Rect((Screen.width-width)/2,Screen.height*.08f,width,height);
                GUI.Box(new Rect(rect.x-6,rect.y-24,width+12,height+56),"NEREID     /     ROV "+pilot.serial+"     /     ПРЯМОЙ ЭФИР");
                GUI.DrawTexture(rect,output);
                GUI.Label(new Rect(rect.x,rect.yMax,width,35),"Стрелки • ход    PgUp/Dn • глубина    Enter • захват    Home • домой    End • авто    Esc • выход");
            }
            else if(cable!=null && !UI.UiInputGate.Blocked)
                GUI.Box(new Rect(Screen.width*.5f-160,Screen.height*.78f,320,26),"[H] Карабин лебёдки №"+cable.serial+" • груз / личная обвязка");
        }

        void OnDestroy()
        {
            if(feedCamera)feedCamera.targetTexture=null;
            if(output){output.Release();Destroy(output);}
            if(lineMaterial)Destroy(lineMaterial);
        }
    }
}

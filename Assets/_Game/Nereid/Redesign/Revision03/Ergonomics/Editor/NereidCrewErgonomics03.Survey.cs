using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object=UnityEngine.Object;

namespace Raid.Nereid.Editor
{
    public static partial class NereidCrewErgonomics03
    {
        [Serializable] sealed class Surface
        {
            public string equipment;
            public float height, width, depth, assemblyHeight;
        }
        [Serializable] sealed class Glass
        {
            public string station;
            public float width, height, centreAboveDeck, eyeDistance;
            public int clearFaceSamples, clearRenderedSamples, requestedSamples;
            public bool inRange, clearStandingSpace;
            public string firstObstruction;
            public string firstVisualObstruction;
        }
        [Serializable] sealed class Palm
        {
            public string equipment;
            public float height,faceWidth,faceHeight;
        }
        [Serializable] sealed class Reading
        {
            public string status;
            public float vesselScale, controllerHeight, controllerDiameter, standingEyeHeight, protectedPassageWidth;
            public Surface[] furniture;
            public Glass[] displays;
            public Palm[] palmControls;
            public string[] checks;
        }
        [Serializable] sealed class Comparison
        {
            public Reading before, after;
            public bool secondInstallPreservesMeasurements;
        }

        // Run on a closed project copy. The scene is reopened without saving editor changes.
        public static void MeasureChange()
        {
            string[] args=Environment.GetCommandLineArgs();
            int i=Array.IndexOf(args,"-ergonomics-report");
            if(i<0 || i+1>=args.Length)throw new ArgumentException("Supply -ergonomics-report and an external JSON path.");
            string report=Path.GetFullPath(args[i+1]);
            const string scene="Assets/_Game/Scenes/InterfaceVerticalSlice.unity";
            EditorSceneManager.OpenScene(scene,OpenSceneMode.Single);
            var vessel=Object.FindFirstObjectByType<NereidVessel>().transform;
            var data=new Comparison();
            try
            {
                data.before=Read(vessel,false);
                Install(vessel);
                data.after=Read(vessel,true);
                string installed=JsonUtility.ToJson(data.after);
                Install(vessel);
                data.secondInstallPreservesMeasurements=installed==JsonUtility.ToJson(Read(vessel,true));
            }
            finally
            {
                Directory.CreateDirectory(Path.GetDirectoryName(report));
                File.WriteAllText(report,JsonUtility.ToJson(data,true));
                EditorSceneManager.OpenScene(scene,OpenSceneMode.Single);
            }
            if(data.after.status!="passed" || !data.secondInstallPreservesMeasurements)
                throw new InvalidDataException("Ergonomics survey failed. See "+report);
            Debug.Log("NEREID ERGONOMICS PASS "+report);
        }

        public static void Verify(Transform vessel)
        {
            var reading=Read(vessel,true);
            if(reading.status!="passed")throw new InvalidDataException(JsonUtility.ToJson(reading,true));
            Debug.Log("NEREID ERGONOMICS PASS "+JsonUtility.ToJson(reading));
        }

        static Reading Read(Transform vessel,bool strict)
        {
            Physics.SyncTransforms();
            var diver=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Game/Prefabs/Diver.prefab").GetComponent<CharacterController>();
            float eye=diver.height*.5f-diver.center.y+.6f;
            var errors=new List<string>();
            var fittings=new List<Surface>();
            var scene=vessel.gameObject.scene.GetPhysicsScene();
            Surface Sample(string title,string rootName,string part,Vector3 offset,float floor,float low,float high)
            {
                var root=Search(vessel,rootName);
                var mesh=Search(root,part).GetComponent<MeshFilter>();
                var ghost=new GameObject("Survey mesh contact"){hideFlags=HideFlags.HideAndDontSave};
                try
                {
                    ghost.transform.SetParent(mesh.transform,false);
                    var probe=ghost.AddComponent<MeshCollider>();
                    probe.sharedMesh=mesh.sharedMesh;
                    Physics.SyncTransforms();
                    Vector3 point=part=="FixedJaw"?mesh.GetComponent<MeshRenderer>().bounds.center:
                        root.position+root.rotation*offset;
                    var ray=new Ray(point+vessel.up*5,-vessel.up);
                    if(!probe.Raycast(ray,out var hit,9))throw new InvalidDataException("Surface probe missed "+title);
                    var frame=root.GetComponentsInChildren<MeshRenderer>(true).Where(m=>m.enabled && m.gameObject.activeInHierarchy)
                        .SelectMany(m=>Corners(m,root)).ToArray();
                    var floorAt=vessel.TransformPoint(Vector3.up*floor);
                    var entry=new Surface{ equipment=title,height=Vector3.Dot(hit.point-floorAt,vessel.up),
                        width=frame.Max(p=>p.x)-frame.Min(p=>p.x),depth=frame.Max(p=>p.z)-frame.Min(p=>p.z),
                        assemblyHeight=frame.Max(p=>p.y)-frame.Min(p=>p.y)};
                    fittings.Add(entry);
                    if(strict && (entry.height<low || entry.height>high))
                        errors.Add(title+" working height "+entry.height.ToString("F3")+" m");
                    return entry;
                }
                finally{Object.DestroyImmediate(ghost);}
            }
            Sample("Workshop worktop","Machinist's bench","Machined bed and detachable swarf tray",Vector3.zero,0,.87f,1.01f);
            Sample("Vice jaw top","Pressure jaw assembly","FixedJaw",new(.163f,0,0),0,1.13f,1.40f);
            foreach(string hand in new[]{"Port","Starboard"})
            {
                Sample(hand+" seat contact",hand+" suspension watch seat","Upholstered rolled cushions and side bolsters",
                    Vector3.back*.09f,4.85f,.43f,.51f);
                Sample(hand+" chart working surface",hand+" sounding table","Survey chart enamelled linework",
                    Vector3.zero,4.85f,.89f,1.08f);
            }
            var screens=vessel.GetComponentsInChildren<ShipConsole>().Where(s=>s.isActiveAndEnabled && s.IsMonitor)
                .OrderBy(s=>s.kind).Select(s=>MeasureGlass(vessel,s,eye,scene,strict,errors)).ToArray();
            var palms=vessel.GetComponentsInChildren<ShipConsole>().Where(s=>s.isActiveAndEnabled && !s.IsMonitor && s.screenAnchor)
                .Select(s=>
                {
                    var face=s.dispatchButton?s.dispatchButton.hitFace:s.screenAnchor.GetComponent<Collider>();
                    var size=PalmFaceSize(face);
                    return new Palm{equipment=s.kind.ToString(),height=Vector3.Dot(s.screenAnchor.position-vessel.position,vessel.up),
                        faceWidth=size.x,faceHeight=size.y};
                }).OrderBy(s=>s.equipment).ToArray();
            var dispatch = palms.FirstOrDefault(p=>p.equipment=="Feed");
            if (strict && (dispatch==null || !palms.Any(p=>p.equipment=="Sleep" &&
                Mathf.Abs(p.height-dispatch.height)<.08f && Mathf.Abs(p.faceWidth-dispatch.faceWidth)<.01f &&
                Mathf.Abs(p.faceHeight-dispatch.faceHeight)<.01f)))
                errors.Add("The rest station must have the same reachable palm face as the dispatch controls.");
            if(strict && screens.Length!=3)errors.Add("Expected three active physical workstations, found "+screens.Length);
            const float bodyWidth=.92f;
            if(strict)
            {
                var doors=vessel.GetComponentsInChildren<NereidPassageDoor>();
                var leaves=new HashSet<Collider>(doors.SelectMany(d=>new Collider[]{d.portSeal,d.starboardSeal}));
                void Walk(Vector3 a,Vector3 b)
                {
                    Vector3 wa=vessel.TransformPoint(a),wb=vessel.TransformPoint(b);
                    int steps=Mathf.CeilToInt(Vector3.Distance(wa,wb)/.18f);
                    for(int k=0;k<=steps;k++)
                    {
                        var point=Vector3.Lerp(wa,wb,(float)k/steps);
                        var hit=Footprint(scene,point,vessel.up,bodyWidth*.5f,diver.height,leaves);
                        if(hit)
                        {
                            errors.Add("Crew lane "+a+" -> "+b+" enters "+hit.name+" at "+vessel.InverseTransformPoint(point));
                            break;
                        }
                    }
                }
                Walk(new(-3.575f,0,-9.94f),new(3.27f,0,-9.94f));
                Walk(new(-3.575f,0,-9.94f),new(-3.575f,0,-13.84f));
                Walk(new(3.27f,0,-9.94f),new(3.29f,0,-10.43f));
                Walk(new(-2.53f,4.85f,-25.21f),new(-2.53f,4.85f,-26.80f));
                Walk(new(-2.53f,4.85f,-26.80f),new(-.23f,4.85f,-27.40f));
                Walk(new(-.23f,4.85f,-27.40f),new(-.23f,4.85f,-28.0f));
            }
            return new Reading{status=errors.Count==0?"passed":"failed",vesselScale=vessel.lossyScale.y,
                controllerHeight=diver.height,controllerDiameter=diver.radius*2,standingEyeHeight=eye,
                protectedPassageWidth=bodyWidth,furniture=fittings.ToArray(),displays=screens,palmControls=palms,checks=errors.ToArray()};
        }

        static Vector2 PalmFaceSize(Collider face)
        {
            if(!face)return Vector2.zero;
            if(face is BoxCollider box)return FaceSize(box);
            if(face is MeshCollider mesh && mesh.sharedMesh)
            {
                var s=mesh.sharedMesh.bounds.size;
                return new(mesh.transform.TransformVector(Vector3.right*s.x).magnitude,mesh.transform.TransformVector(Vector3.forward*s.z).magnitude);
            }
            return new(face.bounds.size.x,face.bounds.size.y);
        }

        static IEnumerable<Vector3> Corners(Renderer r,Transform root)
        {
            var box=r.localBounds;
            foreach(float x in new[]{box.min.x,box.max.x})
            foreach(float y in new[]{box.min.y,box.max.y})
            foreach(float z in new[]{box.min.z,box.max.z})
                yield return Quaternion.Inverse(root.rotation)*(r.transform.TransformPoint(new(x,y,z))-root.position);
        }

        static Collider Footprint(PhysicsScene scene,Vector3 floor,Vector3 up,float radius,float height,HashSet<Collider> ignore=null)
        {
            var hits=new Collider[48];
            // A small sole clearance avoids treating the supporting floor or flush standing plate as furniture.
            int count=scene.OverlapCapsule(floor+up*(radius+.12f),floor+up*(height-radius),
                radius,hits,Physics.AllLayers,QueryTriggerInteraction.Ignore);
            for(int i=0;i<count;i++)
                if(ignore==null || !ignore.Contains(hits[i]))return hits[i];
            return null;
        }

        static Glass MeasureGlass(Transform vessel,ShipConsole station,float eyeHeight,PhysicsScene scene,
            bool strict,List<string> errors)
        {
            var a=station.screenAnchor;
            var face=a.GetComponent<BoxCollider>();
            var size=FaceSize(face);
            var marker=vessel.Find(Layout+"/"+station.kind+" | standing eye");
            var eye=marker?marker.position:a.position-Vector3.ProjectOnPlane(a.forward,vessel.up).normalized*2.48f;
            eye+=vessel.up*(eyeHeight-Vector3.Dot(eye-station.transform.position,vessel.up));
            var foot=eye-vessel.up*eyeHeight;
            var reading=new Glass{station=station.kind.ToString(),width=size.x,height=size.y,
                centreAboveDeck=Vector3.Dot(a.position-station.transform.position,vessel.up),
                eyeDistance=Vector3.Distance(eye,a.position),inRange=Vector3.Distance(foot+vessel.up*.90f,station.transform.position)<=station.range,
                clearStandingSpace=!Footprint(scene,foot,vessel.up,.35f,1.80f),requestedSamples=9};
            var picture=new List<Vector3>();
            foreach(float x in new[]{-.488f,0,.488f})foreach(float y in new[]{-.488f,0,.488f})
            {
                Vector3 sample=a.position+a.right*x*size.x+a.up*y*size.y;
                picture.Add(sample);
                var ray=new Ray(eye,(sample-eye).normalized);
                if(scene.Raycast(ray.origin,ray.direction,out var hit,4,Physics.AllLayers,QueryTriggerInteraction.Ignore) &&
                    hit.collider==face && station.MatchesDisplayPlane(ray,hit.distance))reading.clearFaceSamples++;
                else if(string.IsNullOrEmpty(reading.firstObstruction))
                    reading.firstObstruction=hit.collider?hit.collider.transform.parent.name+"/"+hit.collider.name+" at "+x+","+y:"outside four-metre operating ray";
            }
            reading.clearRenderedSamples=VisibleGlass(vessel,eye,picture,out reading.firstVisualObstruction);
            if(strict && ((size-station.DisplaySize).sqrMagnitude>.0001f || reading.clearFaceSamples!=9 || reading.clearRenderedSamples!=9 ||
                !reading.inRange || !reading.clearStandingSpace))
                errors.Add("Monitor "+station.kind+" matched rays "+reading.clearFaceSamples+"/9, standing="+
                    reading.clearStandingSpace+", within range="+reading.inRange+", obstruction="+reading.firstObstruction+", visual="+reading.firstVisualObstruction);
            return reading;
        }
    }
}

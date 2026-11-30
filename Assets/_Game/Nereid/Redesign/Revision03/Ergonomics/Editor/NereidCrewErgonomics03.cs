using System;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Raid.Nereid.Editor
{
    // Coordinates describe mounting positions on the vessel. Furniture dimensions and
    // offsets from the floor are world metres, independently of the parent rig scale.
    public static partial class NereidCrewErgonomics03
    {
        const string Assembly = "NEREID | Industrial outfitting 02";
        const string Layout = "NEREID | Crew stations 03";

        sealed class CrewRoom
        {
            public readonly Transform vessel, shop, bridge, labWatch, helmWatch, marker;
            public CrewRoom(Transform vessel, Transform marker)
            {
                this.vessel=vessel;
                this.marker=marker;
                var industrial=Child(vessel,Assembly);
                shop=Child(industrial,"02 Harpoon fitting shop");
                bridge=Child(industrial,"03 Navigation bridge");
                labWatch=Child(industrial,"04 Essential watch instruments/Calibration bay");
                helmWatch=Child(industrial,"04 Essential watch instruments/Bridge watch");
            }
        }

        public static Transform Install(Transform vessel)
        {
            if(!vessel || !vessel.GetComponent<NereidVessel>() || !vessel.gameObject.scene.IsValid() || Application.isPlaying)
                throw new InvalidOperationException("Crew stations require the stopped NEREID scene.");
            var marker=vessel.Find(Layout);
            if(marker) return marker;
            Undo.IncrementCurrentGroup();
            int undo=Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName("Fit NEREID crew stations");
            try
            {
                marker=Mark(vessel,Layout,Vector3.zero);
                var r=new CrewRoom(vessel,marker);
                Workshop(r);
                Helm(r);
                OtherFurniture(r);
                foreach(var screen in vessel.GetComponentsInChildren<ShipConsole>())
                {
                    if(!screen.isActiveAndEnabled)continue;
                    if(screen.IsMonitor)FitDisplay(r,screen);
                    else if(screen.kind==ShipConsoleKind.Sleep)FitRestSwitch(r,screen);
                }
                Physics.SyncTransforms();
                Undo.CollapseUndoOperations(undo);
                EditorSceneManager.MarkSceneDirty(vessel.gameObject.scene);
                return marker;
            }
            catch
            {
                Undo.RevertAllDownToGroup(undo);
                throw;
            }
        }

        static Transform Child(Transform parent,string name)
        {
            foreach(Transform candidate in parent) if(candidate.name==name)return candidate;
            return parent.Find(name) ?? throw new InvalidOperationException("Missing NEREID equipment "+parent.name+" / "+name);
        }

        static Transform Search(Transform parent,string name)
            => parent.GetComponentsInChildren<Transform>(true).FirstOrDefault(c=>c.name==name && c.gameObject.activeInHierarchy);

        static Transform Mark(Transform parent,string name,Vector3 local)
        {
            var record=new GameObject(name).transform;
            Undo.RegisterCreatedObjectUndo(record.gameObject,"Place crew survey datum");
            record.SetParent(parent,false);
            record.localPosition=local;
            return record;
        }

        static void Fit(CrewRoom r,Transform t,Vector3 mount,Vector3 euler,Vector3 worldScale)
        {
            Undo.RecordObject(t,"Fit "+t.name);
            t.SetPositionAndRotation(r.vessel.TransformPoint(mount),r.vessel.rotation*Quaternion.Euler(euler));
            Vector3 prior=t.lossyScale;
            t.localScale=Vector3.Scale(t.localScale,new(worldScale.x/Mathf.Abs(prior.x),
                worldScale.y/Mathf.Abs(prior.y),worldScale.z/Mathf.Abs(prior.z)));
            PrefabUtility.RecordPrefabInstancePropertyModifications(t);
        }

        static void Move(Transform t,Vector3 destination)
        {
            Undo.RecordObject(t,"Seat "+t.name);
            t.position=destination;
            PrefabUtility.RecordPrefabInstancePropertyModifications(t);
        }

        static void FitDisplay(CrewRoom r,ShipConsole station)
        {
            var anchor=station.screenAnchor;
            if(!anchor || !anchor.TryGetComponent<BoxCollider>(out var face))
                throw new InvalidOperationException("Missing active glass on "+station.name);
            var carrier=anchor.parent;
            if(carrier.name!="Articulated display carrier")
                throw new InvalidOperationException("Missing articulated instrument mount on "+station.name);
            bool bridge=station.kind==ShipConsoleKind.Depths;
            bool tank=station.kind==ShipConsoleKind.Reservoir;
            var size=tank?new Vector2(3.86f,2.30f):bridge?new Vector2(3.32f,2.15f):new Vector2(3.20f,2.10f);
            if(bridge)
            {
                Undo.RecordObject(station.transform,"Square the command post to its chart wings");
                station.transform.SetPositionAndRotation(r.vessel.TransformPoint(new(-.23f,4.85f,-29.18f)),
                    r.vessel.rotation*Quaternion.Euler(0,180,0));
                PrefabUtility.RecordPrefabInstancePropertyModifications(station.transform);
            }
            var physical=FaceSize(face);
            Undo.RecordObject(carrier,"Size complete physical monitor");
            carrier.localScale=Vector3.Scale(carrier.localScale,new(size.x/physical.x,size.y/physical.y,1));
            float desired=tank?1.98f:bridge?1.93f:1.93f;
            carrier.position+=r.vessel.up*(desired-Vector3.Dot(anchor.position-station.transform.position,r.vessel.up));
            PrefabUtility.RecordPrefabInstancePropertyModifications(carrier);
            Undo.RecordObject(station,"Match world canvas to glass");
            station.screenSize=size;
            PrefabUtility.RecordPrefabInstancePropertyModifications(station);

            var keyboard=Child(station.transform,"Sloping operator deck");
            float keyboardHeight=Vector3.Dot(keyboard.position-station.transform.position,r.vessel.up);
            Move(keyboard,keyboard.position+r.vessel.up*(.73f-keyboardHeight));

            Vector3 normal=Vector3.ProjectOnPlane(anchor.forward,r.vessel.up).normalized;
            if(tank)
            {
                var drawers=Search(r.vessel,"Reservoir | instrument-side reference drawers");
                var side=-Vector3.Cross(r.vessel.up,normal);
                var at=station.transform.position+side*(size.x*.5f+.29f)+normal*.27f;
                var orientation=(Quaternion.Inverse(r.vessel.rotation)*Quaternion.LookRotation(normal,r.vessel.up)).eulerAngles;
                Fit(r,drawers,r.vessel.InverseTransformPoint(at),orientation,new(1.07f,.55f,.95f));
            }
            float distance=tank?2.67f:2.42f;
            Vector3 eye=anchor.position-normal*distance;
            eye+=r.vessel.up*(1.50f-Vector3.Dot(eye-station.transform.position,r.vessel.up));
            var aim=Mark(r.marker,station.kind+" | standing eye",r.marker.InverseTransformPoint(eye));
            aim.rotation=Quaternion.LookRotation(anchor.position-aim.position,r.vessel.up);
        }

        static Vector2 FaceSize(BoxCollider face) => new(
            face.transform.TransformVector(Vector3.right*face.size.x).magnitude,
            face.transform.TransformVector(Vector3.up*face.size.y).magnitude);

        static void FitRestSwitch(CrewRoom r,ShipConsole station)
        {
            var key=station.screenAnchor;
            Vector3 foot=station.transform.position;
            float current=Vector3.Dot(key.position-foot,r.vessel.up);
            if (!station.dispatchButton)
                throw new InvalidOperationException("Fit the crew rest plunger in the playable layout before placing it.");
            Vector3 shift = r.vessel.up * (1.34f-current);
            foreach (var item in new[] { station.dispatchButton.cap.parent, station.transform.Find("Protected switch case") })
            {
                Undo.RecordObject(item,"Level the rest station with the dispatch controls");
                item.position += shift;
                PrefabUtility.RecordPrefabInstancePropertyModifications(item);
            }
        }

        static void GroupScale(Transform vessel,Vector3 datum,float multiplier,params string[] names)
        {
            var origin=vessel.TransformPoint(datum);
            foreach(string name in names)
            {
                var t=Search(vessel,name);
                if(!t)continue;
                Undo.RecordObject(t,"Set working scale of "+name);
                t.position=origin+(t.position-origin)*multiplier;
                t.localScale*=multiplier;
                PrefabUtility.RecordPrefabInstancePropertyModifications(t);
            }
        }

        static void OtherFurniture(CrewRoom r)
        {
            GroupScale(r.vessel,new(5.02f,0,-5.04f),.50f,"Wet specimen bench","C-frame specimen reader","Specimen transport pods");
            GroupScale(r.vessel,new(-3.85f,0,-1.74f),.475f,"Port tank observation seats");
            GroupScale(r.vessel,new(1.74f,4.85f,-25.43f),.49f,"Bathymetric plotting chest","Relief sounding chart");
        }
    }
}

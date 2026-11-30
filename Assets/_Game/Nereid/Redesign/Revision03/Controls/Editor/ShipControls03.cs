using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Raid.Nereid.Editor
{
    public static class ShipControls03
    {
        [MenuItem("RAID/NEREID Revision 03/Fit door signals, sleep switch and equipment")]
        public static void InstallInScene() => Install(Object.FindAnyObjectByType<NereidVessel>().transform);

        public static void Install(Transform vessel)
        {
            NereidFunctionalRedesign.InstallRestSwitch();
            var scene = vessel.gameObject.scene;
            var layout = Object.FindObjectsByType<ExpeditionLayout>().Single(x => x.gameObject.scene == scene);
            var vendor = layout.dispenser;
            if (!vendor || !vendor.TryGetComponent(out BoxCollider shell) || !vendor.GetComponent<InventionVendorDisplay>())
                throw new InvalidOperationException("Missing physical cabinet in expedition layout");
            // Keep the back feet on their mount as the cabinet gains face area and depth.
            var backFoot = shell.center - new Vector3(0,shell.size.y,shell.size.z)*.5f;
            Vector3 fixedFoot = vendor.TransformPoint(backFoot);
            SizeMetres(vendor,new Vector3(1.28f,1.14f,1.16f));
            vendor.position += fixedFoot-vendor.TransformPoint(backFoot);
            Mark(vendor);
            var basket = Object.FindObjectsByType<CargoBasket>().Single(x => x.gameObject.scene == scene);
            // Lateral growth keeps the cable, cage floor and hopper unload height on their travel datums.
            SizeMetres(basket.transform,new Vector3(1.15f,1,1.14f));
            Mark(basket.transform);
            foreach (var door in vessel.GetComponentsInChildren<NereidPassageDoor>(true))
            {
                if (!door.portSeal || !door.starboardSeal) throw new InvalidOperationException(door.name);
                var a = door.portSeal.bounds;
                var b = door.starboardSeal.bounds;
                var center = (a.center+b.center)*.5f;
                center.y = Mathf.Min(a.max.y,b.max.y)+.095f;
                door.signals = FitFaces(door.transform,"Carriage interlocks",center,door.transform.forward);
                Mark(door);
            }
            var pressure = vessel.GetComponentInChildren<NereidPressureDoors>(true);
            DoorIndicators Seal(Transform leaf,Transform opposite,string label)
            {
                var left=leaf.GetComponent<BoxCollider>().bounds;
                var right=opposite.GetComponent<BoxCollider>().bounds;
                var center=(left.center+right.center)*.5f;
                center.y=Mathf.Min(left.max.y,right.max.y)+.095f;
                return FitFaces(pressure.transform,label,center,pressure.transform.right);
            }
            pressure.cabinSignals=Seal(pressure.innerPort,pressure.innerStarboard,"Cabin lock telltales");
            pressure.seaSignals=Seal(pressure.outerPort,pressure.outerStarboard,"Sea lock telltales");
            Mark(pressure);
            EditorSceneManager.MarkSceneDirty(scene);
            Debug.Log($"[NEREID03] {vessel.GetComponentsInChildren<NereidPassageDoor>(true).Length} dry doors, two wet gates, vending collider {shell.bounds.size}, cargo plan {basket.transform.lossyScale}.");
        }

        static void SizeMetres(Transform t,Vector3 metres)
        {
            t.localScale = Vector3.Scale(t.localScale, new Vector3(
                metres.x/t.TransformVector(Vector3.right).magnitude,
                metres.y/t.TransformVector(Vector3.up).magnitude,
                metres.z/t.TransformVector(Vector3.forward).magnitude));
        }
        static void Mark(Object item)
        {
            EditorUtility.SetDirty(item);
            PrefabUtility.RecordPrefabInstancePropertyModifications(item);
        }
        static DoorIndicators FitFaces(Transform mount,string label,Vector3 center,Vector3 normal)
        {
            var existing=mount.Find(label);
            if (existing && existing.TryGetComponent<DoorIndicators>(out var installed)) return installed;
            var holder = new GameObject(label).transform;
            holder.SetParent(mount,false);
            holder.SetPositionAndRotation(center,Quaternion.LookRotation(normal,Vector3.up));
            SizeMetres(holder,Vector3.one);
            var signals=holder.gameObject.AddComponent<DoorIndicators>();
            var windows=new List<Renderer>();
            var dogs=new List<Transform>();
            var graphite=NereidDispatchAuthoring.GetMaterial("Graphite forged frames");
            var alloy=NereidDispatchAuthoring.GetMaterial("Machined titanium");
            var lamp=NereidDispatchAuthoring.GetMaterial("Process key cyan");
            for(int side=-1;side<=1;side+=2)
            {
                var face=new GameObject(side<0?"Inboard operator face":"Outboard operator face").transform;
                face.SetParent(holder,false);
                face.localPosition=new Vector3(0,0,side*.255f);
                face.localRotation=Quaternion.Euler(0,side<0?180:0,0);
                // Two fixed overhead readouts show the state from either approach. No solid geometry in the opening.
                NereidDispatchAuthoring.Box(face,"Cut-off glare hood",new(0,.018f,0),new(.74f,.146f,.052f),graphite);
                var spindle=new GameObject("Rotary lock witness").transform;
                spindle.SetParent(face,false);
                spindle.localPosition=new(-.26f,.018f,.033f);
                NereidDispatchAuthoring.Box(spindle,"Cam index",Vector3.zero,new(.085f,.028f,.019f),alloy);
                dogs.Add(spindle);
                for(int i=0;i<3;i++)
                    windows.Add(NereidDispatchAuthoring.Solid(face,"Stroke "+(i+1),
                        new(-.112f+i*.148f,.018f,.033f),new(.116f,.034f,.012f),lamp,PrimitiveType.Cube).GetComponent<Renderer>());
            }
            signals.windows=windows.ToArray();
            signals.dogs=dogs.ToArray();
            return signals;
        }
    }
}

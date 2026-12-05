using System;
using System.Collections.Generic;
using System.Linq;
using Raid.Factory;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Raid.Nereid.Editor
{
    /// <summary>One-time, undoable installation onto existing fishing and ship sockets in a stopped scene.</summary>
    public static partial class NereidMillRevision02
    {
        const string Root = "Assets/_Game/Nereid/Redesign/Revision02/Mill/";
        const string Installed = "Revision 02 catch works and crew fittings";
        static readonly string[] Cabinets = { "Port suit locker", "Starboard suit locker", "Port relief suit locker", "Starboard relief suit locker" };

        [MenuItem("RAID/NEREID Revision 02/Install catch works and crew fittings")]
        static void InstallOpen()
        {
            var ship = Object.FindAnyObjectByType<NereidVessel>();
            if (!ship) throw new InvalidOperationException("Open the NEREID expedition scene.");
            Install(ship.transform);
        }

        public static void Install(Transform vessel)
        {
            if (Application.isPlaying || !vessel || !vessel.gameObject.scene.IsValid())
                throw new InvalidOperationException("The NEREID vessel must be in a stopped scene.");
            if (vessel.Find(Installed) is Transform existing && existing)
            {
                var existingMotion = existing.GetComponent<CatchMillMotion>();
                BindInstalledCassettes(existingMotion);
                Finish(vessel,existingMotion);
                return;
            }
            var scene = vessel.gameObject.scene;
            var mill = Object.FindObjectsByType<FactoryVisuals>().Single(f => f.gameObject.scene == scene);
            var layout = Object.FindObjectsByType<ExpeditionLayout>().Single(f => f.gameObject.scene == scene);
            if (mill.processingLanes.Length != 4 || !layout.goshaDen) throw new InvalidOperationException("Install the playable layout first.");
            var banks = mill.processingLanes.GroupBy(l => l.spout.GetComponentInParent<ProcessorDriveVisual>()).ToArray();
            if (banks.Length != 2 || banks.Any(b => !b.Key || b.Count()!=2 || b.Any(l => !l.landing || !l.intake || !l.cutter)))
                throw new InvalidOperationException("The four fish lanes must resolve to their two presses.");
            Undo.IncrementCurrentGroup();
            int undo = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName("Refit four processing tracks and crew gear");
            try
            {
                var rack = new GameObject(Installed);
                rack.transform.SetParent(vessel,false);
                Undo.RegisterCreatedObjectUndo(rack, "Install catch works");
                var motion = Undo.AddComponent<CatchMillMotion>(rack);
                motion.factory=mill;
                motion.tracks=new CatchMillMotion.Track[mill.processingLanes.Length];
                var fans = new List<Transform>();
                Undo.RecordObject(mill,"Connect live press indicators");
                for (int i=0;i<mill.processingLanes.Length;i++)
                {
                    var lane=mill.processingLanes[i];
                    var rot=Quaternion.LookRotation(Vector3.ProjectOnPlane(lane.landing.position-lane.intake.position,vessel.up),vessel.up);
                    var bed=Fit("Catch conveyor cassette",lane.landing,lane.landing.position,rot,vessel.lossyScale);
                    var flights=new Transform[9];
                    for (int j=0;j<flights.Length;j++)
                    {
                        flights[j]=Instance("Replaceable belt flight",bed);
                        flights[j].name="Belt flight "+(j+1);
                        Mark(flights[j].gameObject);
                    }
                    motion.tracks[i]=new CatchMillMotion.Track{cassette=bed,tensionDrum=Named(bed,"Take-up drum"),cleats=flights};
                    HideMesh(lane.landing.parent.Find("Belt underframe"));
                }
                foreach(var bank in banks)
                {
                    var drive=bank.Key;
                    Transform first=drive.firstShaft, second=drive.secondShaft;
                    var root=Fit("Two lane separation head",drive.transform,first.position,vessel.rotation,vessel.lossyScale);
                    Fit("Split pressure spout",drive.intakeCollar,drive.intakeCollar.position,vessel.rotation,vessel.lossyScale);
                    foreach(var name in new[]{"Four-lane cast conveyor bed","Starboard press mounting cheek","Port press mounting cheek",
                        "Hinged press bonnet and exit manifold","Removable drive-side hatch","Press light recess","Press working light",
                        "Four fraction discharge drawers","Front cutting shaft","Return cutting shaft"})
                        HideMesh(drive.transform.Find(name));
                    var lens=Named(root,"Process signal lens").GetComponent<Renderer>();
                    if(mill.processorLamp==drive.batchLamp)mill.processorLamp=lens;
                    if(mill.secondProcessorLamp==drive.batchLamp)mill.secondProcessorLamp=lens;
                    Undo.RecordObject(drive,"Connect the cutter assembly to its own shaft pivots");
                    drive.firstShaft=Named(root,"Infeed scoring spindle");
                    drive.secondShaft=Named(root,"Countercut spindle");
                    drive.secondShaft.position=second.position;
                    Mark(drive.secondShaft);
                    drive.batchLamp=lens;
                    Mark(drive);
                    fans.Add(Named(root,"Motor impeller"));
                    for(int i=0;i<drive.outlets.Length;i++)
                    {
                        var outlet=drive.outlets[i];
                        var pan=Fit("Fraction inspection tray",outlet.bin,outlet.bin.position,vessel.rotation,vessel.lossyScale);
                        if((drive.dischargedFractions & (1<<i))!=0)
                            Sign(pan,"Fraction stencil",new[]{"БИО","ХИТ","СПЛ","ЭЛК"}[i],new(0,.006f,-.236f),Vector3.back,.26f,.050f);
                    }
                }
                var saddles=vessel.Find("Separation manifold and support skids/Open press inspection saddles");
                if(saddles)
                    foreach(Transform t in saddles)
                        if(t.name!="Short splash guide")HideMesh(t);
                motion.driveFans=fans.ToArray();motion.Pose(0);
                foreach(var track in motion.tracks)
                    foreach(var cleat in track.cleats)Mark(cleat);
                Mark(mill);Mark(motion);
                for(int i=0;i<Cabinets.Length;i++)
                {
                    var locker=Named(vessel,Cabinets[i]);
                    var gear=Instance("Crew dressing tackle",locker);
                    Sign(gear,"Watch number","0"+(i+1),new(0,2.207f,.434f),Vector3.forward,.43f,.12f);
                }
                Instance("Inspection bench tooling",Named(vessel,"Barrel inspection bench"));
                var vendor=Instance("Deck supply vendor trim",layout.dispenser);
                Sign(vendor,"Service strip","СНАРЯЖЕНИЕ",new(0,1.080f,.110f),Vector3.forward,.79f,.089f);
                var bottleRack=Named(vessel,"Hinged reservoir bottle cassette");
                Fit("Emergency air cradle",bottleRack,bottleRack.position,vessel.rotation,vessel.lossyScale);
                HideMesh(bottleRack);
                HideMesh(Named(vessel,"Aft oxygen test bottle"));HideMesh(Named(vessel,"Forward oxygen test bottle"));
                var oldBed=Named(vessel,"Gosha sleeping berth");
                var den=layout.goshaDen;
                var pos=den.position-vessel.TransformVector(Vector3.up*.22f);
                var berth=Fit("Companion watch berth",den,pos,den.rotation,vessel.lossyScale);
                HideMesh(oldBed);
                Sign(berth,"Gosha nameplate","ГОША",new(.482f,.519f,-.003f),Vector3.left,.51f,.108f);
                var lantern=Named(berth,"Caged bunk lantern");
                var lightGo=new GameObject("Berth lantern pool");
                lightGo.transform.SetParent(lantern,false);
                lightGo.transform.position=berth.TransformPoint(new(.331f,.83f,.41f));
                lightGo.transform.rotation=Quaternion.LookRotation(berth.TransformDirection(new Vector3(-.47f,-.76f,-.38f)));
                var lamp=lightGo.AddComponent<Light>();
                lamp.type=LightType.Spot;lamp.color=new Color(1,.66f,.35f);lamp.intensity=4.2f;
                lamp.range=3.4f;lamp.spotAngle=85;lamp.innerSpotAngle=38;lamp.shadows=LightShadows.None;
                Undo.RegisterCreatedObjectUndo(lightGo,"Fit berth reading lamp");
                Finish(vessel,motion);
                EditorSceneManager.MarkSceneDirty(scene);
                Undo.CollapseUndoOperations(undo);
            }
            catch {Undo.RevertAllDownToGroup(undo); throw;}
        }

        static void BindInstalledCassettes(CatchMillMotion motion)
        {
            if (!motion || !motion.factory || motion.tracks.Length != TeamProgress.ProcessorCount ||
                motion.factory.processingLanes.Length != motion.tracks.Length)
                throw new InvalidOperationException("The installed catch works needs four authored tracks.");

            bool changed = false;
            for (int i = 0; i < motion.tracks.Length; i++)
            {
                var landing = motion.factory.processingLanes[i].landing;
                var cassette = landing ? landing.Find("Catch conveyor cassette") : null;
                if (!cassette || !motion.tracks[i].tensionDrum || !motion.tracks[i].tensionDrum.IsChildOf(cassette))
                    throw new InvalidOperationException($"Cassette and take-up drum must share processing lane {i+1}.");
                if (motion.tracks[i].cassette == cassette) continue;
                if (!changed && !EditorSceneManager.IsPreviewScene(motion.gameObject.scene))
                    Undo.RecordObject(motion,"Bind existing processor cassettes");
                motion.tracks[i].cassette = cassette;
                changed = true;
            }
            if (changed && !EditorSceneManager.IsPreviewScene(motion.gameObject.scene))
            {
                Mark(motion);
                EditorSceneManager.MarkSceneDirty(motion.gameObject.scene);
            }
        }

        static Transform Instance(string name,Transform parent)
        {
            var asset=AssetDatabase.LoadAssetAtPath<GameObject>(Root+name+".prefab");
            if (!asset)throw new InvalidOperationException("Missing refit prefab "+name);
            var obj=(GameObject)PrefabUtility.InstantiatePrefab(asset,parent);
            Undo.RegisterCreatedObjectUndo(obj,"Fit "+name);
            return obj.transform;
        }

        static Transform Fit(string name,Transform socket,Vector3 position,Quaternion rotation,Vector3 scale)
        {
            var tr=Instance(name,socket);
            tr.SetPositionAndRotation(position,rotation);
            Vector3 inherited=tr.lossyScale;
            tr.localScale=new(scale.x/inherited.x,scale.y/inherited.y,scale.z/inherited.z);
            Mark(tr);
            return tr;
        }

        static Transform Named(Transform root,string name) =>
            root.GetComponentsInChildren<Transform>(true).FirstOrDefault(t=>t.name==name)
            ?? throw new InvalidOperationException("Missing physical fitting '"+name+"' under "+root.name);

        static void HideMesh(Transform t)
        {
            if(t && t.TryGetComponent<Renderer>(out var renderer))
            {
                Undo.RecordObject(renderer,"Retire the previous skin");
                renderer.enabled=false;Mark(renderer);
            }
        }

        static void Sign(Transform root,string name,string value,Vector3 at,Vector3 normal,float width,float height)
        {
            var go=new GameObject(name,typeof(RectTransform));
            go.transform.SetParent(root,false);
            go.transform.SetLocalPositionAndRotation(at,Quaternion.LookRotation(-normal,Vector3.up));
            var text=go.AddComponent<TextMeshPro>();
            text.font=AssetDatabase.LoadAssetAtPath<TMP_FontAsset>("Assets/_Game/UI/Overhaul/Fonts/Jura/Jura-Regular.asset");
            text.text=value;text.fontSize=height*5.7f;text.color=new Color(.96f,.84f,.59f);
            text.alignment=TextAlignmentOptions.Center;text.textWrappingMode=TextWrappingModes.NoWrap;
            text.rectTransform.sizeDelta=new(width,height);text.raycastTarget=false;
            Undo.RegisterCreatedObjectUndo(go,"Fit "+name);
        }

        static void Mark(Object obj)
        {
            EditorUtility.SetDirty(obj);
            PrefabUtility.RecordPrefabInstancePropertyModifications(obj);
        }
    }
}

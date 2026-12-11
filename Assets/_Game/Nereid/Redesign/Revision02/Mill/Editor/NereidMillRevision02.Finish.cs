using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Raid.Nereid.Editor
{
    public static partial class NereidMillRevision02
    {
        const string Refit = "Open die heads and numbered watch canopies";

        static void Finish(Transform vessel,CatchMillMotion motion)
        {
            if(!motion || !motion.factory)throw new InvalidOperationException("Install the four working belts before the press portals.");
            if(motion.transform.Find(Refit))return;
            Undo.IncrementCurrentGroup();
            int undo=Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName("Outfit open press portals and watch stations");
            try
            {
                Undo.RecordObject(motion,"Connect both reduction gears");
                var banks=motion.factory.processingLanes.GroupBy(l=>l.spout.GetComponentInParent<Raid.Factory.ProcessorDriveVisual>()).ToArray();
                var rolls=new List<Transform>();var wheels=new List<Transform>();
                for(int i=0;i<banks.Length;i++)
                {
                    var group=banks[i];var press=group.Key;
                    var roof=Fit("Raised separation portal",press.transform,press.firstShaft.position,vessel.rotation,vessel.lossyScale);
                    // Transmissions occupy the outboard sides; the operator can walk between both banks.
                    float side=i==0?-1:1;
                    roof.localScale=Vector3.Scale(roof.localScale,new(side,1,1));
                    Mark(roof);
                    rolls.Add(Named(roof,"Knurled upper draw roll"));
                    wheels.Add(Named(roof,"Front flywheel with balance weights"));
                    Sign(roof,"Separator plate","Переработчик",new(0,1.245f,.373f),Vector3.forward,.68f,.11f);
                    var plate=roof.Find("Separator plate");
                    plate.localScale=new(side,1,1);Mark(plate);
                    var lettering=plate.GetComponent<TextMeshPro>();
                    lettering.color=Color.white;Mark(lettering);

                    // Only the second physical roller follows the tighter nip in the installed cassette.
                    // The original game contacts and the driven scoring shaft are the gameplay datum.
                    var cutting=press.firstShaft.parent;
                    press.secondShaft.position=cutting.TransformPoint(new(0,-.076f,-.17f));
                    Mark(press.secondShaft);

                    var spout=group.First().spout;
                    Fit("Open gravity distributor",spout,spout.position,vessel.rotation,vessel.lossyScale);
                    var first=group.First();var last=group.Last();
                    var landing=(first.landing.position+last.landing.position)*.5f;
                    var intake=(first.intake.position+last.intake.position)*.5f;
                    // The old omnidirectional 25-power lamp illuminated the wall at either end of the mill.
                    // Reuse its actual shade and isolate the working field of the two lanes.
                    var cantilever=Named(press.transform,"Inspection wash").GetComponent<Light>();
                    Aim(cantilever,Vector3.Lerp(intake,landing,.52f),9.5f,7.1f,74f,
                        NereidPracticalBeam.WorkLightColour);
                    var hood=Named(vessel,(i==0?"Outboard":"Inboard")+" cutter inspection lamp");
                    var cutterLight=hood.GetComponentInChildren<Light>(true);
                    Aim(cutterLight,roof.TransformPoint(new(0,.56f,.16f)),7.5f,6.3f,71f,NereidPracticalBeam.WorkLightColour);
                    var lamp=NewSpot(roof,"Draw head work pool",new(-.32f,.971f,.333f));
                    Aim(lamp,Vector3.Lerp(intake,landing,.78f),7.1f,7.7f,55f,NereidPracticalBeam.WorkLightColour);
                }
                motion.drawRolls=rolls.ToArray();motion.flywheels=wheels.ToArray();Mark(motion);

                for(int i=0;i<Cabinets.Length;i++)
                {
                    var locker=Named(vessel,Cabinets[i]);
                    var canopy=Instance("Personal dressing canopy",locker);
                    Sign(canopy,"Crew berth identifier","0"+(i+1),new(0,2.529f,.446f),Vector3.forward,.68f,.292f);
                    var number=canopy.Find("Crew berth identifier").GetComponent<TextMeshPro>();
                    number.color=new Color(.035f,.070f,.095f);Mark(number);
                    if(i!=0 && i!=3)continue;
                    var lamp=NewSpot(canopy,"Dressing inspection beam",new(0,2.147f,.460f));
                    Aim(lamp,canopy.TransformPoint(new(i==0?.22f:-.22f,.97f,.14f)),4.1f,3.4f,76f,NereidPracticalBeam.WorkLightColour);
                }
                var berth=Named(vessel,"Companion watch berth");
                // These two older skins each contained a solid slab over the sleeping and display space.
                // The original floor collider, feed hopper, dry stores and actual pipe remain in place.
                HideMesh(Named(vessel,"Companion shelter lamellae"));
                HideMesh(Named(vessel,"Bunk reading lamp and pressure controls"));
                HideMesh(Named(berth,"Berth backrest and nameplate"));
                var oldSign=berth.Find("Gosha nameplate");
                if(oldSign)HideMesh(oldSign);
                var den=Instance("Quilted berth alcove",berth);
                Sign(den,"Companion berth name","ГОША",new(.378f,1.047f,-.007f),Vector3.left,.75f,.17f);
                var light=Named(berth,"Berth lantern pool").GetComponent<Light>();
                Aim(light,berth.TransformPoint(new(-.28f,.29f,.18f)),6f,3.3f,85f,NereidPracticalBeam.WorkLightColour);
                var pool=Named(vessel,"Bunk reading pool").GetComponent<Light>();
                Undo.RecordObject(pool.transform,"Mount the ceiling reading light on the new crown");
                pool.transform.position=den.TransformPoint(new(.153f,1.134f,-.07f));Mark(pool.transform);
                Aim(pool,den.TransformPoint(new(-.17f,.255f,.01f)),4.2f,3.9f,82f,NereidPracticalBeam.WorkLightColour);

                var mark=new GameObject(Refit);mark.transform.SetParent(motion.transform,false);
                Undo.RegisterCreatedObjectUndo(mark,"Record installed refit");
                EditorSceneManager.MarkSceneDirty(vessel.gameObject.scene);
                Undo.CollapseUndoOperations(undo);
            }
            catch{Undo.RevertAllDownToGroup(undo);throw;}
        }

        static Light NewSpot(Transform root,string name,Vector3 local)
        {
            var go=new GameObject(name);
            go.transform.SetParent(root,false);go.transform.localPosition=local;
            var light=go.AddComponent<Light>();
            Undo.RegisterCreatedObjectUndo(go,"Mount "+name);
            return light;
        }

        static void Aim(Light light,Vector3 target,float power,float range,float angle,Color tint)
        {
            if(!light)throw new InvalidOperationException("Expected a live work luminaire.");
            Undo.RecordObject(light,"Focus the equipment work light");
            Undo.RecordObject(light.transform,"Aim the equipment work light");
            light.type=LightType.Spot;light.intensity=power;light.range=range;light.color=tint;
            light.shadows=LightShadows.None;light.spotAngle=angle;light.innerSpotAngle=angle*.59f;
            light.transform.rotation=Quaternion.LookRotation((target-light.transform.position).normalized);
            Mark(light.transform);Mark(light);
        }
    }
}

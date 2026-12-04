using System;
using UnityEditor;
using UnityEngine;

namespace Raid.Nereid.Editor
{
    public static partial class NereidIndustrialInterior02
    {
        static void InstallWatchStations(Transform vessel, Transform outfitting)
        {
            const string label = "04 Essential watch instruments";
            if (outfitting.Find(label)) return;
            var fittings = Group(outfitting, label);
            var shop = outfitting.Find("02 Harpoon fitting shop");
            var bridge = outfitting.Find("03 Navigation bridge");
            var panel = vessel.GetComponentInChildren<NereidDefenseLighting>(true);
            // Lighting on the shield's essential bus shares the supply of the alarm beacons.
            // The ordinary luminaires on the room circuit continue to dim with the cabin.
            var reserve = Group(panel ? panel.transform : fittings, "Industrial emergency inspection circuit");
            var lab = Group(fittings, "Calibration bay");
            var watch = Group(fittings, "Bridge watch");
            var bath = Group(fittings, "Aquarium inspection ports");
            BuildLab(lab, shop, reserve);
            BuildHelm(watch, bridge, reserve);
            BuildTankInspection(bath, reserve);
        }

        static void BuildLab(Transform room, Transform shop, Transform reserve)
        {
            // A return on the existing bench brings the open vice into view at the threshold.
            // Its end lies forward of the automatic door's cross passage at Z -9.94.
            var stand = Place(room, "PartsLocker", "Tool return / testing pedestal",
                new(2.45f, .007f, -9.08f), new(0, -82, 0), new(1.70f, .595f, .97f));
            Obstacle(stand, new(0, .69f, 0), new(.64f, 1.37f, .51f));
            var vice = shop.Find("Pressure jaw assembly");
            if (Unmoved(vice,new(4.53f,.905f,-8.622f)))
                FitFurniture(vice, new(2.45f,.859f,-9.38f), new(0,-21,0), Vector3.one * 1.31f);
            var spears = shop.Find("Stripped harpoon / spareline and tips");
            if (Unmoved(spears, new(3.20f,.923f,-8.62f)))
                FitFurniture(spears, new(3.76f,.924f,-8.62f), new(0,4,0), new(1.36f,1.12f,1.17f));
            Place(room, "PressureBay", "Calibration recorder bridge plate", new(4.956f, 1.67f, -10.14f),
                new(0,90,0), new(1.64f, .90f, 1));
            Place(room, "BenchLoadRecorder", "Twin-spool proof recorder", new(4.80f, 1.66f, -10.13f),
                new(0,90,0), new(1.11f, 1.13f, .97f));
            Place(room, "GuardLamp", "Recorder inspection visor", new(4.75f,2.23f,-10.14f),
                new(-19,90,0), new(1.49f, .94f, 1));
            Place(room, "GuardLamp", "Bench apron service lamp", new(3.15f,2.01f,-8.375f),
                new(-25,0,0), new(.76f,.8f,.86f));
            WorkingLight(room,"Swarf bench working pool",new(3.27f,1.94f,-8.48f),new(2.59f,.92f,-9.30f),
                NereidPracticalBeam.WorkLightColour,12.4f,5.25f,74);
            Essential(room,reserve,"Emergency calibration key",new(3.10f,1.93f,-8.50f),new(2.76f,.88f,-9.24f),
                NereidPracticalBeam.WorkLightColour,4.65f,4.45f,85);
            Essential(room,reserve,"Recorder strip inspection",new(4.56f,2.17f,-10.20f),new(4.65f,1.62f,-10.12f),
                NereidPracticalBeam.WorkLightColour,2.38f,2.55f,87);
        }

        static void BuildHelm(Transform room, Transform bridge, Transform reserve)
        {
            Place(room,"CourseRepeater","Binnacle / optical heading band",new(-.23f,6.161f,-29.33f),
                new(0,180,0),new(1.14f,.85f,.96f));
            foreach (int side in new[]{-1,1})
            {
                string hand=side<0?"Port":"Starboard";
                float x=-.23f+side*1.70f;
                var table = bridge.Find(hand+" sounding table");
                if (table && (table.localScale-Vector3.one).sqrMagnitude < .001f)
                    FitFurniture(table,table.localPosition,table.localEulerAngles,new(1.24f,1,1.12f));
                var chair=bridge.Find(hand+" suspension watch seat");
                if (chair && (chair.localScale-Vector3.one*1.09f).sqrMagnitude < .001f)
                    FitFurniture(chair,chair.localPosition,chair.localEulerAngles,Vector3.one*1.23f);
                float wingX=-.23f+side*.997f;
                var cabinet=Place(room,"PartsLocker",hand+" helm junction locker",new(wingX,4.85f,-29.43f),
                    new(0,180+side*6,0),new(.67f,.60f,.94f));
                Obstacle(cabinet,new(0,.69f,0),new(.61f,1.37f,.52f));
            }
            Place(room,"GuardLamp","Navigation red-adaptation visor",new(-.23f,6.69f,-30.01f),
                new(-42,180,0),new(1.33f,.87f,.88f));
            WorkingLight(room,"Chart and telegraph key",new(.96f,6.68f,-29.85f),new(.84f,5.58f,-28.79f),
                NereidPracticalBeam.WorkLightColour,10.4f,5.5f,78);
            // Crossing pools pick out the rubber seat edge and both casting shoulders.
            Essential(room,reserve,"Port watch relief lamp",new(-2.66f,6.71f,-29.78f),new(-1.71f,5.80f,-28.20f),
                NereidPracticalBeam.WorkLightColour,6.4f,6.6f,75);
            Essential(room,reserve,"Compass and starboard watch lamp",new(.22f,6.66f,-29.85f),new(.56f,5.72f,-28.69f),
                NereidPracticalBeam.WorkLightColour,6.7f,5.85f,88);
        }

        static void BuildTankInspection(Transform room, Transform reserve)
        {
            var lamps = room.gameObject.AddComponent<NereidSpecimenInspection>();
            var a = new Vector3(-2.38f,-.44f,-3.18f);
            var b = new Vector3(2.38f,-.44f,-1.03f);
            Place(room,"TankPrism","Port submerged elongated prism",a,new(-19,-90,0),new(2.36f,1.19f,1));
            Place(room,"TankPrism","Starboard submerged elongated prism",b,new(-19,90,0),new(2.36f,1.19f,1));
            // WetCargoShoal swims below the shield's stock centre, deeper than the old sill wash.
            lamps.port=Essential(room,reserve,"Port specimen crosslight",a+new Vector3(.11f,-.07f,0),
                new(.82f,-2.16f,-1.76f),NereidPracticalBeam.WorkLightColour,19f,10f,88);
            lamps.starboard=Essential(room,reserve,"Starboard specimen crosslight",b+new Vector3(-.11f,-.07f,0),
                new(-.81f,-2.33f,-2.79f),NereidPracticalBeam.WorkLightColour,17.6f,10.35f,87);
        }

        static Light Essential(Transform room,Transform bus,string name,Vector3 from,Vector3 to,Color colour,
            float intensity,float range,float spread)
        {
            var lamp = WorkingLight(room,name,from,to,colour,intensity,range,spread);
            lamp.transform.SetParent(bus,true);
            return lamp;
        }

        static bool Unmoved(Transform item,Vector3 at) => item && (item.localPosition-at).sqrMagnitude<.0004f;

        static void FitFurniture(Transform t,Vector3 point,Vector3 rotation,Vector3 scale)
        {
            Undo.RecordObject(t,"Fit watch station furniture");
            t.localPosition=point;
            t.localRotation=Quaternion.Euler(rotation);
            t.localScale=scale;
            PrefabUtility.RecordPrefabInstancePropertyModifications(t);
        }
    }
}

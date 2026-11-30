using UnityEditor;
using UnityEngine;

namespace Raid.Nereid.Editor
{
    public static partial class NereidCrewErgonomics03
    {
        static void Workshop(CrewRoom r)
        {
            void Shop(string name,Vector3 mount,Vector3 size,float yaw=0) =>
                Fit(r,Child(r.shop,name),mount,new(0,yaw,0),size);
            void Watch(string name,Vector3 mount,Vector3 size,float yaw=0) =>
                Fit(r,Child(r.labWatch,name),mount,new(0,yaw,0),size);
            var bench=new Vector3(3.61f,0,-8.66f);
            Shop("Machinist's bench",bench,new(1.14f,1.02f,.97f));
            // The bench reuses a separate Rev01 collider, authored under the previous visual.
            // Keep the user's original nested collider, but fit it to the resized bed.
            var support=Search(r.vessel,"Split-bed harpoon fitter").GetComponentInChildren<BoxCollider>(true);
            if(support)
            {
                var body=Child(r.shop,"Machinist's bench");
                Undo.RecordObject(support,"Match the bench collision to its new worktop");
                support.center=support.transform.InverseTransformPoint(body.position+r.vessel.up*.47f);
                var scale=support.transform.lossyScale;
                support.size=new Vector3(3.18f/Mathf.Abs(scale.x),.94f/Mathf.Abs(scale.y),.84f/Mathf.Abs(scale.z));
                PrefabUtility.RecordPrefabInstancePropertyModifications(support);
            }
            Shop("Stripped harpoon / spareline and tips",bench+new Vector3(.069f,.478f,-.015f),Vector3.one*1.04f,3);
            Watch("Tool return / testing pedestal",new(2.91f,.004f,-8.98f),new(1.68f,.64f,1.08f),-88);
            Shop("Pressure jaw assembly",new(2.91f,.465f,-9.09f),Vector3.one*.90f,-17);
            Shop("Drawer cabinet / consumables",new(4.66f,0,-8.68f),new(1.18f,1.04f,1.0f),8);

            // Wall hardware now hangs within the standing crew member's view above this particular bed.
            GroupScale(r.vessel,new(3.69f,0,-8.20f),.54f,"Tool shadow board","Regulator section plate","Workshop legend");
            Shop("Power race below toolboard",new(3.64f,.659f,-8.32f),new(1.22f,.83f,.88f));
            Shop("Calibration reference pressure",new(4.27f,.94f,-8.31f),Vector3.one*.84f);
            Shop("Bench shielded worklight",new(3.73f,1.20f,-8.31f),new(1.13f,.93f,1));
            Watch("Calibration recorder bridge plate",new(4.95f,.94f,-8.96f),new(1.32f,1.03f,.82f),90);
            Watch("Twin-spool proof recorder",new(4.84f,.928f,-8.96f),new(1.03f,1.06f,.89f),90);
            Watch("Recorder inspection visor",new(4.80f,1.21f,-8.96f),new(1.16f,.84f,.95f),90);
            Fit(r,Child(r.labWatch,"Bench apron service lamp"),new(3.14f,1.19f,-8.36f),new(-24,0,0),new(.94f,.85f,.88f));
            Fit(r,Search(r.vessel,"SkillTree | instrument-side reference drawers"),new(4.72f,0,-11.30f),
                new(0,90,0),new(1.13f,.63f,1.04f));
            Aim(r,"Swarf bench working pool",new(3.27f,1.16f,-8.43f),new(2.95f,.55f,-9.06f));
            Aim(r,"Emergency calibration key",new(3.12f,1.14f,-8.46f),new(2.93f,.53f,-9.0f));
            Aim(r,"Recorder strip inspection",new(4.70f,1.20f,-8.96f),new(4.76f,.90f,-8.96f));

            var card=Search(r.vessel,"Shop night working pool");
            if(card)Aim(r,card.name,new(3.65f,1.32f,-8.74f),new(3.62f,.53f,-8.67f));
        }

        static void Aim(CrewRoom r,string name,Vector3 from,Vector3 to)
        {
            var lamp=Search(r.vessel,name);
            if(!lamp)return;
            Undo.RecordObject(lamp,"Aim "+name);
            lamp.position=r.vessel.TransformPoint(from);
            lamp.rotation=Quaternion.LookRotation(r.vessel.TransformPoint(to)-lamp.position,r.vessel.up);
            PrefabUtility.RecordPrefabInstancePropertyModifications(lamp);
        }

        static void Helm(CrewRoom r)
        {
            const float deck=4.85f;
            foreach(int sign in new[]{-1,1})
            {
                string hand=sign<0?"Port":"Starboard";
                float x=-.23f+sign*1.38f;
                float yaw=180+sign*13;
                Vector3 console=new(x,deck,-29.23f);
                Fit(r,Child(r.bridge,hand+" sounding table"),console,new(0,yaw,0),new(1.22f,1.025f,1.10f));
                // Hood and actual dials are separate prefabs. Their placement follows the same sloping return.
                var cluster=r.vessel.TransformPoint(console)+r.vessel.rotation*Quaternion.Euler(0,yaw,0)*new Vector3(0,1.195f,.235f);
                var bank=Child(r.bridge,hand+" hooded gauge bank");
                Fit(r,bank,r.vessel.InverseTransformPoint(cluster),new(0,yaw,0),new(1.07f,.94f,1));
                for(int i=-1;i<=1;++i)
                {
                    var mark=cluster+bank.rotation*new Vector3(i*.315f,-.010f,-.075f);
                    Fit(r,Child(r.bridge,hand+" sounding dial "+(i+2)),r.vessel.InverseTransformPoint(mark),
                        new(0,yaw,i*24),Vector3.one*.72f);
                }
                var chair=Child(r.bridge,hand+" suspension watch seat");
                Fit(r,chair,new(x+sign*.10f,deck,-28.65f),new(0,sign*13,0),new(1.07f,1.04f,1.05f));
                var ped=Search(chair,"Seat height column and suspension yoke");
                Vector3 baseAt=chair.position;
                Undo.RecordObject(ped,"Lower the chair suspension");
                float h=Vector3.Dot(ped.position-baseAt,r.vessel.up);
                ped.position-=r.vessel.up*h*.31f;
                ped.localScale=Vector3.Scale(ped.localScale,new(1,.69f,1));
                PrefabUtility.RecordPrefabInstancePropertyModifications(ped);
                foreach(var id in new[]{"Upholstered rolled cushions and side bolsters","Seat back anti-slip handholds and spine"})
                {
                    var upholstery=Search(chair,id);
                    Move(upholstery,upholstery.position-r.vessel.up*.226f);
                }
                var seatHit=chair.GetComponentInChildren<BoxCollider>(true);
                Undo.RecordObject(seatHit,"Fit seat obstacle to cushion height");
                seatHit.center=new(0,.245f,0);
                seatHit.size=new(.48f,.49f,.43f);
                PrefabUtility.RecordPrefabInstancePropertyModifications(seatHit);
                Fit(r,Child(r.helmWatch,hand+" helm junction locker"),
                    new(-.23f+sign*.79f,deck,-29.27f),new(0,180+sign*6,0),new(1.16f,.61f,1.04f));
            }
            Fit(r,Child(r.helmWatch,"Binnacle / optical heading band"),new(.836f,deck+.683f,-29.34f),
                new(0,188,0),new(.79f,.79f,.86f));
            Aim(r,"Chart and telegraph key",new(.96f,6.62f,-29.85f),new(.95f,5.37f,-29.08f));
            Aim(r,"Port watch relief lamp",new(-2.66f,6.63f,-29.78f),new(-1.58f,5.34f,-28.68f));
            Aim(r,"Compass and starboard watch lamp",new(.22f,6.59f,-29.85f),new(.82f,5.37f,-29.05f));
        }
    }
}

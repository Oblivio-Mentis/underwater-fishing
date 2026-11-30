using UnityEngine;

namespace Raid.Nereid.Editor
{
    public static partial class NereidRedesignInterior
    {
        static void Hall(Room r)
        {
            // The lip and feed discharge breathe through this hole. The cast segments load
            // into outboard bearings; nothing spans the swallow or the forward pipe.
            Vector3 centre=new(0,1.56f,7.62f);
            foreach(int sign in new[]{-1,1})
            {
                string hand=sign<0?"Port":"Starboard";
                Vector3 outer=X*sign;
                var plate=r.Part(hand+" bell-mouth dog plate",centre+outer*2.56f);
                float start=sign<0?105:-10,end=sign<0?190:75;
                Arc(plate,r.frame,r.hull,centre,-X*1.20f,Y,2.39f,2.08f,.20f,180-end,180-start,7);
                Arc(plate,r.ochre,r.steel,centre-Z*.19f,-X*1.20f,Y,2.35f,2.24f,.060f,180-end+4,180-start-4,7);
                for(int k=0;k<4;k++)
                {
                    float angle=Mathf.Lerp(start+4,end-4,(k+.40f)/4)*Mathf.Deg2Rad;
                    var ray=X*1.20f*Mathf.Cos(angle)+Y*Mathf.Sin(angle);
                    var foot=centre+ray*2.26f;
                    plate.Tube(r.steel,foot-Z*.22f,foot-Z*.305f,.083f,-1,6);
                }
                var bearing=new Vector3(sign*3.19f,1.88f,7.48f);
                var anchor=new Vector3(sign*5.19f,3.36f,7.37f);
                var casting=r.Part(hand+" graft reaction clevis",bearing);
                Cast(casting,r.ivory,r.frame,bearing,-X,Y,.30f,
                    new(-.47f,-.50f),new(.37f,-.50f),new(.57f,-.25f),new(.53f,.22f),new(.12f,.54f),new(-.38f,.42f),new(-.55f,.10f));
                foreach(var p in new[]{bearing,anchor})
                {
                    casting.Tube(r.frame,p-Z*.09f,p-Z*.28f,.265f,-1,12);
                    casting.Tube(r.steel,p-Z*.28f,p-Z*.36f,.201f,-1,12);
                    casting.Tube(r.ochre,p-Z*.36f,p-Z*.41f,.102f,-1,6);
                }
                var strut=r.Part(hand+" telescopic graft restraint",(bearing+anchor)*.5f);
                var axis=(anchor-bearing).normalized;
                var a=bearing-Z*.28f;var b=anchor-Z*.28f;
                strut.Tube(r.steel,a+axis*.16f,Vector3.Lerp(a,b,.61f),.102f,-1,10);
                strut.Tube(r.ochre,Vector3.Lerp(a,b,.43f),b-axis*.16f,.199f,.174f,10);
                strut.Tube(r.rubber,Vector3.Lerp(a,b,.42f),Vector3.Lerp(a,b,.48f),.211f,-1,10);
                strut.Beam(r.hull,bearing+outer*.12f-Y*.28f,new(sign*4.08f,.15f,7.90f),.22f,.31f);
                strut.Beam(r.frame,anchor+Y*.08f+Z*.18f,new(sign*5.68f,4.35f,7.86f),.33f,.29f);

                // Two radial knees support the new coaming and visually lead the eye to the mouth.
                foreach(float z in new[]{4.84f,6.67f})
                {
                    var at=new Vector3(sign*4.70f,4.01f,z);
                    var knee=r.Part(hand+" overhead saddle "+(z<5?"aft":"fore"),at);
                    knee.Beam(r.frame,at+outer*.91f-Y*.55f,at-outer*.08f,.31f,.32f);
                    knee.Beam(r.blue,at-outer*.08f,at-outer*1.56f+Y*.21f,.25f,.25f);
                    knee.Beam(r.steel,at+outer*.64f-Y*.34f-Z*.18f,at-outer*1.19f+Y*.11f-Z*.18f,.079f,.094f);
                }
                var rail=r.Part(hand+" service skid",new(sign*3.38f,0,4.93f));
                foreach(float z in new[]{3.23f,4.52f,5.81f,7.1f})
                {
                    var at=new Vector3(sign*3.31f,.028f,z);
                    rail.Box(r.frame,at,new(.29f,.029f,1.18f),default,.029f);
                    rail.Box(r.ochre,at+Y*.016f,new(.047f,.012f,.82f));
                    rail.Box(r.steel,at+Z*.47f+Y*.013f,new(.20f,.012f,.078f));
                }
                r.TaskLamp(hand+" jaw inspection projector",new(sign*4.48f,3.89f,6.69f),
                    centre+outer*.75f,1.02f,sign<0,sign<0?16:9,6.8f);
            }
            r.Sign("Containment plate","БИОУЗЕЛ  /  ПОДАЧА",new(-3.97f,2.95f,7.49f),-Z,1.78f,.28f,r.frame);
            // Broken arch frames leave the cargo hatch, central rail and tank floor in
            // one vertical well. The deep knees stay high at the window shoulders.
            foreach(int sign in new[]{-1,1})
            foreach(float z in new[]{-7.27f,-.37f,3.42f})
            {
                int bay=z<-4?1:z<1?2:3;
                var pos=new Vector3(sign*4.68f,3.83f,z);
                var rib=r.Part((sign<0?"Port":"Starboard")+" split vault frame "+bay,pos);
                var flank=X*sign;
                var seat=pos+flank*.91f-Y*.52f;
                var knuckle=pos-flank*.14f+Y*.14f;
                var tip=pos-flank*1.71f+Y*.30f;
                rib.Beam(r.hull,seat,knuckle,.26f,.30f);
                rib.Beam(r.blue,knuckle,tip,.23f,.26f);
                rib.Beam(r.ivory,seat+Y*.44f+flank*.07f,tip+Y*.13f,.15f,.12f);
                foreach(float t in new[]{.22f,.59f})
                    rib.Beam(r.steel,Vector3.Lerp(knuckle,tip,t),Vector3.Lerp(seat+Y*.44f,tip+Y*.13f,t+.14f),.081f,.083f);
                rib.Box(r.ochre,knuckle-Z*.14f,new(.25f,.13f,.055f));
            }
            r.Sign("Hall departure board","←  МАСТЕРСКАЯ    ·    ЦЕХ  →",new(0,2.97f,-7.91f),Z,2.60f,.26f,r.frame);
            // The hatch/rail above the reservoir and the full glazing under foot stay open.
            foreach(int sign in new[]{-1,1})
            {
                var at=new Vector3(sign*2.48f,.033f,-2);
                var edge=r.Part((sign<0?"Port":"Starboard")+" tank sill",at);
                for(int i=0;i<5;i++)
                {
                    var shoe=new Vector3(at.x,.021f,-5.78f+1.88f*i);
                    edge.Box(r.frame,shoe,new(.15f,.038f,1.64f),default,.04f);
                    edge.Box(r.steel,shoe+Y*.021f,new(.087f,.018f,1.12f));
                    edge.Box(r.ice,shoe+Y*.032f+Z*.61f,new(.068f,.009f,.15f));
                }
            }
        }

        static void Workshop(Room r)
        {
            // The working upgrade screen is on the outboard wall, facing the central aisle.
            // Machinery occupies the forward return, keeping the monitor's firing cone clear.
            var datum=new Vector3(3.69f,0,-8.57f);
            var desk=r.Part("Split-bed harpoon fitter",datum);
            foreach(float off in new[]{-1.18f,1.18f})
            {
                var leg=datum+X*off;
                Cast(desk,r.blue,r.frame,leg,Z,Y,.22f,new(-.36f,.03f),new(.36f,.03f),new(.36f,.18f),
                    new(.25f,.27f),new(.20f,.82f),new(-.35f,.82f));
                desk.Box(r.frame,leg+Y*.075f,new(.40f,.15f,.84f));
            }
            desk.Box(r.ivory,datum+Y*.88f,new(2.86f,.145f,.79f),default,.095f);
            desk.Box(r.frame,datum+Y*.66f+Z*.19f,new(2.48f,.38f,.28f),default,.08f);
            desk.Box(r.ochre,datum+Y*.774f-Z*.39f,new(1.33f,.056f,.055f));
            desk.Collision(datum+Y*.46f,new(2.84f,.92f,.75f));
            var bed=datum+Y*1.04f;
            var slide=r.Part("Harpoon calibration slide",bed);
            foreach(float oz in new[]{-.125f,.125f})
                slide.Tube(r.steel,bed-X*1.05f+Z*oz,bed+X*.80f+Z*oz,.046f,-1,10);
            foreach(float ox in new[]{-.87f,.52f})
            {
                var jaw=bed+X*ox;
                Cast(slide,r.ochre,r.frame,jaw,Z,Y,.21f,new(-.18f,-.08f),new(.18f,-.08f),
                    new(.18f,.14f),new(.10f,.28f),new(-.09f,.28f),new(-.18f,.15f));
            }
            var sample=r.Part("Clamped replaceable spear barrel",bed+Y*.20f);
            sample.Tube(r.steel,bed-X*.95f+Y*.20f,bed+X*1.05f+Y*.20f,.056f,.035f,8);
            sample.Tube(r.rubber,bed-X*.89f+Y*.20f,bed-X*.22f+Y*.20f,.095f,.079f,10);
            var p=bed+X*.99f+Y*.02f;
            var screw=r.Part("Vise handwheel",p);
            Arc(screw,r.ochre,r.frame,p,Z,Y,.16f,.119f,.058f,0,360,10);
            for(int i=0;i<3;i++)
            {
                var spoke=Quaternion.AngleAxis(i*120,X)*Y;
                screw.Beam(r.steel,p,p+spoke*.134f,.030f,.035f);
            }
            var shadow=datum+new Vector3(0,1.65f,.36f);
            var board=r.Part("Tool shadow board",shadow);
            board.Box(r.frame,shadow,new(2.78f,.98f,.13f),default,.085f);
            board.Box(r.blue,shadow-Z*.071f,new(2.62f,.81f,.045f),default,.07f);
            for(int k=0;k<4;k++)
            {
                var at=shadow+new Vector3(-.96f+k*.31f,-.025f,-.12f);
                var end=at+Y*(.23f-k*.026f)+X*.037f;
                board.Beam(r.steel,at-Y*.22f,end,.055f,.073f);
                board.Beam(r.steel,end-X*.068f,end-Y*.065f,.055f,.050f);
                board.Beam(r.steel,end+X*.068f,end-Y*.065f,.055f,.050f);
                board.Box(r.ochre,at-Y*.14f,new(.076f,.15f,.068f));
            }
            // An editable engraved cross-section of the regulator pressure valve.
            var diagram=r.Part("Regulator section plate",shadow+X*.79f);
            var d=shadow+X*.75f-Z*.118f;
            diagram.Box(r.ivory,d,new(.80f,.51f,.039f),default,.026f);
            foreach(float y in new[]{-.103f,.103f})diagram.Beam(r.blue,d-X*.30f+Y*y-Z*.03f,d+X*.25f+Y*y-Z*.03f,.016f,.014f);
            Arc(diagram,r.blue,r.blue,d-Z*.028f,-X,Y,.172f,.151f,.009f,0,360,12);
            r.TaskLamp("Bench inspection arm",datum+new Vector3(-.42f,2.58f,.12f),bed,1.42f,true,15,5);
            r.Sign("Workshop legend","МАСТЕРСКАЯ  /  КАЛИБРОВКА",datum+new Vector3(.02f,2.28f,.28f),
                -Z,2.30f,.23f,r.frame);
        }
    }
}

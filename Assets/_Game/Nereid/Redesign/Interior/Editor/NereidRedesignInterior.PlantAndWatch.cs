using UnityEngine;

namespace Raid.Nereid.Editor
{
    public static partial class NereidRedesignInterior
    {
        static void Processing(Room r)
        {
            // Two open gantries, one for each pair of working lanes. All four
            // belts, shafts, grinders and their fish/VFX bindings belong to FactoryVisuals.
            for(int pair=0;pair<2;pair++)
            {
                float x=pair==0?-4.90f:-2.25f;
                string tag=pair==0?"Outboard":"Inboard";
                var gantry=r.Part(tag+" mill extraction truss",new(x,2.60f,-13.73f));
                foreach(int sign in new[]{-1,1})
                {
                    var p=new Vector3(x+sign*.69f,2.66f,-13.93f);
                    var crown=p+new Vector3(-sign*.16f,.62f,-.48f);
                    gantry.Beam(r.frame,p,crown,.14f,.13f);
                    gantry.Beam(r.steel,p+Y*.08f+Z*.09f,crown+Z*.57f,.071f,.070f);
                    gantry.Box(r.blue,crown+Y*.10f,new(.28f,.19f,.75f),default,.07f);
                    gantry.Beam(r.ochre,p+Z*.77f+Y*.16f,p+Z*.11f,.079f,.073f);
                }
                var p0=new Vector3(x,2.49f,-14.19f);
                var hood=r.Part(tag+" split mist hood",p0);
                foreach(int sign in new[]{-1,1})
                {
                    var pos=p0+X*(sign*.36f);
                    Cast(hood,r.blue,r.frame,pos,Z,Y,.63f,new(-.46f,-.11f),new(.44f,-.11f),
                        new(.48f,-.01f),new(.18f,.23f),new(-.28f,.23f),new(-.49f,.08f));
                    hood.Box(r.rubber,pos-Y*.115f,new(.54f,.038f,.77f));
                    foreach(float z in new[]{-.24f,-.07f,.10f,.27f})
                        hood.Box(r.steel,pos+new Vector3(0,-.139f,z),new(.50f,.026f,.038f));
                    hood.Tube(r.ochre,pos+Y*.22f-Z*.12f,pos+Y*.39f-Z*.12f,.115f,.101f,8);
                    hood.Tube(r.steel,pos+Y*.37f-Z*.12f,pos+Y*.55f-Z*.22f,.10f,-1,8);
                }
                var tray=r.Part(tag+" segregated drain",new(x,0,-14.99f));
                for(int i=0;i<2;i++)
                {
                    var d=new Vector3(x+(i-.5f)*.67f,.023f,-15.17f);
                    tray.Box(r.frame,d,new(.62f,.035f,1.02f));
                    for(int j=0;j<8;j++)tray.Box(r.steel,d+Z*((j-3.5f)*.114f)+Y*.021f,new(.53f,.019f,.042f));
                }
                r.TaskLamp(tag+" cutter inspection lamp",new(x,2.41f,-13.61f),new(x,.91f,-14.35f),
                    1.09f,pair==0,9,4.8f);
                r.Sign(tag+" overhead lane number",pair==0?"ЛИНИИ  1 · 2":"ЛИНИИ  3 · 4",
                    new(x,2.63f,-13.56f),Z,1.20f,.22f,r.frame);
            }
            // Floor combs mark the central operator lane without a raised trip lip.
            var well=r.Part("Flush washdown spine",new(-3.56f,.026f,-12.77f));
            for(int i=0;i<5;i++)
            {
                var at=new Vector3(-3.56f,.028f,-14.80f+i*.92f);
                well.Box(r.frame,at,new(.30f,.024f,.82f),default,.034f);
                for(int n=0;n<6;n++)
                    well.Box(r.steel,at+Z*((n-2.5f)*.122f)+Y*.014f,new(.24f,.012f,.038f),Quaternion.Euler(0,11,0));
            }
            r.Sign("Mill entry designation","ЦЕХ  /  ПЕРЕРАБОТКА",new(-4.87f,2.78f,-8.39f),-Z,1.84f,.25f,r.frame);
        }

        static void Equipment(Room r)
        {
            // Assembly canopies are suspended over the locker bank. The stair
            // runs portside and the original, interactable vending machine remains clear.
            foreach(float z in new[]{-18.48f,-21.92f})
            {
                var at=new Vector3(3.20f,2.95f,z);
                var bonnet=r.Part(z>-20?"Forward dressing canopy":"Aft dressing canopy",at);
                Cast(bonnet,r.ivory,r.frame,at,-X,Y,2.42f,new(-.90f,-.20f),new(.46f,-.20f),
                    new(.82f,-.09f),new(.92f,.15f),new(.60f,.30f),new(-.90f,.30f));
                var left=at-X*.54f-Y*.22f;
                bonnet.Box(r.frame,left,new(.29f,.065f,2.23f));
                bonnet.Box(r.ice,left-Y*.037f,new(.109f,.025f,1.90f));
                foreach(float zz in new[]{-.93f,.93f})
                {
                    var eye=at+new Vector3(.66f,.21f,zz);
                    bonnet.Tube(r.steel,eye,eye+Y*.27f,.055f,-1,8);
                    bonnet.Tube(r.frame,eye+Y*.22f,eye+Y*.31f,.108f,-1,8);
                }
            }
            var cradle=new Vector3(3.84f,.05f,-16.82f);
            var rack=r.Part("Hinged reservoir bottle cassette",cradle);
            rack.Box(r.frame,cradle+Y*.09f,new(.63f,.18f,.93f));
            rack.Box(r.blue,cradle+X*.23f+Y*.61f,new(.13f,1.02f,.91f));
            foreach(float z in new[]{-.22f,.22f})
            {
                var p=cradle+Z*z;
                var bottle=r.Part((z<0?"Aft":"Forward")+" oxygen test bottle",p+Y*.69f);
                bottle.Tube(r.frame,p+Y*.16f,p+Y*.25f,.155f,.168f,12);
                bottle.Tube(r.ivory,p+Y*.24f,p+Y*.93f,.166f,-1,12);
                bottle.Tube(r.blue,p+Y*.92f,p+Y*1.05f,.166f,.064f,12);
                bottle.Tube(r.steel,p+Y*1.05f,p+Y*1.14f,.061f,-1,8);
                bottle.Beam(r.ochre,p+Y*1.13f-Z*.095f,p+Y*1.13f+Z*.095f,.041f,.047f);
                foreach(float h in new[]{.38f,.74f})
                    bottle.Tube(r.rubber,p+Y*h,p+Y*(h+.052f),.172f,-1,12);
            }
            rack.Collision(cradle+Y*.56f,new(.60f,1.12f,.90f));
            r.TaskLamp("Breathing set check light",new(3.41f,2.87f,-17.90f),new(3.73f,.95f,-17.72f),
                .73f,false,9,4.7f);
            r.Sign("Equipment door plate","СНАРЯЖЕНИЕ",new(2.89f,2.66f,-16.31f),-Z,1.47f,.24f,r.frame);
            r.Sign("Bridge stair plate","↑  МОСТИК",new(-3.76f,2.43f,-17.57f),Z,.95f,.22f,r.frame);
        }

        static void Airlock(Room r)
        {
            // Outboard pump nests against the forward wall inside the existing flood
            // chamber. Neither the moving seal nor the pressure-pad ray passes through it.
            var at=new Vector3(8.11f,.60f,-12.58f);
            var shoe=r.Part("Flood bypass pump bed",at);
            Cast(shoe,r.blue,r.frame,at,-X,Y,.29f,new(-.85f,-.50f),new(.85f,-.50f),
                new(.85f,-.31f),new(.57f,-.08f),new(.45f,.10f),new(-.59f,.10f),new(-.85f,-.22f));
            var pump=at+new Vector3(-.145f,.24f,-.21f);
            var volute=r.Part("Faceted flood pump volute",pump);
            volute.Tube(r.frame,pump+Z*.13f,pump-Z*.17f,.38f,.345f,14);
            volute.Tube(r.blue,pump-Z*.15f,pump-Z*.23f,.343f,.287f,14);
            Arc(volute,r.steel,r.frame,pump-Z*.234f,-X,Y,.238f,.175f,.043f,0,360,12);
            for(int i=0;i<6;i++)
            {
                var spoke=Quaternion.AngleAxis(60*i,Z)*Y;
                volute.Tube(r.steel,pump+spoke*.267f-Z*.20f,pump+spoke*.267f-Z*.256f,.035f,-1,6);
            }
            var bore=pump+X*.28f+Y*.14f+Z*.025f;
            var tube=r.Part("Flood bypass return and valve",bore);
            tube.Tube(r.ochre,bore,bore+X*.48f,.113f,-1,10);
            tube.Tube(r.steel,bore+X*.45f,bore+X*.56f+Y*.09f,.111f,-1,10);
            tube.Tube(r.ochre,bore+X*.56f+Y*.09f,bore+X*.56f+Y*.63f,.111f,-1,10);
            tube.Tube(r.steel,bore+X*.56f+Y*.60f,bore+X*.56f+Y*.69f,.144f,-1,10);
            var gauge=bore+X*.55f+Y*.37f-Z*.12f;
            tube.Tube(r.frame,gauge+Z*.05f,gauge-Z*.04f,.104f,-1,12);
            tube.Tube(r.ivory,gauge-Z*.04f,gauge-Z*.052f,.084f,-1,12);
            tube.Beam(r.alarm,gauge-Z*.058f,gauge+new Vector3(-.047f,.033f,-.058f),.014f,.012f);
            // Keep the full door aperture, pad clearances and gradual waterline untouched.
            r.TaskLamp("Flood valve inspection light",pump+new Vector3(.33f,1.05f,.07f),pump,.43f,false,4.6f,3.6f);
            r.Sign("Flood pump identification","ОСУШЕНИЕ  /  02",pump+new Vector3(.05f,.66f,.02f),-Z,1.08f,.18f,r.frame);
            var seal=r.Part("Dry threshold foot markings",new(5.49f,.025f,-14));
            for(int k=0;k<8;k++)
                seal.Box(r.ochre,new(5.42f,.028f,-14+(k-3.5f)*.305f),new(.13f,.014f,.13f),Quaternion.Euler(0,26,0));
        }

        static void Bridge(Room r)
        {
            // Helm, seats and sea windows are the existing functional fixtures.
            // The brow follows the two panoramic wings and holds red-adaptation reading lamps.
            foreach(int sign in new[]{-1,1})
            {
                string hand=sign<0?"Port":"Starboard";
                var at=new Vector3(sign*2.27f,6.94f,-30.03f);
                var visor=r.Part(hand+" folded chartroom brow",at);
                Cast(visor,r.blue,r.frame,at,Z,Y,3.61f,new(-.23f,-.22f),new(.10f,-.22f),new(.60f,-.05f),
                    new(.64f,.12f),new(.49f,.21f),new(-.26f,.21f));
                visor.Box(r.rubber,at+new Vector3(0,-.20f,-.10f),new(3.32f,.045f,.14f));
                for(int n=0;n<3;n++)
                {
                    var p=at+X*((n-1)*1.08f)+new Vector3(0,-.16f,.18f);
                    visor.Box(r.frame,p,new(.68f,.063f,.095f));
                    visor.Box(r.warm,p-Y*.037f,new(.53f,.015f,.047f));
                }
                var cabinet=new Vector3(sign*4.09f,5.23f,-28.39f);
                var repeater=r.Part(hand+" bridge repeater chest",cabinet);
                Cast(repeater,r.ivory,r.frame,cabinet,Z,Y,.29f,new(-.73f,-.33f),new(.73f,-.33f),
                    new(.73f,.13f),new(.54f,.37f),new(-.62f,.37f),new(-.73f,.22f));
                var face=cabinet-X*(sign*.17f)+Y*.07f;
                for(int n=0;n<3;n++)
                {
                    var p=face+Z*((n-1)*.36f);
                    repeater.Tube(r.frame,p,p-X*(sign*.037f),.127f,-1,12);
                    repeater.Tube(r.steel,p-X*(sign*.038f),p-X*(sign*.047f),.105f,-1,12);
                    repeater.Tube(r.rubber,p-X*(sign*.048f),p-X*(sign*.057f),.091f,-1,12);
                    var h=p-X*(sign*.062f);
                    repeater.Beam(r.ochre,h,h+Y*(.053f+n*.006f)+Z*((n-1)*.032f),.012f,.015f);
                }
            }
            r.TaskLamp("Bridge recessed chart key",new(1.51f,7.00f,-26.27f),new(1.65f,5.73f,-25.49f),
                .74f,true,6.5f,4.3f);
            r.Sign("Bridge landing plate","ХОДОВАЯ РУБКА",new(-1.15f,6.95f,-24.93f),-Z,1.34f,.23f,r.frame);
        }
    }
}

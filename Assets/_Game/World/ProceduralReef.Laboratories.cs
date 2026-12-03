using Raid.World;
using UnityEngine;
using UnityEngine.Rendering;

namespace Raid.Nereid
{
    public sealed partial class ProceduralReef
    {
        // A pressed plate has an everted lip, clipped corners and a separately shaded face.
        // Coordinates are centred on the backing plane; +Z points into the room.
        static void PressedStationPlate(ReefGeometry mesh, Vector3 centre, Quaternion facing,
            float width, float height, float lip, Color edge, Color face)
        {
            float x = width * .5f, y = height * .5f;
            float cut = Mathf.Min(.23f, Mathf.Min(x, y) * .32f);
            var border = new Vector2[] { new(-x + cut, -y), new(x - cut, -y), new(x, -y + cut),
                new(x, y - cut), new(x - cut, y), new(-x + cut, y), new(-x, y - cut), new(-x, -y + cut) };
            int middle = mesh.Add(centre + facing * (Vector3.forward * lip), face);
            int contour = mesh.VertexCount;
            Vector3 Front(Vector2 v) => centre + facing * new Vector3(v.x * (1f - .5f * lip / x),
                v.y * (1f - .5f * lip / y), lip);
            foreach (var corner in border) mesh.Add(Front(corner), face);
            for (int i = 0; i < border.Length; i++)
            {
                int next = (i + 1) % border.Length;
                mesh.Face(middle, contour + i, contour + next);
                var a = border[i]; var b = border[next];
                Flat(mesh, centre + facing * new Vector3(a.x, a.y, 0), centre + facing * new Vector3(b.x, b.y, 0),
                    Front(b), Front(a), edge);
            }
        }

        static void FitStationWallBay(ReefGeometry mesh, Vector3 sill, Quaternion facing, float width, int service)
        {
            Vector3 At(float x, float y, float z) => sill + facing * new Vector3(x,y,z);
            var coating = service == 0 ? new Color(.26f,.34f,.33f) : new Color(.36f,.42f,.39f);
            PressedStationPlate(mesh, At(0,1.66f,0), facing, width, 2.49f, .09f, Enamel * .72f, coating);
            Box(mesh, At(0,.84f,.105f), new Vector3(width - .28f,.075f,.035f), facing, Paint[4]);
            // Service louvers and removable inspection covers share Nereid's enamel, bare metal and oxide trim.
            if (service == 0)
            {
                PressedStationPlate(mesh, At(-width*.16f,1.91f,.091f), facing, width*.50f,.67f,.055f,Enamel,Paint[4]*.52f);
                for (int i = 0; i < 4; i++)
                    Box(mesh, At(-width*.16f,1.71f+.116f*i,.155f),new Vector3(width*.40f,.044f,.054f),facing,Enamel);
            }
            else
            {
                Box(mesh,At(width*.28f,2.42f,.105f),new Vector3(.29f,.062f,.034f),facing,service==1 ? BrushedSteel : Enamel);
                Box(mesh,At(width*.34f,1.52f,.13f),new Vector3(.046f,.28f,.075f),facing,Paint[4]);
            }
        }

        static void FitGalleryUpperWall(ReefGeometry shell, Vector3 sill, Quaternion facing,
            float length, RoomPlan room, System.Collections.Generic.List<WallGap> gaps, Vector2 wall, Vector2 tangent, Vector3 worldTangent)
        {
            // The broad pressure liner stepping back above the galleries reads at ship scale.
            // Avoid occluding the elevated emergency outlet or inspection windows.
            int bays = Mathf.Max(2,Mathf.FloorToInt(length/4.2f));
            float pitch = (length-1.6f)/bays;
            float lower = room.galleryDeck + 1.33f, height = room.height - lower - 1.34f;
            if (height < 1.1f) return;
            for (int i=0; i<bays; i++)
            {
                float offset=(i+.5f-bays*.5f)*pitch;
                float width = pitch-.13f;
                Vector2 centre = wall + tangent*offset;
                bool aperture = gaps.Exists(g => g.top > lower-.15f && g.bottom < lower+height &&
                    Mathf.Abs(Vector2.Dot(centre-g.at,tangent)) < (g.width+width)*.5f+.18f);
                if (aperture) continue;
                var position=sill+worldTangent*offset+Vector3.up*(lower+height*.5f);
                PressedStationPlate(shell,position,facing,width,height,.13f,Enamel*.67f,
                    i % 3 == 1 ? new Color(.22f,.33f,.34f) : new Color(.34f,.39f,.35f));
                var stripe = position-Vector3.up*(height*.31f)+facing*Vector3.forward*.14f;
                Box(shell,stripe,new Vector3(width*.88f,.09f,.033f),facing,Enamel*.79f);
            }
        }

        // Rectangular steel sections keep flat flange faces even on diagonal knuckles.
        static void StationBeam(ReefGeometry metal, Vector3 a, Vector3 b, float web, float flange,
            Vector3 widthAxis, Color finish)
        {
            var axis = b - a;
            Box(metal, (a + b) * .5f, new Vector3(web, flange, axis.magnitude),
                Quaternion.LookRotation(axis, widthAxis), finish);
        }

        void FitHallDeck(DungeonPlan station, RoomPlan hall, ReefGeometry metal, Quaternion turn)
        {
            // Flush drainage trays run either side of the transfer lane. The inset combs
            // and occasional enamel survey marks remain below the existing deck seam caps.
            float halfRun=hall.size.y*.5f-.72f, lane=Mathf.Min(3.1f,hall.size.x*.16f);
            int bays=Mathf.Max(2,Mathf.FloorToInt(halfRun*2/3.5f));
            float pitch=halfRun*2/bays;
            Vector3 At(float x,float y,float z) => station.World(hall.centre.x+x,y,hall.centre.y+z);
            void Stamp(float x,float y,float z,float width,float depth,Color shade)
            {
                var c=At(x,y,z);
                Face(metal,c,turn*Vector3.right*(width*.5f),turn*Vector3.forward*(depth*.5f),shade);
            }
            var lights=Into(Batch.Glow,station.origin);
            for (int i=0;i<bays;i++)
            {
                float z=(i+.5f)*pitch-halfRun;
                for(int side=-1;side<=1;side+=2)
                {
                    int first=metal.VertexCount;
                    var x=side*lane;
                    Stamp(x,.11f,z,.63f,pitch-.22f,Paint[4]*.66f);
                    Stamp(x-side*.365f,.112f,z,.061f,pitch-.25f,Enamel);
                    for(int slat=0;slat<6;slat++)
                        Stamp(x,.118f,z+(slat-2.5f)*(pitch-.53f)/6,.51f,.065f,Enamel*.84f);
                    if (side==1 && i%2==0)
                        Box(lights,At(x-side*.45f,.121f,z+.31f),new Vector3(.055f,.015f,.27f),turn,
                            new Color(.22f,.45f,.43f));
                    metal.SetPractical(first,At(x,1.10f,z+.31f),0);
                }
            }
        }

        void FitHallCrossframes(DungeonPlan station, RoomPlan hall, ReefGeometry metal, Quaternion turn)
        {
            float w = hall.size.x*.5f, d = hall.size.y*.5f, roof = hall.height;
            Vector3 At(float x,float y,float z) => station.World(hall.centre.x+x,y,hall.centre.y+z);
            var depthAxis = turn * Vector3.forward;
            var lights = Into(Batch.Glow, station.origin);
            var hull = new Color(.15f,.23f,.25f);
            var enamel = new Color(.49f,.51f,.42f);
            // Deep cantilever knees catch the light several metres below the roof. Their lower
            // ends stay above both lower entrances and the upper deck's clear headroom.
            for (int bay = -1; bay <= 1; bay++)
            {
                float z = bay * d * .67f;
                for (int side = -1; side <= 1; side += 2)
                {
                    int first = metal.VertexCount;
                    var shoe = At(side*(w-.24f),Mathf.Max(hall.galleryDeck+2.55f,roof*.61f),z);
                    var elbow = At(side*w*.74f,roof-1.44f,z);
                    var tip = At(side*w*.51f,roof-.55f,z);
                    var spring = At(side*(w-.28f),roof-.48f,z);
                    StationBeam(metal,shoe,elbow,.37f,.55f,depthAxis,hull);
                    StationBeam(metal,elbow,tip,.31f,.49f,depthAxis,hull);
                    StationBeam(metal,spring,tip,.22f,.43f,depthAxis,enamel*.76f);
                    StationBeam(metal,Vector3.Lerp(shoe,elbow,.51f),Vector3.Lerp(spring,tip,.37f),.13f,.23f,depthAxis,BrushedSteel*.78f);
                    Box(metal,shoe,new Vector3(.45f,.68f,.90f),turn,Paint[1]);
                    var tubeA = Vector3.Lerp(shoe,elbow,.26f) - Vector3.up*.27f;
                    var tubeB = Vector3.Lerp(shoe,elbow,.78f) - Vector3.up*.27f;
                    StationBeam(metal,tubeA,tubeB,.15f,.40f,depthAxis,Paint[4]);
                    bool working = bay == 0 || bay * side > 0;
                    if (working)
                        StationBeam(lights,Vector3.Lerp(tubeA,tubeB,.09f)-Vector3.up*.082f,
                            Vector3.Lerp(tubeA,tubeB,.91f)-Vector3.up*.082f,.045f,.24f,depthAxis,
                            bay == 0 ? new Color(.23f,.50f,.52f) : new Color(.41f,.46f,.48f));
                    metal.SetPractical(first,working ? (tubeA+tubeB)*.5f-Vector3.up*.33f :
                        At(0,hall.galleryDeck,z),bay == 0 ? 0 : 1);
                }
                int tieStart = metal.VertexCount;
                Box(metal,At(0,roof-.47f,z),new Vector3(w*1.03f,.25f,.40f),turn,hull);
                metal.SetPractical(tieStart,At(0,roof-1.5f,z+.6f),0);
            }
        }

        void FitGalleryBalcony(DungeonPlan station, RoomPlan hall, ReefGeometry metal, Quaternion turn)
        {
            float w = hall.size.x*.5f, deck = hall.galleryDeck, z = -hall.size.y*.07f;
            float root = w-2.12f, nose = Mathf.Max(.65f,root-Mathf.Min(5.5f,w*.46f));
            float length = root-nose;
            if (length < 1.6f) return;
            Vector3 At(float x,float y,float dz) => station.World(hall.centre.x+x,y,hall.centre.y+z+dz);
            int first = metal.VertexCount;
            const float halfDeck = 1.22f;
            Box(metal,At((root+nose)*.5f,deck-.12f,0),new Vector3(length,.24f,halfDeck*2),turn,Paint[4]*.73f);
            for (int sign = -1; sign <= 1; sign += 2)
            {
                var socket = At(root,deck-1.20f,sign*.77f);
                var tip = At(nose+.64f,deck-.24f,sign*.77f);
                StationBeam(metal,socket,tip,.16f,.19f,turn*Vector3.forward,Enamel*.82f);
                Box(metal,At((root+nose)*.5f,deck+.99f,sign*halfDeck),new Vector3(length,.10f,.10f),turn,BrushedSteel);
                Box(metal,At((root+nose)*.5f,deck+.48f,sign*halfDeck),new Vector3(length,.054f,.055f),turn,Enamel);
                for (int i = 0; i <= 2; i++)
                    Box(metal,At(Mathf.Lerp(nose+.055f,root-.06f,i*.5f),deck+.50f,sign*halfDeck),
                        new Vector3(.075f,.99f,.08f),turn,Enamel);
            }
            Box(metal,At(nose,deck+1f,0),new Vector3(.10f,.095f,2*halfDeck),turn,BrushedSteel);
            // A compact angled process desk at the tip leaves the route along the gallery open.
            var facing = turn * Quaternion.Euler(0,90,0);
            var console = At(nose+.21f,deck+.81f,0);
            Box(metal,console-Vector3.up*.37f,new Vector3(.89f,.88f,.58f),facing,Paint[1]);
            var rake = facing * Quaternion.Euler(-34,0,0);
            PressedStationPlate(metal,console,rake,1.35f,.86f,.12f,Enamel,new Color(.28f,.35f,.33f));
            var face = console+rake*new Vector3(-.16f,.08f,.13f);
            Box(metal,face,new Vector3(.67f,.34f,.038f),rake,Paint[4]);
            var markers = Into(Batch.Glow, station.origin);
            for (int k = 0; k < 3; k++)
                Box(markers,face+rake*new Vector3(-.18f+.13f*k,-.05f+.022f*k,.027f),
                    new Vector3(.070f,.046f+.045f*k,.022f),rake,new Color(.20f,.57f,.56f));
            metal.SetPractical(first,face+facing*Vector3.forward*.36f+Vector3.up*.34f,0);
        }

        void FitStationWorkBay(DungeonPlan station, RoomPlan room, ReefGeometry metal, Quaternion turn)
        {
            // Reserve a real length of wall. Door, porthole and loot positions can all vary by seed.
            const float bayHalfWidth = 2.0f;
            Vector2 wall = default, inside = default;
            float best = -1;
            for (int side = 0; side < 4; side++)
            {
                int axis = side / 2;
                Vector2 inward = (axis == 0 ? Vector2.right : Vector2.up) * (side % 2 == 0 ? 1 : -1);
                Vector2 along = axis == 0 ? Vector2.up : Vector2.right;
                float depth = axis == 0 ? room.size.x : room.size.y;
                float run = axis == 0 ? room.size.y : room.size.x;
                float travel = run*.5f - bayHalfWidth - .75f;
                if (travel < 0) continue;
                for (int i = -1; i <= 1; i++)
                {
                    Vector2 candidate = room.centre - inward*(depth*.5f) + along*(i*travel);
                    float clearance = Vector2.Distance(candidate+inward,room.salvageTray) - 2.9f;
                    if (clearance <= 0) continue;
                    foreach (var gap in station.gaps)
                    {
                        if (gap.axis != axis || Mathf.Abs(Vector2.Dot(candidate-gap.at,inward)) > .1f) continue;
                        clearance = Mathf.Min(clearance, Mathf.Abs(Vector2.Dot(candidate-gap.at,along)) -
                            gap.width*.5f - bayHalfWidth - .34f);
                    }
                    if (clearance <= Mathf.Max(0,best)) continue;
                    best = clearance; wall = candidate; inside = inward;
                }
            }
            if (best < 0) return;
            Vector3 foot = station.World(wall.x+inside.x*.46f,0,wall.y+inside.y*.46f);
            var heading = Quaternion.LookRotation(turn * new Vector3(inside.x,0,inside.y));
            Vector3 At(float x,float y,float z) => foot + heading*new Vector3(x,y,z);
            var steel = new Color(.32f,.39f,.39f);
            var ivory = new Color(.51f,.51f,.41f);
            var optics = Into(Batch.Glow,station.origin);
            int first = metal.VertexCount;
            float top = Mathf.Min(4.0f,room.height-.75f);
            Box(metal,At(0,.27f,.63f),new Vector3(3.83f,.32f,1.31f),heading,Paint[4]*.73f);
            for (int side = -1; side <= 1; side+=2)
            {
                Box(metal,At(side*1.72f,top*.53f,.12f), new Vector3(.16f,top,.32f),heading,steel);
                StationBeam(metal,At(side*1.72f,top-.69f,.12f),At(side*1.72f,top-.16f,1.05f),
                    .14f,.15f,heading*Vector3.right,Enamel);
            }
            Box(metal,At(0,top-.13f,.61f),new Vector3(3.92f,.27f,1.15f),heading,Paint[1]);
            Vector3 lamp = At(.62f,top-.30f,.93f);
            bool pump = room.exhibit == 1;
            Box(optics,lamp,new Vector3(1.13f,.046f,.20f),heading,
                pump ? new Color(.74f,.78f,.80f) : new Color(.62f,.66f,.69f));
            if (pump)
            {
                // Heat exchanger: a tapered drum, belted flanges and an ochre bypass line.
                Vector3 Bearing(float x) => At(x,1.36f,.61f);
                metal.Tube(new[]{Bearing(-1.55f),Bearing(-1.31f),Bearing(-1.15f),Bearing(.97f),Bearing(1.24f),Bearing(1.39f)},
                    new[]{.22f,.40f,.69f,.69f,.43f,.27f},steel,12);
                foreach (float x in new[]{-1.10f,-.89f,.70f,.94f})
                    metal.Tube(new[]{Bearing(x),Bearing(x+.073f)},new[]{.73f,.73f},Enamel,12);
                for (int end = -1; end <= 1; end += 2)
                    Box(metal,At(end*.87f,.62f,.60f),new Vector3(.39f,.45f,.97f),heading,BrushedSteel*.76f);
                var run = new[]{Bearing(-1.59f),At(-1.60f,2.52f,.61f),At(-1.35f,2.81f,.61f),
                    At(1.25f,2.81f,.61f),At(1.51f,2.52f,.61f),Bearing(1.51f)};
                metal.Tube(run,new[]{.12f,.12f,.13f,.13f,.12f,.12f},BrushedSteel,8);
            }
            else if (room.exhibit == 2)
            {
                // Two pressure cassettes with an empty central bay where one has been pulled.
                for (int i = -1; i <= 1; i++)
                {
                    float x = i*1.02f;
                    Box(metal,At(x,top-.46f,.64f),new Vector3(.79f,.25f,.76f),heading,steel);
                    Box(metal,At(x,.52f,.64f),new Vector3(.88f,.16f,.86f),heading,Paint[1]);
                    if (i == 0) continue;
                    float head = Mathf.Min(top-.63f,2.91f);
                    metal.Tube(new[]{At(x,.61f,.63f),At(x,.83f,.63f),At(x,head-.27f,.63f),At(x,head,.63f)},
                        new[]{.28f,.44f,.44f,.27f},ivory,8);
                    for (int band = 0; band < 2; band++)
                    {
                        float y = Mathf.Lerp(.96f,head-.4f,band);
                        metal.Tube(new[]{At(x,y,.63f),At(x,y+.13f,.63f)},new[]{.46f,.46f},Enamel,8);
                    }
                    Box(metal,At(x,1.67f,1.055f),new Vector3(.11f,.78f,.047f),heading,Paint[4]);
                }
            }
            else
            {
                // Paired hydrophone terminals. A broken screen sits dark next to the live receiver.
                for (int side = -1; side <= 1; side += 2)
                {
                    float x = side*.84f;
                    Box(metal,At(x,1.02f,.59f),new Vector3(1.44f,1.14f,.90f),heading,Paint[1]);
                    var angle = heading * Quaternion.Euler(-26,0,side == -1 ? 0 : -5);
                    var desk = At(x,1.72f,.81f);
                    PressedStationPlate(metal,desk,angle,1.65f,.73f,.13f,steel,ivory);
                    Box(metal,desk+angle*new Vector3(-.14f,.04f,.14f),new Vector3(.92f,.44f,.046f),angle,Paint[4]*.52f);
                    if (side == -1)
                        for (int k = 0; k < 5; k++)
                            Box(optics,desk+angle*new Vector3(-.48f+k*.12f,.025f+.045f*Mathf.Sin(k*1.32f),.174f),
                                new Vector3(.095f,.035f,.023f),angle,new Color(.17f,.49f,.45f));
                }
                metal.Tube(new[]{At(0,2.04f,.22f),At(.16f,2.44f,.25f),At(.14f,top-.28f,.10f)},
                    new[]{.048f,.07f,.07f},Rust,6);
            }
            metal.SetPractical(first,lamp-Vector3.up*.29f,pump ? 1 : 0);
        }

        static Vector2[] PressureMouth(float halfWidth, float shoulder, float rise, float crown)
        {
            return new Vector2[]{new(-halfWidth,-.20f),new(-halfWidth,shoulder),new(-crown,rise),
                new(crown,rise),new(halfWidth,shoulder),new(halfWidth,-.20f)};
        }

        // A two-sided pressed box section, open down to the deck. Looking from the sea
        // exposes the flange and its dark reveal; looking out from the lab shows its return.
        static void FitPressureFlange(ReefGeometry shell, Vector3 centre, Quaternion facing,
            Vector2[] throat, float width, float depth, Color finish)
        {
            Vector3 P(Vector2 v,float z) => centre + facing*new Vector3(v.x,v.y,z);
            Vector2 Lip(Vector2 v) => new(v.x + Mathf.Sign(v.x)*width, v.y + (v.y>0 ? width : 0));
            for (int i=1;i<throat.Length;i++)
            {
                var a=throat[i-1]; var b=throat[i];
                var A=Lip(a); var B=Lip(b);
                Flat(shell,P(a,0),P(b,0),P(b,depth),P(a,depth),Enamel*.58f);
                Flat(shell,P(a,depth),P(b,depth),P(B,depth),P(A,depth),finish);
                Flat(shell,P(A,depth),P(B,depth),P(B,0),P(A,0),Paint[1]);
                Flat(shell,P(A,0),P(B,0),P(b,0),P(a,0),finish*.69f);
            }
        }

        void FitStationDock(DungeonPlan site, ReefGeometry metal, float door, float mouth)
        {
            var facing=Quaternion.Euler(0,site.yaw,0);
            var markers=Into(Batch.Glow,site.origin);
            var pale=new Color(.53f,.55f,.46f);
            var marine=new Color(.16f,.31f,.34f);
            var amber=new Color(.95f,.48f,.13f);
            var blue=new Color(.26f,.70f,.68f);
            float width=site.EntryHalfWidth;
            Vector3 At(float x,float y,float z) => site.World(x,y,z);
            Vector2[] Profile(float t)
            {
                float half=Mathf.Lerp(site.EntryDoorWidth*.5f+.16f,width,t);
                float rise=Mathf.Lerp(DungeonPlan.EntryDoorHeight+.16f,DungeonPlan.EntryCrown,t);
                return PressureMouth(half,Mathf.Lerp(rise-.68f,DungeonPlan.EntrySpring,t),rise,half*.65f);
            }
            var back=Profile(0); var fore=Profile(1);
            // Splayed boarding lock with a short canopy projecting clear of the broken rock.
            float outer=mouth+.76f;
            for (int i=1;i<fore.Length;i++)
            {
                var a=back[i-1]; var b=back[i]; var A=fore[i-1]; var B=fore[i];
                Flat(metal,At(a.x,a.y,door+.08f),At(A.x,A.y,outer),
                    At(B.x,B.y,outer),At(b.x,b.y,door+.08f),i==3 ? marine*.71f : marine);
            }
            FitPressureFlange(metal,At(0,0,door+.10f),facing,back,.18f,.28f,pale);
            FitPressureFlange(metal,At(0,0,(door+outer)*.5f),facing,Profile(.5f),.17f,.26f,Enamel);
            FitPressureFlange(metal,At(0,0,outer-.16f),facing,fore,.48f,.39f,pale);
            FitPortalManifold(site,metal,mouth);
            // Docking shoes step down into the bed. The centre has a smooth ramp with
            // millimetre-high stripes; the handholds and feed lines stay along the edge.
            float start=door+.18f,end=outer+2.55f;
            float body=(outer-start);
            Box(metal,At(0,.01f,start+body*.5f),new Vector3(width*1.72f,.16f,body),facing,Paint[1]*.83f);
            Vector3 Toe(float x)
            {
                var p=At(x,0,end);
                var sand=OnMeshBed(new Vector2(p.x,p.z));
                p.y=Mathf.Min(site.origin.y+.06f,sand.y+.065f);
                return p;
            }
            var deckL=At(-width*.86f,.092f,outer); var deckR=At(width*.86f,.092f,outer);
            Flat(metal,deckL,Toe(-width*.8f),Toe(width*.8f),deckR,Enamel*.83f);
            for (int side=-1;side<=1;side+=2)
            {
                float x=side*width;
                var shoe=At(x+.29f*side,1.76f,outer+.11f);
                Box(metal,shoe,new Vector3(.69f,3.55f,.93f),facing,marine);
                PressedStationPlate(metal,shoe+facing*Vector3.forward*.49f,facing,.81f,2.93f,.11f,Enamel,pale);
                Box(metal,shoe+facing*new Vector3(0,.59f,.64f),new Vector3(.42f,1.13f,.18f),facing,Paint[4]);
                for (int light=0;light<3;light++)
                    Box(markers,shoe+facing*new Vector3(0,.94f-light*.285f,.75f),
                        new Vector3(.20f,.17f,.044f),facing,light==2?blue:amber);
                for (int k=0;k<4;k++)
                    Box(metal,At(side*(width*.66f),.102f,outer-.36f-k*.52f),
                        new Vector3(.47f,.018f,.14f),facing*Quaternion.Euler(0,side*27f,0),BrushedSteel);
                var rail=new[]{At(side*(width-.32f),.17f,outer+1.96f),At(side*(width-.32f),.95f,outer+1.67f),
                    At(side*(width-.32f),1.02f,outer+.24f),At(side*(width-.32f),.16f,outer+.12f)};
                metal.Tube(rail,new[]{.09f,.09f,.09f,.09f},BrushedSteel*.87f,7);
            }
            // The broad key at the top and the short approach lamps are visible before the
            // wall consoles. Retired shutters are stowed up in the header, never across the waterway.
            var header=At(0,DungeonPlan.EntryCrown+.28f,outer+.18f);
            Box(metal,header,new Vector3(width*1.60f,.66f,.81f),facing,marine);
            PressedStationPlate(metal,header+facing*Vector3.forward*.42f,facing,width*1.54f,.56f,.085f,pale,marine);
            for (int k=-1;k<=1;k++)
                Box(markers,header+facing*new Vector3(k*.67f,0,.523f),new Vector3(.49f,.096f,.038f),facing,
                    site.stationType==StationType.PumpWell ? amber : blue);
            FitDockEquipment(site,metal,facing,outer,width);
        }

        void FitDockEquipment(DungeonPlan site,ReefGeometry metal,Quaternion facing,float mouth,float width)
        {
            // Each arrival has a different silhouette mounted on the exposed seaward face.
            Vector3 At(float x,float y,float z) => site.World(x,y,mouth+z);
            float x=-(width+.89f);
            var steel=new Color(.30f,.39f,.39f);
            var scope=Into(Batch.Glow,site.origin);
            if (site.stationType==StationType.PumpWell)
            {
                for (int i=0;i<2;i++)
                {
                    float axis=x-i*.82f;
                    var flow=new[]{At(axis,.13f,.22f),At(axis,.73f,1.06f),
                        At(axis,2.94f,1.06f),At(axis,3.55f,.51f),At(axis,3.55f,-.46f)};
                    metal.Tube(flow,new[]{.21f,.31f,.31f,.27f,.27f},i==0 ? BrushedSteel : steel,10);
                    for(int j=0;j<2;j++)
                        metal.Tube(new[]{At(axis,.99f+j*1.59f,1.06f),At(axis,1.13f+j*1.59f,1.06f)},
                            new[]{.38f,.38f},Enamel,10);
                }
            }
            else if(site.stationType==StationType.Observatory)
            {
                var hub=At(x,2.85f,.80f);
                StationBeam(metal,At(x,.1f,.11f),hub,.22f,.28f,facing*Vector3.right,Enamel);
                var tilt=facing*Quaternion.Euler(-22,-17,0);
                Vector3 Sensor(float az,float radius,float depth) =>
                    hub+tilt*new Vector3(Mathf.Cos(az)*radius,Mathf.Sin(az)*radius,depth);
                const int petals=9;
                for(int i=0;i<petals;i++)
                {
                    float a=2*Mathf.PI*i/petals,b=a+2*Mathf.PI/petals-.035f;
                    Flat(metal,Sensor(a,.19f,.04f),Sensor(a,.97f,.38f),Sensor(b,.97f,.38f),Sensor(b,.19f,.04f),steel);
                }
                metal.Tube(new[]{hub,hub+tilt*Vector3.forward*.84f},new[]{.13f,.06f},BrushedSteel,8);
                var eye=hub+tilt*Vector3.forward*.84f;
                scope.Tube(new[]{eye,eye+tilt*Vector3.forward*.095f},new[]{.082f,.067f},new Color(.31f,.73f,.70f),8);
            }
            else
            {
                // Outboard cargo corbel, pulley and separated sling parked beside the cargo lane.
                var basePoint=At(x,.16f,.06f); var elbow=At(x,3.90f,.14f); var arm=At(x-.92f,4.23f,1.82f);
                StationBeam(metal,basePoint,elbow,.37f,.31f,facing*Vector3.right,steel);
                StationBeam(metal,elbow,arm,.28f,.42f,Vector3.up,BrushedSteel);
                StationBeam(metal,Vector3.Lerp(basePoint,elbow,.73f),Vector3.Lerp(elbow,arm,.81f),
                    .12f,.18f,facing*Vector3.right,Enamel);
                var wheelAxis=facing*Vector3.right*.16f;
                metal.Tube(new[]{arm-wheelAxis,arm+wheelAxis},new[]{.28f,.28f},Enamel,12);
                var sling=arm-Vector3.up*1.61f;
                metal.Tube(new[]{arm,sling,sling+facing*new Vector3(-.25f,-.24f,.06f),
                    sling+facing*new Vector3(-.43f,-.06f,.06f)},new[]{.045f,.055f,.076f,.065f},BrushedSteel,7);
            }
        }

        void FitStationEscapeTrunk(DungeonPlan site, ReefGeometry metal, float inner, float outer)
        {
            var facing=Quaternion.Euler(0,site.yaw+180,0);
            var zero=site.World(site.EscapeDoor.x,site.EscapeSill,outer);
            Vector3 At(float x,float y,float z) => zero+facing*new Vector3(x,y,z);
            const float width=DungeonPlan.EscapeHalfWidth, rise=DungeonPlan.EscapeHeight;
            float length=inner-outer;
            var aperture=PressureMouth(width,2.80f,rise,1.45f);
            var shell=new Color(.20f,.30f,.32f);
            var porcelain=new Color(.55f,.55f,.44f);
            var lens=Into(Batch.Glow,site.origin);
            for (int i=1;i<aperture.Length;i++)
            {
                var a=aperture[i-1];var b=aperture[i];
                Flat(metal,At(a.x,a.y,-length),At(a.x,a.y,.48f),At(b.x,b.y,.48f),At(b.x,b.y,-length),shell);
            }
            int hoops=Mathf.Max(2,Mathf.CeilToInt(length/2.95f));
            for(int i=0;i<hoops;i++)
            {
                float z=Mathf.Lerp(-length+.13f,-.5f,i/(float)(hoops-1));
                FitPressureFlange(metal,At(0,0,z),facing,PressureMouth(width-.13f,2.68f,rise-.11f,1.39f),
                    .19f,.15f,i%2==0?Enamel:porcelain*.74f);
            }
            FitPressureFlange(metal,At(0,0,.26f),facing,aperture,.35f,.48f,porcelain);
            // The outside landings are rigid swim platforms, including the raised freight
            // sill. Only side kick-plates and a half handrail rise above the landing.
            float floorStart=-length+.06f,floorEnd=2.14f;
            Box(metal,At(0,-.074f,(floorStart+floorEnd)*.5f),new Vector3(width*1.83f,.22f,floorEnd-floorStart),
                facing,Paint[1]);
            for(int j=0;j<7;j++)
                Box(metal,At(0,.044f,.30f+j*.255f),new Vector3(3.13f,.012f,.056f),facing,Enamel);
            for (int side=-1;side<=1;side+=2)
            {
                var arm=new[]{At(side*(width-.26f),-.14f,2.02f),At(side*(width-.26f),-.95f,.30f),
                    At(side*(width-.26f),-.93f,-.11f)};
                metal.Tube(arm,new[]{.13f,.13f,.15f},Enamel,6);
                float y=side>0 ? 1.65f : 2.45f;
                Box(metal,At(side*(width+.17f),y,.75f),new Vector3(.35f,.82f,.29f),facing,Paint[4]);
                Box(lens,At(side*(width+.17f),y,.91f),new Vector3(.18f,.54f,.045f),facing,new Color(.68f,.72f,.74f));
            }
            // One watertight leaf has swung all the way out against its stop. A folded hinge
            // and wheel stand silhouetted beside the aperture, never inside the return route.
            var hinge=At(-width-.07f,.05f,.80f);
            var leaf=facing*Quaternion.Euler(0,66f,0);
            Vector3 Leaf(float x,float y,float z) => hinge+leaf*new Vector3(x,y,z);
            var panel=Leaf(-.93f,1.30f,.03f);
            Box(metal,panel,new Vector3(1.86f,2.52f,.18f),leaf,Paint[4]);
            PressedStationPlate(metal,panel+leaf*Vector3.forward*.10f,leaf,1.73f,2.42f,.11f,Enamel,shell);
            for (int i=0;i<2;i++)
            {
                var pin=Leaf(-.02f,.43f+i*1.48f,0);
                metal.Tube(new[]{pin,pin+Vector3.up*.29f},new[]{.13f,.13f},BrushedSteel,8);
            }
            var hub=Leaf(-.99f,1.38f,.34f);
            const int spokes=8;
            var wheel=new Vector3[spokes+1];var thickness=new float[spokes+1];
            for(int i=0;i<=spokes;i++)
            {
                float angle=i*2*Mathf.PI/spokes;
                wheel[i]=hub+leaf*new Vector3(Mathf.Cos(angle)*.34f,Mathf.Sin(angle)*.34f,0);
                thickness[i]=.048f;
                if(i%2==0 && i<spokes)
                    metal.Tube(new[]{hub,wheel[i]},new[]{.041f,.032f},BrushedSteel,6);
            }
            metal.Tube(wheel,thickness,BrushedSteel,6);
            // Two upward steps on the green transom are a distinct rescue symbol at a distance.
            Box(metal,At(0,rise+.19f,.67f),new Vector3(1.61f,.41f,.28f),facing,Paint[4]);
            for(int sign=-1;sign<=1;sign+=2)
                StationBeam(lens,At(0,rise+.29f,.83f),At(sign*.40f,rise+.12f,.83f),.055f,.036f,
                    facing*Vector3.forward,new Color(.66f,.71f,.73f));
        }

        void FitPortalManifold(DungeonPlan station, ReefGeometry metal, float mouth)
        {
            // A salvaged lock handle and exposed hydraulic elbows identify the main entrance
            // from the reef. Mount them against the liner, outside the 3 m centre passage.
            var heading = Quaternion.Euler(0, station.yaw-90, 0);
            var basePoint = station.World(station.EntryHalfWidth-.38f,0,mouth-.84f);
            Vector3 At(float x,float y,float z) => basePoint+heading*new Vector3(x,y,z);
            PressedStationPlate(metal,At(0,1.76f,0),heading,1.35f,1.81f,.10f,Enamel,Paint[1]);
            for (int line = 0; line < 2; line++)
            {
                float y = 1.36f+line*.32f;
                var run = new[]{At(-.57f,y+.36f,.12f),At(-.44f,y+.18f,.24f),
                    At(-.27f,y,.28f),At(.40f,y,.28f),At(.56f,y-.17f,.13f)};
                metal.Tube(run,new[]{.074f,.085f,.085f,.085f,.067f},line == 0 ? BrushedSteel : Enamel,8);
            }
            var lens = Into(Batch.Glow, station.origin);
            Box(lens,At(.22f,2.38f,.112f),new Vector3(.61f,.08f,.034f),heading,new Color(.67f,.71f,.72f));
        }

        void LightStationPassages(DungeonPlan station, Quaternion rotation)
        {
            // Recessed pressure-door strips read from either side of the jamb. Brighter strips identify the exit in the dark.
            var lights = Into(Batch.Glow, station.origin);
            var hall = station.rooms[0];
            float front = hall.centre.y + hall.size.y*.5f;
            foreach (var gap in station.gaps)
            {
                bool exterior = gap.axis==1 && Mathf.Abs(gap.at.y-front)<.05f || gap.at==station.EscapeDoor;
                if (gap.bottom>.1f && !exterior || gap.top-gap.bottom<1.6f) continue;
                var along = gap.axis==0 ? Vector2.up : Vector2.right;
                var colour = exterior ? new Color(.82f,.86f,.87f) : new Color(.44f,.48f,.51f);
                var turn = rotation * Quaternion.Euler(0,gap.axis==0 ? 90 : 0,0);
                for (int side=-1; side<=1; side+=2)
                {
                    var jamb = gap.at + along * (side * (gap.width * .5f-.035f));
                    for (int k=0; k<2; k++)
                        Box(lights,station.World(jamb.x,gap.bottom+.66f+k*.21f,jamb.y),
                            new Vector3(.048f,k==0?.26f:.07f,.52f),turn,colour);
                }
            }
        }

        void FitSpecimenGantry(DungeonPlan station, RoomPlan room, ReefGeometry steel, Quaternion turn)
        {
            // The hoist occupies the upper volume of the port-side research bay. Both the
            // central well and the starboard gallery remain clear for divers and cargo.
            int firstVertex = steel.VertexCount;
            float x = -room.size.x * .27f, z = -room.size.y * .07f, roof = room.height;
            Vector3 At(float dx, float dy, float dz) => station.World(room.centre.x+x+dx, dy, room.centre.y+z+dz);
            var markers = Into(Batch.Glow, station.origin);
            var ceramic = new Color(.52f, .52f, .37f);
            var steelBlue = Enamel * .72f;
            for (int side = -1; side <= 1; side += 2)
            {
                float dx = side * .56f;
                Box(steel, At(dx, roof-.29f, 0), new Vector3(.20f,.30f,4.7f),turn,steelBlue);
                for(int end=-1;end<=1;end+=2)
                    Box(steel, At(dx, roof-.13f, end*1.95f),new Vector3(.60f,.23f,.22f),turn,Paint[4]);
            }
            Box(steel,At(0,roof-.55f,.42f),new Vector3(1.62f,.35f,1.08f),turn,BrushedSteel*.78f);
            var elbow=At(.34f,roof-1.42f,1.12f);
            var wrist=At(.18f,roof-2.27f,.15f);
            steel.Tube(new[]{At(0,roof-.62f,.42f),elbow,wrist},new[]{.27f,.21f,.14f},steelBlue,8);
            steel.Tube(new[]{elbow-turn*Vector3.right*.29f,elbow+turn*Vector3.right*.29f},
                new[]{.30f,.30f},Rust,10);
            steel.Tube(new[]{At(-.48f,roof-.72f,.42f),At(-.49f,roof-1.44f,1.08f),wrist},
                new[]{.047f,.075f,.042f},Paint[4],6);

            // The suspended survey sample has a crooked spine, descending pairs of rib cages
            // and a long broken jaw. Space between the ribs is visible from the gallery.
            float y = roof - 2.96f;
            Vector3 Bone(float dz) => At(.17f + .15f*Mathf.Sin(dz*1.8f), y+.11f*dz, dz);
            steel.Tube(new[]{Bone(-1.85f),Bone(-1.0f),Bone(-.35f),Bone(.36f),Bone(1.1f),Bone(1.55f)},
                new[]{.035f,.09f,.14f,.155f,.18f,.087f},ceramic,7);
            for (int i=0;i<8;i++)
            {
                float t=i/7f, dz=Mathf.Lerp(-1.3f,.96f,t);
                float span=.20f+.42f*Mathf.Sin(t*Mathf.PI*.87f);
                for(int side=-1;side<=1;side+=2)
                {
                    var joint=Bone(dz);
                    Vector3 Rib(float outwards,float down,float back) =>
                        joint+turn*new Vector3(side*span*outwards,-span*down,back);
                    steel.Tube(new[]{joint,Rib(.84f,.22f,-.08f),Rib(1,.80f,-.16f),Rib(.38f,1.37f,-.23f)},
                        new[]{.066f,.055f,.043f,.015f},ceramic*(.81f+t*.17f),6);
                }
            }
            for (int side=-1;side<=1;side+=2)
            {
                var joint=Bone(1.1f);
                steel.Tube(new[]{joint,joint+turn*new Vector3(side*.31f,-.17f,.26f),
                    joint+turn*new Vector3(side*.14f,-.31f,.68f)},new[]{.19f,.15f,.055f},ceramic,7);
                var clamp=Bone(.05f)+turn*new Vector3(side*.31f,-.16f,0);
                steel.Tube(new[]{wrist,wrist+turn*new Vector3(side*.39f,-.30f,0),clamp},
                    new[]{.11f,.087f,.055f},BrushedSteel,7);
            }
            var backLight=At(-.75f,y-.20f,-.10f);
            steel.Tube(new[]{At(-.68f,roof-.30f,-.54f),backLight},new[]{.034f,.036f},Paint[4],5);
            Box(steel,backLight,new Vector3(.22f,.19f,1.28f),turn,Paint[1]);
            Box(markers,backLight+turn*Vector3.right*.12f,new Vector3(.035f,.085f,1.06f),turn,new Color(.67f,.71f,.73f));
            steel.SetPractical(firstVertex, backLight, 0);
        }

        void SuspendStationSediment(DungeonPlan station, RoomPlan room, Material material, ref ReefRandom random)
        {
            int count=room.hasGallery?92:28;
            var centers=new Vector3[count*4];
            var corners=new Vector2[count*4];
            var motion=new Vector2[count*4];
            var colors=new Color32[count*4];
            var indices=new int[count*6];
            Vector2[] quad={new(-1,-1),new(-1,1),new(1,1),new(1,-1)};
            Color cool=new(.56f,.78f,.76f), warm=new(.81f,.65f,.45f);
            for(int i=0;i<count;i++)
            {
                Vector3 p;
                if(i%3==0)
                {
                    // A denser pocket of loose fibres slowly circulates in front of the service lamp.
                    p=new Vector3(room.salvageTray.x-room.centre.x,1.9f,room.salvageTray.y-room.centre.y)*.76f;
                    p+=new Vector3(random.Range(-.65f,.65f),random.Range(-.55f,.90f),random.Range(-.65f,.65f));
                }
                else p=new Vector3(random.Range(-.43f,.43f)*room.size.x,random.Range(.75f,room.height-.75f),
                    random.Range(-.43f,.43f)*room.size.y);
                var spec=new Vector2(random.Range(0,6.28f),random.Range(.012f,i%8==0?.047f:.027f));
                var colour=Color.Lerp(room.exhibit==1?warm:cool,Color.white,random.Range(0,.35f));
                colour.a=random.Range(.43f,.84f);
                for(int v=0;v<4;v++){int k=i*4+v;centers[k]=p;corners[k]=quad[v];motion[k]=spec;colors[k]=colour;}
                int n=i*6, b=i*4;
                indices[n]=b;indices[n+1]=b+1;indices[n+2]=b+2;indices[n+3]=b;indices[n+4]=b+2;indices[n+5]=b+3;
            }
            var mesh=new Mesh{name="Suspended silt and fibres",vertices=centers,uv=corners,uv2=motion,colors32=colors,triangles=indices};
            mesh.bounds=new Bounds(Vector3.up*(room.height*.5f),new Vector3(room.size.x,room.height,room.size.y));
            owned.Add(mesh);
            var volume=new GameObject(mesh.name);
            volume.transform.SetParent(region.transform,false);
            volume.transform.SetPositionAndRotation(station.World(room.centre.x,0,room.centre.y),Quaternion.Euler(0,station.yaw,0));
            volume.AddComponent<MeshFilter>().sharedMesh=mesh;
            var renderer=volume.AddComponent<MeshRenderer>();
            renderer.sharedMaterial=material;
            renderer.shadowCastingMode=ShadowCastingMode.Off;
            renderer.receiveShadows=false;
            detail.Add(renderer);
        }
    }
}

using System;
using System.Linq;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Raid.Nereid.Editor
{
    /// <summary>Fits the paired service rooms and restores the enclosed stair inside engineering.</summary>
    public static class ServiceDeckPassages
    {
        const string Kit = "Assets/_Game/Nereid/ShipRebuild/";
        const string RootName = "Service deck passage castings";
        const string Folder = Kit + "Meshes/Service deck passages";
        static readonly Vector3 Foot = new(-2.35f, 0, -17.65f);
        static readonly Vector3 Landing = new(-2.35f, 4.85f, -24.85f);

        static Material Finish(string name) =>
            AssetDatabase.LoadAssetAtPath<Material>(Kit + "Materials/" + name + ".mat")
            ?? throw new InvalidOperationException("Missing passage finish " + name);

        static Transform Part(Transform parent, string path) =>
            parent.Find(path) ?? throw new InvalidOperationException("Missing service deck part " + path);

        static void Modified(Object item)
        {
            EditorUtility.SetDirty(item);
            if (PrefabUtility.IsPartOfPrefabInstance(item)) PrefabUtility.RecordPrefabInstancePropertyModifications(item);
        }

        static void Enable(Transform t, bool value)
        {
            t.gameObject.SetActive(value);
            Modified(t.gameObject);
        }

        static void At(Transform ship, Transform t, Vector3 pos)
        {
            t.position = ship.TransformPoint(pos);
            Modified(t);
        }

        static void Save(ShipSectionMesh mesh) => mesh.Store(Folder + "/" + mesh.node.name + ".asset", true);

        public static void Apply(Transform ship)
        {
            var previous = ship.Find(RootName);
            if (previous) Object.DestroyImmediate(previous.gameObject);
            var assemblies = new GameObject(RootName).transform;
            assemblies.SetParent(ship, false);
            if (!AssetDatabase.IsValidFolder(Folder)) AssetDatabase.CreateFolder(Kit + "Meshes", "Service deck passages");

            var divisions = Part(ship, "Research and separation bulkheads");
            Enable(Part(ship, "Service corridor returns"), false);
            foreach (var door in divisions.GetComponentsInChildren<NereidPassageDoor>())
                SideRoom(ship, assemblies, door);

            var rooms = Part(ship, "NEREID_Rebuilt");
            var equipment = Part(rooms, "EquipmentRoom");
            var transfer = Part(rooms, "AftTransfer");
            Enable(Part(equipment, "Service deck pressure arch"), false);
            Enable(Part(transfer, "Process hall pressure arch"), false);
            CrossPassage(ship, assemblies, Part(equipment,"Machinery passage"), false);
            CrossPassage(ship, assemblies, Part(transfer,"Pump room passage"), true);
            Companionway(ship, assemblies, equipment);
        }

        public static void Validate(Transform ship)
        {
            Physics.SyncTransforms();
            var millWall = Part(ship, RootName + "/Machinery service diaphragm");
            // Both sides of the former stair breach must now terminate on solid, static wall.
            foreach (float x in new[]{-3.20f,-2.58f,-1.80f})
            foreach (float y in new[]{.30f,1.15f,2.0f,2.30f,3.05f})
            foreach (int side in new[]{-1,1})
            {
                var point = ship.TransformPoint(new Vector3(x,y,-16.11f + side*.45f));
                if (!Physics.RaycastAll(point, -side*ship.forward, ship.TransformVector(Vector3.forward*.78f).magnitude,
                        ~0, QueryTriggerInteraction.Ignore).Any(h => h.collider.transform.IsChildOf(millWall)))
                    throw new InvalidOperationException($"Former mill stair breach is open at ({x}, {y}) face {side}.");
            }

            var capsule=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Game/Prefabs/Diver.prefab").GetComponent<CharacterController>();
            foreach(float x in new[]{-3.72f,-3.55f,-3.38f})
            for(int i=0;i<101;i++)
            {
                float z=Mathf.Lerp(-16.98f,-24.28f,i/100f);
                var foot=ship.TransformPoint(new Vector3(x,0,z))+ship.up*(capsule.skinWidth+.04f);
                foreach(var obstacle in Physics.OverlapCapsule(foot+ship.up*capsule.radius,
                    foot+ship.up*(capsule.height-capsule.radius),capsule.radius,~0,QueryTriggerInteraction.Ignore))
                    if(obstacle.transform.IsChildOf(ship))
                        throw new InvalidOperationException($"Port service walk blocked at {x},{z} by {AnimationUtility.CalculateTransformPath(obstacle.transform,ship)}.");
            }
            var stair = Part(ship,"NEREID_Rebuilt/EquipmentRoom/Engineering to bridge");
            var deck = Object.FindAnyObjectByType<NereidDeckNavigation>();
            var stairFoot = deck.bridgeStairFoot;
            if (!stair.gameObject.activeInHierarchy || !stair.GetComponentInChildren<BoxCollider>() ||
                stairFoot.z >= -16.11f || deck.bridgeStairLanding.z >= stairFoot.z)
                throw new InvalidOperationException("The functioning stair must lie entirely inside engineering.");
            // Sample both shoulders and the centre along both landings and every part of the slope.
            float floorToRoof = float.PositiveInfinity;
            for (int step=-3; step<=43; step++)
            foreach (float offset in new[]{-.34f,0f,.34f})
            {
                float t=step/40f;
                var point=Vector3.LerpUnclamped(Foot,Landing,t);
                point.y=Mathf.Lerp(Foot.y,Landing.y,Mathf.Clamp01(t))+.17f;
                point.x+=offset;
                var hits=Physics.RaycastAll(ship.TransformPoint(point),ship.up,ship.TransformVector(Vector3.up*5f).magnitude,
                    ~0,QueryTriggerInteraction.Ignore).Where(h=>h.collider.transform.IsChildOf(ship)).ToArray();
                if(hits.Length==0) throw new InvalidOperationException("Open stair casing above "+point);
                float y=hits.Min(h=>ship.InverseTransformPoint(h.point).y)-point.y+.17f;
                if(y<1.38f) throw new InvalidOperationException($"Stair headroom {y:F2} local at {point}.");
                floorToRoof=Mathf.Min(y,floorToRoof);
            }
            Debug.Log($"Service deck: 30 wall probes closed the old stair opening, 141 overhead probes and 303 service walk capsule positions. Minimum stair/landing headroom {ship.TransformVector(Vector3.up*floorToRoof).magnitude:F2} world metres.");
        }

        static void SideRoom(Transform ship, Transform assemblies, NereidPassageDoor door)
        {
            bool mill = door.passage == PassageId.Separation;
            float x = mill ? -1.40f : 1.40f;
            var at = new Vector3(x, 0, -12.00f);
            var wall = door.transform;
            At(ship, wall, at);
            foreach (Transform t in wall)
                if (t != door.portLeaf && t != door.starboardLeaf)
                    Enable(t, false);

            const float half = .75f, height = 1.86f;
            for (int sign = -1; sign <= 1; sign += 2)
            {
                var leaf = sign < 0 ? door.portLeaf : door.starboardLeaf;
                leaf.localPosition = new(sign * half * .5f, 0, 0);
                leaf.localScale = new(half / 1.02f, height / 2.46f, 1);
                Modified(leaf);
            }
            door.stroke = half + .035f;
            Modified(door);

            var pressure = Finish("Atlantic blue pressure steel");
            var enamel = Finish("Petrol marine enamel");
            var frame = Finish("Graphite forged frames");
            var metal = Finish("Machined titanium");
            var pilot = Finish(mill ? "Process key cyan" : "Feed key amber");
            var glass = Finish("Laminated observation glass");
            var bay = new ShipSectionMesh(assemblies, Vector3.zero, mill ? "Mill observation partition" : "Research observation partition", at);
            // The profile is in doorway coordinates: +u runs aft and +d faces starboard.
            Vector3 P(float u, float y, float d = 0) => new(x + d, y, -12f - u);
            void Plate(Material m, float u, float y, float d, float length, float h, float thick, float bevel = .025f) =>
                bay.Box(m, P(u,y,d), new(thick,h,length), default, bevel);
            void Solid(float u, float y, float len, float h, float thick) =>
                bay.Collision(P(u,y),new(thick,h,len));

            const float end = 4.01f, pocket = 1.60f, top = 3.68f, sill = .58f, crown = 2.46f;
            float glazing = end - pocket;
            foreach (int side in new[]{-1,1})
            {
                var span = pocket - half;
                float mid = side * (half + span * .5f);
                // The two skins straddle a real pocket for the fully retracted leaf.
                foreach (int face in new[]{-1,1})
                {
                    Plate(pressure,mid,height*.5f,face*.107f,span,height,.092f);
                    Plate(enamel,mid,height*.54f,face*.163f,span-.13f,height-.24f,.033f);
                    Plate(metal,side*(half+.07f),height*.50f,face*.188f,.045f,height-.22f,.024f);
                    Plate(pilot,mid,.40f,face*.186f,span*.57f,.033f,.021f);
                }
                Solid(mid,height*.5f,span,height,.26f);
                Plate(frame,side*(pocket+.01f),top*.50f,0,.105f,top,.26f);
                float midGlass = side * (pocket + glazing*.5f);
                Plate(pressure,midGlass,sill*.5f,0,glazing,sill,.20f);
                Plate(glass,midGlass,(sill+crown)*.5f,0,glazing-.024f,crown-sill,.052f,.008f);
                Solid(midGlass,crown*.5f,glazing,crown,.16f);
                Plate(enamel,midGlass,(crown+top)*.5f,0,glazing,top-crown,.20f);
                Solid(midGlass,(crown+top)*.5f,glazing,top-crown,.20f);
                foreach(float y in new[]{sill,crown})
                    Plate(frame,midGlass,y,0,glazing,.080f,.24f);
                Plate(frame,side*end,top*.50f,0,.072f,top,.228f);
                Plate(frame,side*(half+.012f),height*.50f,0,.039f,height,.34f);
                foreach(int face in new[]{-1,1})
                {
                    Plate(metal,midGlass,.145f,face*.107f,glazing-.16f,.046f,.024f);
                    Plate(pressure,midGlass,crown+.23f,face*.103f,glazing-.21f,.31f,.032f);
                }
            }
            Plate(frame,0,(height+top)*.5f,0,2*pocket,top-height,.28f);
            Solid(0,(height+top)*.5f,2*pocket,top-height,.28f);
            foreach(int face in new[]{-1,1})
            {
                Plate(pressure,0,height+.30f,face*.147f,2*pocket-.08f,.50f,.101f);
                Plate(enamel,0,(height+.60f+top)*.5f,face*.153f,2*pocket-.12f,top-height-.67f,.047f);
                Plate(frame,0,height+.15f,face*.204f,1.05f,.115f,.079f);
                Plate(pilot,0,height+.151f,face*.247f,.67f,.032f,.018f);
            }
            Save(bay);
        }

        static void CrossPassage(Transform ship, Transform assemblies, Transform door, bool forward)
        {
            // Centre each transverse motor on the gallery, keeping its production door, seals and interlocks.
            var centre = new Vector3(0,0,forward ? -8.08f : -16.11f);
            At(ship,door,centre);
            const float span = 1.30f;
            float oldHalf = forward ? 3.76f : 3.08f;
            door.localScale = new(span / oldHalf,.395f,.50f);
            Modified(door);
            if (forward)
            {
                // This insert joins the observation hall ceiling and spans the complete vessel beam.
                var coffer=Part(door,"Pressure infill");
                coffer.localScale=new(.5f/door.localScale.x,.5f/door.localScale.y,1);
                Modified(coffer);
            }
            var part=new ShipSectionMesh(assemblies,Vector3.zero,forward ? "Forward service diaphragm" : "Machinery service diaphragm",centre);
            var plate=Finish("Atlantic blue pressure steel");
            var enamel=Finish("Petrol marine enamel");
            var dark=Finish("Graphite forged frames");
            var metal=Finish("Machined titanium");
            // Both cassettes on the motor already include opaque front and back faces. Join at their outer castings.
            float outer=(2*oldHalf+.08f)*door.localScale.x;
            float edge=5.96f, top=forward ? 3.62f : 3.68f;
            const float lintel=2.40f;
            foreach(int side in new[]{-1,1})
            {
                float width=edge-outer+.018f, x=side*(edge-width*.5f);
                var p=centre+new Vector3(x,top*.5f,0);
                part.Box(plate,p,new(width,top,.215f),default,.015f);
                part.Collision(p,new(width,top,.215f));
                foreach(int face in new[]{-1,1})
                {
                    for(int i=0;i<2;i++)
                    {
                        float panel=side*(outer+width*(.25f+i*.5f));
                        var offset=centre+new Vector3(panel,1.47f,face*.120f);
                        part.Box(enamel,offset,new(width*.5f-.09f,2.52f,.049f),default,.058f);
                        part.Box(dark,offset+new Vector3(0,-1.13f,face*.024f),new(width*.5f-.20f,.105f,.034f));
                    }
                    part.Box(metal,centre+new Vector3(x,3.00f,face*.123f),new(width-.17f,.042f,.040f));
                }
                // Conceal the upper slot above the pocket without covering the decorative cassette face.
                float breadth=outer-span;
                part.Box(plate,centre+new Vector3(side*(outer-breadth*.5f),2.27f,0),new(breadth,.265f,.15f),default,.012f);
                part.Collision(centre+new Vector3(side*(outer-breadth*.5f),1.20f,0),new(breadth,2.40f,.17f));
            }
            var head=centre+Vector3.up*((top+lintel)*.5f);
            part.Box(plate,head,new(2*outer,top-lintel+.025f,.24f),default,.012f);
            part.Collision(head,new(2*outer,top-lintel,.24f));
            foreach(int face in new[]{-1,1})
                part.Box(enamel,head+Vector3.forward*face*.132f,new(2*outer-.12f,top-lintel-.095f,.043f));
            Save(part);
        }

        static void Companionway(Transform ship, Transform assemblies, Transform equipment)
        {
            var watch=Part(ship,"Watch deck revision");
            Enable(Part(watch,"Main hall companionway"),false);
            Enable(Part(watch,"Companionway overhead"),false);
            Enable(Part(equipment,"Sloped companionway overhead"),false);
            Enable(Part(equipment,"Bridge companionway lining"),true);
            var stairs=Part(equipment,"Engineering to bridge");
            Enable(stairs,true);
            At(ship,stairs,(Foot+Landing)*.5f);
            stairs.localScale = new(.76f,1,1);
            Modified(stairs);
            var ramp=Part(stairs,"Inclined collision");
            Enable(ramp,true);
            var collision=ramp.GetComponent<BoxCollider>();
            collision.enabled=true;
            Modified(collision);
            var deck=Object.FindAnyObjectByType<NereidDeckNavigation>();
            deck.bridgeStairFoot=Foot;
            deck.bridgeStairLanding=Landing;
            var air=Part(watch,"Stairwell pressure volume");
            air.SetPositionAndRotation(ship.TransformPoint((Foot+Landing)*.5f+Vector3.up*.90f),
                ship.rotation*Quaternion.LookRotation(Landing-Foot));
            Modified(air);
            foreach(var waypoint in deck.companionWaypoints)
            {
                if(!waypoint) continue;
                switch(waypoint.name)
                {
                    case "Companion waypoint 24": At(ship,waypoint,new(2.40f,.14f,-12)); break;
                    case "Companion waypoint 27": At(ship,waypoint,new(0,.14f,-16.72f)); break;
                    case "Companion waypoint 31": At(ship,waypoint,Foot+Vector3.up*.14f); break;
                    case "Companion waypoint 32": At(ship,waypoint,Vector3.Lerp(Foot,Landing,.35f)+Vector3.up*.14f); break;
                    case "Companion waypoint 33": At(ship,waypoint,Vector3.Lerp(Foot,Landing,.72f)+Vector3.up*.14f); break;
                    case "Companion waypoint 34": At(ship,waypoint,Landing + new Vector3(0,.18f,-.2f)); break;
                    case "Companion waypoint 39": At(ship,waypoint,new(Foot.x,.14f,-17.10f)); break;
                }
            }
            Modified(deck);
            // An illuminated wall panel and flush tread nosings mark the turn from the equipment entrance.
            var marks=new ShipSectionMesh(assemblies,Vector3.zero,"Companionway deck markers",Foot);
            var iron=Finish("Graphite forged frames");
            var steel=Finish("Machined titanium");
            var key=Finish("Rescue ochre");
            var light=Finish("Amber work light");
            for(int i=0;i<3;i++)
            {
                var p=Foot+new Vector3(0,.025f,.19f+.13f*i);
                foreach(int side in new[]{-1,1})
                    marks.Box(key,p+Vector3.right*(.40f+i*.055f)*side,new(.26f,.015f,.046f),default,.008f);
            }
            // Fit to the port machinery liner rather than suspending a sign in the corridor.
            var plaque=new Vector3(-4.003f,1.12f,-17.20f);
            marks.Box(iron,plaque,new(.10f,.45f,1.12f));
            marks.Box(steel,plaque+Vector3.right*.052f,new(.040f,.355f,1.065f));
            marks.Box(iron,plaque+Vector3.right*.082f,new(.031f,.298f,1.008f));
            var face=plaque+Vector3.right*.103f + Vector3.back*.32f;
            for(int i=0;i<3;i++)
                marks.Box(light,face+new Vector3(0,-.076f+i*.065f,.12f-i*.093f),new(.012f,.026f,.104f),default,.002f);
            // The port-side service walk bypasses the stair at deck level. Its flush guides turn at the lower landing.
            const float edge=-3.90f;
            for(int i=0;i<5;i++)
            {
                float z=-17.84f-1.42f*i;
                marks.Box(iron,new(edge,.036f,z),new(.072f,.016f,.82f),default,.009f);
                marks.Box(steel,new(edge,.047f,z),new(.023f,.009f,.73f),default,.003f);
                marks.Box(light,new(edge,.048f,z+.31f),new(.043f,.010f,.083f),default,.003f);
            }
            var title = new GameObject("Companionway destination", typeof(RectTransform), typeof(TMPro.TextMeshPro)).GetComponent<TMPro.TextMeshPro>();
            title.transform.SetParent(marks.node, false);
            title.transform.localPosition = plaque - Foot + new Vector3(.112f, .008f, .113f);
            title.transform.localRotation = Quaternion.LookRotation(Vector3.left, Vector3.up);
            title.font = AssetDatabase.LoadAssetAtPath<TMPro.TMP_FontAsset>("Assets/_Game/UI/Overhaul/Fonts/PTSans-SDF.asset");
            title.fontSize = 1.15f;
            title.alignment = TMPro.TextAlignmentOptions.Center;
            title.rectTransform.sizeDelta = new(.71f,.24f);
            title.text = "МОСТИК";
            title.color = new Color(.90f,.94f,.87f);

            // Recessed aisle lamps are mounted to the liner below the bright cabin panels.
            var lampBody=Finish("Petrol marine enamel");
            for (int i=0; i<4; i++)
            {
                var socket = new Vector3(-4.014f,.39f,-17.35f-2.11f*i);
                marks.Box(iron,socket,new(.11f,.19f,.42f));
                marks.Box(lampBody,socket+new Vector3(.035f,.023f,0),new(.12f,.15f,.36f));
                marks.Box(light,socket+new Vector3(.083f,-.041f,0),new(.027f,.038f,.245f));
            }
            marks.Lamp("Lower landing courtesy light",new Color(1f,.84f,.63f),new(-2.77f,1.39f,-17.12f),4.4f,5.3f);
            marks.Lamp("Port service aisle reflected light",new Color(.72f,.89f,1f),new(-3.64f,1.30f,-22.02f),2.6f,4.7f);
            // The first step and each post interval carry a small recessed marker on the solid tread lip.
            for(int step=0;step<39;step+=5)
            {
                var front=Vector3.Lerp(Foot,Landing,step/39f);
                front.y=Landing.y*(step+1)/39f-.037f;
                foreach(int side in new[]{-1,1})
                {
                    var nose=front+new Vector3(.585f*side,0,.012f);
                    marks.Box(iron,nose,new(.16f,.053f,.021f));
                    marks.Box(light,nose+Vector3.forward*.012f,new(.113f,.018f,.012f));
                }
            }
            Save(marks);
        }
    }
}

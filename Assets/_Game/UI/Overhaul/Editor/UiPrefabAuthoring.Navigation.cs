using System.Collections.Generic;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace Raid.UI.Editor
{
    public static partial class UiPrefabAuthoring
    {
        const string ChartArt = "Assets/_Game/UI/Overhaul/Art/Navigation/";
        // Lay out the map on the terminal's complete 1180 x 810 active glass.
        // The hull-mounted canvas supplies the scale for this particular monitor.
        static void BuildNavigation(TerminalView view, Transform page)
        {
            var atlas = AssetDatabase.LoadAssetAtPath<Texture2D>(ChartArt + "Biomes.png");
            var shader = AssetDatabase.LoadAssetAtPath<Shader>(ChartArt + "BathymetricChart.shader");
            var material = AssetDatabase.LoadAssetAtPath<Material>(ChartArt + "Chart.mat");
            if (!material)
            {
                material = new Material(shader);
                AssetDatabase.CreateAsset(material,ChartArt + "Chart.mat");
            }

            var chart = Full(page,"Navigation chart");
            var backdrop = chart.gameObject.AddComponent<RawImage>();
            backdrop.material = material;
            backdrop.texture = atlas;
            backdrop.uvRect = new Rect(.0001f,4.0001f,.9998f,.9998f);
            backdrop.raycastTarget = false;
            Text(chart,"Title","НАВИГАЦИЯ",23,TextColor,new Vector2(-419,355),new Vector2(252,38)).characterSpacing = 10;
            Panel(chart,"Depth scale",Hex("568181"),new Vector2(-452,1),new Vector2(1.6f,644));
            float[] levels = {244,88,-73,-235};
            string[] meters = {"100 м","400 м","800 м","1200 м"};
            for (int i=0;i<levels.Length;i++)
            {
                Text(chart,meters[i],meters[i],18,TextColor,new Vector2(-510,levels[i]),new Vector2(84,34),TextAlignmentOptions.MidlineRight);
                Image(chart,"Sounding",Sprite("Disc"),Hex("BBE6E6"),new Vector2(-452,levels[i]),new Vector2(8,8));
            }

            var routes = Full(chart,"Routes");
            var stations = Full(chart,"Stations");
            string[] names = {"SHIP",UiText.NavigationBluebody,UiText.NavigationTunnels,"CORALS","UNDERWATER CAVES","MURKY WATER","WATER STREAMS","SUNKEN CITY","THE ABYSS"};
            string[] palette = {"AECACC","8BE9B9","9DAFB8","D891AA","8FC5CA","98C7B4","B7A7D7","8CBDD9","90B2BB"};
            Vector2[] positions = {
                new(-137,levels[0]),new(197,levels[0]), new(-250,levels[1]),new(30,levels[1]),new(310,levels[1]),
                new(-250,levels[2]),new(30,levels[2]),new(310,levels[2]),new(30,levels[3])
            };
            // Only two expedition maps exist in the game. A future route must be
            // backed by a real replicated destination before it can become selectable.
            int[] destinations = {0,1,2,0,0,0,0,0,0};
            var outgoing = new List<GameObject>[names.Length];
            view.depths = new UiNavigationDepthView[names.Length];
            for (int i=0;i<names.Length;i++)
            {
                var rect = Node(stations,names[i],positions[i],new Vector2(i==8?736:266,102));
                var card = rect.gameObject.AddComponent<UiNavigationDepthView>();
                card.depth = destinations[i];
                card.atlasCell = i;
                card.artwork = rect.gameObject.AddComponent<RawImage>();
                card.artwork.texture = atlas;
                card.artwork.material = material;
                card.artwork.color = Hex(palette[i]);
                card.button = rect.gameObject.AddComponent<Button>();
                card.button.targetGraphic = card.artwork;
                var colors = card.button.colors;
                colors.disabledColor = Color.white;
                colors.highlightedColor = new Color(.88f,1,.96f,1);
                card.button.colors = colors;
                card.title = Text(rect,"Location",names[i],16,Color.white,new Vector2(0,-21),new Vector2(i==8?650:202,32),TextAlignmentOptions.Center);
                card.title.characterSpacing = 4;
                card.title.textWrappingMode = TextWrappingModes.NoWrap;
                view.depths[i] = card;
                outgoing[i] = new List<GameObject>();
            }

            void Link(int from,int to,Vector2 a,Vector2 b)
            {
                var delta = b-a;
                var group = Node(routes,names[from]+" → "+names[to],a,Vector2.zero);
                group.localRotation = Quaternion.Euler(0,0,Mathf.Atan2(delta.y,delta.x)*Mathf.Rad2Deg);
                Color color = Hex("D4EEEE");
                void Stroke(string name,Vector2 center,float length,float angle)
                {
                    var line = Image(group,name,null,color,center,new Vector2(length,1.8f));
                    line.preserveAspect = false;
                    line.rectTransform.localRotation = Quaternion.Euler(0,0,angle);
                }
                float length = delta.magnitude;
                Stroke("Route",new Vector2(length*.5f,0),length,0);
                Stroke("Arrowhead",new Vector2(length-3.5f,2),8, -30);
                Stroke("Arrowhead",new Vector2(length-3.5f,-2),8,30);
                outgoing[from].Add(group.gameObject);
            }
            // Work from the painted edges (inside the RawImage hit rectangles).
            Vector2 Side(int station, int sign) => positions[station] + new Vector2(sign * 107,0);
            Vector2 End(int station, int sign) => positions[station] + new Vector2(sign * 20,sign * 48);
            Link(1,0,Side(1,-1),Side(0,1));
            Link(0,2,End(0,-1),End(2,1));
            Link(2,3,Side(2,1),Side(3,-1));
            Link(3,4,Side(3,1),Side(4,-1));
            Link(3,6,positions[3]+Vector2.down*48,positions[6]+Vector2.up*48);
            Link(6,5,Side(6,-1),Side(5,1));
            Link(6,7,Side(6,1),Side(7,-1));
            for(int i=5;i<8;i++) Link(i,8,positions[i]+Vector2.down*48,new(positions[i].x,positions[8].y+48));
            for(int i=0;i<view.depths.Length;i++)
            {
                view.depths[i].outgoing=outgoing[i].ToArray();
                view.depths[i].Present(destinations[i]==1,destinations[i]==1);
            }
            // Align with the eastern column and leave the diver's right-hand tool outside the caption.
            var dive = Node(chart,"Dive",new Vector2(336,-337),new Vector2(215,50));
            var bezel = dive.gameObject.AddComponent<RawImage>();
            bezel.texture=atlas;
            bezel.material=material;
            bezel.uvRect=new Rect(.0001f,5.0001f,.9998f,.9998f);
            bezel.color=Hex("C4E8EC");
            view.diveButton=dive.gameObject.AddComponent<Button>();
            view.diveButton.targetGraphic=bezel;
            var diveLabel=Text(dive,"Caption","Погрузиться",21,TextColor,Vector2.zero,new Vector2(190,36),TextAlignmentOptions.Center);
            diveLabel.characterSpacing=6;
            view.diveButton.interactable=false;
        }

        [MenuItem("RAID/UI/Rebuild navigation chart")]
        public static void BakeNavigation()
        {
            LoadAuthoringFont();
            var path = PrefabFolder + "/TerminalView.prefab";
            using var contents = new PrefabUtility.EditPrefabContentsScope(path);
            var view = contents.prefabContentsRoot.GetComponent<TerminalView>();
            for(int i=view.navigationPage.childCount-1;i>=0;i--)
                Object.DestroyImmediate(view.navigationPage.GetChild(i).gameObject);
            BuildNavigation(view,view.navigationPage);
            EditorUtility.SetDirty(view);
            Debug.Log("[RAID UI] Navigation chart baked.");
        }
    }
}

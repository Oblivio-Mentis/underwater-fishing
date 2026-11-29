using System;
using Raid.Vfx;
using UnityEditor;
using UnityEngine;

namespace Raid.Editor
{
    public sealed class CreatureShowcase : EditorWindow
    {
        CreatureStage stage;
        int species;
        bool playing=true,loop=true, markers=true;
        float speed=1;
        WaterFxKind single;
        double last;
        Vector2 scroll;
        [MenuItem("RAID/VFX/Creature Showcase")]
        public static void Open()
        {
            var window=GetWindow<CreatureShowcase>("Creature VFX Showcase");
            window.minSize=new Vector2(630,540);
            window.Show();
        }
        void OnEnable(){last=EditorApplication.timeSinceStartup;EditorApplication.update+=Tick;}
        void OnDisable(){EditorApplication.update-=Tick;stage?.Dispose();stage=null;}
        void Tick()
        {
            double now=EditorApplication.timeSinceStartup;
            float dt=(float)Math.Min(.05,now-last);last=now;
            if(stage==null || !playing)return;
            if(stage.Clock>=5)
            {
                if(loop)stage.Reset();
                else {playing=false;return;}
            }
            stage.Step(dt*speed);
            Repaint();
        }
        void OnGUI()
        {
            stage??=new CreatureStage(species);
            scroll=EditorGUILayout.BeginScrollView(scroll);
            EditorGUILayout.BeginHorizontal();
            int next=EditorGUILayout.Popup("Species",species,CreatureStage.Species);
            if(next!=species){species=next;stage.Select(next);}
            if(GUILayout.Button("Edit profile",GUILayout.Width(88)))Selection.activeObject=stage.Rig.Profile;
            EditorGUILayout.EndHorizontal();
            EditorGUILayout.BeginHorizontal();
            EditorGUI.BeginChangeCheck();
            if(stage.IsFish)stage.phase=(FishBehaviour)EditorGUILayout.EnumPopup("Phase",stage.phase);
            else stage.attack=(AttackerPose)EditorGUILayout.EnumPopup("Attack",stage.attack);
            stage.dead=GUILayout.Toggle(stage.dead,"Dead",GUILayout.Width(60));
            if(EditorGUI.EndChangeCheck())stage.Reset();
            EditorGUILayout.EndHorizontal();
            var viewport=GUILayoutUtility.GetRect(300,Mathf.Clamp(position.height-260,245,700),GUILayout.ExpandWidth(true));
            if(Event.current.type==EventType.Repaint)
            {
                GUI.DrawTexture(viewport,stage.Draw(viewport),ScaleMode.StretchToFill,false);
                if(markers)DrawMarkers(viewport);
            }
            var ev=Event.current;
            if(viewport.Contains(ev.mousePosition))
            {
                if(ev.type==EventType.MouseDrag && ev.button==0){stage.yaw+=ev.delta.x*.6f;stage.pitch=Mathf.Clamp(stage.pitch+ev.delta.y*.5f,-86,86);ev.Use();Repaint();}
                else if(ev.type==EventType.ScrollWheel){stage.zoom=Mathf.Clamp(stage.zoom+ev.delta.y*.043f,.45f,3.2f);ev.Use();Repaint();}
            }
            EditorGUILayout.BeginHorizontal();
            if(GUILayout.Button(playing?"Pause":"Play"))playing=!playing;
            if(GUILayout.Button("Replay")){stage.Reset();playing=true;}
            loop=GUILayout.Toggle(loop,"Loop",GUILayout.Width(54));
            speed=EditorGUILayout.Slider(speed,.15f,1.5f);
            if(GUILayout.Button("¼×",GUILayout.Width(42)))speed=.25f;
            if(GUILayout.Button("1×",GUILayout.Width(42)))speed=1;
            GUILayout.Label(stage.Clock.ToString("0.00")+" s",GUILayout.Width(52));
            EditorGUILayout.EndHorizontal();
            EditorGUILayout.BeginHorizontal();
            if(GUILayout.Button("Front")){stage.yaw=180;stage.pitch=0;}
            if(GUILayout.Button("Side")){stage.yaw=85;stage.pitch=6;}
            if(GUILayout.Button("Top")){stage.yaw=178;stage.pitch=86;}
            stage.zoom=EditorGUILayout.Slider(stage.zoom,.45f,3.2f);
            EditorGUILayout.EndHorizontal();
            EditorGUILayout.BeginHorizontal();
            EditorGUI.BeginChangeCheck();
            stage.effects=GUILayout.Toggle(stage.effects,"Effects");
            stage.wet=GUILayout.Toggle(stage.wet,"Underwater");
            stage.ground=GUILayout.Toggle(stage.ground,"Floor");
            stage.sharpTurn=GUILayout.Toggle(stage.sharpTurn,"Sharp turn");
            if(EditorGUI.EndChangeCheck())stage.Reset();
            stage.lightBackground=GUILayout.Toggle(stage.lightBackground,"Light backdrop");
            markers=GUILayout.Toggle(markers,"Anchors");
            EditorGUILayout.EndHorizontal();
            var points=stage.Rig.Profile.anchors;
            var names=new string[points.Length+1];names[0]="All anatomical bindings";
            for(int i=0;i<points.Length;i++)names[i+1]=(i+1)+" · "+points[i].part+" / "+points[i].effect;
            stage.focus=EditorGUILayout.Popup("Emission point",stage.focus+1,names)-1;
            EditorGUILayout.BeginHorizontal();
            single=(WaterFxKind)EditorGUILayout.EnumPopup("Library effect",single);
            if(GUILayout.Button("Emit",GUILayout.Width(66))){stage.Fire(single);stage.Step(.033f);Repaint();}
            EditorGUILayout.EndHorizontal();
            stage.strength=EditorGUILayout.Slider("Intensity",stage.strength,.05f,2);
            stage.scale=EditorGUILayout.Slider("Effect scale",stage.scale,.15f,2.5f);
            EditorGUILayout.EndScrollView();
        }

        void DrawMarkers(Rect rect)
        {
            Handles.BeginGUI();
            var old=Handles.color;
            for(int i=0;i<stage.Rig.Profile.anchors.Length;i++)
            {
                if(stage.focus>=0 && stage.focus!=i || !stage.Rig.TrySampleIndex(i,out var sample))continue;
                var setting=stage.Rig.Profile.anchors[i];
                Handles.color=setting.enabled?new Color(.25f,.94f,.80f,.92f):Color.grey;
                Vector2 Screen(Vector3 world)
                {
                    var p=stage.Camera.WorldToViewportPoint(world);
                    return new Vector2(rect.x+p.x*rect.width,rect.y+(1-p.y)*rect.height);
                }
                var p=Screen(sample.position); var q=Screen(sample.position+sample.direction*sample.area*2.2f);
                var r=Screen(sample.position+stage.Camera.transform.right*sample.area);
                float radius=Mathf.Max(2,(p-r).magnitude);
                Handles.DrawWireDisc(p,Vector3.forward,radius);
                Handles.DrawAAPolyLine(2,p,q);
                if(stage.focus==i)GUI.Label(new Rect(q.x+3,q.y-14,140,25),setting.part.ToString(),EditorStyles.whiteMiniLabel);
            }
            Handles.color=old;Handles.EndGUI();
        }
    }
}
using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Object=UnityEngine.Object;

namespace Raid.Nereid.Editor
{
    public static class ShipPhotometryInstall
    {
        const string Folder="Assets/_Game/Nereid/Redesign/Revision02/ShipAtmosphere/";
        const string Name="Dry ship atmosphere and passage lights";

        [MenuItem("RAID/NEREID Revision 02/Install ship lighting and atmosphere")]
        public static void InstallOpen()
        {
            var vessel=Object.FindAnyObjectByType<NereidVessel>();
            if(!vessel)throw new InvalidOperationException("Open the expedition scene.");
            Install(vessel.transform);
        }

        public static void Install(Transform vessel)
        {
            if(!vessel || Application.isPlaying || !vessel.gameObject.scene.IsValid())throw new InvalidOperationException("Install in a stopped expedition scene.");
            if(vessel.Find(Name) is Transform installed && installed)
            {
                foreach(var lamp in installed.GetComponentsInChildren<Light>(true))
                    if(lamp.name=="Warm main passage key" && !lamp.TryGetComponent<UniversalAdditionalLightData>(out _))
                    {
                        LimitShadowTile(lamp);
                        EditorSceneManager.MarkSceneDirty(vessel.gameObject.scene);
                    }
                return;
            }
            Undo.IncrementCurrentGroup();int group=Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName("Install dry-ship photography and service-passage lighting");
            try
            {
                var root=Node(vessel,Name,Vector3.zero);
                Undo.RegisterCreatedObjectUndo(root.gameObject,"Fit ship optics");
                var rig=root.gameObject.AddComponent<ShipCabinAtmosphere>();rig.vessel=vessel.GetComponent<NereidVessel>();
                rig.watchGrade=Grade(root,"Sealed watch",30);
                rig.battleGrade=Grade(root,"Action stations",31);
                var motes=new List<ParticleSystem>();
                Cove(root,CovePosition(true),new Vector3(-.28f,.48f,-10.45f),true,motes);
                Cove(root,CovePosition(false),new Vector3(.22f,.51f,-13.68f),false,motes);
                rig.ventilation=motes.ToArray();
                EditorSceneManager.MarkSceneDirty(vessel.gameObject.scene);
                Undo.CollapseUndoOperations(group);
            }
            catch {Undo.RevertAllDownToGroup(group);throw;}
        }

        static Volume Grade(Transform root,string name,float priority)
        {
            var node=Node(root,name+" grade",Vector3.zero);
            var volume=node.gameObject.AddComponent<Volume>();
            volume.isGlobal=true;volume.priority=priority;volume.weight=0;
            volume.sharedProfile=AssetDatabase.LoadAssetAtPath<VolumeProfile>(Folder+name+".asset");
            if(!volume.sharedProfile)throw new InvalidOperationException("Missing URP profile "+name);
            return volume;
        }

        static Vector3 CovePosition(bool warm) => new(warm ? 1.29f : -1.29f, 2.74f, warm ? -8.77f : -12.16f);

        internal static void FitGalleryFixtures(Transform vessel)
        {
            var rig = vessel.Find(Name);
            if (!rig) return;
            for (int i = rig.childCount - 1; i >= 0; i--)
            {
                var fitting = rig.GetChild(i);
                if (fitting.name == "Recessed watchlight")
                    Object.DestroyImmediate(fitting.gameObject);
                else if (fitting.name == "Caged passage luminaire")
                {
                    bool warm = fitting.Find("Warm main passage key");
                    fitting.localPosition = CovePosition(warm);
                    Mark(fitting);
                    var source = fitting.GetComponentInChildren<Light>();
                    var aim = warm ? new Vector3(-.28f,.48f,-10.45f) : new Vector3(.22f,.51f,-13.68f);
                    source.transform.rotation = Quaternion.LookRotation(rig.TransformPoint(aim) - source.transform.position);
                    Mark(source.transform);
                }
            }
        }

        static void Cove(Transform root,Vector3 at,Vector3 aim,bool hero,List<ParticleSystem> motes)
        {
            float side=Mathf.Sign(at.x);
            var mount=Prefab(root,"Caged passage luminaire");
            mount.SetLocalPositionAndRotation(at,Quaternion.LookRotation(-side*Vector3.right));Mark(mount);
            var source=Node(mount,hero?"Warm main passage key":"Cool aft passage key",new Vector3(0,-.043f,.179f));
            source.rotation=Quaternion.LookRotation(root.TransformPoint(aim)-source.position);
            var lamp=source.gameObject.AddComponent<Light>();
            lamp.type=LightType.Spot;lamp.lightUnit=LightUnit.Candela;lamp.intensity=hero?22:14.5f;
            lamp.color=hero?new Color(1,.84f,.66f):new Color(.68f,.86f,1);
            lamp.range=hero?6.7f:6.2f;lamp.spotAngle=67;lamp.innerSpotAngle=32;
            lamp.shadows=hero?LightShadows.Soft:LightShadows.None;
            if(hero)
            {
                LimitShadowTile(lamp);
                lamp.shadowNearPlane=.075f;lamp.shadowBias=.12f;lamp.shadowNormalBias=.28f;lamp.shadowStrength=.39f;
            }
            // Colonies stay in the pocket right below each vent; no fog sheets or global particles.
            var drawer=Node(mount,"Dust in the grille's beam",new Vector3(0,-.16f,.30f));
            drawer.rotation=source.rotation;
            var ps=drawer.gameObject.AddComponent<ParticleSystem>();
            ps.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
            var main=ps.main;main.loop=true;main.playOnAwake=false;main.maxParticles=12;
            main.duration=7;main.simulationSpace=ParticleSystemSimulationSpace.Local;main.scalingMode=ParticleSystemScalingMode.Shape;
            main.startSpeed=new ParticleSystem.MinMaxCurve(.075f,.20f);
            main.startSize=new ParticleSystem.MinMaxCurve(.010f,.024f);
            main.startLifetime=new ParticleSystem.MinMaxCurve(2.1f,5.1f);
            main.startRotation=new ParticleSystem.MinMaxCurve(0,Mathf.PI);
            main.startColor=new ParticleSystem.MinMaxGradient(new Color(.82f,.84f,.81f,.41f),new Color(1,.89f,.73f,.68f));
            main.cullingMode=ParticleSystemCullingMode.AlwaysSimulate;
            var emission=ps.emission;emission.rateOverTime=2.2f;
            var shape=ps.shape;shape.shapeType=ParticleSystemShapeType.Cone;shape.radius=.16f;shape.angle=18;
            var noise=ps.noise;noise.enabled=true;noise.quality=ParticleSystemNoiseQuality.Low;noise.strength=.061f;noise.frequency=.39f;noise.scrollSpeed=.10f;
            var fade=ps.colorOverLifetime;fade.enabled=true;
            var gradient=new Gradient();
            gradient.SetKeys(new[]{new GradientColorKey(Color.white,0),new GradientColorKey(Color.white,1)},
                new[]{new GradientAlphaKey(0,0),new GradientAlphaKey(.68f,.21f),new GradientAlphaKey(.51f,.68f),new GradientAlphaKey(0,1)});
            fade.color=gradient;
            var renderer=ps.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial=AssetDatabase.LoadAssetAtPath<Material>(Folder+"Materials/Vent illuminated dust.mat");
            renderer.renderMode=ParticleSystemRenderMode.Billboard;renderer.shadowCastingMode=ShadowCastingMode.Off;
            renderer.receiveShadows=false;renderer.lightProbeUsage=LightProbeUsage.Off;renderer.reflectionProbeUsage=ReflectionProbeUsage.Off;
            renderer.minParticleSize=0;renderer.maxParticleSize=.007f;
            motes.Add(ps);
        }

        static void LimitShadowTile(Light source)
        {
            // URP reads its own resolution tier. The project assigns 256 px to Low on both quality levels.
            var settings=Undo.AddComponent<UniversalAdditionalLightData>(source.gameObject);
            var properties=new SerializedObject(settings);
            properties.FindProperty("m_AdditionalLightsShadowResolutionTier").intValue=
                UniversalAdditionalLightData.AdditionalLightsShadowResolutionTierLow;
            properties.ApplyModifiedProperties();
        }

        static Transform Prefab(Transform parent,string name)
        {
            var asset=AssetDatabase.LoadAssetAtPath<GameObject>(Folder+name+".prefab");
            if(!asset)throw new InvalidOperationException("Missing fitting "+name);
            return ((GameObject)PrefabUtility.InstantiatePrefab(asset,parent)).transform;
        }
        static Transform Node(Transform root,string name,Vector3 at)
        {
            var t=new GameObject(name).transform;t.SetParent(root,false);t.localPosition=at;return t;
        }
        static void Mark(Transform t)
        {
            EditorUtility.SetDirty(t);PrefabUtility.RecordPrefabInstancePropertyModifications(t);
        }
    }
}

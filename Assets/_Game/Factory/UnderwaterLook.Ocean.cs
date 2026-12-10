using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering.Universal;

namespace Raid
{
    public sealed partial class UnderwaterLook
    {
        DiverMotor viewed;
        bool initialFog,appliedFog;
        FogMode initialMode;
        float initialDensity,wetBlend,waterMood;
        Color initialColor;
        UnityEngine.Rendering.AmbientMode deckAmbientMode;
        Color deckSky,deckHorizon,deckGround;
        UnderwaterGrading grading;
        Light oceanFill;
        float oceanFillBase=1.5f;
        bool oceanFillEnabled;
        int shownState;
        float predatorProximity, breathPhase;
        const float BeamCandela=245f;
        bool lampOn;
        float lampGain=.78f,targetLampGain=.78f,nextLampSample;
        Light diveLamp;
        Light equipmentFill;
        static readonly int WaterShader=Shader.PropertyToID("_NereidTurbidity");
        static readonly int LampShader=Shader.PropertyToID("_NereidLampForward");
        static readonly int LampOriginShader=Shader.PropertyToID("_NereidLampOriginRange");
        static readonly int LampConeShader=Shader.PropertyToID("_NereidLampCone");
        static readonly int WaterTintShader=Shader.PropertyToID("_NereidWaterTint");
        static readonly int ReefClarityShader=Shader.PropertyToID("_NereidReefClarity");
        static readonly int WaterLightShader=Shader.PropertyToID("_NereidWaterLight");
        static readonly int ExtinctionShader=Shader.PropertyToID("_NereidExtinction");
        static readonly int UnifiedShader=Shader.PropertyToID("_NereidUnified");
        static readonly int SunDirectionShader=Shader.PropertyToID("_NereidSunDirection");
        static readonly int SunRadianceShader=Shader.PropertyToID("_NereidSunRadiance");
        static readonly int SunPhaseShader=Shader.PropertyToID("_NereidSunPhase");
        static readonly int VolumetricStepsShader=Shader.PropertyToID("_NereidVolumetricSteps");
        static readonly int VolumetricDistanceShader=Shader.PropertyToID("_NereidVolumetricDistance");
        static readonly int LampScatterShader=Shader.PropertyToID("_NereidLampScatterGain");
        static readonly int VisibilityFloorShader=Shader.PropertyToID("_NereidVisibilityFloor");
        static readonly int FlowShader=Shader.PropertyToID("_NereidFlow");
        static readonly int FlowTimeShader=Shader.PropertyToID("_NereidFlowTime");
        static readonly int PeerPositionsShader=Shader.PropertyToID("_NereidPeerLampPositions");
        static readonly int PeerDirectionsShader=Shader.PropertyToID("_NereidPeerLampDirections");
        static readonly int PeerRadianceShader=Shader.PropertyToID("_NereidPeerLampRadiance");
        static readonly int PeerCountShader=Shader.PropertyToID("_NereidPeerLampCount");
        static readonly Vector3 SunThroughWater=new(-.49f,.84f,-.21f);
        readonly Vector4[] peerPositions=new Vector4[4],peerDirections=new Vector4[4],peerRadiance=new Vector4[4];
        float volumetricStrength;
        public float WaterBlend=>wetBlend;
        // Zero while the eye is dry or the feature is switched off in the profile.
        public float VolumetricStrength=>volumetricStrength;
        internal Camera DiverCamera => camera;
        internal bool EyeSubmerged => IsEyeUnderwater();

        void SaveOceanSettings()
        {
            initialFog=RenderSettings.fog;
            initialMode=RenderSettings.fogMode;
            initialDensity=RenderSettings.fogDensity;
            initialColor=RenderSettings.fogColor;
            deckAmbientMode=RenderSettings.ambientMode;
            deckSky=RenderSettings.ambientSkyColor;
            deckHorizon=RenderSettings.ambientEquatorColor;
            deckGround=RenderSettings.ambientGroundColor;
            grading=UnderwaterGrading.Active;
            foreach(var light in FindObjectsByType<Light>(FindObjectsInactive.Exclude))
                if(light!=null && light.name=="Ocean reflected fill")
                {
                    oceanFill=light;
                    oceanFillBase=light.intensity;
                    oceanFillEnabled=light.enabled;
                    break;
                }
        }

        // The dry ship and the airlock keep their authored ambience; the sea states replace it.
        void ApplyAmbient(UnderwaterGrading.State state,float blend)
        {
            RenderSettings.ambientMode=blend>0?UnityEngine.Rendering.AmbientMode.Trilight:deckAmbientMode;
            RenderSettings.ambientSkyColor=Color.Lerp(deckSky,state.sky,blend);
            RenderSettings.ambientEquatorColor=Color.Lerp(deckHorizon,state.equator,blend);
            RenderSettings.ambientGroundColor=Color.Lerp(deckGround,state.ground,blend);
        }

        void BindDiveLamp(Transform eye)
        {
            if(diveLamp!=null)Destroy(diveLamp.gameObject);
            var node=new GameObject("Diver helmet inspection light");
            node.transform.SetParent(eye,false);
            node.transform.localPosition=new Vector3(-.17f,.20f,.22f);
            // The helmet-mounted lamp converges on the reticle at normal fishing distance.
            node.transform.localRotation=Quaternion.LookRotation(Vector3.forward*8f-node.transform.localPosition);
            diveLamp=node.AddComponent<Light>();
            diveLamp.type=LightType.Spot;diveLamp.spotAngle=56;diveLamp.innerSpotAngle=24;
            diveLamp.range=24;diveLamp.color=new Color(.91f,.96f,1f);
            diveLamp.renderMode=LightRenderMode.ForcePixel;
            diveLamp.lightUnit=UnityEngine.Rendering.LightUnit.Candela;
            diveLamp.shadows=LightShadows.None;diveLamp.intensity=BeamCandela;diveLamp.enabled=false;
            var bounce=new GameObject("Reflected light on the diver's equipment");
            bounce.transform.SetParent(node.transform,false);
            bounce.transform.position=eye.TransformPoint(new Vector3(.42f,.11f,.06f));
            equipmentFill=bounce.AddComponent<Light>();
            equipmentFill.type=LightType.Point;
            equipmentFill.range=1.05f;
            equipmentFill.color=new Color(.98f,.92f,.86f);
            equipmentFill.lightUnit=UnityEngine.Rendering.LightUnit.Candela;
            equipmentFill.shadows=LightShadows.None;
            equipmentFill.enabled=false;
            float outer=Mathf.Cos(.5f*diveLamp.spotAngle*Mathf.Deg2Rad);
            float inner=Mathf.Cos(.5f*diveLamp.innerSpotAngle*Mathf.Deg2Rad);
            Shader.SetGlobalVector(LampConeShader,new Vector4(outer,inner,0,0));
            lampOn=true;
            nextLampSample=0;
        }

        void UpdateDiveLamp(bool submerged)
        {
            if(diveLamp==null)return;
            var progress = RaidWorld.Instance?.LocalProgress?.skills;
            diveLamp.range = 24 + SkillTreeDefinition.Value(progress, SkillLine.FlashRange);
            float extraWidth = SkillTreeDefinition.Value(progress, SkillLine.FlashWidth);
            diveLamp.spotAngle = 2 * Mathf.Atan(Mathf.Tan(28 * Mathf.Deg2Rad) + extraWidth / diveLamp.range) * Mathf.Rad2Deg;
            Shader.SetGlobalVector(LampConeShader,new Vector4(Mathf.Cos(diveLamp.spotAngle * .5f * Mathf.Deg2Rad),
                Mathf.Cos(diveLamp.innerSpotAngle * .5f * Mathf.Deg2Rad),0,0));
            if(submerged && viewed!=null && viewed.IsOwner && !viewed.IsDead &&
                !UI.UiInputGate.Blocked && Keyboard.current!=null && Keyboard.current.lKey.wasPressedThisFrame)
                lampOn=!lampOn;
            // Companion helmets read the same synced switch for their water shafts.
            if(viewed!=null && viewed.IsOwner && viewed.LampOn!=lampOn)viewed.SetLamp(lampOn);

            diveLamp.enabled=lampOn && viewed!=null && !viewed.IsDead && wetBlend>.04f;
            equipmentFill.enabled=viewed && !viewed.IsDead && wetBlend>.04f;
            equipmentFill.intensity=.18f*wetBlend;
            var lamp=diveLamp.transform;
            var pos=lamp.position;
            var dir=lamp.forward;
            if(diveLamp.enabled && Time.unscaledTime>=nextLampSample)
            {
                nextLampSample=Time.unscaledTime+.10f;
                // Wreck plating and close rocks should retain their colour inside the beam.
                targetLampGain=Physics.Raycast(pos,dir,out var surface,9f,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore)
                    ?Mathf.Lerp(.24f,.78f,Mathf.InverseLerp(.8f,8f,surface.distance)): .78f;
            }
            lampGain=Mathf.Lerp(lampGain,targetLampGain,1-Mathf.Exp(-Time.unscaledDeltaTime*9f));
            diveLamp.intensity=BeamCandela*wetBlend*lampGain;
            Shader.SetGlobalVector(LampShader,new Vector4(dir.x,dir.y,dir.z,diveLamp.enabled?diveLamp.intensity:0));
            Shader.SetGlobalVector(LampOriginShader,new Vector4(pos.x,pos.y,pos.z,diveLamp.range));
        }

        bool IsEyeUnderwater()
        {
            if(camera==null || viewed==null) return false;
            var chamber=Nereid.NereidAirlock.Active;
            var eye=camera.transform.position;
            if(chamber!=null && chamber.Contains(eye))return chamber.IsSubmerged(eye);
            var vessel=Nereid.NereidVessel.Active;
            return !viewed.IsInside && (!vessel || !vessel.ContainsSealed(eye));
        }

        bool InAirlock()
        {
            if(camera==null)return false;
            var chamber=Nereid.NereidAirlock.Active;
            return chamber!=null && chamber.Contains(camera.transform.position);
        }

        void LateUpdate()
        {
            if(Nereid.NereidVessel.Active==null)return;
            bool wet=IsEyeUnderwater();
            float dt=Time.unscaledDeltaTime;
            wetBlend=Mathf.MoveTowards(wetBlend,wet?1:0,dt*2.4f);
            var threats=ThreatDirector.Instance;
            var coast = Nereid.ProceduralReef.Active;
            bool onCoast = coast && coast.ShowingCoast;
            if(camera)
            {
                float range=onCoast ? Mathf.Max(DiverMotor.NormalViewDistance,coast.PanoramaRange) : DiverMotor.NormalViewDistance;
                if (threats && threats.DefenseActive)
                    range=Mathf.Max(range,Nereid.DefenseAtmosphereView.Stock.BankViewDistance+80);
                if(camera.farClipPlane!=range)camera.farClipPlane=range;
            }
            var world = RaidWorld.Instance;
            var mood = world ? world.progression?.manualFeeding : null;
            float targetMood = mood != null && world.KrakenAngry ? mood.angryWaterBlend : 0f;
            float change = (mood?.angryWaterBlend ?? .65f) / Mathf.Max(.01f, mood?.moodFadeSeconds ?? 2.5f);
            waterMood = Mathf.MoveTowards(waterMood, targetMood, dt * change);
            float defenseConcealment = threats ? threats.DefenseConcealment : 0f;
            float blackout = Mathf.Max(threats ? threats.DefenseBlackout : 0f, waterMood * wetBlend);
            float concealment = Mathf.Max(defenseConcealment, waterMood *
                (threats && threats.defenseTuning ? threats.defenseTuning.concealment : 1f));
            Shader.SetGlobalFloat("_NereidCoastHorizon",onCoast ? 1f-Mathf.Clamp01(concealment) : 0f);
            bool abyss=RaidWorld.Instance!=null && RaidWorld.Instance.CurrentDepth>=2;
            bool night = RaidWorld.Instance && RaidWorld.Instance.IsNight;
            Shader.SetGlobalVector(WaterLightShader,new Vector4(abyss?1:-1,blackout,blackout*(1-grading.defenseReefDaylight),night ? 1f : 0f));
            float dryHaze=(1-wetBlend)*defenseConcealment;
            Shader.SetGlobalFloat("_RaidDryHaze",dryHaze);
            UpdateDiveLamp(wet);
            bool inLock=InAirlock();
            float height=camera!=null?camera.transform.position.y:0f;
            float belowShelf=Mathf.SmoothStep(0,1,Mathf.InverseLerp(-13f,-24f,height));
            float belowRift=Mathf.SmoothStep(0,1,Mathf.InverseLerp(-24f,-40f,height));
            float lowerWater=abyss?belowRift:belowShelf;
            var state=!wet&&inLock?grading.Airlock:abyss?grading.Abyss:grading.Shallow;
            float gradeBlend=wet?wetBlend:inLock?.65f:0f;
            ApplyAmbient(wet?state:grading.Deck,gradeBlend);

            if(blackout>.001f)
            {
                // Preserve enough light on nearby fins and hands to read their silhouettes against the dark water.
                float dim=Mathf.Lerp(1,Mathf.Lerp(.75f,grading.defenseAmbientGain,wetBlend),blackout);
                RenderSettings.ambientSkyColor*=dim;
                RenderSettings.ambientEquatorColor*=dim;
                RenderSettings.ambientGroundColor*=dim;
            }
            if(wetBlend>0)
            {
                appliedFog=true;
                // With unified optics the fullscreen pass integrates the veil itself;
                // Unity fog stays off so no material is fogged twice.
                RenderSettings.fog=!grading.volumetricScattering;
                RenderSettings.fogMode=FogMode.ExponentialSquared;
                float density=Mathf.Lerp(state.fogTop,state.fogBottom,lowerWater);
                float ink=threats && camera?threats.DefenseInkAt(camera.transform.position):0;
                float murk=Mathf.Clamp01(concealment+ink*.55f);
                RenderSettings.fogDensity=Mathf.Lerp(initialDensity,density+wetBlend*(concealment*grading.defenseAddedFog+ink*.16f),wetBlend);
                var nightTint=abyss?grading.defenseRiftTint:grading.defenseShelfTint;
                var waterTint=Color.Lerp(Color.Lerp(state.tintTop,state.tintBottom,lowerWater),nightTint,concealment);
                waterTint=Color.Lerp(waterTint,new Color(.004f,.009f,.014f),ink);
                Shader.SetGlobalFloat("_RaidConcealment",murk*wetBlend);
                // Custom reef and hull transmission follows the camera through the same layers.
                var clarity=Vector4.Lerp(state.clarityTop,state.clarityBottom,lowerWater);
                clarity.x+=concealment*grading.defenseAddedExtinction;
                clarity.x=Mathf.Lerp(clarity.x,Mathf.Max(.015f,clarity.x),ink);
                Shader.SetGlobalVector(ReefClarityShader,clarity);
                // RenderSettings accepts a display-space colour. Our scattering shaders use scene radiance.
                var fogTint=QualitySettings.activeColorSpace==ColorSpace.Linear?waterTint.gamma:waterTint;
                RenderSettings.fogColor=Color.Lerp(initialColor,fogTint,wetBlend);
                Shader.SetGlobalVector(WaterTintShader,(Vector4)waterTint);
                if(camera!=null)camera.backgroundColor=RenderSettings.fogColor;
            }
            else {ResetFog();PresentSeaThroughGlass(abyss,concealment);}
            Shader.SetGlobalFloat(WaterShader,wetBlend);
            PublishWaterOptics(state,lowerWater,blackout,concealment);
            PublishFlow(wetBlend,abyss);
            if(oceanFill!=null)
            {
                // The reflected light lifts the equipment silhouette while the helmet illuminates the central subject.
                float dry=oceanFillEnabled?oceanFillBase:0;
                float target=Mathf.Lerp(dry,state.oceanFill,wetBlend);
                oceanFill.enabled=oceanFillEnabled || wetBlend>.01f;
                oceanFill.intensity=target*Mathf.Lerp(1,grading.defenseFillGain,blackout);
            }
            // Keep a continuous breathing rhythm as the animal approaches or retreats.
            float danger=wet && viewed!=null && !viewed.IsDead && threats!=null
                ? threats.NearbyDanger(camera.transform.position, engagedAnglerOnly: true) : 0f;
            predatorProximity=Mathf.MoveTowards(predatorProximity,danger,dt*(danger>predatorProximity?.8f:.48f));
            breathPhase=Mathf.Repeat(breathPhase+dt*Mathf.Lerp(2.2f,3.65f,predatorProximity),2*Mathf.PI);
            float fear=predatorProximity*wetBlend*(viewed!=null?1f-viewed.HypoxiaSeverity:0f);
            float breath=Mathf.Sin(breathPhase);
            var deckState=grading.Deck;
            if(profile!=null)
            {
                if(profile.TryGet<ColorAdjustments>(out var color))
                {
                    float exposure=Mathf.Lerp(state.exposureTop,state.exposureBottom,lowerWater);
                    color.postExposure.Override(Mathf.Lerp(deckState.exposureTop,exposure,gradeBlend)+fear*(.43f*breath-.06f)-blackout*grading.defenseExposureStops*Mathf.Lerp(.16f,1,wetBlend));
                    color.saturation.Override(Mathf.Lerp(deckState.saturationTop,Mathf.Lerp(state.saturationTop,state.saturationBottom,lowerWater),gradeBlend));
                    color.contrast.Override(Mathf.Lerp(deckState.contrastTop,Mathf.Lerp(state.contrastTop,state.contrastBottom,lowerWater),gradeBlend));
                }
                if(profile.TryGet<Bloom>(out var bloom))
                {
                    bloom.intensity.Override(Mathf.Lerp(deckState.bloom,state.bloom,gradeBlend));
                    bloom.threshold.Override(Mathf.Lerp(deckState.bloomThreshold,state.bloomThreshold,gradeBlend));
                }
                if(profile.TryGet<Vignette>(out var vignette))
                    vignette.intensity.Override(Mathf.Lerp(deckState.vignette,state.vignette,gradeBlend)+fear*(.065f-.05f*breath));
            }
        }

        // Publishes the single optical model that both the fullscreen pass and the
        // material shaders read, so no pixel is veiled by two different curves.
        void PublishWaterOptics(UnderwaterGrading.State state,float lowerWater,float blackout,float concealment)
        {
            var sigma=Vector3.Lerp(state.extinctionTop,state.extinctionBottom,lowerWater);
            float ink=ThreatDirector.Instance!=null && camera?ThreatDirector.Instance.DefenseInkAt(camera.transform.position):0f;
            sigma*=Mathf.Lerp(1f,1f+concealment*.9f+ink*1.6f,wetBlend);
            Shader.SetGlobalVector(ExtinctionShader,new Vector4(sigma.x,sigma.y,sigma.z,0f));
            bool unified=grading.volumetricScattering && wetBlend>.001f;
            Shader.SetGlobalFloat(UnifiedShader,unified?1f:0f);
            Shader.SetGlobalFloat(VolumetricStepsShader,grading.VolumetricSteps);
            Shader.SetGlobalFloat(VolumetricDistanceShader,grading.volumetricDistance);
            Shader.SetGlobalFloat(LampScatterShader,grading.lampScatter);
            if(!unified)
            {
                volumetricStrength=0f;
                Shader.SetGlobalFloat(PeerCountShader,0f);
                return;
            }
            var sun=RenderSettings.sun;
            Vector3 radiance;
            if(sun!=null)
            {
                var light=sun.color.linear*sun.intensity;
                radiance=new Vector3(light.r,light.g,light.b);
            }
            else radiance=new Vector3(.2f,.4f,.5f);
            float scatter=state.sunScatter*Mathf.Lerp(1f,grading.defenseReefDaylight,blackout);
            Shader.SetGlobalVector(SunDirectionShader,new Vector4(SunThroughWater.x,SunThroughWater.y,SunThroughWater.z,0f));
            Shader.SetGlobalVector(SunRadianceShader,new Vector4(radiance.x,radiance.y,radiance.z,scatter));
            // The second component lets the shelf fade the shafts with depth; the rift
            // already carries its own weak daylight through the profile.
            Shader.SetGlobalVector(SunPhaseShader,new Vector4(state.sunPhase,state==grading.Abyss?0f:1f,0f,0f));
            // Gameplay readability: distant creatures keep a floor of their own
            // contrast through the night and the defense blackout.
            float night=RaidWorld.Instance!=null && RaidWorld.Instance.IsNight?1f:0f;
            float floor=Mathf.Clamp(.10f+night*.16f+concealment*.10f+blackout*.10f,.05f,.45f);
            Shader.SetGlobalFloat(VisibilityFloorShader,floor);
            volumetricStrength=wetBlend*grading.volumetricGain;
            PublishPeerLamps();
        }

        // Companion lamps are part of the water, not of the local helmet beam. Four
        // nearest crew lamps cover a full raid without a per-lamp network channel.
        void PublishPeerLamps()
        {
            int count=0;
            var root=UI.UiRoot.Instance;
            if(root!=null && root.Context!=null)
            foreach(var diver in root.Context.Players)
            {
                if(count>=peerPositions.Length)break;
                if(diver==null || diver==viewed || !diver.IsClientInitialized ||
                   diver.IsDead || diver.IsInside || !diver.LampOn)continue;
                var offset=new Vector3(-.17f,.20f,.22f);
                var rotation=diver.ViewRotation;
                var lens=diver.ObserverLampLens;
                var origin=lens && lens.gameObject.activeInHierarchy ? lens.transform.position : diver.HelmetLampOrigin+rotation*offset;
                var direction=(rotation*(Vector3.forward*8f-offset)).normalized;
                peerPositions[count]=new Vector4(origin.x,origin.y,origin.z,24f);
                peerDirections[count]=new Vector4(direction.x,direction.y,direction.z,BeamCandela*1.65f);
                peerRadiance[count]=new Vector4(.91f,.96f,1f,0f);
                count++;
            }
            Shader.SetGlobalVectorArray(PeerPositionsShader,peerPositions);
            Shader.SetGlobalVectorArray(PeerDirectionsShader,peerDirections);
            Shader.SetGlobalVectorArray(PeerRadianceShader,peerRadiance);
            Shader.SetGlobalFloat(PeerCountShader,count);
        }

        // World-space drift for kelp, silt and suspension, sampled from the swimmer's current.
        public static Vector3 VisualCurrent {get;private set;}

        void PublishFlow(float wet, bool abyss)
        {
            VisualCurrent = wet > 0 && camera && viewed
                ? viewed.AmbientCurrentAt(camera.transform.position, abyss) * wet
                : Vector3.zero;
            var coast=Nereid.ProceduralReef.Active;
            if (!abyss && wet>0 && camera && coast && coast.Layout!=null)
            {
                var p=camera.transform.position;
                var edge=coast.Layout.BoundaryCurrent(new Vector2(p.x,p.z),out _);
                VisualCurrent+=new Vector3(edge.x,0,edge.y)*wet;
            }
            var direction=VisualCurrent.normalized;
            Shader.SetGlobalVector(FlowShader,new Vector4(direction.x,0,direction.z,VisualCurrent.magnitude));
            Shader.SetGlobalFloat(FlowTimeShader,Time.time);
        }

        void PresentSeaThroughGlass(bool abyss,float haze)
        {
            var state=abyss?grading.Abyss:grading.Shallow;
            var clarity=state.clarityBottom;
            clarity.x+=haze*grading.defenseAddedExtinction;
            Shader.SetGlobalVector(ReefClarityShader,clarity);
            Shader.SetGlobalVector(WaterTintShader,(Vector4)Color.Lerp(state.tintBottom,abyss?grading.defenseRiftTint:grading.defenseShelfTint,haze));
            Shader.SetGlobalFloat("_RaidConcealment",haze);
        }

        void ResetFog()
        {
            RenderSettings.fog=initialFog;RenderSettings.fogMode=initialMode;
            RenderSettings.fogDensity=initialDensity;RenderSettings.fogColor=initialColor;
            if(camera!=null)camera.backgroundColor=initialColor;
            appliedFog=false;Shader.SetGlobalFloat(WaterShader,0);
            Shader.SetGlobalFloat("_RaidConcealment",0);
            Shader.SetGlobalFloat(UnifiedShader,0);
            Shader.SetGlobalFloat(PeerCountShader,0);
            volumetricStrength=0f;
        }

        void RestoreOceanSettings()
        {
            Shader.SetGlobalVector(WaterLightShader,Vector4.zero);
            RenderSettings.ambientMode=deckAmbientMode;
            RenderSettings.ambientSkyColor=deckSky;
            RenderSettings.ambientEquatorColor=deckHorizon;
            RenderSettings.ambientGroundColor=deckGround;
            if(oceanFill!=null){oceanFill.intensity=oceanFillBase;oceanFill.enabled=oceanFillEnabled;}
            if(appliedFog)ResetFog();
            Shader.SetGlobalFloat("_RaidDryHaze",0);
            Shader.SetGlobalFloat("_RaidConcealment",0);
            Shader.SetGlobalVector(LampShader,Vector4.zero);
            if(diveLamp!=null)Destroy(diveLamp.gameObject);
        }
    }
}

using System;
using UnityEngine;

namespace Raid.Vfx
{
    [CreateAssetMenu(menuName = "RAID/VFX/Fishing art direction")]
    public sealed class FishingArt : ScriptableObject
    {
        public enum Variant { A, B, C }

        [Serializable]
        public sealed class Look
        {
            [Min(.1f)] public float poseScale = 1f;
            [Min(.1f)] public float bubbleDensity = 1f, bubbleSize = 1f;
            [Min(.1f)] public float duration = 1f, travelSpeed = 1f, contrast = 1f;
            [Min(.1f)] public float wakeLength = 1f, wakeWidth = 1f;
            [Tooltip("Peak displacement of the background in metres for a reference-sized fin stroke.")]
            [Min(0)] public float deflection = .155f;
            [Tooltip("Visibility of water carried along the three-dimensional flow, including in open water.")]
            [Range(0,2)] public float currentVisibility = .9f;
            public FishingWaterForm wakeForm = FishingWaterForm.Ribbon;

            internal FishingWaterStyle Water(int count, bool priority = false, float length = 1f, float width = 1f, float time = 1f)
            {
                return new FishingWaterStyle
                {
                    form = wakeForm, count = count, priority = priority, contrast = contrast,
                    speed = travelSpeed, lifetime = duration * time,
                    length = wakeLength * length, width = wakeWidth * width
                };
            }
            internal FishingWaterStyle Air(int count, bool priority = false, float time = 1f)
            {
                return new FishingWaterStyle
                {
                    count = Mathf.Max(1, Mathf.RoundToInt(count * bubbleDensity)), priority = priority,
                    lifetime = duration * time, contrast = contrast, speed = travelSpeed
                };
            }
        }

        [Serializable]
        public sealed class SpeciesWater
        {
            [Min(0)] public int contactBubbles = 13, strokeBubbles = 7, surgeBubbles = 24;
            [Tooltip("Shortest time between two ordinary strokes of this same fin, in seconds.")]
            [Min(.05f)] public float strokeInterval = .24f;
            [Tooltip("Minimum fin speed relative to the body in world metres per second.")]
            [Min(.01f)] public float strokeThreshold = .22f;
            [Min(.05f)] public float wakeSize = 1f;
            [Min(.05f)] public float bubbleSize = 1f;
            [Tooltip("Size of the groups of small membranes wrapping the rear flanks.")]
            [Min(0)] public float flankClusterScale = 1;
            [Tooltip("Seconds for the groups to travel from mid-flank to the caudal fin.")]
            [Range(.12f,.65f)] public float flankTransit = .34f;
        }

        [Tooltip("Shared URP material that refracts the opaque scene inside moving volumes of water.")]
        public Material wakeMaterial;
        internal static Material WakeMaterial => Settings ? Settings.wakeMaterial : null;

        [Tooltip("Braided rope seen on a confirmed catch. Both divers see the same owner's colour.")]
        public Material loadedCable;
        public Color amberCable=new Color(.93f,.69f,.25f);
        public Color brassCable=new Color(.89f,.81f,.54f);
        [Range(0,22)] public float cooperativeFraming=16f;
        internal static float CooperativeFraming => Settings ? Settings.cooperativeFraming : 0;
        internal static Material CableMaterial => Settings ? Settings.loadedCable : null;
        internal static Color CableColor(int owner) => (owner&1)==0 ? Settings.amberCable : Settings.brassCable;

        [Tooltip("Used by every viewer unless the launch option -raid-fishing-art A, B or C is specified.")]
        public Variant selected = Variant.B;
        public Look natural = new Look(), expressive = new Look(), heightened = new Look();
        public SpeciesWater needlefish = new SpeciesWater(), lanternfish = new SpeciesWater(),
            bristlefish = new SpeciesWater(), sailray = new SpeciesWater();

        static FishingArt instance;
        static bool readOption;
        static Variant? launchVariant;
        static readonly Look fallback = new Look();
        static readonly SpeciesWater fallbackSpecies = new SpeciesWater();

        static FishingArt Settings
        {
            get
            {
                if (!instance) instance = Resources.Load<FishingArt>("Fishing art");
                return instance;
            }
        }

        static Variant Selected(FishingArt asset)
        {
            if (!readOption)
            {
                readOption = true;
                var args = Environment.GetCommandLineArgs();
                int at = Array.IndexOf(args, "-raid-fishing-art");
                if (at >= 0 && at + 1 < args.Length &&
                    Enum.TryParse(args[at + 1], true, out Variant value) && Enum.IsDefined(typeof(Variant), value))
                    launchVariant = value;
            }
            return launchVariant ?? asset.selected;
        }

        public static Look Active
        {
            get
            {
                var asset = Settings;
                if (!asset) return fallback;
                switch (Selected(asset))
                {
                    case Variant.A: return asset.natural;
                    case Variant.C: return asset.heightened;
                    default: return asset.expressive;
                }
            }
        }

        internal static SpeciesWater For(string species)
        {
            var asset = Settings;
            if (!asset) return fallbackSpecies;
            switch (species)
            {
                case "Bristlefish": return asset.bristlefish;
                case "Lanternfish": return asset.lanternfish;
                case "Sailray": return asset.sailray;
                default: return asset.needlefish;
            }
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        public static event Action<string, Vector3> Pulsed;
        public static event Action<FishActor,string,Vector3,int> ClusterBorn;
#endif
        internal static void MarkCluster(FishActor actor,string flank,Vector3 point,int count)
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (count>0) ClusterBorn?.Invoke(actor,flank,point,count);
#endif
        }
        internal static void Mark(string cue, Vector3 point)
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            Pulsed?.Invoke(cue, point);
#endif
        }
    }
}

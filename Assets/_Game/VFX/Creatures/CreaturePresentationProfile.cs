using System;
using UnityEngine;

namespace Raid
{
    public enum CreaturePart
    {
        Head, Mouth, Jaw, Gills, Body, DorsalFin, LeftPectoralFin, RightPectoralFin,
        TailRoot, TailTip, Belly, LeftWing, RightWing, SuctionPoint, InkOutlet, TongueRoot, TongueTip, JetOutlet
    }

    // Names intentionally match the shared water effects catalog; the anatomy can load independently of the renderer.
    public enum CreatureEmission { MicroBubbles, BubbleBurst, BubbleStream, LargeBubbles, TailWash, Jet, Silt, Energy, Mechanical, Ink, Impact, Feedback }
    public enum CreatureTrigger { Swimming, HardStroke, Braking, Struggle, Contact, Bite, Attach, Detach, Jet, DisturbedGround }
    public enum CreatureEmitterShape { Point, Disc, Cone }

    [Serializable]
    public sealed class CreatureBinding
    {
        public CreaturePart part;
        [Tooltip("Path inside the actual model. An empty path on a catch fish follows its deforming skin.")] public string bone;
        public Vector3 position, euler;
        [Min(.001f)] public float radius = .045f;
        public CreatureEmitterShape shape;
        public bool enabled = true;
        public CreatureEmission effect;
        public CreatureTrigger trigger;
        [Range(0,2)] public float intensity = 1;
        [Range(0,1)] public float inheritedVelocity = .6f;
        [Min(0)] public float groundReach;
    }

    [CreateAssetMenu(menuName="RAID/VFX/Creature presentation profile")]
    public sealed class CreaturePresentationProfile : ScriptableObject
    {
        public string species;
        [Min(.05f)] public float strokeFrequency = 1, spineAmplitude = 1, tailAmplitude = 1;
        [Range(.1f,2)] public float tailLag = .9f, finAction = 1, banking = 1;
        [Range(.03f,.8f)] public float transitionSeconds = .18f;
        [Range(0,2)] public float hitResponse = 1;
        [Header("Fishing silhouette")]
        [Tooltip("Length of the repeating load, hold, kick and recovery phrase.")]
        [Range(.45f,2.8f)] public float strokePhraseSeconds=1.16f;
        [Tooltip("Bend of the spine following its arc length, during resistance.")]
        [Range(.3f,1.4f)] public float fightCurvature=1;
        [Tooltip("Lift of independent pectorals or wings during a power stroke.")]
        [Range(.2f,1.5f)] public float strokeBladeLift=1;
        public CreatureBinding[] anchors = Array.Empty<CreatureBinding>();

        public static CreaturePresentationProfile Load(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            if (id.StartsWith("Defense.",StringComparison.Ordinal)) id = id.Substring(8);
            return Resources.Load<CreaturePresentationProfile>("CreaturePresentation/" + id);
        }
    }
}

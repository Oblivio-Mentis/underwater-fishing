using System.Collections.Generic;
using Raid.Nereid;
using Raid.World;
using UnityEngine;

namespace Raid
{
    [RequireComponent(typeof(MeshFilter), typeof(MeshRenderer), typeof(BoxCollider))]
    public sealed class SeabedSalvageActor : MonoBehaviour
    {
        static readonly List<SeabedSalvageActor> spawned = new();
        static SeabedSalvageDefinition definition;
        static bool reportedMissingDefinition;

        string stableId;
        SeabedSalvageResource resource;
        int variant;
        bool available = true;
        MeshFilter model;
        MeshRenderer body;
        BoxCollider shape;

        public static IReadOnlyList<SeabedSalvageActor> Spawned => spawned;
        public string StableId => stableId;
        public SeabedSalvageResource Resource => resource;
        public int Variant => variant;
        public bool IsAvailable => available && isActiveAndEnabled;
        public string Prompt => "[E] Собрать " + SeabedSalvageDefinition.ResourceName(resource);
        public Vector3 InteractionPoint => model && model.sharedMesh ? transform.TransformPoint(model.sharedMesh.bounds.center) : transform.position;

        public static SeabedSalvageDefinition Definition
        {
            get
            {
                if (!definition) definition = Resources.Load<SeabedSalvageDefinition>("SeabedSalvage/Definition");
                if (!definition && !reportedMissingDefinition)
                {
                    reportedMissingDefinition = true;
                    Debug.LogError("[WORLD-01] SeabedSalvage/Definition.asset is missing.");
                }
                return definition;
            }
        }

        void Awake()
        {
            model = GetComponent<MeshFilter>();
            body = GetComponent<MeshRenderer>();
            shape = GetComponent<BoxCollider>();
        }

        internal void Configure(SeabedSalvagePlacement placement)
        {
            stableId = placement.stableId;
            resource = placement.resource;
            variant = placement.variant;
            transform.SetPositionAndRotation(placement.position, placement.rotation);
            transform.localScale = Vector3.one * placement.scale;
            ApplyVariant();
        }

        void OnEnable()
        {
            spawned.Add(this);
            if (ProceduralReef.Active)
            {
                ProceduralReef.Active.Built += OnReefBuilt;
                ProceduralReef.Active.RegisterSalvageRenderer(body);
            }
        }

        void OnDisable()
        {
            spawned.Remove(this);
            if (ProceduralReef.Active)
            {
                ProceduralReef.Active.Built -= OnReefBuilt;
                ProceduralReef.Active.UnregisterSalvageRenderer(body);
            }
        }

        void OnReefBuilt(ProceduralReef reef) => reef.RegisterSalvageRenderer(body);

        void ApplyVariant()
        {
            if (!model) Awake();
            var asset = Definition?.Get(resource, variant);
            if (asset?.mesh == null) return;
            model.sharedMesh = asset.mesh;
            body.sharedMaterial = Definition.material;
            shape.center = asset.mesh.bounds.center;
            shape.size = asset.mesh.bounds.size + new Vector3(.035f, .025f, .035f);
            Present(available);
        }

        void Present(bool visible)
        {
            if (body) body.enabled = visible;
            if (shape) shape.enabled = visible;
        }

        internal void MarkCollected()
        {
            available = false;
            Present(false);
        }

        public static bool TryAim(DiverMotor diver, Camera camera, out SeabedSalvageActor actor)
        {
            actor = null;
            if (!diver || !camera || diver.IsHelpless) return false;
            float range = Definition?.tuning ? Definition.tuning.interactionDistance : 2.2f;
            var tool = diver.GetComponent<HarpoonTool>();
            int mask = tool && tool.tuning ? tool.tuning.hitMask : Physics.DefaultRaycastLayers;
            if (!Physics.Raycast(camera.transform.position, camera.transform.forward, out var hit, range, mask,
                QueryTriggerInteraction.Ignore)) return false;
            actor = hit.collider.GetComponentInParent<SeabedSalvageActor>();
            return actor && actor.IsAvailable;
        }

        internal bool ServerCanCollect(DiverMotor diver)
        {
            if (!available || !diver || diver.IsHelpless) return false;
            float range = Definition?.tuning ? Definition.tuning.interactionDistance : 2.2f;
            var tool = diver.GetComponent<HarpoonTool>();
            int mask = tool && tool.tuning ? tool.tuning.hitMask : Physics.DefaultRaycastLayers;
            var eye = diver.transform.position + Vector3.up * .6f;
            bool inRange = (eye - InteractionPoint).sqrMagnitude <= (range + .35f) * (range + .35f);
            bool hitPile = Physics.Raycast(eye, diver.AimDirection, out var hit, range, mask, QueryTriggerInteraction.Ignore) &&
                hit.collider.GetComponentInParent<SeabedSalvageActor>() == this;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (!inRange || !hitPile)
                Debug.Log($"[WORLD-01 QA] server reject id={StableId} range={inRange} hit={hitPile} eye={eye} target={InteractionPoint} " +
                    $"aim={diver.AimDirection} hitName={(hit.collider ? hit.collider.name : "none")} hitDistance={hit.distance}");
#endif
            return inRange && hitPile;
        }

        public void RequestCollect()
        {
            if (RaidWorld.Instance) RaidWorld.Instance.RequestSeabedSalvageCollection(stableId);
        }

#if UNITY_EDITOR
        void OnDrawGizmos()
        {
            if (!IsAvailable) return;
            Gizmos.color = resource switch
            {
                SeabedSalvageResource.Biomass => new Color(.25f, .65f, .45f),
                SeabedSalvageResource.Chitin => new Color(.72f, .72f, .60f),
                SeabedSalvageResource.Scrap => new Color(.55f, .62f, .65f),
                _ => new Color(.35f, .65f, .72f)
            };
            Gizmos.DrawWireSphere(InteractionPoint, .12f);
        }
#endif
    }
}

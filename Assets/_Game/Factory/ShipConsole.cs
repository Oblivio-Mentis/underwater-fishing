using System.Collections.Generic;
using UnityEngine;

namespace Raid
{
    public enum ShipConsoleKind { Process, Feed, Workshop, Depths, Reservoir, SkillTree, CargoControl, Sleep }

    // Physical, scene-authored access points. Server validates its own station list.
    public sealed class ShipConsole : MonoBehaviour
    {
        public ShipConsoleKind kind;
        public Transform screenAnchor;
        public Nereid.NereidDispatchButton dispatchButton;
        public float range=3.2f;
        public float screenScale=.0018f;
        [Tooltip("Visible display width and height in world metres.")]
        public Vector2 screenSize;
        public Vector2 DisplaySize
        {
            get
            {
                if(screenSize.x>0 && screenSize.y>0)return screenSize;
                if(kind==ShipConsoleKind.SkillTree)return new Vector2(2.15f,1.46f);
                return new Vector2(2.64f,1.94f)*(screenScale/.0018f);
            }
        }
        public static readonly List<ShipConsole> Stations=new List<ShipConsole>();
        public string Caption => kind==ShipConsoleKind.Sleep?"Закончить ночь":kind==ShipConsoleKind.CargoControl?"Грузовой подъёмник":kind==ShipConsoleKind.SkillTree?"Дерево навыков":kind==ShipConsoleKind.Process?"Переработчик":kind==ShipConsoleKind.Feed?"Кормление":kind==ShipConsoleKind.Workshop?"Сервисный пульт":kind==ShipConsoleKind.Depths?"Навигация":"Резервуар";
        void OnEnable() { if(!Retired && kind!=ShipConsoleKind.Workshop && !Stations.Contains(this))Stations.Add(this); if (displayLight) displayLight.enabled = true; }
        [Header("Display spill")]
        [SerializeField, Range(0, 2)] float displayIntensity = .55f;
        [SerializeField, Range(.4f, 1.4f)] float displayReach = 1.05f;
        Light displayLight;

        void Start()
        {
            if (!IsMonitor || !screenAnchor || Application.isBatchMode && SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) return;
            var housing = new GameObject("Display reflected light");
            housing.transform.SetParent(screenAnchor, false);
            // The face looks toward local -Z. Graze the keyboard and lower lip.
            housing.transform.SetPositionAndRotation(screenAnchor.position - screenAnchor.up * (DisplaySize.y * .28f)
                - screenAnchor.forward * .12f, Quaternion.LookRotation(-screenAnchor.forward * .48f - screenAnchor.up, screenAnchor.right));
            displayLight = housing.AddComponent<Light>();
            displayLight.type = LightType.Spot;
            displayLight.spotAngle = 126;
            displayLight.innerSpotAngle = 63;
            displayLight.range = displayReach;
            displayLight.intensity = displayIntensity;
            displayLight.color = new Color(.73f, .92f, .91f);
            if (kind is ShipConsoleKind.Reservoir or ShipConsoleKind.SkillTree)
            {
                displayLight.color = new Color(.56f, .94f, .85f);
                displayLight.intensity = displayIntensity * 1.5f;
                displayLight.innerSpotAngle = 78;
            }
            displayLight.shadows = LightShadows.None;
        }

        void OnDisable() { Stations.Remove(this); if (displayLight) displayLight.enabled = false; }
        public bool InRange(DiverMotor diver) => diver!=null && (diver.transform.position-transform.position).sqrMagnitude<=range*range;
        internal bool Retired => kind is ShipConsoleKind.Reservoir or ShipConsoleKind.Process or ShipConsoleKind.Feed or ShipConsoleKind.CargoControl or ShipConsoleKind.Sleep;
        public bool IsMonitor => kind==ShipConsoleKind.Depths || kind==ShipConsoleKind.Reservoir || kind==ShipConsoleKind.SkillTree;

        // Use the physical face collider and its actual world-space display plane. Hull props occlude the ray.
        public static ShipConsole ResolveSight(DiverMotor player,Camera camera)
        {
            if(player==null || !player.IsInside || camera==null)return null;
            var ray=camera.ViewportPointToRay(new Vector3(.5f,.5f,0));
            return ResolveSight(player,ray);
        }

        internal static ShipConsole ResolveSight(DiverMotor player, Ray ray)
        {
            if(!Physics.Raycast(ray,out var hit,4f,~0,QueryTriggerInteraction.Ignore))return null;
            var station=hit.collider.GetComponentInParent<ShipConsole>();
            if(station==null || station.Retired || station.kind==ShipConsoleKind.Workshop || !station.isActiveAndEnabled || !station.InRange(player))return null;
            if(station.dispatchButton)
                return hit.collider==station.dispatchButton.hitFace && Vector3.Dot(ray.direction,station.screenAnchor.forward)>.12f ? station : null;
            if(!station.IsMonitor)return station;
            return station.MatchesDisplayPlane(ray,hit.distance)?station:null;
        }

        internal bool CanKeepMonitor(DiverMotor diver)
        {
            if (Retired || !isActiveAndEnabled || !screenAnchor || !InRange(diver) || !diver.IsInside ||
                diver.IsHelpless || diver.IsTrapped || gameObject.scene != diver.gameObject.scene) return false;
            return !Physics.Linecast(diver.transform.position+Vector3.up*.6f,screenAnchor.position,out var hit,
                Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore) || hit.collider.GetComponentInParent<ShipConsole>()==this;
        }

        public bool MatchesDisplayPlane(Ray ray,float hitDistance)
        {
            var anchor=screenAnchor;
            if(anchor==null || Vector3.Dot(ray.direction,anchor.forward)<=.015f)return false;
            var plane=new Plane(anchor.forward,anchor.position);
            if(!plane.Raycast(ray,out var distance) || Mathf.Abs(distance-hitDistance)>.22f)return false;
            var point=Quaternion.Inverse(anchor.rotation)*(ray.GetPoint(distance)-anchor.position);
            Vector2 half=DisplaySize*.5f;
            return Mathf.Abs(point.x)<=half.x && Mathf.Abs(point.y)<=half.y;
        }
        public static bool CanUseKind(DiverMotor diver, ShipConsoleKind kind)
        {
            if(diver==null || diver.IsHelpless || diver.IsTrapped || !diver.IsInside)return false;
            var eye=diver.transform.position+Vector3.up*.6f;
            var station=ResolveSight(diver,new Ray(eye,diver.AimDirection));
            return station!=null && station.kind==kind && station.gameObject.scene==diver.gameObject.scene;
        }

        internal static bool CanPressAt(DiverMotor diver,ShipConsoleKind kind,Vector3 point)
        {
            if(!diver || diver.IsHelpless || diver.IsTrapped || !diver.IsInside)return false;
            var eye=diver.transform.position+Vector3.up*.6f;
            var offset=point-eye;
            if(!(offset.sqrMagnitude>.0001f && offset.sqrMagnitude<16.9f))return false;
            var station=ResolveSight(diver,new Ray(eye,offset.normalized));
            return station && station.kind==kind && station.gameObject.scene==diver.gameObject.scene;
        }

        public bool Supports(WorldAction action) => false;
        public static bool CanUse(DiverMotor diver,WorldAction action)
        {
            foreach(var station in Stations)
            {
                if(station==null || diver==null || station.gameObject.scene!=diver.gameObject.scene || !station.isActiveAndEnabled || !station.Supports(action) || !station.InRange(diver))continue;
                Vector3 eye=diver.transform.position+Vector3.up*.6f;
                Vector3 destination=station.screenAnchor!=null?station.screenAnchor.position:station.transform.position+Vector3.up*1.1f;
                RaycastHit hit;
                if(!Physics.Linecast(eye,destination,out hit,~0,QueryTriggerInteraction.Ignore) || hit.collider.GetComponentInParent<ShipConsole>()==station)return true;
            }
            return false;
        }
    }
}

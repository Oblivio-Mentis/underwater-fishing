using System.Collections.Generic;
using TMPro;
using UnityEngine;

namespace Raid
{
    public sealed class InventionVendorDisplay : MonoBehaviour
    {
        internal const string ReadyTitle="ТЕХНОЛОГИИ";
        internal const string ReadyHint="";
        internal static readonly Color Locked=new(.64f,.71f,.73f);
        static readonly Color Available=new(.93f,.97f,1f),Full=new(.77f,.82f,.86f);
        internal readonly Dictionary<string,Transform> products=new();
        [System.Serializable]
        sealed class Slot
        {
            public string id, code;
            public Transform sample;
            public TMP_Text label;
            public Vector2 halfSize=new(TechRigShell.CellHalfWidth,TechRigShell.CellHalfHeight);
        }

        [SerializeField] List<Slot> slots=new();
        [SerializeField] internal Transform flap;
        [SerializeField] internal TMP_Text code,title,purpose,status;
        [SerializeField] internal LineRenderer frame;
        [SerializeField] internal AudioSource audioCue;
        [SerializeField] internal AudioClip sound;

        Quaternion flapRest=Quaternion.identity;

        void Awake()
        {
            if(audioCue && UI.UiRoot.Instance?.Audio)audioCue.outputAudioMixerGroup=UI.UiRoot.Instance.Audio.effects;
            if(flap)flapRest=flap.localRotation;
            foreach(var slot in slots)
            {
                Register(slot);
                // The configured rack predates the portable seine. Use the same folded mesh as the hand and parcel.
                if (SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null && slot.id == "net" && slot.sample && slot.sample.GetComponentInChildren<MeshFilter>() is MeshFilter prior)
                {
                    prior.gameObject.SetActive(false);
                    TechRigShell.BuildSaleSample(slot.sample.gameObject,"net",.195f);
                }
            }
            if (title) StyleReadout();
            var glass = transform.Find("Стекло витрины");
            if (glass && glass.TryGetComponent<Renderer>(out var glazing))
            {
                var block = new MaterialPropertyBlock();
                glazing.GetPropertyBlock(block);
                block.SetColor("_Color", new Color(1,1,1,.55f));
                glazing.SetPropertyBlock(block);
            }
        }

        internal void AddSlot(string id,string code,Transform sample,TMP_Text label)
        {
            var slot=new Slot{id=id,code=code,sample=sample,label=label};
            slots.Add(slot);
            Register(slot);
        }

        void Register(Slot slot)
        {
            if(!slot.sample)return;
            bool active = SkillTreeDefinition.ActiveDevice(slot.id);
            slot.sample.gameObject.SetActive(active);
            if (slot.label) slot.label.gameObject.SetActive(false);
            if (!active) return;
            products[slot.id]=slot.sample;
            if (slot.id=="net")
                slot.sample.localRotation=Quaternion.Euler(53,-12,0);
            if (Application.isPlaying && SystemInfo.graphicsDeviceType!=UnityEngine.Rendering.GraphicsDeviceType.Null &&
                !slot.sample.Find("Shelf lamp"))
            {
                var lamp=new GameObject("Shelf lamp").AddComponent<Light>();
                lamp.transform.SetParent(slot.sample,false);
                lamp.transform.position=slot.sample.position+transform.up*.13f+transform.forward*.13f;
                lamp.type=LightType.Point;
                lamp.color=new Color(.91f,.96f,1);
                lamp.range=.52f;
                lamp.intensity=.8f;
                lamp.shadows=LightShadows.None;
            }
        }

        internal void StyleReadout()
        {
            title.color=Available;
            title.fontSizeMin=.48f; title.fontSizeMax=.85f; title.enableAutoSizing=true;
            title.alignment=TextAlignmentOptions.Center;
            title.rectTransform.sizeDelta=new Vector2(1.12f,.105f);
            if (status)
            {
                status.alignment=TextAlignmentOptions.Center;
                status.enableAutoSizing=true;
                status.fontSizeMin=.31f; status.fontSizeMax=.45f;
                status.rectTransform.sizeDelta=new Vector2(1.12f,.072f);
                status.rectTransform.anchoredPosition=new Vector2(0,.768f);
            }
            if (UI.UiRoot.Instance && UI.UiRoot.Instance.font) title.font=UI.UiRoot.Instance.font;
            if (purpose) purpose.gameObject.SetActive(false);
            if (code) code.gameObject.SetActive(false);
            RefreshReadout();
        }

        internal bool TryProduct(Vector3 localPoint,out TechItem item)
        {
            foreach(var slot in slots)
            {
                if(!SkillTreeDefinition.ActiveDevice(slot.id) || !slot.sample || !slot.sample.gameObject.activeInHierarchy)continue;
                var center=transform.InverseTransformPoint(slot.sample.position);
                if(Mathf.Abs(center.x-localPoint.x)>slot.halfSize.x || Mathf.Abs(center.y-localPoint.y)>slot.halfSize.y)continue;
                item=TechCatalog.Find(slot.id);
                return item!=null;
            }
            item=null;
            return false;
        }

        internal Vector3 ProductPosition(string id,float front)
        {
            if(!products.TryGetValue(id,out var sample))return Vector3.zero;
            var center=transform.InverseTransformPoint(sample.position);
            center.z=front;
            return transform.TransformPoint(center);
        }
        Transform moving;
        Vector3 origin;
        float until;
        int lastRevision=-1, lastPurchaseCount=-1;
        TechItem aimed;
        bool paidCharge
        {
            get
            {
                var world = RaidWorld.Instance;
                return world && world.View != null && world.View.FindRackClaim(world.LocalProgress,"charge",world.ClaimInFlight) != null;
            }
        }
        internal Transform PromptAnchor => aimed!=null && products.TryGetValue(aimed.id,out var target) ? target : null;
        internal VendorAction PromptAction => action;
        internal string PromptReason => action switch {
            VendorAction.Insufficient => "Недостаточно свободной биомассы", VendorAction.Locked => TeamProgress.TechnologyNotResearched, VendorAction.Full => "Нет места",
            VendorAction.TeamLimit => RaidWorld.VendorTeamLimitReason,
            VendorAction.Ready when aimed?.id == "charge" && !paidCharge => $"Заряд · {SkillTreeDefinition.ChargePrice} биомассы", _ => null
        };
        VendorAction action;

        internal void RefreshLabels(TeamProgress team)
        {
            if(team==null || (team.teamRevision==lastRevision && team.techPurchases.Count==lastPurchaseCount))return;
            lastRevision=team.teamRevision;
            lastPurchaseCount=team.techPurchases.Count;
            if (aimed != null) RefreshReadout();
        }

        internal void PresentAim(TechItem product,VendorAction next)
        {
            if(aimed==product && action==next)return;
            aimed=product;action=next;
            frame.enabled=product!=null;
            if(product!=null && products.TryGetValue(product.id,out var sample))
            {
                var p=transform.InverseTransformPoint(sample.position);
                var box=GetComponent<BoxCollider>();
                float front=box?box.center.z+box.size.z*.5f:TechRigShell.VendorGlassZ;
                frame.transform.position=transform.TransformPoint(new Vector3(p.x,p.y,front+.016f));
                frame.startColor=frame.endColor=ActionColor();
            }
            RefreshReadout();
        }

        void RefreshReadout()
        {
            title.text=aimed?.id switch { "charge"=>"ДИНАМИТ", "vacuum"=>"РЫБОСОС", "net"=>"НЕВОД", _=>ReadyTitle };
            string detail=aimed==null ? "" : PromptReason ?? "";
            title.rectTransform.anchoredPosition=new Vector2(0,string.IsNullOrEmpty(detail) ? .842f : .877f);
            if (status)
            {
                status.text = detail;
                status.color = ActionColor();
            }
        }
        Color ActionColor() => action switch {
            VendorAction.Ready => Available,
            VendorAction.Insufficient or VendorAction.Full or VendorAction.TeamLimit => Full,
            VendorAction.Locked => Locked,
            _ => Color.white
        };

        internal void Dispense(string item)
        {
            if(moving)moving.localPosition=origin;
            moving=products.TryGetValue(item,out var value)?value:null;
            if(moving)origin=moving.localPosition;

            until=Time.unscaledTime+.8f;
            if (RaidWorld.Instance?.Sounds is WorldSoundPool sounds)
                sounds.Shot(WorldSound.VendorDispatch, audioCue ? audioCue.transform.position : transform.position, 1f, sound);
            else if (audioCue && sound)
            {
                GameSpatialAudio.Apply(audioCue, 1f);
                audioCue.PlayOneShot(sound, .55f);
            }
        }
        void Update()
        {
            float phase=Mathf.Clamp01((until-Time.unscaledTime)/.8f);
            if(phase==0 && !moving)return;
            float travel=Mathf.Sin(Mathf.PI*phase);
            if(flap)flap.localRotation=flapRest*Quaternion.Euler(-63*travel,0,0);
            if(moving)moving.localPosition=origin+Vector3.forward*(travel*.048f);
            if(phase==0){moving=null;}
        }
    }
}

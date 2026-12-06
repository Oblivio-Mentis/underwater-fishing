using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace Raid.UI
{
    // Private render passes use the same depth-tested silhouette as an attacking fish.
    // They never touch an actor's combat signal, material slots, or network state.
    sealed class TutorialHighlights
    {
        readonly Dictionary<Transform,List<Part>> outlines = new();
        readonly HashSet<Transform> wanted = new();
        readonly List<Transform> stale = new();
        readonly List<Transform> stations = new();
        readonly List<Tint> tints = new();
        Transform previousTarget, previousEnd;
        RectTransform[] previousGroup;
        Material mask, edge, halo, monitorEdge, monitorHalo, stationInk;
        Mesh faceQuad;
        readonly MaterialPropertyBlock stationProperties=new();
        float stationDeadline;
        struct Part { internal Renderer source, mask, edge, halo; internal Mesh hull; }
        sealed class Tint { internal Graphic graphic; internal Color original, applied; }

        internal void Stations(List<Transform> targets)
        {
            stations.Clear();
            if (targets != null) stations.AddRange(targets);
            stationDeadline = Time.unscaledTime + .32f;
        }
        internal void Draw(TutorialHint hint, float pulse)
        {
            wanted.Clear();
            if (!hint.FocusOnly && hint.Id != null && stationDeadline >= Time.unscaledTime)
                foreach (var t in stations) if (t) wanted.Add(t);
            var target = hint.FocusOnly ? null : hint.WorldHighlight ? hint.WorldHighlight : hint.Target;
            if (target && hint.WorldHighlight)
            {
                var station=target.GetComponentInParent<ShipConsole>();
                if (station && station.dispatchButton && station.dispatchButton.cap && target.IsChildOf(station.dispatchButton.cap))
                    target=station.transform;
            }
            if (target && !(target is RectTransform) && (hint.WorldHighlight || target.GetComponent<FishActor>() ||
                target.GetComponent<ShipConsole>() || target.GetComponent<CargoDispatch>() || target.GetComponent<Nereid.CargoBasket>())) wanted.Add(target);
            stale.Clear();
            foreach (var pair in outlines)
                if (!pair.Key || !wanted.Contains(pair.Key)) stale.Add(pair.Key);
            foreach (var key in stale) Remove(key);
            foreach (var t in wanted)
            {
                if (!outlines.TryGetValue(t,out var parts)) parts = Create(t);
                foreach (var p in parts)
                    if (p.mask && p.edge && p.halo)
                        p.mask.enabled = p.edge.enabled = p.halo.enabled = p.source && p.source.enabled;
            }

            if (stationInk) stationInk.SetFloat("_Pulse",pulse);
            if (edge) edge.SetFloat("_Opacity",Mathf.Lerp(.70f,1,pulse));
            if (halo) halo.SetFloat("_Opacity",Mathf.Lerp(.30f,.75f,pulse));

            if (monitorEdge) monitorEdge.SetFloat("_Opacity", Mathf.Lerp(.85f, 1, pulse));
            if (monitorHalo) monitorHalo.SetFloat("_Opacity", Mathf.Lerp(.55f, .9f, pulse));
            if (hint.FocusOnly)
            {
                ResetTint();
                return;
            }
            var uiTarget = hint.Target as RectTransform;
            if (uiTarget != previousTarget || previousEnd != hint.FocusEnd || previousGroup != hint.FocusGroup)
            {
                ResetTint();
                previousTarget = uiTarget;
                previousEnd = hint.FocusEnd;
                previousGroup = hint.FocusGroup;
                AddTint(uiTarget);
                AddTint(hint.FocusEnd);
                if (hint.FocusGroup != null)
                    foreach (var r in hint.FocusGroup) AddTint(r);
            }
            foreach (var tint in tints)
            {
                if (!tint.graphic) continue;
                // Keep live changes such as a critical health or feeding colour.
                if (tint.graphic.color != tint.applied) tint.original = tint.graphic.color;
                Color c = tint.original * Mathf.Lerp(.68f,2.45f,pulse);
                c.a = tint.original.a;
                tint.applied = c;
                if (tint.graphic.color != c) tint.graphic.color = c;
            }
        }

        void AddTint(RectTransform r)
        {
            if (!r) return;
            foreach (var graphic in r.GetComponentsInChildren<Graphic>(true))
            {
                if (tints.Exists(t => t.graphic == graphic)) continue;
                tints.Add(new Tint { graphic = graphic, original = graphic.color, applied = graphic.color });
            }
        }
        void ResetTint()
        {
            foreach (var tint in tints)
                if (tint.graphic && tint.graphic.color == tint.applied) tint.graphic.color = tint.original;
            tints.Clear();
            previousTarget = previousEnd = null;
            previousGroup = null;
        }
        internal static bool ButtonSize(Nereid.NereidDispatchButton button, Transform face, out Vector2 size)
        {
            size=default;
            if (button.hitFace is not MeshCollider hit || !hit.sharedMesh) return false;
            var bounds=hit.sharedMesh.bounds;
            var min=Vector2.positiveInfinity;
            var max=Vector2.negativeInfinity;
            for (int i=0;i<8;i++)
            {
                var sign=new Vector3((i&1)==0?-1:1,(i&2)==0?-1:1,(i&4)==0?-1:1);
                var corner=hit.transform.TransformPoint(bounds.center+Vector3.Scale(bounds.extents,sign));
                var offset=corner-face.position;
                var projected=new Vector2(Vector3.Dot(offset,face.right),Vector3.Dot(offset,face.up));
                min=Vector2.Min(min,projected);
                max=Vector2.Max(max,projected);
            }
            size=max-min;
            return size.x>.01f && size.y>.01f;
        }

        // Instrument chassis combine bezels, stands and individual fasteners in a
        // single mesh. Trace only the physical screen or travelling switch face.
        bool StationFace(ShipConsole station, out Renderer faceInk)
        {
            faceInk=null;
            var face=station.screenAnchor;
            if (!face) return false;
            bool button=station.dispatchButton;
            Vector2 size=station.DisplaySize;
            if (button && !ButtonSize(station.dispatchButton,face,out size)) return false;
            if (!button && !station.IsMonitor) return false;
            faceInk=Perimeter(face,face.position-face.forward*(button ? .006f : .012f),face.rotation,size,button);
            return faceInk;
        }

        Renderer DeckWindow(BoxCollider box)
        {
            Vector3 scale=box.transform.lossyScale;
            Vector3 size=Vector3.Scale(box.size,new Vector3(Mathf.Abs(scale.x),Mathf.Abs(scale.y),Mathf.Abs(scale.z)));
            int thin=size.x<size.y ? 0 : 1;
            if (size.z<size[thin]) thin=2;
            Vector3 normal=thin==0 ? box.transform.right : thin==1 ? box.transform.up : box.transform.forward;
            if (Vector3.Dot(normal,Vector3.up)<0) normal=-normal;
            Vector3 up=thin==2 ? box.transform.up : box.transform.forward;
            Vector2 face=thin==0 ? new Vector2(size.y,size.z) : thin==1 ? new Vector2(size.x,size.z) : new Vector2(size.x,size.y);
            Vector3 centre=box.transform.TransformPoint(box.center)+normal*(size[thin]*.5f+.012f);
            return Perimeter(box.transform,centre,Quaternion.LookRotation(-normal,up),face,false);
        }

        Renderer Perimeter(Transform parent,Vector3 position,Quaternion rotation,Vector2 size,bool button)
        {
            if (!stationInk)
            {
                var shader=Resources.Load<Shader>("TutorialStationPerimeter");
                if (!shader) return null;
                stationInk=new Material(shader){hideFlags=HideFlags.DontSave};
                faceQuad=new Mesh{name="Tutorial instrument perimeter", hideFlags=HideFlags.DontSave};
                faceQuad.vertices=new[] { new Vector3(-.5f,-.5f,0),new Vector3(-.5f,.5f,0),
                    new Vector3(.5f,.5f,0),new Vector3(.5f,-.5f,0) };
                faceQuad.uv=new[] { Vector2.zero, Vector2.up, Vector2.one, Vector2.right };
                faceQuad.triangles=new[] {0,1,2,0,2,3};
                faceQuad.RecalculateBounds();
            }
            float shortest=Mathf.Min(size.x,size.y);
            // The stroke sits just inside the bezel. Overscan gives its halo room.
            size *= button ? .97f : .985f;
            Vector2 quadSize=size+Vector2.one*(shortest*.20f);
            var view=new GameObject("Tutorial instrument perimeter",typeof(MeshFilter),typeof(MeshRenderer));
            view.layer=parent.gameObject.layer;
            view.transform.SetParent(parent,false);
            view.transform.SetPositionAndRotation(position,rotation);
            float sx=parent.TransformVector(view.transform.localRotation*Vector3.right).magnitude;
            float sy=parent.TransformVector(view.transform.localRotation*Vector3.up).magnitude;
            view.transform.localScale=new Vector3(quadSize.x/Mathf.Max(.0001f,sx),quadSize.y/Mathf.Max(.0001f,sy),1);
            view.GetComponent<MeshFilter>().sharedMesh=faceQuad;
            var faceInk=view.GetComponent<MeshRenderer>();
            faceInk.sharedMaterial=stationInk;
            faceInk.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
            faceInk.receiveShadows=false;
            stationProperties.SetVector("_Dimensions",new Vector4(quadSize.x,quadSize.y,size.x*.5f,size.y*.5f));
            stationProperties.SetFloat("_Corner",shortest*(button ? .48f : .048f));
            faceInk.SetPropertyBlock(stationProperties);
            return faceInk;
        }

        List<Part> Create(Transform target)
        {
            var parts = new List<Part>();
            outlines.Add(target,parts);
            var deck=Nereid.NereidDeckNavigation.Active;
            if (deck && deck.reservoirGlass is BoxCollider box && target==box.transform)
            {
                parts.Add(new Part { edge=DeckWindow(box) });
                return parts;
            }
            bool monitor = target.TryGetComponent<ShipConsole>(out var station) &&
                station.kind is ShipConsoleKind.Reservoir or ShipConsoleKind.SkillTree;
            if (station && !monitor && StationFace(station,out var trace))
            {
                parts.Add(new Part { edge=trace });
                return parts;
            }
            if (!mask)
            {
                var shader = Resources.Load<Shader>("RaidFishOutline");
                if (!shader) return parts;
                mask = DroppedItemView.OutlinePass(shader,0,Color.clear,2995,true,32);
                halo = DroppedItemView.OutlinePass(shader,4.1f,new Color(.89f,.045f,.021f,.55f),3007,false,32);
                edge = DroppedItemView.OutlinePass(shader,1.8f,new Color(1f,.27f,.15f,1f),3008,false,32);
            }
            if (monitor && !monitorEdge)
            {
                var shader = mask.shader;
                monitorEdge = DroppedItemView.OutlinePass(shader, 3.2f, new Color(1f, .105f, .074f, 1f), 3008, false, 32);
                monitorHalo = DroppedItemView.OutlinePass(shader, 4.8f, new Color(.89f, .045f, .021f, .55f), 3007, false, 32);
            }
            foreach (var r in target.GetComponentsInChildren<Renderer>(true))
            {
                if (monitor && (r.GetComponentInParent<ShipConsole>() != station ||
                    r.name is not ("Pressure casing" or "Display seal" or "Machined vertical edge" or "Wing casting"))) continue;
                if (r.name is "Defense silhouette" or "Proximity outline" or "Tutorial silhouette") continue;
                if (r is not MeshRenderer && r is not SkinnedMeshRenderer) continue;
                var skin = r as SkinnedMeshRenderer;
                var mesh = skin ? skin.sharedMesh : r.GetComponent<MeshFilter>()?.sharedMesh;
                if (!mesh) continue;
                var hull = mesh.isReadable ? DroppedItemView.CreateOutlineHull(mesh,skin) : null;
                parts.Add(new Part { source=r, hull=hull,
                    halo=DroppedItemView.OutlinePart(r,hull?hull:mesh,monitor ? monitorHalo : halo,"Tutorial silhouette"),
                    mask=DroppedItemView.OutlinePart(r,hull?hull:mesh,mask,"Tutorial silhouette"),
                    edge=DroppedItemView.OutlinePart(r,hull?hull:mesh,monitor ? monitorEdge : edge,"Tutorial silhouette") });
            }
            return parts;
        }
        void Remove(Transform key)
        {
            foreach (var p in outlines[key])
            {
                if (p.mask) { p.mask.enabled=false; Object.Destroy(p.mask.gameObject); }
                if (p.edge) { p.edge.enabled=false; Object.Destroy(p.edge.gameObject); }
                if (p.halo) { p.halo.enabled=false; Object.Destroy(p.halo.gameObject); }
                if (p.hull) Object.Destroy(p.hull);
            }
            outlines.Remove(key);
        }
        internal void Clear()
        {
            ResetTint();
            stale.Clear();
            stale.AddRange(outlines.Keys);
            foreach (var t in stale) Remove(t);
            stations.Clear();
        }
        internal void Dispose()
        {
            Clear();
            if (mask) Object.Destroy(mask);
            if (edge) Object.Destroy(edge);
            if (halo) Object.Destroy(halo);
            if (monitorEdge) Object.Destroy(monitorEdge);
            if (monitorHalo) Object.Destroy(monitorHalo);
            if (stationInk) Object.Destroy(stationInk);
            if (faceQuad) Object.Destroy(faceQuad);
        }
    }
}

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
        Material mask, edge;
        float stationDeadline;
        struct Part { internal Renderer source, mask, edge; internal Mesh hull; }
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
            if (hint.Id != null && UiRoot.Instance && UiRoot.Instance.Page == UiPage.None &&
                stationDeadline >= Time.unscaledTime && !(hint.Target is RectTransform))
                foreach (var t in stations) if (t) wanted.Add(t);
            var target = hint.WorldHighlight ? hint.WorldHighlight : hint.Target;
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
                    if (p.mask && p.edge) p.mask.enabled = p.edge.enabled = p.source && p.source.enabled;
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
                Color c = tint.original * (1f + .27f*pulse);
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
        List<Part> Create(Transform target)
        {
            var parts = new List<Part>();
            outlines.Add(target,parts);
            if (!mask)
            {
                var shader = Resources.Load<Shader>("RaidFishOutline");
                if (!shader) return parts;
                mask = DroppedItemView.OutlinePass(shader,0,Color.clear,2995,true,32);
                edge = DroppedItemView.OutlinePass(shader,3.2f,new Color(1f,.105f,.074f,1f),3008,false,32);
            }
            foreach (var r in target.GetComponentsInChildren<Renderer>(true))
            {
                if (r.name is "Defense silhouette" or "Proximity outline" or "Tutorial silhouette") continue;
                if (r is not MeshRenderer && r is not SkinnedMeshRenderer) continue;
                var skin = r as SkinnedMeshRenderer;
                var mesh = skin ? skin.sharedMesh : r.GetComponent<MeshFilter>()?.sharedMesh;
                if (!mesh) continue;
                var hull = mesh.isReadable ? DroppedItemView.CreateOutlineHull(mesh,skin) : null;
                parts.Add(new Part { source=r, hull=hull,
                    mask=DroppedItemView.OutlinePart(r,hull?hull:mesh,mask,"Tutorial silhouette"),
                    edge=DroppedItemView.OutlinePart(r,hull?hull:mesh,edge,"Tutorial silhouette") });
            }
            return parts;
        }
        void Remove(Transform key)
        {
            foreach (var p in outlines[key])
            {
                if (p.mask) { p.mask.enabled=false; Object.Destroy(p.mask.gameObject); }
                if (p.edge) { p.edge.enabled=false; Object.Destroy(p.edge.gameObject); }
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
        }
    }
}

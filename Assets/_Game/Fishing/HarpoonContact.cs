using FishNet.Object;
using UnityEngine;

namespace Raid
{
    // Captured in the moving render surface's frame at the server physics hit.
    public struct HarpoonContact
    {
        public NetworkObject target;
        public bool tail, ball;
        public int defenseId;
        public int surfaceTriangle; // one-based; zero is a contact without mesh coordinates
        public Vector3 barycentric;
        public Vector3 localPoint, localNormal, localDirection;

        public static HarpoonContact FromHit(NetworkObject target, Transform surface, bool tail, RaycastHit hit, Vector3 direction)
        {
            return new HarpoonContact
            {
                target=target, tail=tail, surfaceTriangle=hit.collider is MeshCollider ? hit.triangleIndex+1 : 0,
                barycentric=hit.barycentricCoordinate,
                localPoint=surface.InverseTransformPoint(hit.point),
                localNormal=surface.localToWorldMatrix.transpose.MultiplyVector(hit.normal).normalized,
                localDirection=surface.InverseTransformVector(direction).normalized
            };
        }

        public bool Resolve(out Transform surface, out Vector3 point, out Vector3 normal, out Vector3 direction)
        {
            surface=null;point=normal=direction=Vector3.zero;
            if(target==null)return false;
            if(defenseId>0)
            {
                if(!target.TryGetComponent<ThreatDirector>(out var raid) || !raid.TryDefenseSurface(defenseId,out surface))return false;
                ResolveOn(surface,out point,out normal,out direction);
                point=raid.DeformDefenseContact(defenseId,point);
                return true;
            }
            if(ball)
            {
                if(!target.TryGetComponent<RaidWorld>(out var world) || !world.TryBallAnchor(out surface,out var center))return false;
                point=center+localPoint;
                normal=localNormal;
                direction=localDirection;
                return true;
            }
            surface=target.TryGetComponent<FishActor>(out var fish)?fish.ImpactSurface(tail):target.transform;
            if(surface==null)return false;
            ResolveOn(surface,out point,out normal,out direction);
            return true;
        }

        internal void ResolveOn(Transform surface,out Vector3 point,out Vector3 normal,out Vector3 direction)
        {
            var p=localPoint; var n=localNormal; var d=localDirection;
            var root=tail?surface.parent:surface;
            if(surfaceTriangle>0 && root && root.TryGetComponent<TripoSwimRig>(out var rig) &&
                rig.TryContact(tail,surfaceTriangle-1,barycentric,out p,out n))
            {
                if(Vector3.Dot(n,localNormal)<0)n=-n;
                d=root.GetComponent<CatchFishModel>().SkinDirection(localPoint+(tail?Vector3.back*.43f:Vector3.zero),localDirection);
                surface=root;
            }
            else if (surface.TryGetComponent<CatchFishModel>(out var spine))
                spine.SampleContact(localPoint,localNormal,localDirection,out p,out n,out d);
            point=surface.TransformPoint(p);
            normal=surface.worldToLocalMatrix.transpose.MultiplyVector(n).normalized;
            direction=surface.TransformVector(d).normalized;
        }
    }
}

using System;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using Object=UnityEngine.Object;

namespace Raid.Tests
{
    public sealed class SquidTerrainTests
    {
        static readonly Vector3 Water=new(700,300,700);
        static readonly Type Scenery=Type.GetType("Raid.SquidScenery, Assembly-CSharp",true);
        const BindingFlags Query=BindingFlags.Static|BindingFlags.NonPublic;
        GameObject rock;

        [TearDown]
        public void ClearRock()
        {
            if(rock)Object.DestroyImmediate(rock);
        }

        void PlaceRock(Vector3 at,Vector3 size,bool mesh=false)
        {
            rock=GameObject.CreatePrimitive(PrimitiveType.Cube);
            rock.transform.SetPositionAndRotation(at,Quaternion.identity);
            rock.transform.localScale=size;
            if(mesh)
            {
                Object.DestroyImmediate(rock.GetComponent<BoxCollider>());
                rock.AddComponent<MeshCollider>().sharedMesh=rock.GetComponent<MeshFilter>().sharedMesh;
            }
            Physics.SyncTransforms();
        }

        [Test]
        public void TongueStopsAtRockImmediatelyBeforeTarget()
        {
            var target=Water+Vector3.forward*9;
            PlaceRock(target-Vector3.forward*.13f,new Vector3(2,2,.06f),mesh:true);
            var tip=(Vector3)Scenery.GetMethod("LimitTongue",Query).Invoke(null,new object[]{Water,target,.21f});
            Assert.That(tip.z-Water.z,Is.InRange(8.45f,8.68f));
        }

        [Test]
        public void PoseNeedsRoomForTentaclesAndMantle()
        {
            PlaceRock(Water+Vector3.forward*1.97f,new Vector3(1.2f,1.5f,.35f));
            Assert.That(Physics.CheckSphere(Water,1),Is.False);
            var fits=Scenery.GetMethod("Fits",Query);
            Assert.That(fits.Invoke(null,new object[]{Water,Quaternion.identity,1f,Vector3.zero}),Is.False);
            Assert.That(fits.Invoke(null,new object[]{Water,Quaternion.Euler(0,90,0),1f,Vector3.zero}),Is.True);
        }

        [Test]
        public void SpawnMustBeReachableFromOutsideAClosedMesh()
        {
            PlaceRock(Water,Vector3.one*24,mesh:true);
            var hasEntrance=Scenery.GetMethod("HasEntrance",Query);
            Assert.That(hasEntrance.Invoke(null,new object[]{Water,Water.y+32}),Is.False);
            Assert.That(hasEntrance.Invoke(null,new object[]{Water+Vector3.right*13,Water.y+32}),Is.True);
        }

        [Test]
        public void SquidCanStillHideUnderAnOpenOverhang()
        {
            PlaceRock(Water+Vector3.up*4,new Vector3(9,2,9),mesh:true);
            Assert.That(Scenery.GetMethod("HasEntrance",Query).Invoke(null,new object[]{Water,Water.y+32}),Is.True);
        }

        [Test]
        public void DecorativeRockBlocksTheTongueOnItsQueryLayer()
        {
            PlaceRock(Water+Vector3.forward*5,new Vector3(2,2,1),mesh:true);
            rock.layer=2;
            rock.AddComponent(Type.GetType("Raid.Nereid.SquidCover, Assembly-CSharp",true));
            rock.GetComponent<MeshCollider>().excludeLayers=Physics.AllLayers;
            Physics.SyncTransforms();
            var target=Water+Vector3.forward*10;
            Assert.That(Physics.Linecast(Water,target),Is.False);
            Assert.That(Scenery.GetMethod("ClearTube",Query).Invoke(null,new object[]{Water,target,.21f}),Is.False);
        }
    }
}

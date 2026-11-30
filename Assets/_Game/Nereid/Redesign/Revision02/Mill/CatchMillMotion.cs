using System;
using UnityEngine;
using Raid.Factory;

namespace Raid.Nereid
{
    /// <summary>The press drive and this return belt both read the age of the same network batch.</summary>
    public sealed class CatchMillMotion : MonoBehaviour
    {
        [Serializable] public struct Track
        {
            public Transform tensionDrum;
            public Transform[] cleats;
        }

        public FactoryVisuals factory;
        public Track[] tracks = Array.Empty<Track>();
        public Transform[] driveFans = Array.Empty<Transform>();
        public Transform[] drawRolls = Array.Empty<Transform>();
        public Transform[] flywheels = Array.Empty<Transform>();
        [Min(.1f)] public float beltSpeed = 1.95f;
        [Min(.1f)] public float axleSeparation = 2.79f;
        [Min(.01f)] public float drumRadius = .096f;

        void LateUpdate()
        {
            if (factory && factory.IsProcessing) Pose(factory.Elapsed);
        }

        public void Pose(float seconds)
        {
            float arc = Mathf.PI * drumRadius;
            float loop = 2 * (axleSeparation + arc);
            foreach (var track in tracks)
            {
                if (track.tensionDrum)
                    track.tensionDrum.localRotation = Quaternion.AngleAxis(-seconds * beltSpeed / drumRadius * Mathf.Rad2Deg, Vector3.right);
                for (int i = 0; i < track.cleats.Length; i++)
                {
                    var flight = track.cleats[i];
                    if (!flight) continue;
                    float d = Mathf.Repeat(seconds * beltSpeed + loop * i / track.cleats.Length, loop);
                    const float top = -.045f, front = .118f;
                    float y = top, z, pitch = 0;
                    if (d < axleSeparation) z = front - d;
                    else if (d < axleSeparation + arc)
                    {
                        float a = (d - axleSeparation) / drumRadius;
                        y -= drumRadius * (1 - Mathf.Cos(a));
                        z = front - axleSeparation - drumRadius * Mathf.Sin(a);
                        pitch = -a * Mathf.Rad2Deg;
                    }
                    else if (d < 2 * axleSeparation + arc)
                    {
                        z = front - axleSeparation + d - axleSeparation - arc;
                        y -= 2 * drumRadius;
                        pitch = -180;
                    }
                    else
                    {
                        float a = (d - 2 * axleSeparation - arc) / drumRadius;
                        y -= drumRadius * (1 + Mathf.Cos(a));
                        z = front + drumRadius * Mathf.Sin(a);
                        pitch = -180 - a * Mathf.Rad2Deg;
                    }
                    flight.SetLocalPositionAndRotation(new Vector3(0, y, z),Quaternion.AngleAxis(pitch,Vector3.right));
                }
            }
            foreach (var drawRoll in drawRolls)
                if (drawRoll) drawRoll.localRotation = Quaternion.AngleAxis(-seconds * 195, Vector3.right);
            foreach (var wheel in flywheels)
                if (wheel) wheel.localRotation = Quaternion.AngleAxis(seconds * 286, Vector3.forward);
            foreach (var fan in driveFans)
                if (fan) fan.localRotation = Quaternion.AngleAxis(seconds * 490, Vector3.forward);
        }
    }
}

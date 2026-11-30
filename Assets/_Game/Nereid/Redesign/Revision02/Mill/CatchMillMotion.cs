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

        [Min(.05f)] public float runUp=.72f, coastDown=1.2f;
        [Min(0)] public float pressureShoeTravel=.046f;
        public float ShaftSeconds {get;private set;}
        public float Speed {get;private set;}
        readonly float[] bankLoads=new float[2];
        Vector3[] rest;
        bool powered;
        int lastSeed;
        float coastAt, coastSpeed, origin, startSpeed;
        static float Curve(float t) => t*t*(3-2*t);
        static float Integral(float age,float duration)
        {
            float t=Mathf.Clamp01(age/duration);
            return duration*t*t*t*(1-.5f*t)+Mathf.Max(0,age-duration);
        }
        public float BankLoad(int bank) => bankLoads[bank];

        void Awake()
        {
            rest=new Vector3[drawRolls.Length];
            for(int i=0;i<rest.Length;i++)if(drawRolls[i])rest[i]=drawRolls[i].localPosition;
        }

        // The server timestamp fixes run-up and tooth timing even for a late observer.
        // A power cut keeps the inertia of the currently visible axle into the next start.
        internal void Advance()
        {
            bool running=factory && factory.IsProcessing;
            float age=running?factory.Elapsed:0;
            if(running)
            {
                if(!powered || lastSeed!=factory.BatchVisualSeed)
                {
                    origin=ShaftSeconds;startSpeed=Speed;
                    lastSeed=factory.BatchVisualSeed;powered=true;
                }
                float ramp=Mathf.Max(.05f,runUp);
                ShaftSeconds=origin+startSpeed*age+(1-startSpeed)*Integral(age,ramp);
                Speed=Mathf.Lerp(startSpeed,1,Curve(Mathf.Clamp01(age/ramp)));
            }
            else
            {
                if(powered)
                {
                    origin=ShaftSeconds;coastAt=Time.time;coastSpeed=Speed;powered=false;
                }
                float coast=Mathf.Max(.05f,coastDown);
                float elapsed=Mathf.Clamp(Time.time-coastAt,0,coast);
                ShaftSeconds=origin+coastSpeed*(elapsed-Integral(elapsed,coast));
                Speed=coastSpeed*(1-Curve(elapsed/coast));
            }
            for(int bank=0;bank<bankLoads.Length;bank++)bankLoads[bank]=running?factory.CutterLoad(bank,age):0;
        }

        void LateUpdate()
        {
            if(!factory)return;
            if(!factory.workingDrive)
            {
                if(factory.IsProcessing)Pose(factory.Elapsed);
                return;
            }
            if(!powered && Speed<=0 && !wasMoving)return;
            Pose(ShaftSeconds);
            for(int i=0;i<drawRolls.Length && i<bankLoads.Length;i++)
                if(drawRolls[i])drawRolls[i].localPosition=rest[i]+Vector3.up*(pressureShoeTravel*bankLoads[i]);
            wasMoving=powered || Speed>.0001f;
        }
        bool wasMoving;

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

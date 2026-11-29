#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using Raid.Vfx;
using UnityEngine;

namespace Raid
{
    public sealed partial class FishingTrial
    {
        // Availability of the new style parameter is part of this regression; the common V1 driver also compiles without it.
        IEnumerator VfxBudget()
        {
            Vector3 station=ClearCamera(GalleryWater,3.1f);
            host.Motor.Teleport(station-Vector3.up*.6f);host.Motor.LookAtConsole(GalleryWater);
            yield return Pause(.6f);
            Vector3 point=vfxEye.transform.position+vfxEye.transform.forward*2;
            Require(WaterFx.WaterAt(point),"Pressure-test point is outside the water.");
            var method=typeof(WaterFx).GetMethods(BindingFlags.Public|BindingFlags.Static)
                .Single(m=>m.Name=="Emit" && m.GetParameters().Length==9);
            var styleType=method.GetParameters()[8].ParameterType;
            var countField=styleType.GetField("count");
            var priorityField=styleType.GetField("priority");
            int births=0;
            void Observe(WaterFxKind kind,Vector3 where,int count){births+=count;}
            int Request(WaterFxKind kind,int count,bool important)
            {
                var style=Activator.CreateInstance(styleType);
                countField.SetValue(style,count);priorityField.SetValue(style,important);
                births=0;
                method.Invoke(null,new object[]{kind,point,Vector3.up,1f,Vector3.zero,1f,0f,false,style});
                File.AppendAllText(Path.Combine(vfxFolder,"budget.tsv"),
                    $"{Time.frameCount}\t{kind}\t{count}\t{important}\t{births}\n");
                return births;
            }
            File.WriteAllText(Path.Combine(vfxFolder,"budget.tsv"),"gameFrame\tkind\trequested\tpriority\tborn\n");
            WaterFx.Emitted+=Observe;
            try
            {
                int ordinaryBurst=Request(WaterFxKind.BubbleBurst,512,false);
                int nextBurst=Request(WaterFxKind.BubbleBurst,1,false);
                int ordinaryMicro=Request(WaterFxKind.MicroBubbles,512,false);
                int nextWake=Request(WaterFxKind.TailWash,1,false);
                Require(ordinaryBurst>0 && nextBurst==0 && ordinaryMicro>=0 && nextWake==0,"Decorative saturation was not observed.");
                Require(Request(WaterFxKind.BubbleBurst,30,true)==30,"A confirmed contact lost its reserved Air births.");
                Require(Request(WaterFxKind.TailWash,4,true)==4,"A strong stroke lost its reserved water sheets.");
                Require(Request(WaterFxKind.Feedback,2,true)==2,"A landing lost its reserved feedback.");
                yield return null;
                Require(Request(WaterFxKind.BubbleBurst,1,false)==0,"Ordinary births exceeded the saturated family capacity.");
                Require(Request(WaterFxKind.BubbleBurst,8,true)==8,"Priority residents could not use reserved family capacity on the following frame.");
                Check("After decorative pressure, accepted 30 contact bubbles, four directed wakes and two landing births; the next frame accepted eight priority residents in the already saturated BubbleBurst family.");
            }
            finally{WaterFx.Emitted-=Observe;}
        }
    }
}
#endif

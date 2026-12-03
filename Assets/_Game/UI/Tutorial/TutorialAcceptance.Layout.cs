#if UNITY_EDITOR || DEVELOPMENT_BUILD
using UnityEngine;

namespace Raid.UI
{
    internal sealed partial class TutorialAcceptance
    {
        async Awaitable LayoutProof()
        {
            ui.Tutorial.EnableHints(false);
            var camera = diver.GetComponentInChildren<Camera>();
            var config = Resources.Load<TutorialConfig>("TUT-01");
            Check(config && config.hints.Length > 50, "authored tutorial catalogue loaded");
            var display = new TutorialDisplay(ui.hudCanvas, config);
            var directions = new[]{Vector3.right,Vector3.left,Vector3.up,Vector3.down,Vector3.back,Vector3.forward};
            foreach (var size in new[]{new Vector2Int(1152,648),new Vector2Int(960,720),new Vector2Int(1600,720)})
            {
                Screen.SetResolution(size.x,size.y,false);
                await Delay(.5f);
                var actual = new Vector2(Screen.width,Screen.height);
                Log("viewport " + actual);
                Check(Screen.width==size.x && Screen.height==size.y, "requested aspect ratio applied");
                foreach (var d in directions)
                {
                    var hint = new TutorialHint {Id="geometry", Text="Отправляйтесь на рыбалку.", HasPosition=true,
                        Position=camera.transform.TransformPoint(d * 10 + Vector3.forward * .01f)};
                    for (int i=0;i<5;i++) { display.Draw(hint,camera,true); await Awaitable.NextFrameAsync(); }
                    var pixel = RectTransformUtility.WorldToScreenPoint(null,display.ReviewArrow.position);
                    var vp = pixel / actual;
                    Check(vp.x>0 && vp.x<1 && vp.y>0 && vp.y<1,"safe arrow " + d + " at " + vp);
                    if (d==Vector3.left || d==Vector3.right) Check((vp.x-.5f)*d.x>.30f,"horizontal edge");
                    if (d==Vector3.up || d==Vector3.down) Check((vp.y-.5f)*d.y>.30f,"vertical edge");
                    if (d==Vector3.back) Check(Mathf.Abs(vp.x-.5f)>.30f || Mathf.Abs(vp.y-.5f)>.30f,"behind the player");
                    if (d==Vector3.forward) Check(Mathf.Abs(vp.x-.5f)<.03f && vp.y>.51f && vp.y<.64f,"visible target clears the crosshair");
                }
            }
            display.Hide();
            display.Dispose();
            ui.Tutorial.EnableHints(true);
            await Wait(() => ui.Tutorial.VisibleId == "01", 15);
            using var recorder = Unity.Profiling.ProfilerRecorder.StartNew(Unity.Profiling.ProfilerCategory.Scripts,
                "RAID.Tutorial.Update", 256);
            Check(recorder.Valid, "tutorial CPU marker registered");
            for (int i = 0; i < 180; ++i) await Awaitable.NextFrameAsync();
            var costs = recorder.ToArray();
            System.Array.Sort(costs, (a,b) => a.Value.CompareTo(b.Value));
            Check(costs.Length >= 100, "captured stationary gameplay frames");
            Log($"CPU samples {costs.Length}, median {costs[costs.Length/2].Value/1000f:F1} us, p95 {costs[costs.Length*95/100].Value/1000f:F1} us");
        }
    }
}
#endif

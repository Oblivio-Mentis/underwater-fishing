#if UNITY_EDITOR || DEVELOPMENT_BUILD
using UnityEngine;
using UnityEngine.InputSystem;

namespace Raid.UI
{
    internal sealed partial class TutorialAcceptance
    {
        async Awaitable LayoutProof()
        {
            var ordinary = ui.hudCanvas.transform.Find("Обучение");
            ui.Tutorial.enabled = false;
            ordinary.gameObject.SetActive(false);
            float originalScale = ui.Settings.scale;
            int originalWidth = Screen.width, originalHeight = Screen.height;
            var camera = diver.GetComponentInChildren<Camera>();
            var config = Resources.Load<TutorialConfig>("TUT-01");
            Check(config && config.hints.Length > 50, "authored tutorial catalogue loaded");
            var display = new TutorialDisplay(ui.hudCanvas, config);
            var directions = new[]{Vector3.right,Vector3.left,Vector3.up,Vector3.down,Vector3.back,Vector3.forward};
            try
            {
                foreach (var size in new[]{new Vector2Int(1280,720),new Vector2Int(1152,720),new Vector2Int(840,480),new Vector2Int(1680,720)})
                {
                    ui.Settings.scale = size.x<=1152 ? 1.20f : .90f;
                    ui.ApplySettings();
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
                        if (d==Vector3.forward) Check(Mathf.Abs(vp.x-.5f)<.03f && vp.y>.51f && vp.y<.70f,"visible target clears the crosshair");
                    }
                    var wrapped = new TutorialHint {Id="geometry",Text="Удерживайте {primary}, чтобы подтянуть рыбу.\nВыберите гарпун {slot}, когда окажетесь в воде."};
                    while (display.VisibleId!="geometry")
                    {
                        display.Draw(wrapped,camera,true);
                        await Awaitable.NextFrameAsync();
                    }
                    display.Draw(wrapped,camera,true);
                    Canvas.ForceUpdateCanvases();
                    var rect=display.ReviewCaption;
                    Vector3[] corners=new Vector3[4];
                    rect.GetWorldCorners(corners);
                    var upper=RectTransformUtility.WorldToScreenPoint(null,(corners[1]+corners[2])*.5f);
                    var lower=RectTransformUtility.WorldToScreenPoint(null,(corners[0]+corners[3])*.5f);
                    var safe=Screen.safeArea;
                    Check(upper.y<safe.yMax && (safe.yMax-upper.y)/safe.height<.065f &&
                        Mathf.Abs(upper.x-safe.center.x)<2 && lower.y>safe.center.y,"caption is anchored near the top edge of the safe area");
                    var instrument=ui.hud.instruments;
                    var cycle=(RectTransform)instrument.normalFeeding.parent;
                    var crew=(RectTransform)instrument.crewGroup.transform;
                    var cycleGroup=cycle.GetComponent<CanvasGroup>();
                    float cycleBefore=cycleGroup.alpha, crewBefore=instrument.crewGroup.alpha;
                    try
                    {
                        cycleGroup.alpha=instrument.crewGroup.alpha=1;
                        wrapped.Text="Кракена нужно регулярно кормить. Сейчас его потребность — 20 единиц пищи. Справа — пищевая ценность улова с учётом уже отправленной еды.";
                        display.Draw(wrapped,camera,true);
                        Canvas.ForceUpdateCanvases();
                        rect.GetWorldCorners(corners);
                        var captionMin=RectTransformUtility.WorldToScreenPoint(null,corners[0]);
                        var captionMax=RectTransformUtility.WorldToScreenPoint(null,corners[2]);
                        cycle.GetWorldCorners(corners);
                        float cycleLeft=RectTransformUtility.WorldToScreenPoint(null,corners[0]).x;
                        crew.GetWorldCorners(corners);
                        float crewRight=RectTransformUtility.WorldToScreenPoint(null,corners[2]).x;
                        Check(captionMin.x>=crewRight && captionMax.x<=cycleLeft && captionMin.y>safe.center.y,
                            "long feeding explanation clears the reticle, crew cards and feeding instruments");
                    }
                    finally { cycleGroup.alpha=cycleBefore; instrument.crewGroup.alpha=crewBefore; }
                    var controls=new HudHint(DiveInstruments.Mark.Spear,
                        new(HudInputGlyph.Control.Left,"Выстрелить"),new(HudInputGlyph.Control.Right,"Прицелиться"),
                        new(HudInputGlyph.Control.Q,"Выбросить"));
                    ui.hud.prompts.Show(controls,true);
                    Canvas.ForceUpdateCanvases();
                    var slots=ui.hud.instruments.hotbar;
                    var slotsTop=RectTransformUtility.WorldToScreenPoint(null,slots.TransformPoint(new Vector3(slots.rect.center.x,slots.rect.yMax,0)));
                    ui.hud.prompts.Root.GetWorldCorners(corners);
                    var controlsBase=RectTransformUtility.WorldToScreenPoint(null,(corners[0]+corners[3])*.5f);
                    Check(Mathf.Abs(controlsBase.x-slotsTop.x)<2 && controlsBase.y>slotsTop.y &&
                        controlsBase.y-slotsTop.y<safe.height*.035f,"ordinary controls centred immediately above inventory");
                    Photo($"layout-{size.x}x{size.y}");
                }
                await CheckTutorialEmphasis(display,camera,config);
                var fire=ui.Context.Harpoon.FireBinding;
                var old=fire.bindings[0];
                try
                {
                    var replacement=old;
                    replacement.overridePath="<Keyboard>/f9";
                    fire.ApplyBindingOverride(0,replacement);
                    var hint=new TutorialHint {Id="geometry",Text="Удерживайте {primary}."};
                    await Wait(()=>{ display.Draw(hint,camera,true); return display.VisibleId==hint.Id; },4);
                    Check(display.ReviewKey("F9"),"inline glyph reflects a live rebound key");
                    var rows=new HudHint(DiveInstruments.Mark.Spear,
                        new(HudInputGlyph.Control.Left,"Выстрелить",fire),new(HudInputGlyph.Control.Right,"Прицелиться"));
                    display.FilterControlHints(ref rows);
                    Check(rows.first.label==null && rows.second.label!=null,"only duplicate bound action filtered");
                    Photo("layout-rebound-F9");
                }
                finally {fire.ApplyBindingOverride(0,old);}
            }
            finally
            {
                display.Hide();
                display.Dispose();
                ui.Settings.scale=originalScale;
                ui.ApplySettings();
                Screen.SetResolution(originalWidth,originalHeight,false);
                ordinary.gameObject.SetActive(true);
                ui.Tutorial.enabled=true;
            }
            await Wait(() => ui.Tutorial.VisibleId != null, 20);
            using var recorder = Unity.Profiling.ProfilerRecorder.StartNew(Unity.Profiling.ProfilerCategory.Scripts,
                "RAID.Tutorial.Update", 256);
            Check(recorder.Valid, "tutorial CPU marker registered");
            for (int i = 0; i < 180; ++i) await Awaitable.NextFrameAsync();
            var costs = recorder.ToArray();
            System.Array.Sort(costs, (a,b) => a.Value.CompareTo(b.Value));
            Check(costs.Length >= 100, "captured stationary gameplay frames");
            Log($"CPU samples {costs.Length}, median {costs[costs.Length/2].Value/1000f:F1} us, p95 {costs[costs.Length*95/100].Value/1000f:F1} us");
        }

        async Awaitable CheckTutorialEmphasis(TutorialDisplay display,Camera camera,TutorialConfig config)
        {
            // Use one visible layout target for each id: this tests the overlay geometry
            // independently of the campaign receipts covered in the gameplay walk.
            var field=ui.hud.instruments.hotbar;
            var hint=new TutorialHint { Text="Проверка расположения.",Target=field,HasTarget=true,Canvas=ui.hudCanvas };
            foreach (var id in new[]{"H01","H02","H.Stock","H.Kraken","H.Window","tour.feed","tour.stock"})
            {
                hint.Id=id;
                await Wait(()=>{display.Draw(hint,camera,true);return display.VisibleId==id;},4);
                Canvas.ForceUpdateCanvases();
                var shade=display.ReviewFocus.canvasRenderer.GetMesh();
                bool present=shade && shade.vertexCount>0;
                bool expected=id.StartsWith("H",System.StringComparison.Ordinal);
                Check(present==expected,id+" has the intended HUD spotlight state");
                if (present)
                {
                    var ink=shade.colors32;
                    Check(ink[0].a==0 && ink[4].a>=85 && ink[4].a<=120,"clear aperture and moderate outer dimming");
                }
            }

            hint.Id="geometry";
            float narrow=0,wide=0;
            byte dim=0,bright=0;
            var chevron=display.ReviewArrow.GetComponent<TutorialChevron>();
            await Wait(()=>
            {
                display.Draw(hint,camera,false);
                if (display.VisibleId!=hint.Id) return false;
                float scale=display.ReviewArrow.localScale.x;
                bool low=scale<1-config.arrowScalePulse*.8f;
                bool high=scale>1+config.arrowScalePulse*.8f;
                if (!low && !high) return false;
                Canvas.ForceUpdateCanvases();
                var mesh=chevron.canvasRenderer.GetMesh();
                if (!mesh || mesh.vertexCount<48) return false;
                var vertices=mesh.vertices;
                float featherWidth=vertices[0].y-vertices[1].y;
                byte luminosity=mesh.colors32[24].a;
                if (low) {narrow=featherWidth; dim=luminosity;}
                if (high) {wide=featherWidth; bright=luminosity;}
                return narrow>0 && wide>0;
            },config.pulseSeconds*4+2);
            Check(wide>narrow*2 && bright>dim*2,"actual halo width and brightness pulse independently of arrow transform");
            display.Draw(hint,camera,true);
            Check(Mathf.Approximately(display.ReviewArrow.localScale.x,1),"reduced motion retains the enlarged static chevron");
        }
    }
}
#endif

using UnityEngine;
using Raid.Nereid;

namespace Raid.UI
{
    public sealed partial class TutorialDirector
    {
        enum PipePage { Receipt, View, Queue }
        Factory.FactoryVisuals factory;
        NereidPipeRoute lessonRoute;
        DiverMotor turnedDiver;
        Quaternion startHeading;
        PipePage pipePage;
        float turnAge, visiblePipeSeconds, routeFraction=-1, dismissedReceiptAt=float.NegativeInfinity;
        bool startedTurn, manualLook;
        readonly RaycastHit[] pipeObstacles=new RaycastHit[24];

        // Sight is tested on the authored transport spline itself. Its transparent
        // wall and the glazed observation deck can both be between the lens and fish.
        bool ClearPipeSight(NereidPipeRoute route,Vector3 point)
        {
            if (!eye) return false;
            Vector3 line=point-eye.transform.position;
            float distance=line.magnitude;
            if (distance<.25f || distance>45f) return false;
            int count=Physics.RaycastNonAlloc(eye.transform.position,line/distance,pipeObstacles,distance,
                Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
            if (count==pipeObstacles.Length) return false;
            var glass=NereidDeckNavigation.Active ? NereidDeckNavigation.Active.reservoirGlass : null;
            for (int i=0;i<count;i++)
            {
                var hit=pipeObstacles[i];
                if (hit.distance>distance-route.radius || hit.collider==glass || hit.transform.IsChildOf(Player.transform) ||
                    hit.transform.IsChildOf(route.transform)) continue;
                return false;
            }
            return true;
        }

        bool FindPipePoint(NereidPipeRoute route,out Vector3 point)
        {
            if (routeFraction>=0)
            {
                point=route.WorldPoint(routeFraction);
                if (ClearPipeSight(route,point)) return true;
            }
            // Prefer a broad middle segment. If a column or deck blocks it, try
            // progressively nearer the real inlet and outlet from this diver's position.
            const int segments=20;
            for (int i=0;i<segments;i++)
            {
                int offset=(i+1)/2*(i%2==0?1:-1);
                float part=(segments/2+offset+.5f)/segments;
                point=route.WorldPoint(part);
                if (!ClearPipeSight(route,point)) continue;
                routeFraction=part;
                return true;
            }
            point=route.WorldPoint(.5f);
            routeFraction=-1;
            return false;
        }

        bool NearLessonRoute(NereidPipeRoute route)
        {
            for (int i=0;i<=12;i++)
                if ((route.WorldPoint(i/12f)-eye.transform.position).sqrMagnitude<36f) return true;
            return false;
        }

        bool PipeAlert => Ctx.Threats && Ctx.Threats.DefenseActive ||
            World.View.gamePhase==GameCyclePhase.Feeding && !World.View.feedingStarted;

        TutorialHint ProcessingLesson()
        {
            if (!ReceivedHud || !World.View.r2Tutorial || !ClearCabin || PipeAlert || !eye) return default;
            bool process=Done("practice.process") && !Done("tour.pipe");
            bool feed=!process && World.View.tutorialFed && !Done("tour.feedpipe");
            if (!process && !feed) return default;
            var kind=process?ShipConsoleKind.Process:ShipConsoleKind.Feed;
            var face=StationFace(kind);
            var station=face ? face.GetComponentInParent<ShipConsole>() : null;
            // A reconnect may lack the TargetRpc timestamp. The durable receipt still
            // leads back to the equipment. A teammate's transaction never turns an
            // unoccupied diver elsewhere in the vessel or at sea.
            if (!factory) factory=FindFirstObjectByType<Factory.FactoryVisuals>();
            var route=factory ? process ? factory.processRoute : factory.feedRoute : null;
            if (!route || !route.IsConnected || route.gameObject.scene!=Player.gameObject.scene) return default;
            bool following=lessonRoute==route && pipePage!=PipePage.Receipt && NearLessonRoute(route);
            if (!following && (!station || !station.InRange(Player)))
                return AtStation(process?"pipe.process.approach":"pipe.feed.approach",
                    process?"Подойдите к переработчику, чтобы осмотреть трубу.":"Подойдите к кнопке кормления, чтобы осмотреть трубу Кракена.",kind);
            if (lessonRoute!=route)
            {
                ResetPipeCamera();
                lessonRoute=route;
            }
            string ack=process?"pipe.process.sent":"pipe.feed.sent";
            string view=process?"pipe.process.view":"pipe.feed.view";
            if (pipePage==PipePage.Receipt)
            {
                float sentAt=process?World.FirstProcessingSentAt:World.FirstFeedingSentAt;
                bool ownFeed=World.FirstFeedingSentAt>0 || Done("practice.feed");
                // All participants get readable context, including a returning player.
                float seconds=sentAt>0 && Time.unscaledTime-sentAt<5 ? 2.5f : 3.3f;
                if (VisibleSeconds(ack)<seconds)
                    return Note(ack,process?"Рыба отправлена на переработку.":
                        ownFeed?"Рыба отправлена Кракену.":"Экипаж отправил рыбу Кракену.");
                pipePage=PipePage.View;
            }
            if (pipePage==PipePage.View)
            {
                if (!FindPipePoint(route,out var point))
                    return Point(process?"pipe.process.find":"pipe.feed.find","Осмотрите трубу со стороны прохода.",point);
                string text=process?"Переработка одной рыбы занимает {seconds} с.":"По этой трубе рыба поступает к Кракену.";
                if (visiblePipeSeconds<config.pipeHoldSeconds || VisibleSeconds(view)<4.2f)
                    return Point(view,text,point);
                if (feed)
                {
                    Complete("tour.feedpipe");
                    return Point(view,text,point);
                }
                pipePage=PipePage.Queue;
            }
            return Note("tour.pipe","Остальные рыбы ждут своей очереди в резервуаре.",true,1.8f);
        }

        void UpdatePipeCamera(TutorialHint hint)
        {
            // Only a newly confirmed transaction addressed to this player can dismiss
            // the distribution screen. The ordinary close path remembers the monitor
            // until the player looks away, so it cannot reopen during the turn.
            if (ReceivedHud && World.View.r2Tutorial && ui.Page==UiPage.Terminal &&
                Ctx.SelectedConsole && Ctx.SelectedConsole.kind==ShipConsoleKind.Reservoir &&
                !InterruptedHudTour && !PipeAlert && !ui.HasDialog && !ui.CheatsOpen)
            {
                float receipt=Mathf.Max(World.FirstProcessingSentAt,World.FirstFeedingSentAt);
                if (receipt>dismissedReceiptAt && Time.unscaledTime-receipt<2f)
                {
                    dismissedReceiptAt=receipt;
                    ui.ClosePanel();
                    nextPoll=0;
                }
            }
            if (hint.Id is not ("pipe.process.view" or "pipe.feed.view") || !hint.HasPosition ||
                !eye || !lessonRoute || !lessonRoute.isActiveAndEnabled || !ClearCabin || PipeAlert || !Player.IsOwner)
            {
                ReleasePipeLook();
                return;
            }
            Vector3 direction=hint.Position-eye.transform.position;
            if (direction.sqrMagnitude<.01f) { ReleasePipeLook(); return; }
            if (!startedTurn)
            {
                turnedDiver=Player;
                startHeading=Player.ViewHeading;
                turnAge=visiblePipeSeconds=0;
                manualLook=false;
                startedTurn=true;
                Player.TutorialControlsLook=true;
            }
            if (!Player.TutorialControlsLook) manualLook=true;
            turnAge+=Time.unscaledDeltaTime;
            float turnSeconds=config.pipeTurnSeconds*(ui.Settings.reduceInterfaceMotion ? 1.25f : 1f);
            if (!manualLook)
            {
                Player.TutorialControlsLook=true;
                float f=Mathf.SmoothStep(0,1,Mathf.Clamp01(turnAge/turnSeconds));
                var facing=Quaternion.Slerp(startHeading,Quaternion.LookRotation(direction),f);
                Player.LookAtConsole(eye.transform.position+facing*Vector3.forward);
            }
            if (turnAge>=turnSeconds && Vector3.Angle(eye.transform.forward,direction)<18)
                visiblePipeSeconds+=Time.unscaledDeltaTime;
            if (visiblePipeSeconds>=config.pipeHoldSeconds)
            {
                Player.TutorialControlsLook=false;
                manualLook=true;
            }
        }

        void ReleasePipeLook()
        {
            if (turnedDiver) turnedDiver.TutorialControlsLook=false;
            turnedDiver=null;
            startedTurn=false;
            turnAge=visiblePipeSeconds=0;
        }

        void ResetPipeCamera()
        {
            ReleasePipeLook();
            pipePage=PipePage.Receipt;
            routeFraction=-1;
            lessonRoute=null;
        }

        void OnDisable() => ResetPipeCamera();
    }
}

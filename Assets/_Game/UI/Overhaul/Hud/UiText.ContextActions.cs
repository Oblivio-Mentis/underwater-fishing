using System.Linq;
using UnityEngine;
using Key = Raid.UI.HudInputGlyph.Control;
using Mark = Raid.UI.DiveInstruments.Mark;

namespace Raid.UI
{
    // All prompts are built from the same authoritative targets and interaction gates as the input handlers.
    public static partial class UiText
    {
        internal static HudHint ContextAction(UiContext c)
        {
            var player=c.Player;var world=c.World;var tool=c.Harpoon;var ui=UiRoot.Instance;
            if(!player || !world || !tool)return default;
            if(player.IsDead)
            {
                var watch=c.Players.Any(member=>member && member!=player && !member.IsHelpless)
                    ?new HudBinding(Key.Right,"Следующий водолаз"):default;
                return new(Mark.Helmet,player.CanRespawn?new(Key.E,"Вернуться на борт"):watch,player.CanRespawn?watch:default);
            }
            if(player.IsHelpless || player.RaidGripVisual!=0)return default;
            if(world.LookAtOwnParcel(player,out int parcel))return new HudHint(Mark.Glove,new(Key.E,"Забрать выданный предмет")).At(world.ParcelAnchor(parcel));
            if(world.AimingAtVendingMachine && c.Interaction!=UiInteraction.DroppedItem)
            {
                var vendor=world.AimedVendor;
                if(!vendor || !vendor.PromptAnchor || vendor.PromptAction==VendorAction.Idle)return default;
                return new HudHint(Mark.Wrench,vendor.PromptAction==VendorAction.Ready ? new(Key.Left,"Получить") : default,
                    note:vendor.PromptReason).At(vendor.PromptAnchor);
            }
            var displayGun=tool.AimedDisplayHarpoon(player.GetComponentInChildren<Camera>());
            if(displayGun)return new HudHint(Mark.Spear,new(Key.Left,"????? ???? ??????")).At(displayGun);
            if(c.Interaction==UiInteraction.Rescue && c.RescueTarget!=null)
            {
                if(!c.Rescue || !c.RescueVisible)return default;
                float progress=c.Rescue.DisplayProgress;
                return new HudHint(Mark.Glove,new(Key.F,"Удерживайте для спасения")){progress=c.Rescue.DisplayTargetOwnerId==c.RescueTarget.OwnerId?progress:0}.BoundTo(c.Rescue.RescueBinding).At(c.RescueTarget.transform,Vector3.up*.45f);
            }
            if(world.HasGoshaBall(player) && world.Gosha.Mode is GoshaMode.Chasing or GoshaMode.Pouncing)
                return new(Mark.Ball,new(Key.Q,"Выложить мяч"),note:"Гоша бежит за вами");
            if(world.GoshaBallInHands(player))
                return new(Mark.Ball,new(ui!=null && ui.WindingBall?Key.LiftLeft:Key.Left,ui!=null && ui.WindingBall?"Отпустите для броска":"Удерживайте для замаха"),new(Key.Q,"Выложить мяч"));
            if(world.IsHoldingGosha(player))return new(Mark.Glove,new(Key.E,"Опустить Гошу"));
            if(tool.IsPulled)
                return new HudHint(Mark.Spear,new(Key.R,"Отцепиться от троса"),note:UiText.HudTetherActor(tool.TetherOwner,true)){caution=true};
            if(tool.HasBallLine)return new(Mark.Ball,new(Key.Left,"Подтянуть мяч"),new(Key.R,"Отцепить мяч"));
            if(tool.TetherActive && tool.HookedFish==null)
            {
                var other=tool.TetherTarget;
                string distance=other?UiText.HudTetherDistance(Vector3.Distance(player.transform.position,other.transform.position),tool.TetherMaxRange):null;
                return new(Mark.Spear,new(Key.Left,"Подтянуть напарника"),new(Key.R,"Отпустить трос"),note:distance);
            }
            var rig=tool.CarriedInvention;
            if(rig!=null)
            {
                var stow=tool.CanStowCarriedInvention(rig,out _)?new HudBinding(Key.R,"Убрать в карман"):default;
                string label=TechCatalog.Find(rig.kind)?.title ?? "Корзина улова";
                var place=rig.operatorId!=player.OwnerId?default:rig.kind=="charge"
                    ?new HudBinding(Key.Left,"Бросить")
                    :new HudBinding(Key.Left,world.PlacementHint??"Установить");
                return new(Mark.Wrench,place,stow,new(Key.Q,"Отпустить"),note:label){caution=world.PlacementHint!=null};
            }
            var assist=tool.AssistTarget;
            var owner=assist?assist.GetComponent<HarpoonTool>():tool;
            var hooked=owner?owner.HookedFish:null;
            if(owner && owner.TryHookedDefense(out var predator))
            {
                if(assist)return new HudHint(Mark.Glove,new(tool.ActiveSlot==1?Key.Left:Key.E,"Стабилизировать напарника"))
                    .BoundTo(tool.ActiveSlot==1?tool.FireBinding:tool.AssistBinding).At(assist.transform,Vector3.up*.45f);
                return new(Mark.Spear,new(Key.Left,"Подтягивать"),new(Key.R,"Освободить трос"));
            }
            if(hooked && hooked.Mode>=FishMode.Hooked && hooked.Mode<=FishMode.Tired)
            {
                if(assist)return new HudHint(Mark.Glove,new(tool.ActiveSlot==1?Key.Left:Key.E,"Стабилизировать напарника"))
                    .BoundTo(tool.ActiveSlot==1?tool.FireBinding:tool.AssistBinding).At(assist.transform,Vector3.up*.45f);
                if(hooked.SoloTow || hooked.RequiresPartner && hooked.HookCount<2)
                    return new(Mark.Spear,new(Key.R,"Освободить трос"),note:"Нужен второй гарпун");
                if(hooked.RequiresPartner)
                    return new HudHint(Mark.Spear,new(Key.Left,"Тянуть вместе"),new(Key.R,"Освободить трос"),
                        note:tool.LineTension>=LineTensionArc.Danger?"Ослабьте свой трос":hooked.Surging?"Рывок рыбы":"Снаружи — сопротивление, внутри — силы рыбы")
                        {caution=tool.LineTension>=LineTensionArc.Danger};
                return new(Mark.Spear,new(Key.Left,"Подтягивать"),new(Key.R,"Освободить трос"));
            }
            if(ui && ui.AimedCargoDispatch)return Dispatch(c).At(ui.CargoButton.transform).WithCargoHold();
            var kind=tool.SelectedItem(out _);
            if(c.View!=null && c.Tuning && CargoDispatch.CanLoad(world,player))
            {
                if(kind==DroppedKind.Salvage)return Load(c,1,true).AtPoint(world.CargoLoadingPosition,-1);
                if(tool.FishLoadTarget(out var fish,out _))return Load(c,fish.cargoSize,false).AtPoint(world.CargoLoadingPosition,-1).WithCargoHold();
                if(kind!=DroppedKind.None)return new HudHint(Mark.Crate,note:"Этот предмет нельзя поместить в клеть"){caution=true}.AtPoint(world.CargoLoadingPosition,-1);
            }
            if(ui && ui.AimedPad!=null)
            {
                var pad=ui.AimedPad;
                if(pad.CanRequest)return new HudHint(Mark.Submarine,new(Key.Left,pad.Sea?"Затопить шлюз":"Осушить шлюз")).At(pad.transform);
                return new HudHint(Mark.Submarine,note:world.Airlock.Caption){caution=true}.At(pad.transform);
            }
            if(c.Interaction==UiInteraction.DroppedItem && tool.CanPickUp(c.AimedDrop))
            {
                var item=c.AimedDrop;
                return (item.kind==DroppedKind.Harpoon && tool.OwnsHarpoon?new HudHint(Mark.Spear,new(Key.E,"Обменять гарпун")):
                    new HudHint(Icon(item.kind),new(Key.E,"Поднять"))).At(world.DropAnchor(item.id));
            }
            if(world.AimedInvention is TechRig outlet && RaidWorld.HasCatchOutlet(outlet) &&
               outlet.contents.Count>0 && !UiInputGate.PointerReserved)return InstalledEquipment(c,outlet).At(world.RigAnchor(outlet.serial));
            var stack=tool.InventionInSlot(tool.ActiveSlot);
            if(stack.count>0 && tool.CanDrawPocketInvention && (!UiInputGate.PointerReserved || tool.WindingCharge))
            {
                string note=(TechCatalog.Find(stack.kind)?.title ?? stack.kind)+"  ×"+stack.count;
                if(stack.kind=="charge")
                    return new(Mark.Wrench,new(tool.WindingCharge?Key.LiftLeft:Key.Left,
                        tool.WindingCharge?"Отпустите для броска":"Бросить · удерживайте для замаха"),new(Key.Q,"Выложить 1 шт."),note:note);
                bool available=world.PlacementHint==null;
                return new(Mark.Wrench,new(available?Key.Left:Key.None,world.PlacementHint??"Установить"),new(Key.Q,"Выложить 1 шт."),note:note){caution=!available};
            }
            if(world.AimedInvention!=null && !UiInputGate.PointerReserved)return InstalledEquipment(c,world.AimedInvention).At(world.RigAnchor(world.AimedInvention.serial));
            if(ui.PhysicalStation)
            {
                var station=ui.PhysicalStation;
                if(station.IsMonitor || ui.CommandPending || world.TravelRemaining>0)return default;
                var face=station.dispatchButton && station.dispatchButton.palmContact ? station.dispatchButton.palmContact :
                    station.screenAnchor ? station.screenAnchor : station.transform;
                return Station(c,station).At(face);
            }
            switch(c.Interaction)
            {
                case UiInteraction.PetGosha:return new HudHint(Mark.Glove,new(Key.E,"Взять и погладить Гошу")).At(world.PetPromptAnchor(false));
                case UiInteraction.PickUpBall:return new HudHint(Mark.Ball,new(Key.E,"Поднять мяч")).At(world.PetPromptAnchor(true));
                case UiInteraction.Loot when !tool.HandsFull:
                    return new HudHint(Mark.Crate,new(Key.E,"Взять обеими руками")).At(c.AimedLoot.transform,c.LootContact);
                case UiInteraction.Assist:
                    return new HudHint(Mark.Glove,new(tool.ActiveSlot==1?Key.Left:Key.E,"Удерживать напарника")).BoundTo(tool.ActiveSlot==1?tool.FireBinding:tool.AssistBinding).At(c.AssistTarget.transform,Vector3.up*.45f);
                case UiInteraction.Cargo:
                    return new HudHint(Mark.Crate,new(Key.E,c.HasCargo && c.View?.hoistPhase==HoistPhase.Loading?"Загрузить и открыть клеть":"Осмотреть клеть")).AtPoint(world.CargoLoadingPosition,-2);
                case UiInteraction.Terminal:
                    return ShipConsole.Stations.Count==0 ? Station(c,null).AtPoint(world.tuning.terminalPosition,-3) : default;
                case UiInteraction.Fish when c.AimedFish && !tool.HandsFull:
                    var fish=c.AimedFish;
                    if(!tool.OwnsHarpoon)break;
                    if(!tool.HarpoonInHands)return new HudHint(Mark.Spear,new(Key.One,"Взять гарпун")).BoundTo(tool.FirstSlotBinding).At(fish.transform,c.FishContact);
                    if(fish.Mode==FishMode.Roam)
                    {
                        if(!fish.RequiresPartner && !tool.CanStowCatch(fish))return new HudHint(Mark.Crate,note:"В инвентаре нет места для рыбы"){caution=true}.At(fish.transform,c.FishContact);
                        return new HudHint(Mark.Spear,new(Key.Left,"Зацепить рыбу"),new(Key.Right,"Прицелиться")).BoundTo(tool.FireBinding).At(fish.transform,c.FishContact);
                    }
                    if(fish.RequiresPartner && fish.Mode>=FishMode.Hooked && fish.Mode<=FishMode.Tired)
                        return new HudHint(Mark.Spear,new(Key.Left,"Поставить второй гарпун")).BoundTo(tool.FireBinding).At(fish.transform,c.FishContact);
                    return new HudHint(Mark.Spear,note:"Рыба уже зацеплена").At(fish.transform,c.FishContact);
            }
            if(tool.HandsFull || kind==DroppedKind.Catch)
                return new(Icon(kind),new(Key.Q,"Выбросить"),note:tool.CarriedSalvage!=null?tool.CarriedSalvage.DisplayName:ReelReadout.Species(tool.HoldingHeavyCatch?tool.CarriedFish?.SpeciesId:tool.CatchSpeciesInSlot(tool.ActiveSlot)));
            var chamber=Nereid.NereidAirlock.Active;
            if(chamber && chamber.Contains(player.transform.position))
            {
                var state=world.Airlock;
                string caption=state.Busy?state.Caption+" · "+Mathf.RoundToInt(state.Water*100)+"%":
                    state.Phase==AirlockPhase.InnerOpen?"Выход в море · кнопка у внешней двери":"Вход на борт · кнопка у внутренней двери";
                return new(Mark.Submarine,note:caption);
            }
            bool raidNearby=c.DefendingReservoir && (c.Threats.WavePosition-player.transform.position).sqrMagnitude<15*15;
            if(raidNearby || !player.IsInside && HudWarnings.AttackNearby(c))
            {
                if(tool.HarpoonInHands)return new(Mark.Jaw,new(Key.Left,"Выстрелить в хищника"),new(Key.Right,"Прицелиться"));
                if(tool.OwnsHarpoon)return new(Mark.Spear,new(Key.One,"Взять гарпун"));
            }
            if(tool.HarpoonInHands)return new HudHint(Mark.Spear,new(Key.Left,"Выстрелить"),new(Key.Right,"Прицелиться"),kind==DroppedKind.Harpoon?new(Key.Q,"Выбросить"):default){idle=true};
            string orders=world.GoshaTrainingHint(player);
            if(!string.IsNullOrEmpty(orders))return Training(world,orders);
            return default;
        }

        static HudHint InstalledEquipment(UiContext c,TechRig rig)
        {
            var primary=rig.kind switch
            {
                "trap"=>new HudBinding(Key.Y,"Переключить ловушку"),
                "cage"=>c.Player.IsTrapped?new(Key.U,"Аварийный выход"):new(Key.Y,"Закрыть / открыть клеть"),
                "net"=>rig.mode=="netting"?new(Key.U,"Стянуть невод"):new(Key.Y,"Взять кромку"),
                "oxygen"=>new(Key.Y,"Подключить кислород"),
                "lure"=>new(Key.Y,"Подать сигнал"),
                "bubbles"=>new(Key.Y,"Переключить питание"),
                "farm"=>new(Key.Y,"Заселить / собрать"),
                "winch"=>new(Key.Y,"Управлять лебёдкой"),
                "robot"=>new(Key.Y,"Передать груз"),
                "mail"=>new(Key.Y,"Загрузить / отправить"),
                "magnet"=>new(Key.Y,"Переключить магнит"),
                _=>default
            };
            var unload=rig.contents.Count>0?new HudBinding(Key.I,"Разгрузить"):default;
            if(RaidWorld.HasCatchOutlet(rig) && rig.contents.Count>0)
            {
                unload=primary;
                primary=new HudBinding(Key.Left,"Забрать одну рыбу");
            }
            var move=rig.health<.99f?new HudBinding(Key.O,"Ремонт"):
                c.Harpoon.CanDrawPocketInvention && c.View.CanPackInvention(rig,c.Player.OwnerId,out _)
                    ?new HudBinding(Key.R,"Забрать в карман"):new HudBinding(Key.T,"Перенести");
            return new(Mark.Wrench,primary,unload,move);
        }

        static Mark Icon(DroppedKind kind)=>kind switch {DroppedKind.Harpoon=>Mark.Spear,DroppedKind.Ball=>Mark.Ball,DroppedKind.Catch=>Mark.Lantern,DroppedKind.Invention=>Mark.Wrench,_=>Mark.Crate};
        static HudHint Training(RaidWorld world,string orders)
        {
            if(world.Gosha.Mode is GoshaMode.Coming or GoshaMode.Fishing or GoshaMode.BringingFish or GoshaMode.GoingHome)
                return new(Mark.Glove,new(Key.H,"Закончить работу"),note:orders);
            var hint=new HudHint(Mark.Glove){idle=true};
            var team=world.View;
            void Add(bool unlocked,Key key,string action)
            {
                if(!unlocked)return;
                var row=new HudBinding(key,action);
                if(hint.first.label==null)hint.first=row;
                else if(hint.second.label==null)hint.second=row;
                else hint.third=row;
            }
            Add(true,Key.G,"Позвать Гошу");
            Add(team!=null && team.TeamRank(SkillLine.GoshaAutonomy)>0,Key.H,(team?.TeamRank(SkillLine.GoshaAutonomy)??0)>=5?"Гоша, на промысел":"Гоша, принеси рыбку");
            Add(true,Key.J,"Сопровождать");
            return hint;
        }
        static HudHint Load(UiContext c,int size,bool salvage)
        {
            var v=c.View;
            if(v.hoistPhase!=HoistPhase.Loading || v.CargoUsed+size>v.Capacity(c.Tuning))
                return new HudHint(Mark.Crate,note:v.hoistPhase!=HoistPhase.Loading?"Клеть в пути":"В клети не хватает места"){caution=true};
            return new(Mark.Crate,new(Key.Left,salvage?"Положить в клеть":"Положить · удерживать для всего улова"));
        }
        internal static HudHint MonitorActions(ShipConsole station)
        {
            if(!station)return default;
            return station.kind switch
            {
                ShipConsoleKind.SkillTree=>new HudHint(Mark.Wrench,new(Key.Left,"Выбрать навык"),new(Key.Right,"Купить доступный навык"),new(Key.Wheel,"Масштаб дерева")){idle=true},
                ShipConsoleKind.Reservoir=>new HudHint(Mark.Lantern,new(Key.Left,"Выбрать назначение"),new(Key.Wheel,"Прокрутить список")){idle=true},
                _=>new HudHint(Mark.Bathymetry,new(Key.Left,"Выбрать на экране")){idle=true}
            };
        }
        static HudHint Dispatch(UiContext c,bool hold=true)
        {
            var v=c.View;
            if(v==null||c.Tuning==null)return default;
            if(v.hoistPhase!=HoistPhase.Loading)return new(Mark.Crate,note:UiText.Phase(v.hoistPhase));
            if(v.CargoUsed==0)return new(Mark.Crate,note:"Клеть пуста");
            if(v.HoistFishCount(c.Tuning)==0 && !v.HasHoistSalvage)
                return new HudHint(Mark.Crate,note:"Резервуар полон"){caution=true};
            return new(Mark.Crate,new(Key.Left,hold?"Удерживать · отправить улов":"Отправить улов"));
        }
        static HudHint Station(UiContext c,ShipConsole console)
        {
            if(!console)return new(Mark.Submarine,new(Key.E,"Открыть терминал"));
            if(console.kind==ShipConsoleKind.CargoControl)return Dispatch(c,false);
            if(console.kind==ShipConsoleKind.Sleep)
                return c.View?.gamePhase==GameCyclePhase.Night
                    ? new(Mark.Submarine,new(Key.Left,"Пойти спать"))
                    : new(Mark.Submarine,note:"Экипаж отдыхает ночью");
            if(console.IsMonitor)return new(Mark.Submarine,new(Key.Left,"Выбрать на экране"),note:console.Caption);
            bool feed=console.kind==ShipConsoleKind.Feed;
            if(!feed && console.kind!=ShipConsoleKind.Process)return new(Mark.Wrench,new(Key.Left,console.Caption));
            var route=c.World.FishRoute;
            var icon=feed?Mark.Jaw:Mark.Wrench;
            if(feed && c.View?.gamePhase!=GameCyclePhase.Feeding && !route.active)
                return new(icon,note:"Кормление доступно, когда Кракен голоден");
            if(route.active)return route.feeding!=feed||route.stopping
                ?new(icon,note:route.stopping?"Клапан закрывается":"Работает другая линия")
                :new(icon,new(Key.Left,"Остановить подачу"));
            var dest=feed?CatchDestination.Feed:CatchDestination.Process;
            if(c.View!=null)
                foreach(var fish in c.View.tank)
                    if(FishRouteQuote.IsDraft(fish,dest))return new(icon,new(Key.Left,feed?"Отправить на кормление":"Начать переработку"));
            return new(icon,note:"Назначьте рыбу на экране аквариума");
        }
        internal static void Warning(HudWarnings.Signal s,UiContext c,float air,out string name,out string advice,out Mark mark,out bool critical)
        {
            var p=c.Player;
            (name,advice,mark,critical)=s switch
            {
                HudWarnings.Signal.Dead=>(p.Spectating?"Наблюдение · "+UiText.HudPlayerName(p.Spectating):p.IsConsumed?"Вас проглотил левиафан":"Водолаз погиб",
                    !p.IsConsumed && !p.CanRespawn && c.Players.Exists(other=>other && other!=p && !other.IsHelpless)?"Напарник может вас спасти":"",Mark.Helmet,false),
                HudWarnings.Signal.Trap when p.RemoraOnFace && p.CanBreakRaidGrip=>("Присоска закрыла обзор","Удерживайте F, чтобы сорвать её с маски",Mark.Glove,true),
                HudWarnings.Signal.Trap when p.RemoraOnFace=>("Присоска закрыла обзор","Напарнику нужно подцепить её гарпуном и смотать трос",Mark.Glove,true),
                HudWarnings.Signal.Trap when p.ThiefHolding=>("Вор тащит вас","Выберите рыбу и выбросьте её на Q",Mark.Glove,true),
                HudWarnings.Signal.Trap when p.HunterHolding=>("Охотник тащит вас в лабораторию",
                    p.CanBreakRaidGrip?"Удерживайте F, чтобы вырваться":"Напарник может освободить вас",Mark.Glove,true),
                HudWarnings.Signal.Trap when p.CanBreakRaidGrip=>("Хищник держит вас","Удерживайте F, чтобы вырваться",Mark.Glove,true),
                HudWarnings.Signal.Trap when p.RaidGripVisual!=0=>("Хищник тащит вас","Напарник может освободить вас",Mark.Glove,true),
                HudWarnings.Signal.Trap=>("Костюм зажат","Напарник может разжать створки",Mark.Glove,true),
                HudWarnings.Signal.Down=>("Нужна помощь","Дождитесь напарника",Mark.Helmet,true),
                HudWarnings.Signal.Hypoxia=>("Гипоксия","Доберитесь до сухого отсека"+(p.AirReserveSpent&&p.AirReserveCooldown>0?" · резерв через "+p.AirReserveCooldown+" с":""),Mark.Bottle,true),
                HudWarnings.Signal.Impact=>("Получен удар","Уходите в укрытие",Mark.Shield,true),
                HudWarnings.Signal.Attack=>("Хищник атакует рядом","Смените направление",Mark.Jaw,true),
                HudWarnings.Signal.Reserve=>("Аварийный воздух",Mathf.CeilToInt(p.AirReserveRemaining)+" с до истощения резерва",Mark.Bottle,false),
                HudWarnings.Signal.CriticalAir=>("Кислород · "+Mathf.CeilToInt(air*100)+"%","Срочно вернитесь в шлюз",Mark.Bottle,true),
                HudWarnings.Signal.Oxygen=>("Мало воздуха · "+Mathf.CeilToInt(air*100)+"%","Возвращайтесь к шлюзу",Mark.Bottle,false),
                HudWarnings.Signal.CriticalPressure=>("Опасное давление","Поднимитесь выше",Mark.Shield,true),
                HudWarnings.Signal.Pressure=>("Давление растёт","Уменьшите глубину",Mark.Shield,false),
                _=>c.Threats && c.Threats.DefenseActive
                    ?c.Threats.Defense.phase switch
                    {
                        DefensePhase.Encirclement=>("Стая приближается","Следите за прожекторами",Mark.Shield,true),
                        DefensePhase.Resolution when c.Threats.Defense.breached=>
                            ("Щит разрушен","Перехватите воров с рыбой",Mark.Jaw,true),
                        DefensePhase.Resolution=>("Хищники отступают","Улов под защитой",Mark.Shield,false),
                        _=>("Атака на щит","Защитите улов гарпуном",Mark.Shield,true)
                    }
                    :("Атака на резервуар","Защитите улов гарпуном",Mark.Jaw,true)
            };
        }
    }
}

using System;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Raid.UI
{
    public sealed partial class SkillTreeView
    {
        static readonly string[] TechnologyCategories = { "Активная рыбалка", "Пассивная добыча", "Охота на монстров", "Оборудование" };
        public RectTransform equipmentPanel;
        public TMP_Text equipmentStatus;
        public Button previousRig, nextRig, robotCamera, trapDispatch;
        TechItem pendingTechnology;
        TechUpgrade pendingUpgrade;
        int pendingTechnologyRank, rigIndex, selectedRobot;
        float technologyRequestUntil;
        bool technologyAccepted;

        void BindTechnology()
        {
            previousRig.onClick.AddListener(() => BrowseRig(-1));
            nextRig.onClick.AddListener(() => BrowseRig(1));
            robotCamera.onClick.AddListener(() =>
            {
                if (selectedRobot <= 0 || App.Context.World == null) return;
                App.Context.World.RequestRobotConsole(selectedRobot);
                App.ClosePanel();
            });
            trapDispatch.onClick.AddListener(() => App.Context.Player?.CmdDispatchTrapNetwork());
        }

        void ShowTechnologyCategories()
        {
            branch = -1;
            technologyCategory = -1;
            selectedTechnology = null;
            categoryItems.Clear();
            Active(hubBack, true);
            Active(hubPage, true);
            Active(branchPage, false);
            Active(equipmentPanel, false);
            Set(hubTitle, "ТЕХНОЛОГИИ");
            for (int i = 0; i < categories.Length; i++)
            {
                Active(categories[i], i < TechnologyCategories.Length);
                if (i >= TechnologyCategories.Length) continue;
                categories[i].caption.text = TechnologyCategories[i];
                categories[i].crown.color = categories[i].rim.color = categories[i].tentacle.color = technologyAccent;
                categories[i].icon.sprite = DiveInstruments.Art(i == 0 ? DiveInstruments.Mark.Spear : i == 1 ? DiveInstruments.Mark.Ray : i == 2 ? DiveInstruments.Mark.Jaw : DiveInstruments.Mark.Wrench);
            }
            BeginPageTransition();
            sound?.PlayOpen();
        }

        void ShowTechnologyItems(int category)
        {
            technologyCategory = category;
            categoryItems.Clear();
            categoryItems.AddRange(TechCatalog.Items.Where(item => item.category == category));
            Active(hubBack, true);
            Active(hubPage, true);
            Active(branchPage, false);
            Active(equipmentPanel, true);
            Set(hubTitle, TechnologyCategories[category]);
            for (int i = 0; i < categories.Length; i++)
            {
                Active(categories[i], i < categoryItems.Count);
                if (i >= categoryItems.Count) continue;
                categories[i].caption.text = categoryItems[i].title;
                categories[i].crown.color = categories[i].rim.color = categories[i].tentacle.color = technologyAccent;
                categories[i].icon.sprite = TechnologySprite(categoryItems[i]);
            }
            selectedTechnology = categoryItems.FirstOrDefault();
            rigIndex = 0;
            RefreshEquipment(App.Context.View);
            BeginPageTransition();
        }

        void OpenTechnology(TechItem item)
        {
            selectedTechnology = item;
            branch = SkillTreeDefinition.BranchCount;
            Active(hubPage, false);
            Active(branchPage, true);
            Active(equipmentPanel, false);
            Set(branchTitle, item.title);
            BuildTechnologyGraph();
            ResetGraph();
            BeginPageTransition();
            sound?.PlayOpen();
        }

        Sprite TechnologySprite(TechItem item)
        {
            if (item.id is "trap" or "cage") return DiveInstruments.PackIcon(item.id);
            if (technologyIcons.TryGetValue(item.id, out var sprite) && sprite != null) return sprite;
            var texture = Resources.Load<Texture2D>("Technology/Icons/" + item.id);
            sprite = texture ? Sprite.Create(texture, new Rect(0, 0, texture.width, texture.height), new Vector2(.5f, .5f)) : DiveInstruments.Art(DiveInstruments.Mark.Wrench);
            technologyIcons[item.id] = sprite;
            return sprite;
        }

        readonly System.Collections.Generic.List<int> techLayout=new();

        int VisibleRanks(TeamProgress team,TechUpgrade upgrade,int owned) =>
            Math.Min(upgrade.values.Length,owned+(team.TechRequirement(selectedTechnology,upgrade)==null || upgrade.id=="unlock" ? 1 : 0));

        bool TechnologyLayoutChanged(TeamProgress team)
        {
            if(techLayout.Count!=selectedTechnology.upgrades.Length)return true;
            for(int i=0;i<techLayout.Count;i++)
            {
                var upgrade=selectedTechnology.upgrades[i];
                int owned=team.TechRank(selectedTechnology.id,upgrade.id);
                if(techLayout[i]!=(owned<<16)+VisibleRanks(team,upgrade,owned))return true;
            }
            return false;
        }
        void BuildTechnologyGraph(bool animateAcquired = false)
        {
            ClearNodes();
            var rootPoint = new Vector2(0, rootHeight);
            AddStructural(selectedTechnology.title, TechnologySprite(selectedTechnology), rootPoint);
            var team = App.Context.View;
            var links = new System.Collections.Generic.List<SkillWires.Link>();
            if (!animateAcquired) techLayout.Clear();
            int layoutIndex = 0;
            bool gated=selectedTechnology.Upgrade("unlock")!=null;
            int column = 0;
            foreach (var upgrade in selectedTechnology.upgrades)
            {
                int owned = team.TechRank(selectedTechnology.id, upgrade.id);
                int visible=VisibleRanks(team,upgrade,owned);
                int previousRank = animateAcquired ? techLayout[layoutIndex] >> 16 : owned;
                int previouslyVisible = animateAcquired ? techLayout[layoutIndex] & 0xffff : visible;
                int layout = (owned << 16) + visible;
                if (animateAcquired) techLayout[layoutIndex] = layout;
                else techLayout.Add(layout);
                layoutIndex++;
                bool unlock=upgrade.id=="unlock";
                float x=unlock ? 0 : Column(column++,selectedTechnology.upgrades.Length-(gated?1:0));
                float rowY=gated && !unlock ? firstPerkHeight-rowSpacing : firstPerkHeight;
                for (int rank = 1; rank <= visible; rank++)
                {
                    var view = RentNode();
                    view.skill = SkillId.None;
                    view.name=selectedTechnology.id+"."+upgrade.id+"."+rank;
                    view.technology = selectedTechnology;
                    view.upgrade = upgrade;
                    view.rank = rank;
                    view.caption.text = upgrade.title + (upgrade.values.Length > 1 ? " " + SkillTreeDefinition.Roman(rank) : "");
                    view.effect.text = TechnologyEffect(selectedTechnology, upgrade, rank);
                    view.icon.sprite = TechnologySprite(selectedTechnology);
                    view.RootPosition(new Vector2(x, rowY - (rank - 1) * rowSpacing));
                    view.SetStructural(false);
                    bool isOwned = rank <= owned;
                    bool available = rank == owned + 1 && team.TechRequirement(selectedTechnology, upgrade) == null;
                    PresentNode(view, isOwned, available, upgrade.NextCost(rank - 1));
                    if (rank > previousRank && isOwned) Celebrate(view);
                    else if (rank > previouslyVisible) view.Reveal(App.Settings.reduceInterfaceMotion);
                    var current = view;
                    view.Purchase = () => BuyTechnology(current);
                    var point = ((RectTransform)view.transform).anchoredPosition;
                    links.Add(Connect(rank == 1 ? gated && !unlock ? new Vector2(0,firstPerkHeight) : rootPoint : new Vector2(x, rowY - (rank - 2) * rowSpacing),
                        point, rank == 1 && (!gated || unlock), false, isOwned));
                }
            }
            wires.SetLinks(links);
            built = true;
        }

        static string TechnologyEffect(TechItem item, TechUpgrade upgrade, int rank)
        {
            if (upgrade.id == "unlock" && !string.IsNullOrWhiteSpace(item.purpose))
                return item.purpose + "\nБесплатная выдача в судовом автомате.";
            if (upgrade.id == "stack")
                return $"В одном слоте инвентаря: {upgrade.values[rank - 1]:0} шт.";
            return upgrade.description;
        }

        void RefreshTechnology(TeamProgress team, bool priceChanged)
        {
            if (branch >= 0 && selectedTechnology != null && (!built || shownTeam != team.teamRevision && TechnologyLayoutChanged(team)))
            {
                BuildTechnologyGraph(built && techLayout.Count == selectedTechnology.upgrades.Length);
                shownTeam = team.teamRevision;
            }
            else if(branch>=0 && priceChanged)
                foreach(var n in nodes)
                    if(n.gameObject.activeSelf && n.technology!=null)
                    {
                        int rank=team.TechRank(n.technology.id,n.upgrade.id);
                        PresentNode(n,n.rank<=rank,n.rank==rank+1 && team.TechRequirement(n.technology,n.upgrade)==null,n.upgrade.NextCost(n.rank-1));
                    }
            shownTeam=team.teamRevision;
            if (branch < 0) RefreshEquipment(team);
        }

        void BuyTechnology(UiSkillNodeView view)
        {
            var team = App.Context.View;
            if (pendingTechnology != null || pending != SkillId.None || view?.technology == null || team == null || !team.CanBuyUpgrades ||
                !App.Context.NearTerminal || App.Context.Player == null || App.Context.Player.IsHelpless) return;
            int owned = team.TechRank(view.technology.id, view.upgrade.id);
            if (view.rank != owned + 1 || team.TechRequirement(view.technology, view.upgrade) != null || !team.Treasury.Covers(view.upgrade.NextCost(owned))) return;
            pendingTechnology = view.technology;
            pendingUpgrade = view.upgrade;
            pendingTechnologyRank = view.rank;
            technologyAccepted = false;
            technologyRequestUntil = Time.unscaledTime + 7;
            App.Context.Player.CmdTechBuy(pendingTechnology.id, pendingUpgrade.id, pendingTechnologyRank - 1, team.teamRevision);
        }

        void CheckTechnologyRequest(TeamProgress team)
        {
            if (pendingTechnology == null) return;
            if (technologyAccepted && team.TechRank(pendingTechnology.id, pendingUpgrade.id) >= pendingTechnologyRank)
            {
                ClearTechnologyRequest();
            }
            else if (Time.unscaledTime > technologyRequestUntil)
            {
                ClearTechnologyRequest();
                ShowResponse("Не получено подтверждение покупки");
            }
        }

        void ClearTechnologyRequest()
        {
            pendingTechnology = null;
            pendingUpgrade = null;
            pendingTechnologyRank = 0;
            technologyAccepted = false;
        }

        void BrowseRig(int delta)
        {
            rigIndex = Mathf.Max(0, rigIndex + delta);
            RefreshEquipment(App.Context.View);
        }

        void RefreshEquipment(TeamProgress team)
        {
            if (team == null || selectedTechnology == null || technologyCategory < 0) return;
            var rigs = team.rigs?.FindAll(rig => rig.kind == selectedTechnology.id && rig.mode is not ("dropped" or "spent"));
            int count = rigs?.Count ?? 0;
            rigIndex = Mathf.Clamp(rigIndex, 0, Math.Max(0, count - 1));
            var rig = count == 0 ? null : rigs[rigIndex];
            string status = selectedTechnology.title + " · в работе " + count;
            if (rig != null) status += "\n№" + rig.serial + " · " + RigState(rig.mode) + " · " + rig.health.ToString("P0") + "\n" + RaidWorld.EquipmentReadout(rig, team);
            Set(equipmentStatus, status);
            Active(previousRig, count > 1);
            Active(nextRig, count > 1);
            previousRig.interactable = rigIndex > 0;
            nextRig.interactable = rigIndex + 1 < count;
            selectedRobot = rig != null && selectedTechnology.id == "robot" && rig.depth == team.expeditionDepth ? rig.serial : 0;
            Active(robotCamera, selectedTechnology.id == "robot");
            robotCamera.interactable = App.Context.NearTerminal && selectedRobot > 0;
            bool network = selectedTechnology.id == "trap" && team.TechRank("trap", "group") > 0;
            Active(trapDispatch, network);
            trapDispatch.interactable = App.Context.NearTerminal && count > 0;
        }

        static string RigState(string mode) => mode switch
        {
            "carried" => "переноска", "placed" => "установлено", "ready" => "готово", "active" => "в работе",
            "armed" => "взведено", "captured" => "с добычей", "damaged" => "повреждено", "deployed" => "установлено",
            "stored" => "на судне", "idle" => "ожидание", "towed" => "буксировка", _ => mode
        };
    }
}

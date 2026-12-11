using System;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Raid.UI
{
    public sealed partial class SkillTreeView
    {
        static readonly string[] TechnologyCategories = { "Активная рыбалка", "Пассивная добыча", "Охота на монстров", "Промышленное оборудование" };
        public RectTransform equipmentPanel;
        public TMP_Text equipmentStatus;
        public Button previousRig, nextRig, robotCamera, trapDispatch;
        int rigIndex, selectedRobot;
        internal TechItem InspectedTechnology => TechnologyOpen && branch >= 0 ? selectedTechnology : null;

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
            Set(hubTitle, "Технологии");
            ArrangeHub(TechnologyCategories.Length);
            for (int i = 0; i < categories.Length; i++)
            {
                Active(categories[i], i < TechnologyCategories.Length);
                if (i >= TechnologyCategories.Length) continue;
                categories[i].caption.text = TechnologyCategories[i];
                bool comingSoon = !TechCatalog.Items.Any(item => item.category == i && SkillTreeDefinition.ActiveDevice(item.id));
                categories[i].SetAppearance(technologyAccent, comingSoon);
                categories[i].icon.sprite = marks.For(i == 0 ? "active" : i == 1 ? "passive" : i == 2 ? "hunt" : "industry");
            }
            BeginPageTransition();
            sound?.PlayOpen();
        }

        void ShowTechnologyItems(int category)
        {
            technologyCategory = category;
            categoryItems.Clear();
            categoryItems.AddRange(TechCatalog.Items.Where(item => item.category == category && item.id != "magnet"));
            Active(hubBack, true);
            Active(hubPage, true);
            Active(branchPage, false);
            Active(equipmentPanel, true);
            Set(hubTitle, TechnologyCategories[category]);
            ArrangeHub(categoryItems.Count, true);
            for (int i = 0; i < categories.Length; i++)
            {
                Active(categories[i], i < categoryItems.Count);
                if (i >= categoryItems.Count) continue;
                categories[i].caption.text = categoryItems[i].title;
                categories[i].SetAppearance(technologyAccent, !SkillTreeDefinition.ActiveDevice(categoryItems[i].id));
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
            branch = item.Upgrade("unlock").Perk.branch;
            Active(hubPage, false);
            Active(branchPage, true);
            Active(equipmentPanel, false);
            Set(branchTitle, item.title);
            BuildOrdinaryGraph();
            ResetGraph();
            BeginPageTransition();
            sound?.PlayOpen();
        }

        Sprite TechnologySprite(TechItem item)
        {
            return marks.For(item.id, DiveInstruments.InventionIcon(item.id));
        }

        void BrowseRig(int delta)
        {
            rigIndex = Mathf.Max(0, rigIndex + delta);
            RefreshEquipment(App.Context.View);
        }

        void RefreshEquipment(TeamProgress team)
        {
            if (team == null || selectedTechnology == null || technologyCategory < 0) return;
            var rigs = team.rigs?.FindAll(rig => rig.kind == selectedTechnology.id && rig.mode is not ("dropped" or "spent" or "pending" or "stored"));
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
            bool network = selectedTechnology.id == "trap" && team.TechRank("trap", "delivery") > 0;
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

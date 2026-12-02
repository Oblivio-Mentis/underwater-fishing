using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Raid.UI
{
    public sealed partial class SkillTreeView : UiView
    {
        public RectTransform hubPage, branchPage, graphViewport, graph;
        public UiSkillCategoryView[] categories;
        public UiMaterialView[] treasury;
        public TMP_Text hubTitle, branchTitle, response;
        public Button backButton;
        public UiSkillNodeView nodePrefab;
        public SkillWires wires;
        public Sprite[] branchIcons, harpoonComponents, resourceMarks;
        public Texture2D marksTexture;
        SkillMarks marks;
        void OnDestroy() => marks?.Dispose();
        public Button hubBack, previousColumn, nextColumn, zoomIn, zoomOut, centerGraph;
        public SkillGraphPan graphInput;
        public UiSoundFeedback sound;
        public Color personalAccent = new(.72f, .25f, .31f), teamAccent = new(.25f, .57f, .78f), technologyAccent = new(.57f, .36f, .78f);
        public float transitionSeconds = .28f;
        [Header("Branch layout in monitor pixels")]
        [Min(1)] public float columnSpacing = 246, rowSpacing = 165;
        public float rootHeight = 240, componentHeight = 66, firstPerkHeight = -115;
        public Vector2 capstonePosition = new(0, -940), openingPan = new(0, -40);
        [Range(.75f,2.4f)] public float openingZoom = .75f;
        readonly List<UiSkillNodeView> nodes = new();
        RaidWorld subscribed;
        int branch = -1, shownPlayer = -1, shownTeam = -1;
        readonly List<SkillId> displayedOwned = new();
        MaterialCost shownTreasury;
        bool canAct => App?.Context.Player && !App.Context.Player.IsHelpless && App.Context.NearTerminal &&
            App.Context.World?.LocalProgress!=null && App.Context.View?.CanBuyUpgrades==true;
        public CanvasGroup hubContent, branchContent;
        public SkillScreenSweep pageSweep;
        [Min(.1f)] public float learnedSeconds = .72f;
        CanvasGroup enteringPage;
        float transitionStarted;

        void BeginPageTransition()
        {
            if (enteringPage) enteringPage.alpha = 1;
            enteringPage = hubPage.gameObject.activeSelf ? hubContent : branchContent;
            transitionStarted = Time.unscaledTime;
            if (branch >= 0 && !App.Settings.reduceInterfaceMotion)
                foreach (var node in nodes)
                    if (node.gameObject.activeSelf) node.Reveal(false, Mathf.Clamp01((((RectTransform)node.transform).anchoredPosition.x + 450) / 900) * .14f);
            UpdatePageTransition();
        }

        void UpdatePageTransition()
        {
            if (!enteringPage) return;
            float t = App.Settings.reduceInterfaceMotion ? 1 :
                Mathf.Clamp01((Time.unscaledTime - transitionStarted) / Mathf.Max(.01f, transitionSeconds));
            enteringPage.alpha = Mathf.Lerp(.32f, 1, Mathf.SmoothStep(0, 1, t));
            if (pageSweep) pageSweep.Show(t, technologyMode ? technologyAccent : branch < 0 ? UiTheme.Cyan : Accent);
            if (t >= 1) enteringPage = null;
        }

        void Celebrate(UiSkillNodeView node)
        {
            bool animate = !App.Settings.reduceInterfaceMotion;
            node.button.ConfirmPurchase();
            if (!animate) return;
            node.frame.Celebrate(learnedSeconds);
            wires.Illuminate(((RectTransform)node.transform).anchoredPosition);
        }
        RectTransform mouthArt;
        CanvasRenderer mouthGlow;
        // The V6 hub shows a different number of choices on each page. The equipment
        // controls occupy the lower right, so their page uses the upper arc.
        void ArrangeHub(int count, bool equipment = false)
        {
            for (int i = 0; i < count; i++)
            {
                float angle = equipment ? Mathf.Lerp(147, 33, count == 1 ? .5f : i / (count - 1f))
                    : 180f - (i + (count == 4 || count == 6 ? .5f : 0f)) * 360f / count;
                float radians = angle * Mathf.Deg2Rad;
                Vector2 radius = new(Mathf.Cos(radians) * (count == 2 ? 368 : 432), Mathf.Sin(radians) * 201);
                var category = categories[i];
                var point = (RectTransform)category.transform;
                point.anchoredPosition = mouthArt.anchoredPosition + radius;
                var arm = category.tentacle.rectTransform;
                arm.anchoredPosition = -radius + radius.normalized * 72;
                arm.sizeDelta = new Vector2(Mathf.Clamp(radius.magnitude * .34f, 85, 140), radius.magnitude - 105);
                arm.localRotation = Quaternion.Euler(0, 0, Mathf.Atan2(-radius.x, radius.y) * Mathf.Rad2Deg);
            }
        }
        bool CanHold(UiSkillNodeView view)
        {
            if (!canAct || pending!=SkillId.None) return false;
            var team=App.Context.View;
            var node=SkillTreeDefinition.Get(view.skill);
            return node!=null && node.Branch==branch && SkillTreeDefinition.IsAvailable(node.Id,Owned(branch)) && team.Treasury.Covers(node.Cost);
        }
        bool shownBuying;
        SkillId pending;
        bool pendingAccepted;
        float deadline, responseUntil, zoom = 1, targetZoom = 1;
        Vector2 pan, targetPan;
        bool built;
        internal bool TechnologyOpen => technologyMode && gameObject.activeInHierarchy;
        bool technologyMode;
        int technologyCategory = -1;
        string scope = "";
        static readonly string[] BranchSections = {
            "harpoon", "suit", "fins", "ship", "logistics", "process", "feed", "gosha", "technology"
        };
        static ProgressionSection Section(string key) => SkillTreeDefinition.Sections.First(section => section.key == key);
        TechItem selectedTechnology;
        readonly List<TechItem> categoryItems = new();

        public override void Bind(UiRoot app)
        {
            base.Bind(app);
            marks = new SkillMarks(marksTexture);
            backButton.onClick.AddListener(() => Back());
            hubBack.onClick.AddListener(() => Back());
            previousColumn.onClick.AddListener(() => Pan(Vector2.right * columnSpacing * targetZoom * 2));
            nextColumn.onClick.AddListener(() => Pan(Vector2.left * columnSpacing * targetZoom * 2));
            zoomIn.onClick.AddListener(() => ZoomAt(Vector2.zero, 1));
            zoomOut.onClick.AddListener(() => ZoomAt(Vector2.zero, -1));
            centerGraph.onClick.AddListener(Overview);
            graphInput.View = this;
            mouthArt=(RectTransform)hubPage.Find("Central mouth");
            mouthGlow=mouthArt.Find("Glow").GetComponent<CanvasRenderer>();
            branchTitle.enableAutoSizing = true;
            branchTitle.fontSizeMin = 16f;
            BindTechnology();
            for (int i = 0; i < categories.Length; i++)
            {
                int index = i;
                categories[i].branch = index;
                categories[i].button.name="Skill category "+index;
                categories[i].button.onClick.AddListener(() => OpenCategory(index));
            }
        }

        internal void Open()
        {
            pending = SkillId.None;
            pendingAccepted = false;
            response.text = "";
            technologyMode = false;
            technologyCategory = -1;
            selectedTechnology = null;
            branch = -1;
            scope = "";
            built = false;
            ShowHub();
        }

        internal void Close() => Subscribe(null);

        internal bool Back()
        {
            if (branch >= 0)
            {
                branch = -1;
                built = false;
                if (technologyMode) ShowTechnologyItems(technologyCategory);
                else ShowHub();
                return true;
            }
            if (technologyMode && technologyCategory >= 0)
            {
                ShowTechnologyCategories();
                return true;
            }
            if (technologyMode) technologyMode = false;
            else if (scope.Length != 0) scope = "";
            else return false;
            ShowHub();
            return true;
        }

        string[] PresentedSections() => scope switch
        {
            "personal" => BranchSections.Take(3).ToArray(),
            "team" => BranchSections.Skip(3).ToArray(),
            _ => new[] { "personal", "team" }
        };

        void ShowHub()
        {
            Active(hubBack, scope.Length != 0);
            Active(hubPage, true);
            Active(branchPage, false);
            Active(equipmentPanel, false);
            Set(hubTitle, Section(scope.Length == 0 ? "progression" : scope).title);
            var choices = PresentedSections();
            ArrangeHub(choices.Length);
            for (int i = 0; i < categories.Length; i++)
            {
                Active(categories[i], i < choices.Length);
                if (i >= choices.Length) continue;
                string key = choices[i];
                int index = Array.IndexOf(BranchSections, key);
                var category = categories[i];
                category.caption.text = Section(key).title;
                category.caption.color = UiTheme.Text;
                var accent = key == "technology" ? technologyAccent : key == "team" || index >= 3 ? teamAccent : personalAccent;
                category.crown.color = category.rim.color = category.tentacle.color = accent;
                category.icon.sprite = marks.For(key);
            }
            RefreshTreasury();
            BeginPageTransition();
            sound?.PlayOpen();
        }

        void OpenCategory(int index)
        {
            if (technologyMode)
            {
                if (technologyCategory < 0 && index < TechnologyCategories.Length) ShowTechnologyItems(index);
                else if (technologyCategory >= 0 && index < categoryItems.Count) OpenTechnology(categoryItems[index]);
                return;
            }
            var choices = PresentedSections();
            if (index >= choices.Length) return;
            var key = choices[index];
            if (scope.Length == 0)
            {
                scope = key;
                ShowHub();
                return;
            }
            if (key == "technology")
            {
                technologyMode = true;
                ShowTechnologyCategories();
                return;
            }
            selectedTechnology = null;
            branch = Array.IndexOf(BranchSections, key);
            Active(hubPage, false);
            Active(branchPage, true);
            Set(branchTitle, Section(key).title);
            BuildOrdinaryGraph();
            ResetGraph();
            BeginPageTransition();
            sound?.PlayOpen();
        }

        Color Accent => technologyMode ? technologyAccent : branch >= 0 && SkillTreeDefinition.Branches[branch].Index >= 3 ? teamAccent : personalAccent;

        readonly Sprite[] categorySprites = new Sprite[SkillTreeDefinition.BranchCount + 1];

        Sprite CategorySprite(int index)
        {
            if (branchIcons != null && index < branchIcons.Length && branchIcons[index]) return branchIcons[index];
            if (index == SkillTreeDefinition.BranchCount) return DiveInstruments.Art(DiveInstruments.Mark.Wrench);
            if (categorySprites[index] != null) return categorySprites[index];
            var texture = Resources.Load<Texture2D>("NereidProgression/Sectors");
            if (texture == null) return DiveInstruments.Art(DiveInstruments.Mark.Spear);
            float width = texture.width / 4f, height = texture.height / 2f;
            return categorySprites[index] = Sprite.Create(texture, new Rect(index % 4 * width, index < 4 ? height : 0, width, height), new Vector2(.5f, .5f));
        }

        void BuildOrdinaryGraph(bool animateAcquired = false)
        {
            ClearNodes();
            var owned = Owned(branch);
            string item = selectedTechnology?.id;
            var perks = SkillTreeDefinition.Perks.Where(definition =>
                branch == definition.branch && (!technologyMode || definition.item == item)).ToArray();
            if (perks.Length == 0) return;
            var byKey = perks.ToDictionary(definition => definition.key);
            var gates = SkillTreeDefinition.Gates.Where(gate => gate.branch == branch).ToDictionary(gate => gate.key);
            var positions = new Dictionary<string, Vector2>();
            var levels = new Dictionary<string, int>();
            var connections = new List<SkillWires.Link>();
            var sprite = technologyMode ? TechnologySprite(selectedTechnology) : marks.For(BranchSections[branch], CategorySprite(branch));
            var cardSize = ((RectTransform)nodePrefab.transform).sizeDelta;
            float horizontal = Mathf.Max(columnSpacing, cardSize.x + 38);
            float vertical = Mathf.Max(rowSpacing, cardSize.y + 46);

            string[] Parents(PerkDefinition definition) => !string.IsNullOrEmpty(definition.gate)
                ? new[] { definition.gate } : definition.requires;
            int Level(string key)
            {
                if (levels.TryGetValue(key, out int level)) return level;
                var inputs = gates.TryGetValue(key, out var gate) ? gate.requires : Parents(byKey[key]);
                return levels[key] = inputs.Length == 0 ? 0 : inputs.Max(Level) + 1;
            }
            bool IsFull(string key) => SkillTreeDefinition.Rank(owned, byKey[key].Line) == byKey[key].MaxRank;
            bool Visible(PerkDefinition definition, IReadOnlyList<SkillId> skills) =>
                SkillTreeDefinition.Rank(skills, definition.Line) > 0 ||
                definition.Inputs.All(key => SkillTreeDefinition.Rank(skills, byKey[key].Line) >= byKey[key].MaxRank);

            foreach (var perk in perks) Level(perk.key);
            foreach (var row in levels.Keys.ToArray().GroupBy(Level).OrderBy(row => row.Key))
            {
                // Reserve lanes for the entire V6 branch, including its currently hidden frontier.
                // Each successor prefers its parents' lane. Siblings fan out without moving learned cards.
                float Preferred(string key)
                {
                    if (row.Key == 0) return Array.IndexOf(perks, byKey[key]);
                    var inputs = gates.TryGetValue(key, out var gate) ? gate.requires : Parents(byKey[key]);
                    return inputs.Average(parent => positions[parent].x);
                }
                var keys = row.OrderBy(Preferred).ToArray();
                var lanes = keys.Select((key,i) => row.Key == 0 ? (i - (keys.Length - 1) * .5f) * horizontal : Preferred(key)).ToArray();
                for (int i = 0; i < lanes.Length; )
                {
                    int end = i + 1;
                    float center = lanes[i];
                    while (end < lanes.Length && lanes[end] < center + (end - i + 1) * horizontal * .5f)
                    {
                        center += (lanes[end] - center) / (end - i + 1);
                        end++;
                    }
                    for (int j = i; j < end; j++)
                        positions[keys[j]] = new Vector2(center + (j - (i + end - 1) * .5f) * horizontal, rootHeight - row.Key * vertical);
                    i = end;
                }
            }

            var root = new Vector2(0, rootHeight + cardSize.y * .5f + 84);
            if (!technologyMode)
            {
                int studied = perks.Sum(perk => SkillTreeDefinition.Rank(owned, perk.Line));
                AddStructural($"Ранги   {studied} / {perks.Sum(perk => perk.MaxRank)}", sprite, root);
            }

            foreach (var gate in gates.Values)
            {
                if (!positions.ContainsKey(gate.key) || !perks.Any(perk => perk.gate == gate.key && Visible(perk, owned))) continue;
                AddStructural("Объединение", sprite, positions[gate.key]);
                foreach (string input in gate.requires)
                    if (Visible(byKey[input], owned))
                        connections.Add(Connect(positions[input], positions[gate.key], false, true, IsFull(input)));
            }

            foreach (var definition in perks)
            {
                if (!Visible(definition, owned)) continue;
                int rank = SkillTreeDefinition.Rank(owned, definition.Line);
                int prior = SkillTreeDefinition.Rank(displayedOwned, definition.Line);
                var point = positions[definition.key];
                var view = AddPerk(definition, rank, point, sprite);
                if (animateAcquired && rank > prior) Celebrate(view);
                else if (animateAcquired && rank == 0 && definition.Inputs.Count > 0 &&
                    !Visible(definition, displayedOwned))
                    view.Reveal(App.Settings.reduceInterfaceMotion);
                if (definition.Inputs.Count == 0 && !technologyMode)
                    connections.Add(Connect(root, point, true, false, rank > 0));
                foreach (string parent in Parents(definition))
                    if (gates.ContainsKey(parent) || Visible(byKey[parent], owned))
                        connections.Add(Connect(positions[parent], point, gates.ContainsKey(parent), false, rank > 0));
            }
            displayedOwned.Clear();
            displayedOwned.AddRange(owned);
            wires.SetLinks(connections);
            built = true;
        }

        SkillWires.Link Connect(Vector2 start, Vector2 end, bool fromCircle, bool toCircle, bool owned)
        {
            float cardHeight = ((RectTransform)nodePrefab.transform).sizeDelta.y;
            float circleHeight = nodePrefab.structuralSize.y;
            float direction = Mathf.Sign(end.y - start.y);
            float gap = Mathf.Abs(end.y - start.y);
            start.y += direction * Mathf.Min(gap * .46f, (fromCircle ? circleHeight : cardHeight) * .5f - 1);
            end.y -= direction * Mathf.Min(gap * .46f, (toCircle ? circleHeight : cardHeight) * .5f - 1);
            return new SkillWires.Link(null, null, start, end, Accent, owned);
        }

        void AddStructural(string caption, Sprite icon, Vector2 position)
        {
            var node = RentNode();
            node.skill = SkillId.None;
            node.name=caption;
            node.technology = null;
            node.caption.text = caption;
            node.effect.text = "";
            node.icon.sprite = icon;
            node.background.color = Color.Lerp(UiTheme.Steel, Accent, .18f);
            node.frame.color = node.outline.color = Accent;
            node.button.interactable = false;
            node.Purchase = null;
            node.RootPosition(position);
            node.SetStructural(true);
        }

        UiSkillNodeView AddPerk(PerkDefinition definition, int rank, Vector2 position, Sprite icon)
        {
            var view = RentNode();
            bool complete = rank >= definition.MaxRank;
            var id = SkillTreeDefinition.Id(definition.Line, complete ? rank : rank + 1);
            view.skill = id;
            view.name = definition.key;
            view.technology = definition.IsTechnology ? selectedTechnology : null;
            view.upgrade = selectedTechnology?.Upgrade(definition.upgrade);
            view.rank = rank;
            view.caption.text = definition.title;
            view.rankLabel.text = definition.IsUnlock ? (complete ? "ИЗУЧЕНО" : "ОТКРЫТИЕ") :
                $"РАНГ   {rank} / {definition.MaxRank}";
            string description = definition.rankDescriptions[complete ? rank - 1 : rank];
            int split = description.IndexOf(" к ", StringComparison.Ordinal);
            bool metric = split > 0 && split <= 10 && description.Substring(0, split).Any(char.IsDigit);
            view.metric.text = metric ? description.Substring(0, split) : "";
            view.effect.text = metric ? description.Substring(split + 1) : description;
            view.effect.rectTransform.anchoredPosition = new Vector2(metric ? 56 : 0, 0);
            view.effect.rectTransform.sizeDelta = new Vector2(metric ? 193 : 307, 52);
            if (!string.IsNullOrEmpty(definition.blocker)) view.effect.text += "\n" + definition.blocker;
            view.icon.sprite = marks.For(definition.key, icon);
            view.RootPosition(position);
            view.SetStructural(false);
            view.Purchase = complete ? null : () => Buy(id);
            PresentNode(view, complete, !complete && SkillTreeDefinition.IsAvailable(id, Owned(branch)),
                complete ? default : SkillTreeDefinition.Get(id).Cost);
            return view;
        }

        void PresentNode(UiSkillNodeView view, bool owned, bool available, MaterialCost cost)
        {
            var money = App.Context.View.Treasury;
            bool learned = view.rank > 0;
            view.background.color = Color.Lerp(new Color(.12f,.23f,.25f), Accent, learned ? .42f : .09f);
            view.icon.color = Color.Lerp(Accent, Color.white, learned ? .59f : .22f);
            view.rankLabel.color = Color.Lerp(Accent, UiTheme.Text, learned ? .47f : .29f);
            view.button.charge.color=Color.Lerp(Accent,Color.white,.22f);
            view.effect.color = new Color(.82f,.90f,.89f);
            view.outline.color = owned ? Color.Lerp(Accent, UiTheme.Text, .52f) : Color.Lerp(UiTheme.Panel,Accent,available && money.Covers(cost) && canAct ? .79f : .38f);
            view.frame.color = view.outline.color;
            view.frame.fill = learned ? .12f : .025f;
            view.wash.color = new Color(Accent.r, Accent.g, Accent.b, learned ? .40f : .23f);
            view.metric.color = learned ? Color.Lerp(Accent, Color.white, .76f) : UiTheme.Text;
            view.frame.SetVerticesDirty();
            view.button.interactable = available && !owned && money.Covers(cost) && canAct;
            var colors = view.button.colors;
            colors.highlightedColor = new Color(1.12f, 1.12f, 1.12f, 1);
            colors.disabledColor = Color.white;
            view.button.colors = colors;
            int slot = 0;
            for (int i = 0; i < view.costs.Length; i++)
            {
                int required = MaterialStrip.Amount(cost, i);
                Active(view.costs[i], required > 0);
                Active(view.costIcons[i], required > 0);
                if (required <= 0) continue;
                ((RectTransform)view.costs[i].transform.parent).anchoredPosition =
                    new Vector2(-78 + 155 * (slot % 2), -49 - 27 * (slot / 2));
                slot++;
                int current = MaterialStrip.Amount(money, i);
                view.costs[i].text = UiNumber.Integer(current) + " / " + UiNumber.Grams(required);
                view.costs[i].color = current < required && !owned ? UiTheme.Amber : UiTheme.Text;
                view.costIcons[i].sprite = resourceMarks[i];
            }
        }

        UiSkillNodeView RentNode()
        {
            foreach (var node in nodes) if (!node.gameObject.activeSelf) { Active(node, true); return node; }
            var created = Instantiate(nodePrefab, graph);
            created.button.Eligible=()=>CanHold(created);
            nodes.Add(created);
            return created;
        }

        void ClearNodes()
        {
            foreach (var node in nodes) Active(node, false);
            wires.SetLinks(Array.Empty<SkillWires.Link>());
        }

        IReadOnlyList<SkillId> Owned(int index)
        {
            if (index < 0) return Array.Empty<SkillId>();
            if (index >= 3) return App.Context.View?.teamSkills ?? (IReadOnlyList<SkillId>)Array.Empty<SkillId>();
            return subscribed?.LocalProgress?.skills ?? (IReadOnlyList<SkillId>)Array.Empty<SkillId>();
        }

        void Buy(SkillId id)
        {
            var context = App.Context;
            var profile = context.World?.LocalProgress;
            var team = context.View;
            var node = SkillTreeDefinition.Get(id);
            if (pending != SkillId.None || profile == null || team == null || context.Player == null ||
                context.Player.IsHelpless || !context.NearTerminal || node?.Branch != branch || !team.CanBuyUpgrades) return;
            var owned = Owned(branch);
            if (owned.Contains(id) || !SkillTreeDefinition.IsAvailable(id, owned)) return;
            if (!team.Treasury.Covers(node.Cost)) { ShowResponse("Не хватает ресурсов для улучшения"); return; }
            pending = id;
            pendingAccepted = false;
            deadline = Time.unscaledTime + 7;
            context.World.RequestSkill(id, team.teamRevision, profile.revision);
        }

        void Subscribe(RaidWorld world)
        {
            if (subscribed == world) return;
            if (subscribed != null) subscribed.SkillResponded -= OnReply;
            subscribed = world;
            if (subscribed != null) subscribed.SkillResponded += OnReply;
        }

        void OnReply(bool success, string explanation)
        {
            if (pending == SkillId.None) return;
            pendingAccepted = success;
            if (!success) { pending = SkillId.None; ShowResponse(explanation); }
        }

        void ShowResponse(string text)
        {
            response.text = text ?? "";
            response.color = UiTheme.Amber;
            responseUntil = Time.unscaledTime + 3.5f;
            sound?.PlayError();
        }

        internal void Refresh()
        {
            if (!gameObject.activeInHierarchy || App?.Context.View == null) return;
            Subscribe(App.Context.World);
            RefreshTreasury();
            if (pending != SkillId.None)
            {
                if (pendingAccepted && Owned(SkillTreeDefinition.Get(pending).Branch).Contains(pending)) {
                    pending = SkillId.None; pendingAccepted = false; }
                else if (Time.unscaledTime > deadline) { pending = SkillId.None; pendingAccepted = false; ShowResponse("Хост не ответил"); }
            }
            var stock = App.Context.View.Treasury;
            bool buying = canAct;
            bool priceChanged = buying!=shownBuying || !stock.Equals(shownTreasury);
            shownBuying=buying; shownTreasury=stock;
            int player = subscribed?.LocalProgress?.revision ?? -1;
            int team = App.Context.View.teamRevision;
            if(branch>=0)
            {
                var owned=Owned(branch);
                bool ownershipChanged=(player!=shownPlayer || team!=shownTeam) && !displayedOwned.SequenceEqual(owned);
                if(!built || ownershipChanged) BuildOrdinaryGraph(built && ownershipChanged);
                else if(priceChanged)
                    foreach(var v in nodes)
                        if(v.gameObject.activeSelf && SkillTreeDefinition.Get(v.skill) is SkillNode node)
                        {
                            bool complete = v.rank == node.Definition.MaxRank;
                            PresentNode(v,complete,!complete && SkillTreeDefinition.IsAvailable(node.Id,owned),complete ? default : node.Cost);
                        }
                shownPlayer=player; shownTeam=team;
            }
            if (technologyMode && branch < 0) RefreshEquipment(App.Context.View);
            if (branch >= 0 && responseUntil <= 0)
            {
                response.color = UiTheme.Muted;
                Set(response, App.Context.View.CanBuyUpgrades ? "" : "Покупка улучшений — ночью");
            }
            if (responseUntil > 0 && Time.unscaledTime > responseUntil) { responseUntil = 0; response.text = ""; }
        }

        void RefreshTreasury()
        {
            if (App?.Context.View == null) return;
            var money = App.Context.View.Treasury;
            for (int i = 0; i < treasury.Length; i++)
            {
                treasury[i].caption.text = MaterialStrip.Label(i);
                treasury[i].icon.sprite = resourceMarks[i];
                treasury[i].SetBalance(MaterialStrip.Amount(money, i));
            }
        }

        internal void GrabGraph()
        {
            targetZoom = zoom;
            targetPan = pan = graph.anchoredPosition;
        }

        internal void Drag(Vector2 delta)
        {
            targetPan=pan=ClampPan(graph.anchoredPosition+delta,zoom);
            graph.anchoredPosition=pan;
        }

        internal void Pan(Vector2 delta)
        {
            targetPan = ClampPan(targetPan + delta, targetZoom);
        }

        internal void Zoom(PointerEventData pointer)
        {
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(graphViewport, pointer.position, pointer.enterEventCamera, out var point)) return;
            ZoomAt(point, pointer.scrollDelta.y);
        }

        void ZoomAt(Vector2 point, float steps)
        {
            float next = Mathf.Clamp(targetZoom * Mathf.Pow(1.22f, steps), Mathf.Min(.65f, OverviewScale(GraphBounds())), 2.4f);
            targetPan = ClampPan(point - (point - targetPan) * (next / targetZoom), next);
            targetZoom = next;
        }

        Vector2 ClampPan(Vector2 requested, float scale)
        {
            Vector2 low = Vector2.zero, high = Vector2.zero;
            foreach (var node in nodes)
            {
                if (!node.gameObject.activeSelf) continue;
                var rect = (RectTransform)node.transform;
                low = Vector2.Min(low, rect.anchoredPosition - rect.sizeDelta * .5f);
                high = Vector2.Max(high, rect.anchoredPosition + rect.sizeDelta * .5f);
            }
            var view = graphViewport.rect.size * .5f - Vector2.one * 22;
            var min = Vector2.Min(openingPan-view*.22f, view - high * scale);
            var max = Vector2.Max(openingPan+view*.22f, -view - low * scale);
            return new Vector2(Mathf.Clamp(requested.x, min.x, max.x), Mathf.Clamp(requested.y, min.y, max.y));
        }

        Bounds GraphBounds()
        {
            Bounds bounds = new Bounds(Vector3.zero, Vector3.zero);
            foreach (var node in nodes)
            {
                if (!node.gameObject.activeSelf) continue;
                var rect = (RectTransform)node.transform;
                bounds.Encapsulate(rect.anchoredPosition - rect.sizeDelta * .5f);
                bounds.Encapsulate(rect.anchoredPosition + rect.sizeDelta * .5f);
            }
            return bounds;
        }

        float OverviewScale(Bounds bounds)
        {
            Vector2 size = graphViewport.rect.size - Vector2.one * 44;
            return Mathf.Min(openingZoom, size.x / Mathf.Max(1, bounds.size.x), size.y / Mathf.Max(1, bounds.size.y));
        }

        void Overview()
        {
            Bounds bounds = GraphBounds();
            targetZoom = OverviewScale(bounds);
            targetPan = ClampPan(-(Vector2)bounds.center * targetZoom, targetZoom);
        }

        void ResetGraph()
        {
            var cardSize = ((RectTransform)nodePrefab.transform).sizeDelta;
            int firstRowCount = 0;
            foreach (var node in nodes)
                if (node.gameObject.activeSelf && node.skill != SkillId.None &&
                    Mathf.Abs(((RectTransform)node.transform).anchoredPosition.y - rootHeight) < 1)
                    firstRowCount++;
            float step = Mathf.Max(columnSpacing, cardSize.x + 38);
            float visibleWidth = cardSize.x + (Mathf.Clamp(firstRowCount, 1, 3) - 1) * step;
            targetZoom = zoom = Mathf.Min(openingZoom, (graphViewport.rect.width - 30) / visibleWidth);
            // Keep the first purchasable row in view. Overview is the explicit fit-to-tree action.
            float rowHeight = cardSize.y * .5f + 84;
            float firstRowY = technologyMode ? 0 : graphViewport.rect.height * .5f - 14
                - (rowHeight + nodePrefab.structuralSize.y * .5f) * zoom;
            targetPan = pan = ClampPan(new Vector2(openingPan.x, firstRowY - rootHeight * zoom), zoom);
            graph.localScale = Vector3.one * zoom;
            graph.anchoredPosition = pan;
        }

        internal void Animate(float dt)
        {
            if (!gameObject.activeInHierarchy) return;
            UpdatePageTransition();
            if(hubPage.gameObject.activeSelf)
            {
                float wave=App.Settings.reduceInterfaceMotion ? 0 : Mathf.Sin(Time.unscaledTime*1.05f);
                mouthGlow.SetAlpha(.86f + .06f * wave);
                mouthArt.localScale = Vector3.one * (1 + .009f * wave);
                bool anyHover = false;
                foreach (var category in categories)
                    anyHover |= category.gameObject.activeSelf && category.Hovered;
                foreach(var category in categories)
                    if(category.gameObject.activeSelf) category.Animate(dt,wave,anyHover);
                return;
            }
            float blend = App.Settings.reduceInterfaceMotion ? 1 : 1 - Mathf.Exp(-16 * dt);
            zoom = Mathf.Lerp(zoom, targetZoom, blend);
            pan = Vector2.Lerp(pan, targetPan, blend);
            graph.localScale = Vector3.one * zoom;
            graph.anchoredPosition = pan;
        }
    }

    internal static class SkillNodeViewExtensions
    {
        internal static void RootPosition(this UiSkillNodeView view, Vector2 position) => ((RectTransform)view.transform).anchoredPosition = position;
        internal static void SetStructural(this UiSkillNodeView view, bool structural)
        {
            view.button.transition = Selectable.Transition.ColorTint;
            ((RectTransform)view.transform).sizeDelta = structural ? view.structuralSize : view.CardSize;
            view.background.enabled = true;
            view.outline.enabled = false; // InstrumentFrame owns the single contour.
            view.background.sprite = view.cardBackground;
            view.outline.sprite = structural ? view.structuralOutline : view.cardOutline;
            view.background.type = view.outline.type = Image.Type.Sliced;
            view.frame.ellipse = false;
            view.frame.enabled = !structural;
            view.background.enabled = !structural;
            view.frame.corner = 12;
            view.frame.SetVerticesDirty();
            var separate = view.structuralIcon && view.structuralCaption;
            if (separate)
            {
                if (structural)
                {
                    view.structuralIcon.sprite = view.icon.sprite;
                    view.structuralCaption.text = view.caption.text;
                }
                view.structuralIcon.gameObject.SetActive(structural);
                view.structuralCaption.gameObject.SetActive(structural);
                view.icon.gameObject.SetActive(!structural);
                view.rankLabel.gameObject.SetActive(!structural);
                view.metric.gameObject.SetActive(!structural);
                view.wash.enabled = !structural;
                view.caption.margin = Vector4.zero;
                view.caption.gameObject.SetActive(!structural);
            }
            view.transform.Find("Cost divider")?.gameObject.SetActive(!structural && view.rank < (SkillTreeDefinition.Get(view.skill)?.Definition.MaxRank ?? 0));
            view.effect.gameObject.SetActive(!structural);
            foreach (var cost in view.costs) cost.transform.parent.gameObject.SetActive(!structural);
        }
    }
}

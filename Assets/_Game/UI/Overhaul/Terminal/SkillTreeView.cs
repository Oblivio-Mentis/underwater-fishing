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
        public Sprite[] branchIcons, harpoonComponents;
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
        bool CanHold(UiSkillNodeView view)
        {
            if (!canAct || pending!=SkillId.None || pendingTechnology!=null) return false;
            var team=App.Context.View;
            if (view.technology!=null)
            {
                int owned=team.TechRank(view.technology.id,view.upgrade.id);
                return view.rank==owned+1 && team.TechRequirement(view.technology,view.upgrade)==null &&
                    team.Treasury.Covers(view.upgrade.NextCost(owned));
            }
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
        TechItem selectedTechnology;
        readonly List<TechItem> categoryItems = new();
        readonly Dictionary<string, Sprite> technologyIcons = new();

        public override void Bind(UiRoot app)
        {
            base.Bind(app);
            backButton.onClick.AddListener(() => Back());
            hubBack.onClick.AddListener(() => Back());
            previousColumn.onClick.AddListener(() => Pan(Vector2.right * columnSpacing * targetZoom * 2));
            nextColumn.onClick.AddListener(() => Pan(Vector2.left * columnSpacing * targetZoom * 2));
            zoomIn.onClick.AddListener(() => ZoomAt(Vector2.zero, 1));
            zoomOut.onClick.AddListener(() => ZoomAt(Vector2.zero, -1));
            centerGraph.onClick.AddListener(Overview);
            graphInput.View = this;
            mouthArt=(RectTransform)hubPage.Find("Central mouth");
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
                if (technologyMode) ShowTechnologyCategories();
                else ShowHub();
                return true;
            }
            if (technologyMode && technologyCategory >= 0)
            {
                ShowTechnologyCategories();
                return true;
            }
            if (technologyMode)
            {
                technologyMode = false;
                ShowHub();
                return true;
            }
            return false;
        }

        void ShowHub()
        {
            Active(hubBack, false);
            Active(hubPage, true);
            Active(branchPage, false);
            Active(equipmentPanel, false);
            Set(hubTitle, "УЛУЧШЕНИЯ");
            for (int i = 0; i < categories.Length; i++)
            {
                bool visible = i < SkillTreeDefinition.BranchCount + 1;
                Active(categories[i], visible);
                if (!visible) continue;
                bool tech = i == SkillTreeDefinition.BranchCount;
                categories[i].caption.text = tech ? "Технологии" : HubName(i);
                categories[i].caption.color = UiTheme.Text;
                categories[i].tentacle.color = tech ? technologyAccent : SkillTreeDefinition.Branches[i].Name == "NEREID" || SkillTreeDefinition.Get(SkillTreeDefinition.Id((SkillLine)(i * 6 + 1), 1))?.Team == true ? teamAccent : personalAccent;
                categories[i].crown.color = categories[i].rim.color = categories[i].tentacle.color;
                categories[i].icon.sprite = CategorySprite(i);
            }
            RefreshTreasury();
            BeginPageTransition();
            sound?.PlayOpen();
        }

        static string HubName(int index) => index switch
        {
            0 => "Гарпун", 1 => "Костюм", 2 => "Ласты", 3 => "Подлодка",
            4 => "Логистика", 5 => "Переработка", 6 => "Кормление", 7 => "Гоша", _ => "Технологии"
        };

        void OpenCategory(int index)
        {
            if (technologyMode && technologyCategory < 0 && index < TechnologyCategories.Length) { ShowTechnologyItems(index); return; }
            if (technologyMode && technologyCategory >= 0 && index < categoryItems.Count) { OpenTechnology(categoryItems[index]); return; }
            if (index == SkillTreeDefinition.BranchCount)
            {
                technologyMode = true;
                ShowTechnologyCategories();
                return;
            }
            technologyMode = false;
            branch = index;
            Active(hubPage, false);
            Active(branchPage, true);
            Set(branchTitle, SkillTreeDefinition.Branches[index].Name);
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
            var visible = SkillTreeDefinition.All.Where(node => node.Branch == branch && (owned.Contains(node.Id) || SkillTreeDefinition.IsAvailable(node.Id, owned))).ToArray();
            var lines = visible.Where(node => !node.Capstone).Select(node => (int)node.Line % SkillTreeDefinition.LinesPerBranch).Distinct().OrderBy(value => value).ToArray();
            float center = lines.Length == 0 ? 0 : (ComponentPosition(lines[0]).x + ComponentPosition(lines[lines.Length-1]).x) * .5f;
            var rootPoint = new Vector2(center, rootHeight);
            AddStructural(SkillTreeDefinition.Branches[branch].Name, CategorySprite(branch), rootPoint);
            var links = new List<SkillWires.Link>();
            for (int i = 0; i < lines.Length; i++)
            {
                int line = lines[i];
                var sample = SkillTreeDefinition.All.First(node => node.Branch == branch && (int)node.Line % SkillTreeDefinition.LinesPerBranch == line);
                var header = ComponentPosition(line);
                AddStructural(sample.LineName, LineIcon(line), header);
                links.Add(Connect(rootPoint, header, true, true, true));
            }
            foreach (var node in visible)
            {
                var point = NodePosition(node);
                var view = AddPerk(node, point);
                if (animateAcquired && !owned.Contains(node.Id) && !SkillTreeDefinition.IsAvailable(node.Id, displayedOwned))
                    view.Reveal(App.Settings.reduceInterfaceMotion);
                if (animateAcquired && owned.Contains(node.Id) && !displayedOwned.Contains(node.Id)) Celebrate(view);
                var dependencies = SkillTreeDefinition.Dependencies(node.Id);
                if (dependencies.Count == 0)
                    links.Add(Connect(ComponentPosition((int)node.Line % SkillTreeDefinition.LinesPerBranch),
                        point, true, false, owned.Contains(node.Id)));
                foreach (var dependency in dependencies)
                {
                    var parent = SkillTreeDefinition.Get(dependency);
                    if (parent == null || !owned.Contains(dependency)) continue;
                    links.Add(Connect(NodePosition(parent), point, false, false, owned.Contains(node.Id)));
                }
            }
            displayedOwned.Clear(); displayedOwned.AddRange(owned);
            wires.SetLinks(links);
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

        Sprite LineIcon(int line) => branch == 0 && line < harpoonComponents.Length && harpoonComponents[line]
            ? harpoonComponents[line] : CategorySprite(branch);
        Vector2 ComponentPosition(int line) => new(Column(line, SkillTreeDefinition.LinesPerBranch - 1), componentHeight);
        float Column(int index, int count) => (index - (count - 1) * .5f) * columnSpacing;

        Vector2 NodePosition(SkillNode node)
        {
            int line = (int)node.Line % SkillTreeDefinition.LinesPerBranch;
            if (node.Capstone) return capstonePosition;
            return new Vector2(ComponentPosition(line).x, firstPerkHeight - (node.Rank - 1) * rowSpacing);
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

        UiSkillNodeView AddPerk(SkillNode node, Vector2 position)
        {
            var view = RentNode();
            view.skill = node.Id;
            view.name=node.Key;
            view.technology = null;
            view.rank = node.Rank;
            view.caption.text = node.Name;
            int note = node.Effect.IndexOf('\n');
            view.effect.text = note >= 0 ? node.Effect.Substring(note+1) :
                node.ValueText.StartsWith("ранг",StringComparison.Ordinal) ? node.Effect : node.Effect+"  "+node.ValueText;
            view.icon.sprite = LineIcon((int)node.Line % SkillTreeDefinition.LinesPerBranch);
            view.RootPosition(position);
            view.SetStructural(false);
            view.Purchase = () => Buy(node.Id);
            PresentNode(view, Owned(branch).Contains(node.Id), SkillTreeDefinition.IsAvailable(node.Id, Owned(branch)), node.Cost);
            return view;
        }

        void PresentNode(UiSkillNodeView view, bool owned, bool available, MaterialCost cost)
        {
            var money = App.Context.View.Treasury;
            view.background.color = Color.Lerp(UiTheme.Steel,Accent,owned ? .24f : .042f);
            view.button.charge.color=Color.Lerp(Accent,Color.white,.22f);
            view.effect.color = new Color(.82f,.90f,.89f);
            view.outline.color = owned ? Color.Lerp(Accent, UiTheme.Text, .52f) : Color.Lerp(UiTheme.Panel,Accent,available && money.Covers(cost) && canAct ? .79f : .38f);
            view.frame.color = view.outline.color;
            view.frame.fill = owned ? .10f : .04f;
            view.frame.SetVerticesDirty();
            view.button.interactable = available && !owned && money.Covers(cost) && canAct;
            var colors = view.button.colors;
            colors.highlightedColor = new Color(1.12f, 1.12f, 1.12f, 1);
            colors.disabledColor = Color.white;
            view.button.colors = colors;
            for (int i = 0; i < view.costs.Length; i++)
            {
                int required = MaterialStrip.Amount(cost, i);
                Active(view.costs[i], required > 0);
                Active(view.costIcons[i], required > 0);
                if (required <= 0) continue;
                int current = MaterialStrip.Amount(money, i);
                view.costs[i].text = UiNumber.Integer(current) + " / " + UiNumber.Grams(required);
                view.costs[i].color = current < required && !owned ? UiTheme.Amber : UiTheme.Text;
                view.costIcons[i].sprite = DiveInstruments.Art(MaterialStrip.Icon(i));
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
            if (SkillTreeDefinition.Get(SkillTreeDefinition.Id((SkillLine)(index*SkillTreeDefinition.LinesPerBranch),1)).Team) return App.Context.View?.teamSkills ?? (IReadOnlyList<SkillId>)Array.Empty<SkillId>();
            return subscribed?.LocalProgress?.skills ?? (IReadOnlyList<SkillId>)Array.Empty<SkillId>();
        }

        void Buy(SkillId id)
        {
            var context = App.Context;
            var profile = context.World?.LocalProgress;
            var team = context.View;
            var node = SkillTreeDefinition.Get(id);
            if (pending != SkillId.None || pendingTechnology != null || profile == null || team == null || context.Player == null ||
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
            if (pendingTechnology != null)
            {
                technologyAccepted = success;
                if (!success) ClearTechnologyRequest();
                if (!success) ShowResponse(explanation);
                return;
            }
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
            CheckTechnologyRequest(App.Context.View);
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
            if(branch>=0 && !technologyMode)
            {
                var owned=Owned(branch);
                bool ownershipChanged=(player!=shownPlayer || team!=shownTeam) && !displayedOwned.SequenceEqual(owned);
                if(!built || ownershipChanged) BuildOrdinaryGraph(built && ownershipChanged);
                else if(priceChanged)
                    foreach(var v in nodes)
                        if(v.gameObject.activeSelf && SkillTreeDefinition.Get(v.skill) is SkillNode node)
                            PresentNode(v,owned.Contains(node.Id),SkillTreeDefinition.IsAvailable(node.Id,owned),node.Cost);
                shownPlayer=player; shownTeam=team;
            }
            if (technologyMode) RefreshTechnology(App.Context.View,priceChanged);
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
                treasury[i].icon.sprite = DiveInstruments.Art(MaterialStrip.Icon(i));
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
            targetZoom = zoom = openingZoom;
            targetPan = pan = openingPan - Vector2.right * (nodes.Count > 0 ? ((RectTransform)nodes[0].transform).anchoredPosition.x * zoom : 0);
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
                mouthArt.localScale=Vector3.one*(1+.013f*wave);
                foreach(var category in categories)
                    if(category.gameObject.activeSelf) category.Animate(dt,wave);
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
            view.background.sprite = view.cardBackground;
            view.outline.sprite = structural ? view.structuralOutline : view.cardOutline;
            view.background.type = view.outline.type = Image.Type.Sliced;
            view.frame.ellipse = false;
            view.frame.corner = structural ? 22 : 10;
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
                bool trapCard = !structural && view.technology?.id is ("trap" or "cage");
                view.icon.gameObject.SetActive(trapCard);
                view.caption.margin = new Vector4(trapCard ? view.iconCaptionInset : 0, 0, 0, 0);
                view.caption.gameObject.SetActive(!structural);
            }
            view.transform.Find("Cost divider")?.gameObject.SetActive(!structural);
            view.effect.gameObject.SetActive(!structural);
            foreach (var cost in view.costs) cost.transform.parent.gameObject.SetActive(!structural);
        }
    }
}

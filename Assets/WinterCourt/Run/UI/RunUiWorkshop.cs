using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;
using Image = UnityEngine.UI.Image;
using Text = UnityEngine.UI.Text;
using Button = UnityEngine.UI.Button;

namespace WinterCourtRun
{
    public sealed partial class RunUi
    {
        static readonly string[] WorkshopBranches = { "snowball", "cryo", "mechanical", "experimental", "mobility", "stamina" };
        static readonly Color PipeInactive = new Color32(52, 71, 79, 255);

        sealed class WorkshopNode
        {
            public UpgradeNode Node;
            public Image Frame, Icon, Lock;
            public Text Caption;
            public readonly List<Image> Pipes = new();
        }

        sealed class WorkshopBranch
        {
            public RectTransform Surface;
            public Image Highlight;
            public readonly List<WorkshopNode> Nodes = new();
        }

        readonly Dictionary<string, WorkshopBranch> workshopBranches = new();
        readonly Dictionary<string, UpgradeNode> workshopCatalog = new();

        RectTransform branchRoot;
        WorkshopBranch activeBranch;
        UpgradeNode selected;
        Text upgradeTitle, upgradeBranch, upgradeDescription, upgradeStatus, upgradePrice, upgradeLevel, upgradeBalance;
        Text upgradePrerequisite, workshopSummary;
        Image upgradeIcon, upgradeCostToken;
        Button buyButton;
        int workshopCurrency = -1, workshopAcquired = -1;
        bool workshopDirty = true;

        void BuildWorkshop()
        {
            tree = Layer("Upgrade Workshop", canvas);
            Backdrop(tree, TreeArt + "Background/factory_background");
            Solid(Layer("Workshop Shade", tree), new Color32(12, 20, 26, 47));
            RectTransform design = Design(tree);
            RectTransform panel = Place("Workshop Panel", design, 96, 66, 1728, 950);
            Picture(panel, TreeArt + "Frames/main_frame", true);

            Artwork(panel, TreeArt + "Icons/core", 34, 25, 66, 66);
            Key(panel, "upgrade.title", 47, 120, 25, 856, 68, Cream, true);

            var balance = Artwork(panel, GameArt + "HUD/hud_currency_frame", 1331, 34, 359, 55, true, false);
            Artwork(balance.transform, CurrencyArt, 17, 10, 35, 35);
            Key(balance.transform, "stage9.shop.balance", 22, 66, 3, 176, 49, Gold, true);
            upgradeBalance = Copy(balance.transform, "", 32, 233, 2, 108, 51, Cream, true, TextAnchor.MiddleRight);

            for (int i = 0; i < WorkshopBranches.Length; i++)
            {
                string branch = WorkshopBranches[i];
                float x = 34 + 278 * i;
                Button tab = ButtonAt(panel, "SkillBranch_" + branch, "stage9.shop." + branch,
                    x, 112, 264, 60, () => SelectBranch(branch), textSize: 25);
                var edge = Solid(Place("Selected Branch", panel, x + 13, 172, 239, 4), Gold);
                workshopBranches.Add(branch, new WorkshopBranch { Highlight = edge });
            }

            var network = Place("Branch Board", panel, 34, 199, 1083, 593);
            Picture(network, GameArt + "HUD/hud_objective_panel", true);
            workshopSummary = Copy(network, "", 24, 23, 11, 1037, 42, Gray, false, TextAnchor.MiddleLeft);
            branchRoot = Place("Upgrade Graphs", network, 8, 56, 1067, 524);

            var detail = Place("Upgrade Detail", panel, 1140, 199, 552, 682);
            Picture(detail, TreeArt + "Frames/detail_panel", true);
            upgradeBranch = Copy(detail, "", 23, 33, 24, 486, 41, Teal, true);
            upgradeIcon = Artwork(detail, TreeArt + "Icons/core", 212, 74, 126, 126);
            upgradeTitle = Copy(detail, "", 34, 33, 203, 486, 64, Cream, true, TextAnchor.MiddleCenter, true);
            Fit(upgradeTitle, 25, 34);
            upgradeDescription = Copy(detail, "", 25, 44, 280, 464, 118, Gray, false, TextAnchor.UpperLeft, true);
            Fit(upgradeDescription, 22, 25);
            upgradeStatus = Copy(detail, "", 23, 44, 404, 463, 40, Teal, true);
            Fit(upgradeStatus, 20, 23);
            upgradePrerequisite = Copy(detail, "", 21, 44, 445, 463, 60, Gold, false, TextAnchor.UpperLeft, true);
            Fit(upgradePrerequisite, 18, 21);

            upgradeCostToken = Artwork(detail, CurrencyArt, 42, 520, 32, 32);
            upgradePrice = Copy(detail, "", 25, 79, 514, 265, 44, Gold, true);
            upgradeLevel = Copy(detail, "", 23, 327, 514, 185, 44, Cream, true, TextAnchor.MiddleRight);
            Fit(upgradeLevel, 20, 23);
            buyButton = ButtonAt(detail, "upgrade.install", "upgrade.install", 34, 579, 485, 72, Buy, "primary", 29);

            treeFirst = ButtonAt(panel, "menu.back", "menu.back", 34, 819, 304, 66,
                () => session.SetSkillOpen(false), textSize: 27);
        }

        void MakeNodes()
        {
            foreach (UpgradeNode node in session.Upgrades.Nodes)
                workshopCatalog.Add(node.Id, node);

            foreach (string branch in WorkshopBranches)
            {
                var view = workshopBranches[branch];
                view.Surface = Layer("Branch_" + branch, branchRoot);
                var nodes = session.Upgrades.Nodes.Where(node => node.Branch == branch).ToList();
                var tiers = nodes.GroupBy(node => node.Tier).OrderBy(column => column.Key).ToList();
                var centers = new Dictionary<string, Vector2>();
                for (int column = 0; column < tiers.Count; column++)
                {
                    var nodesInColumn = tiers[column].ToList();
                    float x = tiers.Count == 1 ? 534 : Mathf.Lerp(137, 930, column / (float)(tiers.Count - 1));
                    for (int row = 0; row < nodesInColumn.Count; row++)
                    {
                        float y = 227 + (row - (nodesInColumn.Count - 1) * .5f) * 145;
                        centers.Add(nodesInColumn[row].Id, new Vector2(x, y));
                    }
                }

                var pipes = Layer("Pipes", view.Surface);
                var controls = Layer("Skill Nodes", view.Surface);
                foreach (UpgradeNode node in nodes)
                {
                    var nodeView = new WorkshopNode { Node = node };
                    Vector2 centre = centers[node.Id];
                    foreach (string requirement in node.Prerequisites)
                    {
                        if (centers.TryGetValue(requirement, out Vector2 start))
                            Connect(pipes, nodeView, start, centre);
                    }
                    DrawNode(controls, nodeView, centre);
                    view.Nodes.Add(nodeView);
                }
            }

            SelectBranch(WorkshopBranches[0], refresh: false);
        }

        void DrawNode(RectTransform controls, WorkshopNode view, Vector2 centre)
        {
            const float size = 97;
            UpgradeNode node = view.Node;
            var target = Place("SkillNode_" + node.Id, controls, centre.x - size / 2, centre.y - size / 2, size, size);
            view.Frame = Picture(target, NodeArt(node, "locked"), false, true);
            view.Frame.raycastTarget = true;
            var button = target.gameObject.AddComponent<Button>();
            button.targetGraphic = view.Frame;
            button.transition = Selectable.Transition.ColorTint;
            ColorBlock colors = button.colors;
            colors.highlightedColor = Cream;
            colors.selectedColor = Gold;
            colors.pressedColor = Gray;
            button.colors = colors;
            button.onClick.AddListener(() =>
            {
                selected = node;
                workshopDirty = true;
                RunFeedback.Play("ui.click");
                RefreshWorkshop();
            });
            view.Icon = Artwork(target, TreeArt + "Icons/" + node.Icon, 23, 23, 51, 51);
            view.Lock = Artwork(target, TreeArt + "Icons/lock", 66, 64, 30, 30);

            var caption = Place("Node caption", controls, centre.x - 86, centre.y + 49, 172, 49);
            view.Caption = Label(caption, "", 21, TextAnchor.UpperCenter, Cream, strong: true, wrap: true);
            Fit(view.Caption, 17, 21);
        }

        static void Connect(RectTransform parent, WorkshopNode view, Vector2 start, Vector2 end)
        {
            float x = (start.x + end.x) * .5f;
            AddPipe(parent, view, start, new Vector2(x, start.y));
            AddPipe(parent, view, new Vector2(x, start.y), new Vector2(x, end.y));
            AddPipe(parent, view, new Vector2(x, end.y), end);
        }

        static void AddPipe(RectTransform parent, WorkshopNode view, Vector2 start, Vector2 end)
        {
            float length = Vector2.Distance(start, end);
            if (length < 2f) return;
            Vector2 position = (start + end) / 2;
            RectTransform bar = At("Pipe", parent, UpperLeft, Middle, position.x, -position.y, length + 2, 8);
            float angle = Mathf.Atan2(start.y - end.y, end.x - start.x) * Mathf.Rad2Deg;
            bar.localRotation = Quaternion.Euler(0, 0, angle);
            Solid(bar, InsetMetal);
            var enamel = Place("Pipe Enamel", bar, 0, 1, length + 2, 4);
            view.Pipes.Add(Solid(enamel, PipeInactive));
        }

        static string NodeArt(UpgradeNode node, string state)
        {
            string family = node.Branch is "mobility" or "stamina" ? "mechanical" : node.Branch;
            return TreeArt + "Nodes/" + family + "_" + node.Type + "_" + state;
        }

        void SelectBranch(string branch, bool refresh = true)
        {
            if (!workshopBranches.TryGetValue(branch, out var next) || next.Surface == null) return;

            activeBranch = next;
            foreach (WorkshopBranch view in workshopBranches.Values)
            {
                Show(view.Surface, view == next);
                Show(view.Highlight, view == next);
            }

            if (selected == null || selected.Branch != branch)
                selected = next.Nodes.Count > 0 ? next.Nodes[0].Node : null;
            workshopDirty = true;
            if (refresh) RefreshWorkshop();
        }

        void Buy()
        {
            if (selected == null) return;
            bool bought = session.Upgrades.TryBuy(selected.Id);
            RunFeedback.Play(bought ? "upgrade.purchase" : "upgrade.error");
            workshopDirty = true;
            RefreshWorkshop();
        }

        void RefreshWorkshop()
        {
            if (session.Upgrades == null) return;
            if (workshopCatalog.Count == 0 && session.Upgrades.Nodes.Count > 0) MakeNodes();
            if (selected == null || activeBranch == null) return;
            int currency = session.Economy.Currency;
            int acquired = session.Upgrades.AcquiredCount;
            if (!workshopDirty && workshopCurrency == currency && workshopAcquired == acquired) return;
            workshopDirty = false;
            workshopCurrency = currency;
            workshopAcquired = acquired;
            Set(upgradeBalance, currency.ToString("N0"));

            string language = RunText.Language;
            int available = 0;
            foreach (WorkshopNode view in activeBranch.Nodes)
            {
                UpgradeNode node = view.Node;
                int level = session.Upgrades.Level(node.Id);
                bool unlocked = HasPrerequisites(node);
                if (unlocked) available++;
                bool focus = selected == node;
                string state = focus ? "selected" : level > 0 ? "purchased" : unlocked ? "available" : "locked";
                view.Frame.sprite = SpriteOf(NodeArt(node, state));
                Show(view.Lock, !unlocked);
                Color accent = focus ? Gold : level > 0 ? Teal : unlocked ? Gray : PipeInactive;
                view.Icon.color = unlocked ? Color.white : new Color(1, 1, 1, .58f);
                view.Caption.color = focus ? Gold : unlocked ? Cream : Gray;
                Set(view.Caption, node.TitleFor(language));
                foreach (Image pipe in view.Pipes) pipe.color = accent;
            }
            Set(workshopSummary, RunText.Get("stage9.shop.node_count", available, activeBranch.Nodes.Count));

            int selectedLevel = session.Upgrades.Level(selected.Id);
            bool maxed = selectedLevel >= selected.MaxLevel;
            bool canBuy = session.Upgrades.CanBuy(selected.Id);
            bool reachable = HasPrerequisites(selected);
            upgradeIcon.sprite = SpriteOf(TreeArt + "Icons/" + selected.Icon);
            Set(upgradeTitle, selected.TitleFor(language));
            Set(upgradeBranch, RunText.Get("upgrade." + selected.Branch));
            Set(upgradeDescription, selected.DescriptionFor(language));
            Set(upgradeStatus, maxed ? RunText.Get("upgrade.maxed")
                : canBuy ? RunText.Get("upgrade.available")
                : reachable ? RunText.Get("upgrade.more_currency") : RunText.Get("stage9.shop.requires"));
            upgradeStatus.color = maxed ? Green : reachable ? (canBuy ? Teal : Gold) : Gold;
            Set(upgradePrerequisite, reachable ? "" : RequiredUpgrades(selected, language));
            Show(upgradeCostToken, !maxed);
            Set(upgradePrice, maxed ? "" : session.Upgrades.Price(selected.Id).ToString("N0"));
            Set(upgradeLevel, RunText.Get("upgrade.rank", selectedLevel, selected.MaxLevel));
            buyButton.interactable = canBuy;
        }

        bool HasPrerequisites(UpgradeNode node)
        {
            foreach (string prerequisite in node.Prerequisites)
                if (session.Upgrades.Level(prerequisite) < 1) return false;
            return true;
        }

        string RequiredUpgrades(UpgradeNode node, string language)
        {
            var titles = new List<string>();
            foreach (string requirement in node.Prerequisites)
                if (session.Upgrades.Level(requirement) == 0 && workshopCatalog.TryGetValue(requirement, out var prerequisite))
                    titles.Add(prerequisite.TitleFor(language));
            return string.Join(", ", titles);
        }
    }
}

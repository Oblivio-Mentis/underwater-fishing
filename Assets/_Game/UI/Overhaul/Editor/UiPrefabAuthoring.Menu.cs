using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Raid.UI.Editor
{
    public static partial class UiPrefabAuthoring
    {
        static GameObject BuildMenu()
        {
            UiKit.Font = font;
            var root = Full(null, "MenuView");
            var view = root.gameObject.AddComponent<MenuView>();
            root.gameObject.AddComponent<CanvasGroup>();
            view.sound = root.gameObject.AddComponent<UiSoundFeedback>();
            var surface = Panel(root, "Surface", new Color(Steel.r, Steel.g, Steel.b, .94f), Vector2.zero, Board);
            Image(surface.transform, "Emblem", Existing(DiveInstruments.Mark.Submarine), Cyan, new Vector2(-510, 335), new Vector2(88, 88));
            view.title = Text(surface.transform, "Title", UiText.MenuBrand, 40, TextColor, new Vector2(30, 335), new Vector2(920, 58));
            view.subtitle = Text(surface.transform, "Subtitle", UiText.MenuMainSubtitle, 21, Muted, new Vector2(30, 288), new Vector2(920, 38));
            view.footer = Text(surface.transform, "Footer", "", 18, Muted, new Vector2(-240, -362), new Vector2(680, 36));
            view.back = Button(surface.transform, "Back", UiText.MenuBack, new Vector2(480, -354), new Vector2(190, 52));
            var pages = new List<RectTransform>();
            var keys = new List<UiPage>();
            RectTransform Page(UiPage key)
            {
                var page = Node(surface.transform, key + " Page", new Vector2(0, -18), new Vector2(1080, 510));
                pages.Add(page); keys.Add(key); page.gameObject.SetActive(false); return page;
            }
            var main = Page(UiPage.Main);
            view.solo = Button(main, "SoloDive", "Играть одному", new Vector2(0, 152), new Vector2(620, 70), true);
            view.createSession = Button(main, "CreateSession", UiText.MenuCreate, new Vector2(-157, 57), new Vector2(300, 58));
            view.joinSession = Button(main, "JoinSession", UiText.MenuJoin, new Vector2(157, 57), new Vector2(300, 58));
            view.mainSettings = Button(main, "MainSettings", UiText.MenuSettings, new Vector2(-157, -23), new Vector2(300, 54));
            view.mainQuit = Button(main, "MainQuit", UiText.MenuQuit, new Vector2(157, -23), new Vector2(300, 54));
            view.mainStatus = Text(main, "Session status", "", 20, UiTheme.Amber, new Vector2(0, -142), new Vector2(900, 90), TextAlignmentOptions.Top);
            BuildConnection(view, Page(UiPage.Connection));
            BuildCrew(view, Page(UiPage.Crew));
            BuildPause(view, Page(UiPage.Pause));
            BuildSettings(view, Page(UiPage.Settings));
            view.pages = pages.ToArray(); view.pageKeys = keys.ToArray();
            AuthorKrakenMenu(view);
            return Save(root.gameObject, "MenuView");
        }

        static void BuildConnection(MenuView view, Transform page)
        {
            view.createIntentButton = Button(page, "CreateIntent", UiText.MenuCreateIntent, new Vector2(-268, 215), new Vector2(520, 48));
            view.joinIntentButton = Button(page, "JoinIntent", UiText.MenuJoinIntent, new Vector2(268, 215), new Vector2(520, 48));
            view.steamTab = Button(page, "SteamTab", UiText.MenuSteamTab, new Vector2(-268, 157), new Vector2(520, 44));
            view.localTab = Button(page, "LocalTestTab", UiText.MenuLocalTab, new Vector2(268, 157), new Vector2(520, 44));
            var steam = Node(page, "SteamSection", new Vector2(-170, -45), new Vector2(680, 360));
            view.steamSection = steam;
            view.steamState = Text(steam, "SteamState", UiText.MenuSteamNotInitialized, 20, Muted, new Vector2(0, 130), new Vector2(640, 32));
            view.steamEnable = Button(steam, "InitializeSteam", UiText.MenuSteamEnable, new Vector2(0, 84), new Vector2(620, 44));
            var create = Node(steam, "CreateLobbySection", Vector2.zero, new Vector2(650, 160));
            view.steamCreateSection = create;
            Text(create, "Help", UiText.MenuSteamCreateHelp, 19, Muted, new Vector2(0, 30), new Vector2(620, 60));
            view.steamCreate = Button(create, "SteamCreateLobby", UiText.MenuSteamCreate, new Vector2(0, -40), new Vector2(620, 50), true);
            var join = Node(steam, "JoinLobbySection", Vector2.zero, new Vector2(650, 200));
            view.steamJoinSection = join;
            Text(join, "Help", UiText.MenuSteamJoinHelp, 19, Muted, new Vector2(0, 60), new Vector2(620, 65));
            view.lobbyInput = UiKit.Input(join, "LobbyIdInput", "", UiText.MenuSteamIdPlaceholder);
            Anchor(view.lobbyInput, new Vector2(.5f, .5f), new Vector2(.5f, .5f), new Vector2(0, 0), new Vector2(620, 54));
            view.steamJoin = Button(join, "SteamJoinLobby", UiText.MenuSteamJoin, new Vector2(0, -78), new Vector2(620, 50), true);
            var local = Node(page, "LocalTestingSection", new Vector2(-170, -45), new Vector2(680, 340));
            view.localSection = local;
            Text(local, "Help", UiText.MenuLocalHelp, 19, UiTheme.Amber, new Vector2(0, 90), new Vector2(640, 70));
            view.addressInput = UiKit.Input(local, "AddressInput", "127.0.0.1", UiText.MenuAddressPlaceholder);
            Anchor(view.addressInput, new Vector2(.5f, .5f), new Vector2(.5f, .5f), new Vector2(0, 20), new Vector2(620, 54));
            view.localHost = Button(local, "LocalHost", UiText.MenuLocalHost, new Vector2(0, -55), new Vector2(620, 50), true);
            view.localJoin = Button(local, "LocalJoin", UiText.MenuLocalJoin, new Vector2(0, -55), new Vector2(620, 50), true);
            view.connectionBusy = Text(page, "Connection status", UiText.MenuConnectionStatus, 19, Muted, new Vector2(390, 95), new Vector2(270, 32));
            view.connectionStatus = Text(page, "Connection detail", UiText.MenuConnectionMissing, 19, TextColor, new Vector2(390, -30), new Vector2(270, 220), TextAlignmentOptions.Top);
            view.cancel = Button(page, "CancelConnection", UiText.MenuConnectionCancel, new Vector2(390, -180), new Vector2(270, 46));
        }

        static void BuildCrew(MenuView view, Transform page)
        {
            view.crewCount = Text(page, "Count", UiText.MenuCount(0), 23, Cyan, new Vector2(-310, 214), new Vector2(450, 34));
            view.crewRole = Text(page, "Role", "", 21, Muted, new Vector2(300, 214), new Vector2(400, 34), TextAlignmentOptions.MidlineRight);
            view.crewRows = new UiCrewRowView[5];
            for (int i = 0; i < 5; i++)
            {
                var row = Panel(page, "CrewSlot" + i, PanelTint, new Vector2(0, 145 - i * 66), new Vector2(1040, 58), true);
                var item = row.gameObject.AddComponent<UiCrewRowView>();
                item.icon = Image(row.transform, "Icon", Sprite("Person"), Cyan, new Vector2(-480, 0), new Vector2(38, 38));
                item.caption = Text(row.transform, "Name", UiText.MenuCrewEmpty, 23, TextColor, new Vector2(-160, 0), new Vector2(580, 36));
                item.state = Text(row.transform, "State", UiText.MenuCrewWaiting, 19, Muted, new Vector2(365, 0), new Vector2(280, 36), TextAlignmentOptions.MidlineRight);
                view.crewRows[i] = item;
            }
            view.crewLobby = Text(page, "Lobby", "", 19, Muted, new Vector2(-100, -218), new Vector2(660, 36));
            view.copyLobby = Button(page, "CopyLobbyId", UiText.MenuCopyLobby, new Vector2(250, -220), new Vector2(280, 48));
            view.invite = Button(page, "SteamInvite", UiText.MenuInvite, new Vector2(545, -220), new Vector2(270, 48), true);
        }

        static void BuildPause(MenuView view, Transform page)
        {
            Text(page, "Controls", UiText.MenuDiveControls, 20, Muted, new Vector2(0, 202), new Vector2(920, 48));
            view.pauseResume = Button(page, "PauseResume", UiText.MenuResume, new Vector2(0, 118), new Vector2(600, 62), true);
            view.pauseSettings = Button(page, "PauseSettings", UiText.MenuSettings, new Vector2(0, 38), new Vector2(600, 58));
            view.pauseCrew = Button(page, "PauseCrew", UiText.MenuCrew, new Vector2(0, -36), new Vector2(600, 58));
            view.disconnect = Button(page, "Disconnect", UiText.MenuDisconnect, new Vector2(0, -110), new Vector2(600, 58));
            view.pauseQuit = Button(page, "PauseQuit", UiText.MenuQuit, new Vector2(0, -184), new Vector2(600, 58));
        }

        static void BuildSettings(MenuView view, Transform page)
        {
            var scroll = UiKit.Scroll(page, "Settings scroll", out var content);
            Anchor((RectTransform)scroll.transform, new Vector2(.5f, .5f), new Vector2(.5f, .5f), Vector2.zero, new Vector2(1040, 510));
            view.settingRows = new UiSettingRowView[14];
            for (int i = 0; i < 14; i++) view.settingRows[i] = Setting(content, "Setting " + i, new Vector2(0, -i * 86), 960);
            view.restoreDefaults = Button(content, "RestoreDefaults", UiText.MenuRestore, new Vector2(0, -14 * 86), new Vector2(400, 52));
            var fit = content.gameObject.AddComponent<ContentSizeFitter>();
            fit.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        }

        static GameObject BuildConfirmation()
        {
            var root = Full(null, "Confirmation");
            var view = root.gameObject.AddComponent<UiConfirmationView>();
            view.sound = root.gameObject.AddComponent<UiSoundFeedback>();
            var shade = Panel(root, "Veil", new Color(0, 0, 0, .72f), Vector2.zero, Board, true);
            shade.preserveAspect = false;
            var surface = Panel(root, "Surface", Steel, Vector2.zero, new Vector2(720, 390), true);
            Image(surface.transform, "Shield", Existing(DiveInstruments.Mark.Shield), UiTheme.Amber, new Vector2(0, 135), new Vector2(46, 46));
            view.title = Text(surface.transform, "Title", "", 30, TextColor, new Vector2(0, 74), new Vector2(640, 54), TextAlignmentOptions.Center);
            view.description = Text(surface.transform, "Description", "", 22, Muted, new Vector2(0, -15), new Vector2(620, 135), TextAlignmentOptions.Top);
            view.cancel = Button(surface.transform, "Cancel", UiText.Cancel, new Vector2(-160, -140), new Vector2(290, 54));
            view.accept = Button(surface.transform, "Accept", UiText.Confirm, new Vector2(160, -140), new Vector2(290, 54), true);
            root.gameObject.SetActive(false);
            return Save(root.gameObject, "Confirmation");
        }

        static GameObject BuildCargo()
        {
            var root = Full(null, "CargoView");
            var view = root.gameObject.AddComponent<CargoView>();
            root.gameObject.AddComponent<CanvasGroup>();
            var surface = Panel(root, "Surface", Steel, Vector2.zero, Board);
            Text(surface.transform, "Title", UiText.CargoTitle, 32, TextColor, new Vector2(-390, 330), new Vector2(620, 48));
            view.capacity = Text(surface.transform, "Capacity", "", 30, Cyan, new Vector2(-300, 240), new Vector2(450, 44));
            view.phase = Text(surface.transform, "Phase", "", 28, TextColor, new Vector2(310, 240), new Vector2(450, 44));
            view.capacityBar = Bar(surface.transform, "Capacity progress", new Vector2(0, 180), new Vector2(1040, 8), Cyan);
            view.steps = new Image[4];
            for (int i = 0; i < 4; i++)
            {
                view.steps[i] = Panel(surface.transform, "Phase " + i, PanelTint, new Vector2(-390 + i * 260, 120), new Vector2(245, 44));
                Text(view.steps[i].transform, "Label", UiText.Phase((HoistPhase)i), 20, TextColor, Vector2.zero, new Vector2(235, 38), TextAlignmentOptions.Center);
            }
            view.phaseBar = Bar(surface.transform, "Phase progress", new Vector2(0, 75), new Vector2(1040, 7), Cyan);
            view.remaining = Text(surface.transform, "Remaining", "", 23, Muted, new Vector2(0, 30), new Vector2(1020, 36));
            view.description = Text(surface.transform, "Description", "", 22, TextColor, new Vector2(0, -35), new Vector2(1000, 70), TextAlignmentOptions.Top);
            view.manifest = Text(surface.transform, "Manifest", "", 22, TextColor, new Vector2(0, -140), new Vector2(1000, 70), TextAlignmentOptions.Top);
            view.stock = Text(surface.transform, "Delivered", "", 21, UiTheme.Green, new Vector2(0, -225), new Vector2(1000, 36));
            view.status = Text(surface.transform, "Status", "", 20, UiTheme.Amber, new Vector2(0, -295), new Vector2(1000, 45));
            return Save(root.gameObject, "CargoView");
        }

        static GameObject BuildReceipt()
        {
            var root = Node(null, "ProcessingReceipt", Vector2.zero, new Vector2(430, 300));
            var view = root.gameObject.AddComponent<ProcessingReceiptHud>();
            view.fade = root.gameObject.AddComponent<CanvasGroup>();
            view.fade.interactable = false; view.fade.blocksRaycasts = false;
            view.sound = root.gameObject.AddComponent<UiSoundFeedback>();
            var panel = Panel(root, "Deposit card", Steel, Vector2.zero, new Vector2(430, 300));
            Anchor(panel.rectTransform, new Vector2(1, 1), new Vector2(1, 1), new Vector2(-42, -125), new Vector2(430, 300));
            view.panel = panel.rectTransform;
            view.title = Text(panel.transform, "Source", "", 21, Cyan, new Vector2(0, 115), new Vector2(390, 34));
            view.rows = new UiReceiptRowView[4];
            for (int i = 0; i < 4; i++)
            {
                var row = Node(panel.transform, "Resource " + i, new Vector2(0, 70 - i * 42), new Vector2(390, 36));
                var item = row.gameObject.AddComponent<UiReceiptRowView>();
                item.icon = Image(row, "Icon", Existing(MaterialStrip.Icon(i)), TextColor, new Vector2(-178, 0), new Vector2(30, 30));
                item.caption = Text(row, "Name", MaterialStrip.Label(i), 18, Muted, new Vector2(-95, 0), new Vector2(135, 30));
                item.balance = Text(row, "Balance", "", 19, TextColor, new Vector2(50, 0), new Vector2(210, 30));
                item.addition = Text(row, "Addition", "", 19, UiTheme.Green, new Vector2(170, 0), new Vector2(95, 30), TextAlignmentOptions.MidlineRight);
                view.rows[i] = item;
            }
            root.gameObject.SetActive(false);
            return Save(root.gameObject, "ProcessingReceiptHud");
        }
    }
}

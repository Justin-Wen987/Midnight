using System;
using UnityEngine;
using UnityEngine.UI;

namespace Midnight
{
    public sealed partial class Theatre
    {
        bool developerMode, developerRun;

        void StartDeveloperRun()
        {
            if (!developerMode) return;
            developerRun = true;
            runCharacterId = ProjectionistCharacterId;
            InitializeRun(Array.Empty<Card>());
            OpenDeveloperTools();
        }

        Button DeveloperButton(string title, float x, float y, float width, Action action, Transform parent, bool primary = false)
        {
            var button = ReplayButton(title, x, y, width, action, parent);
            button.image.sprite = HudArt(primary ? "SettingsTabFocused" : "SettingsTabRest");
            return button;
        }

        void OpenDeveloperTools(int selectedAct = -1)
        {
            if (!developerRun || busy || cancelAim != null || (isBattle && combat.ChoosingDiscard)) return;
            if (selectedAct < 0) selectedAct = Act;
            OpenOverlay("Developer Tools", panel =>
            {
                DeveloperBackdrop(panel, "开发者工具", "试映进度与正式存档、放映档案分开");
                var routes = Rect(panel, "Developer Route", 0, 0, 0, 0);
                var actTabs = new Button[ActNames.Length];
                for (int i = 0; i < ActNames.Length; i++)
                {
                    int act = i;
                    actTabs[i] = DeveloperButton(ActNames[i], -422 + i * 220, 167, 194, () => ShowAct(act), panel);
                }

                var tools = Panel(panel, "Developer Actions", 343, -10, 322, 422, new Color32(14, 10, 10, 170));
                tools.raycastTarget = false;
                DeveloperButton("取得卡牌", 0, 139, 244, () =>
                {
                    closeBrowser();
                    OpenDeveloperCards(selectedAct);
                }, tools.transform, primary: true);
                Label(tools.transform, "结尾预览", 0, 52, 244, 35, 23, Brass).fontStyle = FontStyle.Bold;
                DeveloperButton("三幕通关", 0, 0, 244, () => PreviewDeveloperEnding(true), tools.transform);
                DeveloperButton("放映中断", 0, -58, 244, () => PreviewDeveloperEnding(false), tools.transform);
                DeveloperButton("返回", -413, -262, 172, () => closeBrowser(), panel);
                DeveloperButton("结束试映", 415, -262, 172, Lobby, panel);
                ShowAct(selectedAct);

                void ShowAct(int act)
                {
                    selectedAct = act;
                    for (int i = 0; i < actTabs.Length; i++)
                        actTabs[i].image.sprite = HudArt(i == act ? "SettingsTabFocused" : "SettingsTabRest");
                    Clear(routes);
                    RevealSurface(routes);
                    int start = act * BattlesPerAct;
                    for (int i = 0; i < BattlesPerAct; i++)
                    {
                        int index = start + i;
                        float x = -467 + i % 2 * 340;
                        float y = 98 - i / 2 * 57;
                        var enemy = encounters[encounterOrder[index]];
                        DeveloperButton($"第 {i + 1} 场 · {enemy.name}", x + 57, y, 225,
                            () => JumpDeveloper(index, StartFight), routes);
                        DeveloperButton("奖励", x + 227, y, 88,
                            () => JumpDeveloper(index, EnterBattleReward), routes);
                    }
                    Panel(routes, "Route Rule", -202, -2, 628, 1, Brass).raycastTarget = false;
                    DeveloperButton("器材桌", -422, -47, 194, () => JumpDeveloper(start + 2, EnterShop), routes);
                    DeveloperButton("宝箱", -202, -47, 194, () => JumpDeveloper(start + 3, EnterTreasure), routes);
                    DeveloperButton("休息", 18, -47, 194, () => JumpDeveloper(start + 3, ShowRest), routes);
                    DeveloperButton("剪辑台事件", -422, -105, 194,
                        () => JumpDeveloper(start + 3, () => EnterDeveloperEvent(0)), routes);
                    DeveloperButton("补拍事件", -202, -105, 194,
                        () => JumpDeveloper(start + 3, () => EnterDeveloperEvent(1)), routes);
                    DeveloperButton("试映样片", 18, -105, 194,
                        () => JumpDeveloper(start + 3, () => EnterDeveloperEvent(2)), routes);
                    DeveloperButton("幕间休整", -422, -163, 194,
                        () => JumpDeveloper(start, ShowIntermission), routes);
                }
            });
        }

        void DeveloperBackdrop(Transform panel, string title, string detail)
        {
            Picture(panel, "UI/Screening/DeveloperConsoleArtwork", 0, 0, 1160, 652,
                new Rect(0, 0, 1, 1), Color.white);
            Label(panel, title, 0, 264, 580, 52, 35, Paper).fontStyle = FontStyle.Bold;
            Label(panel, detail, 0, 220, 960, 32, 18, Brass);
        }

        void JumpDeveloper(int index, Action destination)
        {
            closeBrowser();
            if (isBattle) runHealth = combat.Health;
            runHealth = Mathf.Max(1, runHealth);
            encounterIndex = index;
            destination();
            if (room == RunRoom.None) return;
            string location = room switch
            {
                RunRoom.Combat => combat.Enemy.name, RunRoom.Reward => "战后奖励", RunRoom.Shop => "器材桌",
                RunRoom.Treasure => "宝箱", RunRoom.Rest => "休息", RunRoom.Intermission => "幕间休整",
                _ => RouteEventNames[eventChoice]
            };
            var receipt = Label(stage, $"{ActName} · {location}", 0, 258, 520, 43, 24, Brass);
            receipt.gameObject.name = "Developer Arrival";
            receipt.fontStyle = FontStyle.Bold;
            OutlineText(receipt);
            StartCoroutine(Float(receipt));
        }

        void EnterDeveloperEvent(int choice)
        {
            eventAct = Act;
            eventChoice = choice;
            ShowRouteEvent();
        }

        void PreviewDeveloperEnding(bool won)
        {
            JumpDeveloper(won ? RunBattleCount - 1 : encounterIndex, () =>
            {
                combat.Health = won ? runHealth : 0;
                FinishFight(won);
            });
        }

        void OpenDeveloperCards(int act)
        {
            OpenOverlay("Developer Cards", panel =>
            {
                DeveloperBackdrop(panel, "取得卡牌", isBattle ? "加入牌组，战斗中优先进入手牌" : "选中的牌会加入这次试映的牌组");
                ScrollRect grid = null;
                int selected = -1;
                var status = Label(panel, "选择一张牌", -206, -262, 222, 30, 19, Paper);
                var add = DeveloperButton("加入牌组", 7, -263, 164, () => Grant(false), panel, primary: true);
                var upgrade = DeveloperButton("加入升级版", 190, -263, 164, () => Grant(true), panel);
                DeveloperButton("返回开发者工具", -413, -262, 172,
                    () => { closeBrowser(); OpenDeveloperTools(act); }, panel);
                Render(1);

                void Render(float position)
                {
                    if (grid != null)
                    {
                        grid.gameObject.SetActive(false);
                        Destroy(grid.gameObject);
                    }
                    grid = CardGrid(panel, cards, -6, 412, position, choose: (index, scroll) =>
                    {
                        selected = index;
                        status.text = $"已选：{cards[index].name}";
                        Render(scroll);
                    }, selected: selected, width: 1064, cardScale: .88f, firstRowCenter: 102);
                    add.interactable = selected >= 0;
                    upgrade.interactable = selected >= 0 && cards[selected].effect != "curse";
                }

                void Grant(bool upgraded)
                {
                    var card = upgraded ? cards[selected].Upgrade() : cards[selected];
                    runDeck.Add(card);
                    runAdded++;
                    if (isBattle)
                    {
                        bool staysInDrawPile = combat.Hand.Count == Combat.HandLimit;
                        combat.DrawPile.Add(card);
                        combat.Draw(1);
                        Refresh();
                        if (staysInDrawPile && !quietMotion) StartCoroutine(ShowGrantedCardEnteringDraw(card, hand));
                    }
                    TrackDecision("试映加牌", card);
                    status.text = $"已加入 {card.name} · 共 {runDeck.Count} 张";
                    if (!quietMotion) PulseHud(status.rectTransform, .09f);
                }
            });
        }
    }
}

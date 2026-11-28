using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;

namespace Midnight
{
    public sealed partial class Theatre
    {
        const string SettingsPrefix = "Midnight.UI.";
        const string RunSaveKey = "Midnight.Run.v1";
        enum RunRoom { None, Combat, Reward, Shop, Treasure, Rest, Intermission, Event }
        RunRoom room;
        Relic[] treasureOffers;

        [Serializable]
        sealed class SavedRun
        {
            public RunRoom room;
            public string runId, characterId;
            public float runSeconds;
            public RoomRecord[] timeline;
            public long savedUtc;
            public int[] encounterOrder;
            public int eventAct, eventChoice;
            public int encounter, health, discardChoice;
            public Relic relics;
            public Card[] deck;
            public Combat.Snapshot combat;
            public string[] playerStatusOrder, enemyStatusOrder;
            public int[] metrics;
            public Card[] reward;
            public bool rewardClaimed;
            public Card[] supply, refined;
            public bool supplyClaimed, refinedClaimed;
            public int shopRemaining, shopProfile, treasureProfile;
            public bool hasShopProfile, shopCurseTrade;
            public bool[] shopUsed;
            public string shopReceipt;
            public Relic[] treasureOffers;
        }

        bool quietMotion, quietFlash;
        bool isBattle;
        float tempo = 1;
        readonly List<RectTransform> handFaces = new List<RectTransform>();
        int runWins, runElites, runBosses, runAdded, runRemoved, runUpgraded;
        int runPurchased, runRounds, runDamageDealt, runDamageTaken, runHealing, runAmmo;

        void BeginNewRun()
        {
            if (GameData.HasKey(RunSaveKey))
                OpenRunConfirmation("开始新一局？", "进入第一场战斗后会替换上一次存档。", "开始新一局", ChooseCharacter, null);
            else ChooseCharacter();
        }

        int RoomPosition(RunRoom current) => current switch
        {
            RunRoom.Shop => 2, RunRoom.Treasure or RunRoom.Event => 4, RunRoom.Rest => 5, RunRoom.Intermission => -1,
            _ => BattleInAct < 2 ? BattleInAct : BattleInAct == 2 ? 3 : 6
        };

        void AddRoomHeader(RunRoom current)
        {
            room = current;
            SetRoomAudio(current);
            var header = Panel(stage, "Room Header", 0, 322, 1280, 76, new Color32(28, 23, 23, 246));
            header.raycastTarget = false;
            Panel(header.transform, "Bottom Rule", 0, -37, 1280, 2, new Color32(104, 78, 58, 255)).raycastTarget = false;
            DrawRunVitals(header.transform, current == RunRoom.Combat ? combat.Health : runHealth);
            var locations = new[] { "战斗", "战斗", "器材桌", "精英",
                eventAct == Act && current is not (RunRoom.Treasure or RunRoom.Rest) && !(current == RunRoom.Combat && BattleInAct == BattlesPerAct - 1) ? "事件" : "宝箱", "休息", "首领" };
            int position = RoomPosition(current);
            DrawRouteIcons(header.transform, locations, position);
            if (developerRun)
                DeveloperButton("开发者工具", -346, 1, 130, () => OpenDeveloperTools(), header.transform);
            RunIconButton("查看牌组", 489, 1, () => InspectCards("本局牌组", runDeck, current == RunRoom.Combat), header.transform);
            RunIconButton("暂停", 563, 1, OpenPause, header.transform);
            TrackRoom(current);
        }

        void DrawRouteIcon(Transform parent, string name, float y, float size)
        {
            int cell = name switch
            {
                "器材桌" => 1, "精英" => 2, "宝箱" => 3, "休息" => 4,
                "首领" => 5, "事件" => 6, "幕间" => 7, _ => 0
            };
            var uv = new Rect((cell % 4) * .25f, cell < 4 ? .5f : 0, .25f, .5f);
            string atlas = cell is 0 or 2 or 5 ? "UI/RouteIconsCombat" : "UI/RouteIcons";
            Picture(parent, atlas, 0, y, size, size, uv, Color.white);
        }

        void DrawRouteIcons(Transform header, string[] locations, int position)
        {
            var guide = Rect(header, "Route Icons", 0, 0, 474, 63);
            var names = position < 0 ? new[] { "幕间" }.Concat(locations).ToArray() : locations;
            var (tip, title, detail) = HudTooltip(header, "Route Tooltip", 0, -98, 280, 100);
            float first = -(names.Length - 1) * 29;
            for (int i = 0; i < names.Length; i++)
            {
                string name = names[i];
                bool current = i == Mathf.Max(position, 0);
                float x = first + i * 58;
                var node = Panel(guide, name, x, 0, 56, 63, Color.clear);
                DrawRouteIcon(node.transform, name, 5, 55);
                if (current)
                {
                    node.gameObject.name += " · 当前位置";
                    AnimateRoute(guide, x);
                }
                AddEvent(node.gameObject, EventTriggerType.PointerEnter, _ =>
                {
                    title.text = current ? $"{name} · 当前位置" : name;
                    detail.text = name switch
                    {
                        "器材桌" => "兑换牌包或调整牌组",
                        "精英" => "比普通战斗更难",
                        "宝箱" => "选择一件遗物",
                        "休息" => "回复生命或升级一张牌",
                        "首领" => "击败本幕首领",
                        "事件" => "可调整生命或牌组，随后前往宝箱",
                        "幕间" => "休整后进入下一幕",
                        _ => "获胜后可选择战后奖励"
                    };
                    FitTip(tip, title, detail, 280, 100);
                    header.SetAsLastSibling();
                    tip.rectTransform.anchoredPosition = new Vector2(x, -98);
                    RevealBattleTip(tip);
                });
                AddEvent(node.gameObject, EventTriggerType.PointerExit, _ => tip.gameObject.SetActive(false));
            }
        }

        void DrawRunVitals(Transform header, int health)
        {
            Picture(header, "Actors/" + runCharacterId + "Portrait", -580, 1, 45, 45,
                new Rect(0, 0, 1, 1), Color.white);
            var life = new Color32(235, 126, 111, 255);
            var heart = Panel(header, "Heart", -527, 1, 34, 30, life);
            heart.sprite = HudArt("Heart");
            heart.color = Color.white;
            heart.raycastTarget = false;
            headerHealth = Label(header, $"{health}/48", -464, 1, 83, 34, 23, life);
            headerHealth.fontStyle = FontStyle.Bold;
            OutlineText(headerHealth);
            headerHealth.alignment = TextAnchor.MiddleLeft;

            var tip = TipBubble(header, "Vitals Tooltip", -429, -114, 348, 76);
            var detail = Label(tip.transform, "", 0, TipTextLift, 328, 66, 17, Paper);
            tip.gameObject.SetActive(false);
            int slot = 0;
            for (int i = 0; i < RelicCatalog.Length; i++)
            {
                var item = RelicCatalog[i];
                if (!relic.HasFlag(item.id)) continue;
                var badge = RelicArtwork(header, item.id, -601 + 36 * slot++, -60, 32);
                Hint(badge, $"{item.name}\n{item.description}");
            }

            void Hint(Image hit, string description)
            {
                AddEvent(hit.gameObject, EventTriggerType.PointerEnter, _ =>
                {
                    detail.text = description;
                    tip.gameObject.SetActive(true);
                    tip.transform.SetAsLastSibling();
                });
                AddEvent(hit.gameObject, EventTriggerType.PointerExit, _ => tip.gameObject.SetActive(false));
            }
        }

        Button RunIconButton(string title, float x, float y, Action action, Transform parent)
        {
            var button = Button(title, x, y, 61, action, parent, rectangularFeedback: false);
            button.GetComponentInChildren<Text>().gameObject.SetActive(false);
            button.image.color = Color.clear;
            button.transition = Selectable.Transition.None;
            var icon = Panel(button.transform, "Control Artwork", 0, 0, 56, 49, Color.white);
            icon.sprite = HudArt(title == "暂停" ? "Settings" : "Deck");
            icon.preserveAspect = true;
            icon.raycastTarget = false;
            if (title != "暂停" && runDeck != null)
            {
                var badge = Panel(button.transform, "Deck Count Badge", 20, -12, 27, 27, Color.white);
                badge.sprite = HudArt("PileCounter");
                badge.preserveAspect = true;
                badge.raycastTarget = false;
                var count = Label(badge.transform, runDeck.Count.ToString(), 0, 2, 22, 21, 15, Paper);
                count.fontStyle = FontStyle.Bold;
                count.resizeTextForBestFit = true;
                count.resizeTextMinSize = 11;
                count.resizeTextMaxSize = 15;
                OutlineText(count);
            }
            AddEvent(button.gameObject, EventTriggerType.PointerEnter, _ => icon.color = new Color32(255, 218, 153, 255));
            AddEvent(button.gameObject, EventTriggerType.PointerExit, _ => icon.color = Color.white);
            var bubble = TipBubble(parent, title + "提示", x - 14, y - 45, 124, 32);
            Label(bubble.transform, title, 0, TipTextLift, 117, 29, 17, Paper);
            bubble.gameObject.SetActive(false);
            bool hovered = false;
            void UpdateBubble()
            {
                bool show = hovered && button.interactable;
                bubble.gameObject.SetActive(show);
                if (show) bubble.transform.SetAsLastSibling();
            }
            AddEvent(button.gameObject, EventTriggerType.PointerEnter, _ => { hovered = true; UpdateBubble(); });
            AddEvent(button.gameObject, EventTriggerType.PointerExit, _ => { hovered = false; UpdateBubble(); });
            return button;
        }

        void OpenPause()
        {
            if (room == RunRoom.None || busy || cancelAim != null || inspection != null) return;
            OpenOverlay("Pause Menu", parent =>
            {
                var ticket = Panel(parent, "Pause Ticket", 0, 5, 416, 520, Color.white);
                ticket.sprite = HudArt("PauseCabinetArtwork");
                RoomArrive(ticket.rectTransform, Vector2.down * 12, 0, .19f);
                ticket.raycastTarget = false;
                var heading = Label(ticket.transform, "放映暂停", 0, 163, 315, 56, 37, Paper);
                heading.fontStyle = FontStyle.Bold;
                heading.alignByGeometry = true;
                Panel(ticket.transform, "Title Rule", 0, 129, 170, 1, Brass).raycastTarget = false;
                PauseAction("继续", 88, () => closeBrowser(), "SettingsTabFocused");
                PauseAction("设置", 29, () => OpenPausePage(() => ShowPreferences("返回暂停菜单")));
                PauseAction("放映档案", -30, () => OpenPausePage(OpenArchive));
                if (developerRun)
                {
                    PauseAction("开发者工具", -104, () => { closeBrowser(); OpenDeveloperTools(); });
                    PauseAction("结束试映", -163, Lobby);
                }
                else
                {
                    PauseAction("放弃本局", -104, () =>
                    {
                        closeBrowser();
                        OpenRunConfirmation("放弃本局？", "本局进度和存档将被清除。", "确认放弃", () =>
                        {
                            RecordRun(RunOutcome.Abandoned, isBattle ? combat.Health : runHealth);
                            ClearRunSave();
                            Lobby();
                        }, OpenPause);
                    }, "SettingsResetArt");
                    PauseAction("保存并退出", -163, SaveRunAndReturnToLobby);
                }

                ArchiveBackButton(parent, "返回战斗", () => closeBrowser());

                void PauseAction(string title, float y, Action action, string artwork = "SettingsTabRest")
                {
                    var button = Button(title, 0, y, 280, action, ticket.transform, rectangularFeedback: false);
                    button.image.sprite = HudArt(artwork);
                    button.image.color = Color.white;
                    var colors = button.colors;
                    colors.normalColor = artwork == "SettingsResetArt" ? new Color32(249, 162, 152, 255) : new Color32(235, 221, 207, 255);
                    colors.highlightedColor = Color.white;
                    colors.pressedColor = new Color32(192, 174, 156, 255);
                    button.colors = colors;
                    var caption = button.GetComponentInChildren<Text>();
                    caption.color = Paper;
                    caption.alignByGeometry = true;
                    if (artwork == "SettingsTabFocused") caption.fontStyle = FontStyle.Bold;
                }
            });
        }

        void OpenPausePage(Action open)
        {
            closeBrowser();
            open();
            var closePage = closeBrowser;
            closeBrowser = () => { closePage(); OpenPause(); };
        }

        void OpenRunConfirmation(string title, string detail, string confirm, Action action, Action back)
        {
            OpenOverlay("Confirm Run Action", parent =>
            {
                var closeConfirmation = closeBrowser;
                var panel = Panel(parent, "Confirmation Artwork", 0, 6, 555, 300, Color.white);
                panel.sprite = HudArt("RunConfirmation");
                RoomArrive(panel.rectTransform, Vector2.down * 11, 0, .18f);
                panel.raycastTarget = false;

                var heading = Label(panel.transform, title, 0, 61, 470, 54, 31, Brass);
                heading.fontStyle = FontStyle.Bold;
                heading.alignByGeometry = true;
                var message = Label(panel.transform, detail, 0, 7, 452, 68, 20, Paper);
                message.resizeTextForBestFit = true;
                message.resizeTextMinSize = 16;
                message.resizeTextMaxSize = 20;

                ArchiveBackButton(parent, "取消", () => closeBrowser());
                ReplayButton("取消", -103, -72, 170, () => closeBrowser(), panel.transform);
                var confirmButton = ReplayButton(confirm, 103, -72, 170, () =>
                {
                    closeConfirmation();
                    action();
                }, panel.transform);
                confirmButton.image.sprite = HudArt("SettingsResetArt");
                if (back != null)
                    closeBrowser = () => { closeConfirmation(); back(); };
            });
        }

        void ClearRunSave()
        {
            if (developerRun) return;
            GameData.DeleteKey(RunSaveKey);
            GameData.Save();
        }

        void SaveRunAndReturnToLobby()
        {
            if (developerRun) { Lobby(); return; }
            CurrentRoomRecord.health = room == RunRoom.Combat ? combat.Health : runHealth;
            var saved = new SavedRun
            {
                room = room, encounter = encounterIndex, health = runHealth, relics = relic, deck = runDeck.ToArray(),
                runId = runId, characterId = runCharacterId, runSeconds = runSeconds, timeline = roomRecords.ToArray(),
                savedUtc = DateTime.UtcNow.Ticks, encounterOrder = encounterOrder, eventAct = eventAct, eventChoice = eventChoice,
                metrics = new[] { runWins, runElites, runBosses, runAdded, runRemoved, runUpgraded, runPurchased,
                    runRounds, runDamageDealt, runDamageTaken, runHealing, runAmmo }
            };
            switch (room)
            {
                case RunRoom.Combat:
                    saved.combat = combat.Capture();
                    saved.discardChoice = discardChoice;
                    saved.playerStatusOrder = playerOrder.ToArray();
                    saved.enemyStatusOrder = enemyOrder.ToArray();
                    break;
                case RunRoom.Reward:
                    saved.reward = battlePack.Candidates;
                    saved.rewardClaimed = battlePack.Claimed;
                    break;
                case RunRoom.Shop:
                    saved.supply = shopPacks[0].Candidates;
                    saved.refined = shopPacks[1].Candidates;
                    saved.supplyClaimed = shopPacks[0].Claimed;
                    saved.refinedClaimed = shopPacks[1].Claimed;
                    saved.shopRemaining = shop.Remaining;
                    saved.hasShopProfile = true;
                    saved.shopProfile = shopProfile;
                    saved.shopCurseTrade = shopCurseTrade;
                    saved.shopUsed = Enumerable.Range(0, 6).Select(shop.Used).ToArray();
                    saved.shopReceipt = shopReceipt;
                    break;
                case RunRoom.Treasure:
                    saved.treasureOffers = treasureOffers;
                    saved.treasureProfile = treasureProfile;
                    break;
            }
            GameData.SetString(RunSaveKey, JsonUtility.ToJson(saved));
            GameData.Save();
            Lobby();
        }

        static void RestoreStatusOrder(List<string> current, string[] saved)
        {
            if (saved == null) return;
            var ordered = saved.Where(current.Contains).Concat(current).Distinct().ToArray();
            current.Clear();
            current.AddRange(ordered);
        }

        void ResumeSavedRun()
        {
            lastRouteAct = -1;
            var saved = JsonUtility.FromJson<SavedRun>(GameData.GetString(RunSaveKey));
            runCharacterId = string.IsNullOrEmpty(saved.characterId) ? ProjectionistCharacterId : saved.characterId;
            encounterIndex = saved.encounter;
            encounterOrder = saved.encounterOrder?.Length == RunBattleCount ? saved.encounterOrder : null;
            eventAct = encounterOrder == null ? -1 : saved.eventAct;
            eventChoice = saved.eventChoice;
            runHealth = saved.health;
            relic = saved.relics;
            runDeck = saved.deck.ToList();
            runId = string.IsNullOrEmpty(saved.runId) ? Guid.NewGuid().ToString("N") : saved.runId;
            runSeconds = saved.runSeconds;
            roomRecords.Clear();
            if (saved.timeline != null) roomRecords.AddRange(saved.timeline);
            var metrics = saved.metrics;
            (runWins, runElites, runBosses, runAdded, runRemoved, runUpgraded, runPurchased,
                runRounds, runDamageDealt, runDamageTaken, runHealing, runAmmo) =
                (metrics[0], metrics[1], metrics[2], metrics[3], metrics[4], metrics[5], metrics[6],
                    metrics[7], metrics[8], metrics[9], metrics[10], metrics[11]);
            switch (saved.room)
            {
                case RunRoom.Combat:
                    combat = new Combat(saved.combat, CurrentEncounter, relic);
                    discardChoice = saved.discardChoice < combat.Hand.Count ? saved.discardChoice : -1;
                    RenderFight();
                    RestoreStatusOrder(playerOrder, saved.playerStatusOrder);
                    RestoreStatusOrder(enemyOrder, saved.enemyStatusOrder);
                    ReadStatuses(false);
                    ReadStatuses(true);
                    break;
                case RunRoom.Reward:
                    battlePack = new CardPack(saved.reward, saved.rewardClaimed);
                    ShowReward();
                    break;
                case RunRoom.Shop:
                    shop = new ShopStock(saved.shopUsed, saved.shopRemaining);
                    shopProfile = saved.shopProfile;
                    shopCurseTrade = !saved.hasShopProfile || saved.shopCurseTrade;
                    shopPacks = new[] { new CardPack(saved.supply, saved.supplyClaimed),
                        new CardPack(saved.refined, saved.refinedClaimed) };
                    shopReceipt = saved.shopReceipt;
                    ShowShop();
                    break;
                case RunRoom.Treasure:
                    treasureOffers = saved.treasureOffers;
                    treasureProfile = saved.treasureProfile;
                    ShowTreasure();
                    break;
                case RunRoom.Rest:
                    ShowRest();
                    break;
                case RunRoom.Intermission:
                    ShowIntermission();
                    break;
                case RunRoom.Event:
                    ShowRouteEvent();
                    break;
            }
        }

        static readonly Color ModalShade = new Color(0, 0, 0, .84f);

        void OpenOverlay(string name, Action<Transform> content)
        {
            if (inspection != null) return;
            PlayCue("Panel", .43f);
            var previousFocus = EventSystem.current.currentSelectedGameObject;
            EventSystem.current.SetSelectedGameObject(null);
            var surface = Panel(stage, name, 0, 0, 1280, 720, ModalShade);
            inspection = surface.gameObject;
            RevealSurface(surface.rectTransform);
            updateEnemyHover?.Invoke();
            closeBrowser = () =>
            {
                RetireSurface(surface.rectTransform);
                inspection = null;
                closeBrowser = null;
                if (isBattle && !combat.ChoosingDiscard) Refresh();
                if (previousFocus != null && previousFocus.activeInHierarchy)
                    EventSystem.current.SetSelectedGameObject(previousFocus);
            };
            content(surface.transform);
        }

        RectTransform aimOverlay, aimTarget;
        AimTrail aimTrail;
        RawImage aimArrowhead;
        Coroutine aimLockMotion;
        bool aimLocked;
        CanvasGroup aimLockGroup;

        void DrawAim(Vector2 start, Vector2 end, bool locked)
        {
            var actor = enemyArt != null ? enemyArt.rectTransform : target;
            if (aimOverlay == null)
            {
                aimOverlay = Rect(stage, "Attack Aim", 0, 0, 1280, 720);
                aimTrail = Rect(aimOverlay, "Aim Trail", 0, 0, 1280, 720).gameObject.AddComponent<AimTrail>();
                aimTrail.raycastTarget = false;
                aimArrowhead = Picture(aimOverlay, "UI/Screening/AimArrowhead", 0, 0, 44, 35,
                    new Rect(.34f, .315f, .31f, .37f), Color.white);
                aimTarget = Rect(aimOverlay, "Target Lock", 0, 0, 0, 0);
                aimTarget.gameObject.SetActive(false);
                aimLockGroup = aimTarget.gameObject.AddComponent<CanvasGroup>();
                aimLockGroup.blocksRaycasts = false;

                var halfSize = actor.sizeDelta * .5f;
                foreach (int x in new[] { -1, 1 })
                    foreach (int y in new[] { -1, 1 })
                        Picture(aimTarget, "UI/Screening/AimTarget", x * halfSize.x, y * halfSize.y,
                            24, 24, new Rect(x < 0 ? .04f : .75f, y < 0 ? .04f : .75f, .21f, .21f), Color.white);
            }

            if (locked) aimTarget.anchoredPosition = actor.anchoredPosition;
            if (aimLocked != locked)
            {
                aimLocked = locked;
                if (aimLockMotion != null) StopCoroutine(aimLockMotion);
                aimLockMotion = null;
                aimTarget.localScale = Vector3.one;
                if (locked)
                {
                    PlayCue("AimLock", .52f, .22f, .16f);
                    aimTarget.gameObject.SetActive(true);
                    AnimateHud(aimTarget, .10f, t => aimLockGroup.alpha = Mathf.Lerp(.72f, 1, t));
                    if (!quietMotion) aimLockMotion = StartCoroutine(SettleAimTarget());
                }
                else
                {
                    AnimateHud(aimTarget, .08f, t =>
                    {
                        aimLockGroup.alpha = 1 - t;
                        if (t >= 1) aimTarget.gameObject.SetActive(false);
                    });
                }
            }

            float length = Vector2.Distance(start, end);
            var control = Vector2.Lerp(start, end, .52f) + Vector2.up * Mathf.Min(86, length * .23f);
            aimTrail.SetPath(start, control, end, locked);
            if (aimArrowhead != null)
            {
                var tangent = (end - control).normalized;
                aimArrowhead.gameObject.SetActive(length > 12);
                aimArrowhead.rectTransform.anchoredPosition = end - tangent * 11;
                aimArrowhead.rectTransform.localRotation =
                    Quaternion.Euler(0, 0, Mathf.Atan2(tangent.y, tangent.x) * Mathf.Rad2Deg);
                aimArrowhead.color = locked ? Color.white : new Color(.82f, .81f, .78f, .88f);
            }
            MarkAimedChamber(true);
        }

        System.Collections.IEnumerator SettleAimTarget()
        {
            const float duration = .14f;
            for (float elapsed = 0; elapsed < duration; elapsed += Time.unscaledDeltaTime)
            {
                float remaining = 1 - elapsed / duration;
                aimTarget.localScale = Vector3.one * (1 + .12f * remaining * remaining);
                yield return null;
            }
            aimTarget.localScale = Vector3.one;
            aimLockMotion = null;
        }

        void ResetAimVisuals()
        {
            if (aimLockMotion != null) StopCoroutine(aimLockMotion);
            aimLockMotion = null;
            if (aimOverlay != null)
            {
                StopHudMotion(aimTarget);
                aimOverlay.gameObject.SetActive(false);
                Destroy(aimOverlay.gameObject);
            }
            aimOverlay = aimTarget = null;
            aimLocked = false;
            aimLockGroup = null;
            aimTrail = null;
            aimArrowhead = null;
            if (isBattle) MarkAimedChamber(false);
        }

        bool ClearDiscardSelection()
        {
            if (!isBattle || busy || inspection != null || !combat.ChoosingDiscard || discardChoice < 0) return false;
            discardChoice = -1;
            ShowDiscard();
            return true;
        }

        IEnumerable<Card> DrawPileListing() => combat.DrawPile.OrderBy(card => card.name).ThenBy(card => card.upgraded);

        void ResetRunReport()
        {
            runWins = runElites = runBosses = runAdded = runRemoved = runUpgraded = runPurchased = 0;
            runRounds = runDamageDealt = runDamageTaken = runHealing = runAmmo = 0;
        }

        void ShowRunReport(bool won)
        {
            Backdrop("backdrop", new Color(.33f, .33f, .33f));
            Picture(stage, "UI/Screening/DeckRegisterArtwork", 0, 0, 1170, 658,
                new Rect(0, 0, 1, 1), Color.white);
            var artwork = Picture(stage, "UI/Screening/RunReportArtwork", -384, 0, 330, 528,
                new Rect(0, 0, 1, 1), won ? Color.white : new Color32(183, 158, 146, 255));
            FitEnemyTexture(artwork, 330, 528);
            string outcome = won ? "三幕通关" : "放映中断";
            Color accent = won ? new Color32(235, 192, 125, 255) : new Color32(232, 155, 143, 255);
            var heading = Label(stage, outcome, 160, 231, 650, 68, 48, accent);
            heading.fontStyle = FontStyle.Bold;
            RoomArrive(heading.rectTransform, Vector2.down * 14, 0, .24f);
            if (artwork != null) RoomArrive(artwork.rectTransform, Vector2.left * 16, .035f, .27f);
            Label(stage, $"第 {Act + 1} 幕 · {ActName} · 第 {BattleInAct + 1} 场", 160, 174, 650, 38, 21, Paper);
            var sections = new[]
            {
                ("放映进度", new[] { ("胜场", $"{runWins} / {RunBattleCount}"), ("精英", $"{runElites}"),
                    ("首领", $"{runBosses}"), ("经过回合", $"{runRounds}") }),
                ("战斗表现", new[] { ("造成伤害", $"{runDamageDealt}"), ("受到伤害", $"{runDamageTaken}"),
                    ("恢复生命", $"{runHealing}"), ("发射子弹", $"{runAmmo}") }),
                ("牌组变化", new[] { ("加入卡牌", $"{runAdded}"), ("移除卡牌", $"{runRemoved}"),
                    ("升级卡牌", $"{runUpgraded}"), ("器材桌兑换", $"{runPurchased}") })
            };
            for (int i = 0; i < sections.Length; i++)
            {
                float x = 160 + (i - 1) * 236;
                var (section, metrics) = sections[i];
                var box = Panel(stage, "Run Metric Section", x, 14, 218, 230, new Color32(16, 12, 11, 180));
                box.raycastTarget = false;
                RoomArrive(box.rectTransform, Vector2.down * 13, .085f + i * .055f);
                Label(box.transform, section, 0, 82, 194, 32, 21, accent).fontStyle = FontStyle.Bold;
                Panel(box.transform, "Section Rule", 0, 57, 182, 1, Brass).raycastTarget = false;
                for (int row = 0; row < metrics.Length; row++)
                {
                    var (name, value) = metrics[row];
                    float y = 35 - row * 37;
                    Label(box.transform, name, -27, y, 104, 30, 17, Paper).alignment = TextAnchor.MiddleLeft;
                    var number = Label(box.transform, value, 44, y, 92, 30, 20, Paper);
                    number.alignment = TextAnchor.MiddleRight;
                    number.fontStyle = FontStyle.Bold;
                    number.horizontalOverflow = HorizontalWrapMode.Overflow;
                    if (int.TryParse(value, out int metric)) RevealReportValue(number, metric, .14f + i * .055f + row * .025f);
                }
            }
            Label(stage, $"生命 {combat.Health} / 48 · 牌组 {runDeck.Count} 张", 160, -133, 680, 40, 21, Paper);
            if (relic != Relic.None) Label(stage, RelicList(), 160, -171, 690, 32, 17, Brass);
            ReplayButton("查看牌组", -76, -231, 175, () => InspectCards("本局牌组", runDeck, false), stage).image.sprite = HudArt("SettingsTabRest");
            ReplayButton("放映回顾", 160, -231, 175, () => OpenRunReplay(roomRecords.ToArray(), outcome), stage).image.sprite = HudArt("SettingsTabFocused");
            ReplayButton("回到片头", 396, -231, 175, Lobby, stage).image.sprite = HudArt("SettingsTabRest");
            if (developerRun)
                DeveloperButton("开发者工具", 455, 274, 146, () => OpenDeveloperTools(), stage);
        }
    }

}

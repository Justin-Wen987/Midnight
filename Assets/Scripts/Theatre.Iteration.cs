using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Midnight
{
    public sealed partial class Theatre
    {
        const int EditHealthCost = 5, ReshootRecovery = 13, TrialHealthCost = 4;
        static readonly string[] RouteEventNames = { "散场后的剪辑台", "临时补拍", "试映样片", "最后一卷", "不合规格的零件" };
        const int RunBattleCount = 12;
        const int VariantsPerAct = 2;
        static int EncounterAct(int index) => index < RunBattleCount ? index / BattlesPerAct :
            (index - RunBattleCount) / VariantsPerAct;
        int shopProfile, treasureProfile;
        bool shopCurseTrade;
        int ShopRecovery => shopProfile == 1 ? 11 : shopProfile == 2 ? 6 : 8;
        int[] encounterOrder;
        int eventAct = -1, eventChoice;
        Encounter CurrentEncounter => encounters[encounterOrder == null ? encounterIndex : encounterOrder[encounterIndex]];

        void RollRoute()
        {
            encounterOrder = new int[RunBattleCount];
            var random = RewardRandom();
            for (int act = 0; act < ActNames.Length; act++)
            {
                int start = act * BattlesPerAct;
                int variant = RunBattleCount + act * VariantsPerAct;
                var ordinary = new[] { start, start + 1, variant }.OrderBy(_ => random.Next()).ToArray();
                encounterOrder[start] = ordinary[0];
                encounterOrder[start + 1] = ordinary[1];
                encounterOrder[start + 2] = random.Next(2) == 0 ? start + 2 : variant + 1;
                encounterOrder[start + 3] = start + 3;
            }
            eventAct = UnityEngine.Random.Range(0, ActNames.Length);
            eventChoice = UnityEngine.Random.Range(0, RouteEventNames.Length);
        }

        void ShowRouteEvent()
        {
            if (eventChoice >= 3)
            {
                ShowSupplyEvent();
                return;
            }
            bool cut = eventChoice == 0;
            bool trial = eventChoice == 2;
            DrawRoomScene(RunRoom.Event, cut ? "EditingRoom" : trial ? "TrialScreeningRoom" : "ReshootRoom", RouteEventNames[eventChoice]);
            var notice = Panel(stage, "Event Choice", 156, 7, 635, 235, new Color32(17, 11, 11, 145));
            notice.raycastTarget = false;
            Label(notice.transform, cut ? $"支付 {EditHealthCost} 点生命，从牌组移除 1 张牌。" :
                trial ? $"支付 {TrialHealthCost} 点生命，从 3 张升级牌中选 1 张。" :
                $"将 1 张「废片」加入牌组，回复最多 {ReshootRecovery} 点生命。",
                0, 55, 560, 48, 23, Paper);
            int recovery = Math.Min(ReshootRecovery, 48 - runHealth);
            bool available = cut ? runHealth > EditHealthCost && runDeck.Count > 1 : trial ? runHealth > TrialHealthCost : recovery > 0;
            string status = cut || trial ? $"当前生命 {runHealth} / 48" : $"本次可回复 {recovery} 点生命";
            if (!available && cut) status = runHealth <= EditHealthCost ? "生命不足" : "牌组至少要保留 1 张牌";
            if (!available && trial) status = "生命不足";
            if (!available && !cut && !trial) status = "生命已满";
            Label(notice.transform, status, 0, 7, 510, 33, 18, Brass);
            var accept = ReplayButton(cut ? "挑选要剪掉的牌" : trial ? "查看样片" : "接下补拍", -139, -66, 235, cut ? () => ShowEventRemoval(1, -1) : () =>
            {
                if (roomAction != null) return;
                if (trial)
                {
                    var ids = new[] { "C25", "C26", "C27" };
                    var pack = new CardPack(ids.Select(id => cards.Single(c => c.id == id).Upgrade()));
                    ShowPack(RouteEventNames[2], pack, card =>
                    {
                        runHealth -= TrialHealthCost;
                        runDeck.Add(card);
                        runAdded++;
                        TrackDecision($"试映样片 · 支付 {TrialHealthCost} 生命，加入", card);
                        EnterTreasure();
                    }, ShowRouteEvent);
                    return;
                }
                var card = cards.Single(c => c.effect == "curse");
                if (!quietMotion)
                    StartCoroutine(FlyCard(RoomCard(card, new Vector2(310, 18), .80f),
                        DeckRegisterPoint, CardFlight.ToDraw, bend: -50));
                RefillRoomVitals(runHealth, runHealth + recovery, new Vector2(-353, -35));
                RoomFlash(RoomLight, new Vector2(-346, 5), new Vector2(395, 253), new Color(1, .91f, .72f), .35f, -12);
                RunRoomAction(.44f, () =>
                {
                    runDeck.Add(card);
                    runAdded++;
                    runHealth += recovery;
                    runHealing += recovery;
                    TrackDecision($"补拍 · 回复 {recovery} 生命，加入", card);
                    EnterTreasure();
                });
            }, notice.transform);
            accept.image.sprite = HudArt("SettingsTabFocused");
            accept.interactable = available;
            ReplayButton("离开", 139, -66, 235, () => { TrackDecision("离开事件"); EnterTreasure(); }, notice.transform)
                .image.sprite = HudArt("SettingsTabRest");
        }

        void ShowSupplyEvent()
        {
            bool upgrade = eventChoice == 3;
            DrawRoomScene(RunRoom.Event, upgrade ? "EditingRoom" : "EquipmentRoom", RouteEventNames[eventChoice]);
            int index = runDeck.FindIndex(card => upgrade ? !card.upgraded && card.effect != "curse" : card.type == "装填");
            int recovery = Math.Min(7, 48 - runHealth);
            var card = index >= 0 ? runDeck[index] : null;
            string offer = card == null ? "牌组里没有符合条件的牌。" : upgrade ?
                $"支付 3 点生命，升级「{card.name}」。" : $"移除「{card.name}」，回复 {recovery} 点生命。";
            Label(stage, offer, 156, 60, 580, 76, 23, Paper);
            var accept = ReplayButton(upgrade ? "留下最后一卷" : "拆下零件", 20, -55, 230, () =>
            {
                RunRoomAction(.25f, () =>
                {
                    if (upgrade)
                    {
                        runHealth -= 3;
                        runDeck[index] = card.Upgrade();
                        runUpgraded++;
                        TrackDecision("最后一卷 · 支付 3 生命并升级", runDeck[index]);
                    }
                    else
                    {
                        runDeck.RemoveAt(index);
                        runRemoved++;
                        runHealth += recovery;
                        runHealing += recovery;
                        TrackDecision($"零件交换 · 回复 {recovery} 生命并移除", card);
                    }
                    EnterTreasure();
                });
            }, stage);
            accept.image.sprite = HudArt("SettingsTabFocused");
            accept.interactable = card != null && (upgrade ? runHealth > 3 : recovery > 0 && runDeck.Count > 1);
            ReplayButton("离开", 296, -55, 210, () => { TrackDecision("离开事件"); EnterTreasure(); }, stage)
                .image.sprite = HudArt("SettingsTabRest");
        }

        void ShowEventRemoval(float scroll, int selected)
        {
            DrawRoomScene(RunRoom.Event, "EditingRoom", "选择一张牌剪掉");
            var content = Rect(stage, "Editing Deck", 156, 0, 690, 480);
            var grid = CardGrid(content, runDeck, -21, 352, scroll, choose: (index, position) => ShowEventRemoval(position, index),
                selected: selected, width: 690, columns: 4, cardScale: .87f, firstRowCenter: 105);
            ReplayButton("返回", 2, -256, 160, ShowRouteEvent, stage).image.sprite = HudArt("SettingsTabRest");
            if (selected < 0) return;
            ReplayButton($"支付 {EditHealthCost} 生命并移除", 317, -256, 235, () =>
            {
                if (roomAction != null) return;
                var removed = runDeck[selected];
                var cardSlot = (RectTransform)grid.content.GetChild(selected);
                var location = stage.InverseTransformPoint(cardSlot.position);
                cardSlot.gameObject.SetActive(false);
                RefillRoomVitals(runHealth, runHealth - EditHealthCost, new Vector2(-353, -35));
                RoomCardRemoved(removed, location, .87f, true, () =>
                {
                    runHealth -= EditHealthCost;
                    runRemoved++;
                    TrackDecision($"支付 {EditHealthCost} 生命并移除", removed);
                    runDeck.RemoveAt(selected);
                    EnterTreasure();
                });
            }, stage).image.sprite = HudArt("SettingsTabFocused");
        }

        void MarkAimedChamber(bool active)
        {
            if (aimedShell != null)
                aimedShell.gameObject.SetActive(active && combat.Ammo.Count > 0);
        }

        static readonly (string name, string rules)[] StatusRules =
        {
            ("易伤", "每段直接伤害 ×1.5，向下取整。施加时累加，敌方回合开始减 1 层。"),
            ("压制", "每段子弹直接伤害 −1，最低为 1，再结算易伤。重复施加时取较高层数，敌方回合开始减 1 层。"),
            ("灼烧", "敌方行动前按当前层数扣除生命，无视格挡，随后减 1 层。燃烧弹首次命中叠加 2 层，上限 6 层。")
        };

        static string ExplainStatuses(string source) => string.Join("\n", StatusRules.Where(rule => source.Contains(rule.name))
            .Select(rule => $"{rule.name} · {rule.rules}"));

        void WireBattleStatus(Text source, float x)
        {
            var tooltip = TipBubble(stage, "Status Tooltip", x, 35, 360, 108);
            var text = Label(tooltip.transform, "", 0, TipTextLift, 338, 101, 16, Paper);
            tooltip.gameObject.SetActive(false);
            source.raycastTarget = true;
            AddEvent(source.gameObject, EventTriggerType.PointerEnter, _ =>
            {
                text.text = ExplainStatuses(source.text);
                if (text.text.Length == 0) return;
                tooltip.transform.SetAsLastSibling();
                tooltip.gameObject.SetActive(true);
            });
            AddEvent(source.gameObject, EventTriggerType.PointerExit, _ => tooltip.gameObject.SetActive(false));
        }

        string UpgradeChanges(Card before, Card after)
        {
            var changes = new List<string>();
            void Change(string name, int from, int to)
            {
                if (from != to) changes.Add($"{name} {from} → {to}");
            }
            Change("耗能", before.cost, after.cost);
            Change("格挡", before.block, after.block);
            Change("单段伤害", 4 + before.shotBonus, 4 + after.shotBonus);
            Change("易伤层数", before.expose, after.expose);
            Change(before.effect == "shot" ? "攻击次数" : before.effect == "draw" ? "抽牌数" : "装填数", before.amount, after.amount);
            return string.Join("\n", changes);
        }

        void AddResumePreview(Button button)
        {
            var saved = JsonUtility.FromJson<SavedRun>(GameData.GetString(RunSaveKey));
            string time = saved.savedUtc == 0 ? "保存时间未记录" :
                new DateTime(saved.savedUtc, DateTimeKind.Utc).ToLocalTime().ToString("yyyy-MM-dd HH:mm");
            string location = saved.room switch
            {
                RunRoom.Reward => "战后奖励", RunRoom.Shop => "器材桌", RunRoom.Event => "事件",
                RunRoom.Treasure => "宝箱", RunRoom.Rest => "休息", RunRoom.Intermission => "幕间",
                _ => encounters[saved.encounterOrder == null ? saved.encounter : saved.encounterOrder[saved.encounter]].name
            };
            var popup = Panel(stage, "Resume Preview", -39, 29, 306, 84, Color.white);
            popup.sprite = HudArt("ResumePreviewArtwork");
            popup.raycastTarget = false;
            int health = saved.room == RunRoom.Combat ? saved.combat.health : saved.health;
            var progress = Label(popup.transform, $"{ActNames[saved.encounter / BattlesPerAct]} · {location}",
                0, 15, 270, 30, 20, Brass);
            progress.fontStyle = FontStyle.Bold;
            progress.alignByGeometry = true;
            Label(popup.transform, time, -52, -14, 160, 24, 15, Paper).alignByGeometry = true;
            var heart = Panel(popup.transform, "Saved Health Heart", 52, -14, 17, 15, Color.white);
            heart.sprite = HudArt("Heart");
            heart.preserveAspect = true;
            heart.raycastTarget = false;
            Label(popup.transform, $"{health}/48", 99, -14, 66, 24, 16, Paper).alignByGeometry = true;
            popup.gameObject.SetActive(false);
            Coroutine fade = null;
            AddEvent(button.gameObject, EventTriggerType.PointerEnter, _ =>
            {
                popup.gameObject.SetActive(true);
                popup.transform.SetAsLastSibling();
                if (!quietMotion)
                    fade = StartCoroutine(OpeningReveal(popup.rectTransform, Vector2.zero, .15f));
            });
            AddEvent(button.gameObject, EventTriggerType.PointerExit, _ =>
            {
                if (fade != null) StopCoroutine(fade);
                fade = null;
                popup.gameObject.SetActive(false);
            });
        }
    }
}

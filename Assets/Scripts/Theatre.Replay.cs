using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Midnight
{
    public sealed partial class Theatre
    {
        [Serializable]
        sealed class RoomRecord
        {
            public RunRoom room;
            public int encounter, enteredHealth, health;
            public string enemyName;
            public Relic relics;
            public List<RoomDecision> decisions = new List<RoomDecision>();
        }

        [Serializable]
        sealed class RoomDecision
        {
            public string action, cardId;
            public bool upgraded;
        }

        readonly List<RoomRecord> roomRecords = new List<RoomRecord>();

        void TrackRoom(RunRoom current)
        {
            if (current == RunRoom.Reward) current = RunRoom.Combat;
            int health = room == RunRoom.Combat ? combat.Health : runHealth;
            var last = roomRecords.Count == 0 ? null : roomRecords[roomRecords.Count - 1];
            if (last != null)
            {
                last.health = health;
                if (last.room == current && last.encounter == encounterIndex) return;
            }
            roomRecords.Add(new RoomRecord { room = current, encounter = encounterIndex, enteredHealth = health, health = health,
                enemyName = current == RunRoom.Combat ? CurrentEncounter.name : null });
        }

        RoomRecord CurrentRoomRecord => roomRecords[roomRecords.Count - 1];

        void TrackDecision(string action, Card card = null)
        {
            CurrentRoomRecord.decisions.Add(new RoomDecision { action = action, cardId = card?.id, upgraded = card?.upgraded ?? false });
        }

        static string RoomName(RoomRecord point) => point.room switch
        {
            RunRoom.Shop => "器材桌", RunRoom.Treasure => "宝箱", RunRoom.Rest => "休息",
            RunRoom.Intermission => "幕间", RunRoom.Event => "事件",
            _ => point.encounter % BattlesPerAct == 3 ? "首领" : point.encounter % BattlesPerAct == 2 ? "精英" : "战斗"
        };

        Image DrawLink(Transform parent, Vector2 from, Vector2 to, Color color, bool arrow = false)
        {
            var delta = to - from;
            if (delta.sqrMagnitude < .01f) return null;
            var center = (from + to) * .5f;
            var rule = Panel(parent, "Link", center.x, center.y, delta.magnitude + 1, 2.5f, color);
            rule.raycastTarget = false;
            rule.rectTransform.localRotation = Quaternion.Euler(0, 0, Mathf.Atan2(delta.y, delta.x) * Mathf.Rad2Deg);
            if (!arrow) return rule;
            var tip = Label(parent, "›", to.x, to.y, 22, 30, 24, color);
            tip.rectTransform.localRotation = rule.rectTransform.localRotation;
            return rule;
        }

        void HistoryHealth(Transform parent, float x, float y, string value)
        {
            var heart = Panel(parent, "History Heart", x - 42, y, 25, 22, Color.white);
            heart.sprite = HudArt("Heart");
            heart.raycastTarget = false;
            var number = Label(parent, value, x + 16, y, 84, 28, 19, new Color32(235, 126, 111, 255));
            number.fontStyle = FontStyle.Bold;
            OutlineText(number);
        }

        Button ReplayButton(string title, float x, float y, float width, Action click, Transform parent)
        {
            var button = Button(title, x, y, width, click, parent, rectangularFeedback: false);
            button.image.sprite = HudArt("CatalogFilter");
            button.image.color = Color.white;
            var colors = button.colors;
            colors.normalColor = new Color32(213, 196, 174, 255);
            colors.highlightedColor = Color.white;
            colors.pressedColor = new Color32(201, 151, 98, 255);
            colors.disabledColor = new Color32(122, 111, 102, 145);
            button.colors = colors;
            var label = button.GetComponentInChildren<Text>();
            label.color = Paper;
            label.fontSize = 17;
            label.rectTransform.anchoredPosition = new Vector2(0, 2);
            return button;
        }

        void OpenRunReplay(RoomRecord[] points, string outcome)
        {
            OpenOverlay("Run Timeline", parent => DrawRunReplay(parent, points, outcome, "返回结算", () => closeBrowser(), true));
        }

        void DrawRunReplay(Transform parent, RoomRecord[] points, string outcome, string back, Action close,
            bool animate = false, int selectedRoom = -1, Action<int> restore = null)
        {
            if (restore == null) ArchivePage(parent, "放映回顾 · " + outcome, back, close);
            if (points == null || points.Length == 0)
            {
                Label(parent, "暂无节点记录", 0, 89, 520, 52, 23, ArchiveMuted);
                return;
            }

            var chart = Panel(parent, "Health Timeline", 0, 87, 1132, 258, Color.white);
            chart.sprite = HudArt("HistoryTimeline");
            chart.raycastTarget = false;
            float Step(int i) => -496 + 1010f * (i + 1) / (points.Length + 1);
            float Level(int health) => -68 + Mathf.Clamp(health, 0, 48) * 2.9f;
            foreach (int health in new[] { 0, 12, 24, 36, 48 })
            {
                var y = Level(health);
                Label(chart.transform, health.ToString(), -527, y, 43, 23, 14, ArchiveMuted);
                DrawLink(chart.transform, new Vector2(-492, y), new Vector2(521, y), ArchiveWood);
            }
            var detail = Rect(parent, "Room Decisions", 0, -140, 1060, 190);
            var plotted = new GameObject[points.Length];
            var buttons = new Button[points.Length];
            var nodes = new Image[points.Length];
            var positions = new Vector2[points.Length];
            var segments = new RectTransform[points.Length];
            var eventIcons = new List<Image>[points.Length];
            var previous = new Vector2(-496, Level(points[0].enteredHealth));
            var marker = Picture(chart.transform, "Actors/ProjectionistPortrait", 0, 0, 29, 29, new Rect(0, 0, 1, 1), Color.white);
            marker.raycastTarget = false;
            int pinnedRoom = selectedRoom < 0 ? points.Length - 1 : Mathf.Min(selectedRoom, points.Length - 1);
            int shownRoom = -1;
            bool inspectedDuringReveal = false;
            for (int i = 0; i < points.Length; i++)
            {
                int index = i;
                var position = new Vector2(Step(i), Level(points[i].health));
                positions[i] = position;
                var mark = Rect(chart.transform, "Room Point", 0, 0, 1132, 243);
                plotted[i] = mark.gameObject;
                segments[i] = DrawLink(mark, previous, position, new Color32(224, 132, 114, 255)).rectTransform;
                nodes[i] = Panel(mark, "Health Point", position.x, position.y, 11, 11, Paper);
                nodes[i].raycastTarget = false;
                nodes[i].rectTransform.localRotation = Quaternion.Euler(0, 0, 45);
                float width = Mathf.Min(82, 970f / points.Length);
                var roomButton = Button(RoomName(points[i]), position.x, -94, width,
                    () => PinRoom(index), mark);
                roomButton.GetComponent<RectTransform>().sizeDelta = new Vector2(width, 30);
                roomButton.GetComponentInChildren<Text>().gameObject.SetActive(false);
                DrawRouteIcon(roomButton.transform, RoomName(points[i]), 0, Mathf.Min(29, width - 2));
                buttons[i] = roomButton;
                var pointHit = Panel(mark, "Inspect Health Point", position.x, 4, 1010f / (points.Length + 1), 164, Color.clear);
                AddEvent(pointHit.gameObject, EventTriggerType.PointerClick, _ => PinRoom(index), clickFeedback: false);
                foreach (var hit in new[] { pointHit.gameObject, roomButton.gameObject })
                {
                    AddEvent(hit, EventTriggerType.PointerEnter, _ =>
                    {
                        inspectedDuringReveal = true;
                        ShowRoom(index);
                    });
                    AddEvent(hit, EventTriggerType.PointerExit, _ => ShowRoom(pinnedRoom));
                }
                var point = points[i];
                var decisions = point.decisions ?? new List<RoomDecision>();
                var added = decisions.Where(d => !string.IsNullOrEmpty(d.cardId) &&
                    d.action?.Contains("移除") != true && d.action != "升级").ToArray();
                var upgraded = decisions.Where(d => d.action == "升级").ToArray();
                var removed = decisions.Where(d => d.action?.Contains("移除") == true).ToArray();
                var relics = RelicCatalog.Where(item => point.relics.HasFlag(item.id)).ToArray();
                int healing = 0;
                foreach (var decision in decisions)
                {
                    var match = System.Text.RegularExpressions.Regex.Match(decision.action ?? "", @"回复\s*(\d+)\s*生命");
                    if (match.Success && int.TryParse(match.Groups[1].Value, out int amount)) healing += amount;
                }
                if (healing == 0) healing = Mathf.Max(0, point.health - point.enteredHealth);
                var labels = new List<(string title, string art, int amount, string detail)>();
                if (relics.Length > 0)
                    labels.Add(("获得遗物", "HistoryRelic", relics.Length,
                        string.Join("\n", relics.Select(item => item.name + " · " + item.description))));
                AddCardEvents("获得卡牌", "HistoryGainCard", added);
                AddCardEvents("升级卡牌", "HistoryUpgrade", upgraded);
                AddCardEvents("移除卡牌", "HistoryRemove", removed);
                if (healing > 0)
                    labels.Add(("恢复生命", "HistoryHeal", healing, $"+{healing} 生命"));

                eventIcons[i] = new List<Image>();
                if (labels.Count > 0)
                    DrawLink(mark, position, new Vector2(position.x, 76), new Color32(179, 133, 88, 110));
                int columns = Mathf.Min(labels.Count, labels.Count > 2 ? 3 : 2);
                for (int eventIndex = 0; eventIndex < labels.Count; eventIndex++)
                {
                    var entry = labels[eventIndex];
                    float size = Mathf.Min(33, width / columns);
                    float badgeX = position.x + (eventIndex % columns - (columns - 1) * .5f) * size;
                    float badgeY = labels.Count > 3 ? 109 - eventIndex / columns * 24 : 102;
                    var badge = Button(entry.title, badgeX, badgeY, size, () => PinRoom(index), mark,
                        rectangularFeedback: false);
                    badge.image.color = Color.clear;
                    badge.transition = Selectable.Transition.None;
                    badge.GetComponent<RectTransform>().sizeDelta = new Vector2(size, labels.Count > 3 ? 23 : 33);
                    badge.GetComponentInChildren<Text>().gameObject.SetActive(false);
                    var icon = Panel(badge.transform, "Timeline Event Artwork", 0, 0, size - 1,
                        labels.Count > 3 ? 22 : 32, Color.white);
                    icon.sprite = HudArt(entry.art);
                    icon.preserveAspect = true;
                    icon.raycastTarget = false;
                    eventIcons[i].Add(icon);
                    if (entry.amount > 1 || entry.art == "HistoryHeal")
                    {
                        var count = Panel(badge.transform, "Timeline Event Count", size * .32f, -8, 16, 16, Color.white);
                        count.sprite = HudArt("PileCounter");
                        count.raycastTarget = false;
                        OutlineText(Label(count.transform, entry.amount.ToString(), 0, 1, 15, 15, 10, Paper));
                    }
                    var (tip, tipTitle, tipDetail) = HudTooltip(parent, "Timeline Event Tooltip",
                        Mathf.Clamp(badgeX, -428, 428), 154, 305, 125);
                    tipTitle.text = entry.title;
                    tipDetail.text = entry.detail;
                    tipDetail.resizeTextForBestFit = true;
                    tipDetail.resizeTextMinSize = 12;
                    tipDetail.resizeTextMaxSize = 16;
                    FitTip(tip, tipTitle, tipDetail, 305, 125);
                    AddEvent(badge.gameObject, EventTriggerType.PointerEnter, _ =>
                    {
                        HoverRoom(index);
                        tip.transform.SetAsLastSibling();
                        tip.gameObject.SetActive(true);
                    });
                    AddEvent(badge.gameObject, EventTriggerType.PointerExit, _ =>
                    {
                        tip.gameObject.SetActive(false);
                        ShowRoom(pinnedRoom);
                    });
                }

                void AddCardEvents(string title, string asset, RoomDecision[] changes)
                {
                    if (changes.Length == 0) return;
                    string names = string.Join("、", changes.Select(change =>
                    {
                        var known = cards.FirstOrDefault(candidate => candidate.id == change.cardId);
                        return known == null ? change.action : known.name + (change.upgraded ? "＋" : "");
                    }));
                    labels.Add((title, asset, changes.Length, names));
                }
                previous = position;
            }
            marker.transform.SetAsLastSibling();
            ShowRoom(pinnedRoom);
            if (animate && !quietMotion) StartCoroutine(Reveal());

            IEnumerator Reveal()
            {
                foreach (var item in plotted) item.SetActive(false);
                var from = new Vector2(-496, Level(points[0].enteredHealth));
                float segmentTime = Mathf.Clamp(1.25f / plotted.Length, .045f, .3f);
                for (int i = 0; i < plotted.Length; i++)
                {
                    if (chart == null || !chart.gameObject.activeInHierarchy) yield break;
                    plotted[i].SetActive(true);
                    var segment = segments[i];
                    var size = segment.sizeDelta;
                    for (float elapsed = 0; elapsed < segmentTime; elapsed += Time.unscaledDeltaTime)
                    {
                        if (chart == null || !chart.gameObject.activeInHierarchy) yield break;
                        if (inspectedDuringReveal)
                        {
                            segment.sizeDelta = size;
                            segment.anchoredPosition = (from + positions[i]) * .5f;
                            for (int j = i + 1; j < plotted.Length; j++) plotted[j].SetActive(true);
                            yield break;
                        }
                        float progress = Mathf.SmoothStep(0, 1, elapsed / segmentTime);
                        var end = Vector2.Lerp(from, positions[i], progress);
                        segment.sizeDelta = new Vector2(size.x * progress, size.y);
                        segment.anchoredPosition = (from + end) * .5f;
                        marker.rectTransform.anchoredPosition = end + new Vector2(-12, 12);
                        yield return null;
                    }
                    segment.sizeDelta = size;
                    segment.anchoredPosition = (from + positions[i]) * .5f;
                    from = positions[i];
                }
                if (!inspectedDuringReveal) ShowRoom(pinnedRoom);
            }

            void HoverRoom(int index)
            {
                inspectedDuringReveal = true;
                ShowRoom(index);
            }

            void Restore(int index)
            {
                if (restore != null) restore(index);
                else DrawRunReplay(parent, points, outcome, back, close, selectedRoom: index);
            }

            void PinRoom(int index)
            {
                inspectedDuringReveal = true;
                pinnedRoom = index;
                ShowRoom(index);
            }

            void ShowRoom(int index)
            {
                marker.rectTransform.anchoredPosition = positions[index] + new Vector2(-12, 12);
                if (shownRoom == index) return;
                shownRoom = index;
                Clear(detail);
                for (int i = 0; i < buttons.Length; i++)
                {
                    buttons[i].image.color = i == index ? new Color32(112, 75, 45, 255) : Ink;
                    nodes[i].color = i == index ? Brass : Paper;
                    foreach (var icon in eventIcons[i])
                        icon.color = i == index ? Color.white : new Color(.81f, .77f, .72f);
                }
                var point = points[index];
                var decisions = point.decisions ?? new List<RoomDecision>();
                string title = point.room == RunRoom.Combat
                    ? (string.IsNullOrEmpty(point.enemyName) ? encounters[point.encounter].name : point.enemyName) : RoomName(point);
                Label(detail, $"{ActNames[point.encounter / BattlesPerAct]} · {title}", -106, 73, 690, 36, 23, Brass);
                HistoryHealth(detail, 177, 73, $"{point.enteredHealth} → {point.health}");
                var rows = new List<(string text, string art, Action open)>();
                for (int i = 0; i < RelicCatalog.Length; i++)
                {
                    if (!point.relics.HasFlag(RelicCatalog[i].id)) continue;
                    int relicIndex = i;
                    rows.Add((RelicCatalog[i].name, "HistoryRelic",
                        () => ArchiveRelicDetail(parent, relicIndex, () => Restore(index))));
                }
                foreach (var decision in decisions)
                {
                    var baseCard = cards.FirstOrDefault(card => card.id == decision.cardId);
                    string art = decision.action?.Contains("移除") == true ? "HistoryRemove" :
                        decision.action == "升级" ? "HistoryUpgrade" :
                        !string.IsNullOrEmpty(decision.cardId) ? "HistoryGainCard" : null;
                    var recovery = System.Text.RegularExpressions.Regex.Match(decision.action ?? "", @"回复\s*(\d+)\s*生命");
                    if (baseCard == null)
                        rows.Add(recovery.Success ? ($"+{recovery.Groups[1].Value} 生命", "HistoryHeal", null) :
                            (decision.action, art, null));
                    else
                    {
                        var card = decision.upgraded ? baseCard.Upgrade() : baseCard;
                        string label = decision.action == "支付 6 生命并移除" ? $"{card.name} · −6 生命" : card.name;
                        rows.Add((label, art, () => PreviewArchiveCard(parent, card)));
                    }
                    if (recovery.Success && baseCard != null)
                        rows.Add(($"+{recovery.Groups[1].Value} 生命", "HistoryHeal", null));
                }
                if (point.health > point.enteredHealth && !rows.Any(row => row.art == "HistoryHeal"))
                    rows.Add(($"+{point.health - point.enteredHealth} 生命", "HistoryHeal", null));

                int decisionPage = 0;
                var entries = Rect(detail, "Decision Entries", 0, -33, 1050, 122);
                DrawDecisions();

                void DrawDecisions()
                {
                    Clear(entries);
                    RevealSurface(entries);
                    int start = decisionPage * 4;
                    for (int i = start; i < Math.Min(start + 4, rows.Count); i++)
                    {
                        var row = rows[i];
                        float x = ((i - start) % 2 - .5f) * 320;
                        float y = 32 - (i - start) / 2 * 45;
                        Transform host = entries;
                        if (row.open != null)
                        {
                            var button = Button(row.text, x, y, 300, row.open, entries, rectangularFeedback: false);
                            button.image.color = Color.clear;
                            button.transition = Selectable.Transition.None;
                            button.GetComponentInChildren<Text>().gameObject.SetActive(false);
                            host = button.transform;
                            x = y = 0;
                        }
                        if (row.art != null)
                        {
                            var icon = Panel(host, "Replay Detail Icon", x - 132, y, 27, 30, Color.white);
                            icon.sprite = HudArt(row.art);
                            icon.preserveAspect = true;
                            icon.raycastTarget = false;
                        }
                        var label = Label(host, row.text, x + 15, y, 253, 35, 17, Paper);
                        label.alignment = TextAnchor.MiddleLeft;
                        label.raycastTarget = false;
                        if (row.open != null)
                        {
                            AddEvent(host.gameObject, EventTriggerType.PointerEnter, _ => label.color = Brass);
                            AddEvent(host.gameObject, EventTriggerType.PointerExit, _ => label.color = Paper);
                        }
                    }
                    if (rows.Count > 4)
                    {
                        ReplayButton("上一页", -423, 3, 125, () => { decisionPage--; DrawDecisions(); }, entries).interactable = start > 0;
                        ReplayButton("下一页", 423, 3, 125, () => { decisionPage++; DrawDecisions(); }, entries).interactable =
                            start + 4 < rows.Count;
                    }
                }
            }
        }
    }
}

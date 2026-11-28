using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Midnight
{
    public sealed partial class Theatre
    {
        enum RunOutcome { Won, Lost, Abandoned }

        [Serializable]
        sealed class HistoryCard
        {
            public string name, rarity;
            public int copies;
            public Card snapshot;
        }

        [Serializable]
        sealed class RunEntry
        {
            public string id, character;
            public long finishedUtc;
            public float seconds;
            public RunOutcome outcome;
            public RunRoom stopRoom;
            public Relic relics;
            public int encounter, health, wins, rounds, dealt, taken;
            public HistoryCard[] deck;
            public RoomRecord[] timeline;
        }

        [Serializable]
        sealed class RunArchive
        {
            public List<RunEntry> runs = new List<RunEntry>();
        }

        string runId;
        float runSeconds;
        RunArchive archive;
        static string ArchivePath => Path.Combine(GameData.DirectoryPath, "midnight-history.json");
        static readonly Color ArchiveWood = new Color32(63, 46, 42, 255);
        static readonly Color ArchiveMuted = new Color32(161, 147, 134, 255);
        static readonly StringComparer Pinyin = StringComparer.Create(CultureInfo.GetCultureInfo("zh-CN"), false);

        List<RunEntry> RunHistory()
        {
            if (archive != null) return archive.runs;
            try
            {
                if (File.Exists(ArchivePath)) archive = JsonUtility.FromJson<RunArchive>(File.ReadAllText(ArchivePath));
            }
            catch (Exception error) when (error is IOException || error is UnauthorizedAccessException || error is ArgumentException)
            {
                Debug.LogWarning($"无法读取放映档案 · {error.Message}");
            }
            if (archive == null) archive = new RunArchive();
            return archive.runs;
        }

        void RecordRun(RunOutcome outcome, int health)
        {
            if (developerRun) return;
            var runs = RunHistory();
            if (runs.Any(entry => entry.id == runId)) return;
            if (roomRecords.Count > 0) CurrentRoomRecord.health = health;
            runs.Add(new RunEntry
            {
                id = runId, character = "手枪手", finishedUtc = DateTime.UtcNow.Ticks, seconds = runSeconds, outcome = outcome,
                relics = relic, encounter = encounterIndex, stopRoom = outcome == RunOutcome.Abandoned ? room : RunRoom.Combat,
                health = health, wins = runWins, rounds = runRounds,
                dealt = runDamageDealt, taken = runDamageTaken, timeline = roomRecords.ToArray(),
                deck = runDeck.GroupBy(card => (card.id, card.upgraded)).Select(group => new HistoryCard
                {
                    name = group.First().name, rarity = group.First().Rarity, copies = group.Count(), snapshot = group.First()
                }).ToArray()
            });
            try
            {
                Directory.CreateDirectory(GameData.DirectoryPath);
                string pending = ArchivePath + ".tmp";
                File.WriteAllText(pending, JsonUtility.ToJson(archive));
                if (File.Exists(ArchivePath)) File.Replace(pending, ArchivePath, null);
                else File.Move(pending, ArchivePath);
            }
            catch (Exception error) when (error is IOException || error is UnauthorizedAccessException)
            {
                Debug.LogWarning($"本局记录暂未写入磁盘 · {error.Message}");
            }
        }


        void OpenArchive()
        {
            OpenOverlay("Theatre Archive", parent =>
            {
                var close = closeBrowser;
                closeBrowser = () => { Cursor.SetCursor(null, Vector2.zero, CursorMode.Auto); close(); };
                ArchiveHub(parent);
            });
        }

        Image ArchivePage(Transform parent, string title, string backLabel, Action back)
        {
            Clear(parent);
            var header = Panel(parent, "Archive Header", 0, 313, 1224, 66, ArchiveWood);
            header.raycastTarget = false;
            var (wordmark, motif) = title switch
            {
                "卡牌总览" => ("ArchiveTitleCards", null),
                "终局牌组" => ("ArchiveTitleFinalDeck", "UI/Screening/Deck"),
                "遗物收藏" => ("ArchiveTitleRelics", null),
                "怪物图鉴" => ("ArchiveTitleBestiary", (string)null),
                "角色记录" => ("ArchiveTitleCharacter", null),
                "历史记录" => ("ArchiveTitleHistory", null),
                _ => (null, null)
            };
            if (wordmark == null)
                Label(header.transform, title, 0, 0, 560, 56, 34, Paper).fontStyle = FontStyle.Bold;
            else
            {
                const float height = 48;
                const float motifWidth = 54;
                const float gap = 10;
                header.sprite = HudArt(wordmark);
                header.color = Color.white;
                header.preserveAspect = true;
                float width = height * header.sprite.rect.width / header.sprite.rect.height;
                header.rectTransform.sizeDelta = new Vector2(width, height);
                if (motif != null)
                {
                    header.rectTransform.anchoredPosition = new Vector2((motifWidth + gap) * .5f, 313);
                    var icon = Picture(parent, motif, -(width + gap) * .5f, 313, motifWidth, height,
                    new Rect(0, 0, 1, 1), Color.white);
                    FitEnemyTexture(icon, motifWidth, height);
                }
            }
            ArchiveBackButton(parent, backLabel, back);
            RevealSurface(header.rectTransform);
            return header;
        }

        void ArchiveHub(Transform parent)
        {
            Clear(parent);
            var titleArt = Panel(parent, "Archive Hub Title", 0, 304, 310, 59, Color.white);
            titleArt.sprite = HudArt("ArchiveTitleHub");
            titleArt.preserveAspect = true;
            titleArt.raycastTarget = false;
            RoomArrive(titleArt.rectTransform, Vector2.down * 9, 0, .20f);
            Entry("卡牌总览", "", 0, -332, 72, 300, 348, () => ArchiveCards(parent));
            Entry("遗物收藏", "", 1, 0, 72, 300, 348, () => ArchiveRelics(parent));
            Entry("怪物图鉴", "", 2, 332, 72, 300, 348, () => ArchiveEnemies(parent));
            Entry("角色记录", "", 3, 145, -192, 160, 150, () => ArchiveStatistics(parent));
            Entry("历史记录", "", 4, 332, -192, 160, 150, () => ArchiveHistory(parent));
            ArchiveBackButton(parent, "返回", () => closeBrowser());

            void Entry(string title, string description, int cell, float x, float y, float width, float height, Action open)
            {
                var button = Button(title, x, y, width, open, parent, rectangularFeedback: false);
                button.image.color = Color.clear;
                button.transition = Selectable.Transition.None;
                ((RectTransform)button.transform).sizeDelta = new Vector2(width, height);
                var name = button.GetComponentInChildren<Text>();
                name.rectTransform.anchoredPosition = new Vector2(0, -height * .5f + (cell < 3 ? 62 : 25));
                name.color = Paper;
                RoomArrive((RectTransform)button.transform, Vector2.down * 11, .022f * cell, .19f);
                name.fontSize = cell < 3 ? 29 : 19;
                name.fontStyle = FontStyle.Bold;
                OutlineText(name);

                var uv = new Rect((cell % 3) / 3f, cell < 3 ? .479f : .064f, 1f / 3f, cell < 3 ? .444f : .413f);
                var normal = new Color(.84f, .80f, .73f);
                float coverWidth = height * uv.width / uv.height;
                Graphic cover;
                if (cell < 3)
                    cover = Picture(button.transform, "UI/ArchiveCovers", 0, 0, coverWidth, height, uv, normal);
                else
                {
                    var illustration = Panel(button.transform, "Archive Artwork", 0, 13, 168, 101, normal);
                    illustration.sprite = HudArt(cell == 3 ? "Statistics" : "History");
                    illustration.preserveAspect = true;
                    illustration.raycastTarget = false;
                    cover = illustration;
                }
                if (cover != null) cover.transform.SetAsFirstSibling();
                if (description.Length > 0)
                {
                    var note = Label(button.transform, description, 0, -height * .5f + 35, width - 22, 26, 16, Paper);
                    OutlineText(note);
                }
                AddEvent(button.gameObject, EventTriggerType.PointerEnter, _ =>
                {
                    if (cover != null) cover.color = Color.white;
                    name.color = new Color32(252, 218, 154, 255);
                });
                AddEvent(button.gameObject, EventTriggerType.PointerExit, _ =>
                {
                    if (cover != null) cover.color = normal;
                    name.color = Paper;
                });
            }
        }

        Button ArchiveBackButton(Transform parent, string title, Action action)
            => TicketIconButton(parent, title, action, -519, "Back", "Back Artwork");

        Button TicketIconButton(Transform parent, string title, Action action, float x, string sprite, string iconName, float y = -263)
        {
            var button = Button(title, x, y, 110, action, parent, rectangularFeedback: false);
            button.image.color = Color.clear;
            button.transition = Selectable.Transition.None;
            button.GetComponentInChildren<Text>().gameObject.SetActive(false);
            var normal = new Color(.86f, .80f, .72f);
            var icon = Panel(button.transform, iconName, 0, 0, 105, 65, normal);
            icon.sprite = HudArt(sprite);
            icon.preserveAspect = true;
            icon.raycastTarget = false;
            AddEvent(button.gameObject, EventTriggerType.PointerEnter, _ => { if (icon != null) icon.color = Color.white; });
            AddEvent(button.gameObject, EventTriggerType.PointerExit, _ => { if (icon != null) icon.color = normal; });
            return button;
        }

        static int ArchiveType(Card card) => card.type switch
        {
            "射击" or "攻击" => 0,
            "防护" or "技巧" or "装填" or "技能" => 1,
            "诅咒" => 2,
            "状态" => 3,
            "任务" => 4,
            "配件" or "能力" => 5,
            _ => 6
        };

        static readonly string[] CardCategoryNames = { "攻击", "技能", "诅咒", "状态", "任务", "能力", "未分类" };

        static int ArchiveRarity(Card card) => card.Rarity == "普通" ? 0 : card.Rarity == "罕见" ? 1 : card.Rarity == "稀有" ? 2 : 3;
        static string CardThemeName(string theme) => theme switch
        {
            "fire" => "燃烧",
            "pierce" => "穿甲",
            "reload" => "装填",
            "discard" => "弃牌",
            "guard" => "防护",
            "precision" => "精确射击",
            _ => ""
        };

        static int ArchiveCost(Card card) => card.cost < 0 ? 4 : Mathf.Min(card.cost, 3);

        void ArchiveCards(Transform parent)
        {
            ArchivePage(parent, "卡牌总览", "返回档案", () => ArchiveHub(parent));
            var side = Rect(parent, "Catalog Filters", -486, 42, 246, 478);
            Panel(parent, "Catalog Divider", -343, 8, 2, 507, new Color32(128, 98, 68, 200)).raycastTarget = false;
            var gridHost = Rect(parent, "Catalog Cards", 143, 0, 912, 484);
            var number = Label(parent, "", 510, 259, 180, 26, 17, Paper);
            var hint = Label(parent, "", 143, -275, 890, 36, 17, Brass);
            var inputBox = Panel(side.transform, "Card Search", -21, 200, 184, 36, Ink);
            var query = inputBox.gameObject.AddComponent<InputField>();
            var placeholder = Label(inputBox.transform, "搜索卡名、描述或流派", 0, 3, 164, 31, 14, ArchiveMuted);
            var queryText = Label(inputBox.transform, "", 0, 3, 164, 31, 16, Paper);
            placeholder.alignment = queryText.alignment = TextAnchor.MiddleLeft;
            queryText.supportRichText = false;
            query.textComponent = queryText;
            query.placeholder = placeholder;
            query.targetGraphic = inputBox;
            var clearSearch = Button("清空搜索", 94, 200, 33, () => query.text = "", side.transform, rectangularFeedback: false);
            clearSearch.GetComponent<RectTransform>().sizeDelta = new Vector2(33, 33);
            clearSearch.GetComponentInChildren<Text>().gameObject.SetActive(false);
            clearSearch.image.sprite = HudArt("CatalogClear");
            clearSearch.image.color = Color.white;
            clearSearch.image.preserveAspect = true;

            var groups = new[] { new HashSet<int>(), new HashSet<int>(), new HashSet<int>() };
            var sortNames = new[] { "类型", "稀有度", "耗能", "拼音顺序" };
            var sortLabels = new Text[4];
            var previews = new List<(Button button, HashSet<int> group, int index)>();
            int selectedCharacter = 0;
            bool upgraded = false;
            int primarySort = 1;
            bool ascending = true;
            var portraits = new RawImage[CharacterSlotCount];
            var availableTypes = cards.Select(ArchiveType).Distinct().OrderBy(type => type).ToArray();
            var typeIcons = new Image[availableTypes.Length];
            for (int i = 0; i < CharacterSlotCount; i++)
            {
                int character = i;
                var entry = CharacterPreviews[i];
                var role = Button(entry.name, (i - (CharacterSlotCount - 1) * .5f) * 57, 152, 49,
                    () => { selectedCharacter = character; Render(); }, side.transform, rectangularFeedback: false);
                role.image.color = Color.clear;
                role.transition = Selectable.Transition.None;
                role.GetComponentInChildren<Text>().gameObject.SetActive(false);
                portraits[i] = Picture(role.transform, "Actors/" + entry.id + "Portrait", 0, 0, 40, 40,
                    FullArtwork, Color.white);
                if (portraits[i] != null) portraits[i].raycastTarget = false;
            }

            Sort(106, 0);
            var typeArts = new[] { "CatalogAttack", "CatalogSkill", "CatalogOther", "CatalogOther", "CatalogOther", "CatalogEquipment", "CatalogOther" };
            for (int i = 0; i < availableTypes.Length; i++)
            {
                int index = availableTypes[i];
                float spacing = Mathf.Min(57, 228f / availableTypes.Length);
                var button = Button(CardCategoryNames[index], (i - (availableTypes.Length - 1) / 2f) * spacing, 65, spacing - 4, () =>
                {
                    if (!groups[0].Remove(index)) groups[0].Add(index);
                    Render();
                }, side.transform, rectangularFeedback: false);
                button.image.color = Color.clear;
                button.GetComponent<RectTransform>().sizeDelta = new Vector2(spacing - 4, 40);
                button.GetComponentInChildren<Text>().gameObject.SetActive(false);
                var glyph = Panel(button.transform, "Category Icon", 0, 0, 33, 33, Color.white);
                glyph.sprite = HudArt(typeArts[index]);
                glyph.preserveAspect = true;
                glyph.raycastTarget = false;
                typeIcons[i] = glyph;
                button.targetGraphic = glyph;
            }
            Sort(25, 1);
            var rarityNames = new[] { "普通", "罕见", "稀有", "其他" };
            var rarityTints = new Color[] { Paper, new Color32(161, 211, 225, 255), Brass, new Color32(203, 161, 212, 255) };
            for (int i = 0; i < rarityNames.Length; i++)
            {
                int index = i;
                var hit = Panel(side.transform, "稀有度 " + rarityNames[i], -50, -5 - i * 25, 122, 24, Color.clear);
                var mark = Panel(hit.transform, "Rarity Checkbox", -48, 0, 19, 19, Color.white);
                mark.sprite = HudArt("SettingsUnchecked");
                mark.raycastTarget = false;
                Label(hit.transform, rarityNames[i], 10, 3, 79, 23, 16, rarityTints[i]).alignment = TextAnchor.MiddleLeft;
                var toggle = hit.gameObject.AddComponent<Toggle>();
                toggle.targetGraphic = mark;
                toggle.onValueChanged.AddListener(selected =>
                {
                    if (selected) groups[1].Add(index);
                    else groups[1].Remove(index);
                    mark.sprite = HudArt(selected ? "SettingsChecked" : "SettingsUnchecked");
                    PlayCue("UiClick", .48f);
                    Render();
                });
            }
            Sort(-112, 2);
            var costs = new[] { "0", "1", "2", "3+", "X" };
            for (int i = 0; i < costs.Length; i++) FilterChip(costs[i], (i - 2) * 46, -151, 42, groups[2], i);
            Sort(-188, 3);
            var upgradeHit = Panel(side.transform, "预览升级", 0, -225, 224, 35, Color.clear);
            var upgradeCheck = Panel(upgradeHit.transform, "Upgrade Checkbox", -93, 0, 26, 26, Color.white);
            upgradeCheck.sprite = HudArt("SettingsUnchecked");
            upgradeCheck.raycastTarget = false;
            Label(upgradeHit.transform, "预览升级", -12, 4, 115, 34, 18, Paper).alignment = TextAnchor.MiddleLeft;
            var preview = upgradeHit.gameObject.AddComponent<Toggle>();
            preview.targetGraphic = upgradeCheck;
            preview.SetIsOnWithoutNotify(upgraded);
            preview.onValueChanged.AddListener(selected =>
            {
                upgraded = selected;
                PlayCue("UiClick", .48f);
                upgradeCheck.sprite = HudArt(selected ? "SettingsChecked" : "SettingsUnchecked");
                Render();
            });
            query.onValueChanged.AddListener(_ => Render());
            Render();

            void Sort(float y, int field)
            {
                var button = Button(sortNames[field], 0, y, 224, () =>
                {
                    ascending = primarySort != field || !ascending;
                    primarySort = field;
                    Render();
                }, side.transform, rectangularFeedback: false);
                button.image.sprite = HudArt("CatalogFilter");
                button.image.color = Color.white;
                button.GetComponent<RectTransform>().sizeDelta = new Vector2(224, 36);
                sortLabels[field] = button.GetComponentInChildren<Text>();
                sortLabels[field].rectTransform.anchoredPosition = new Vector2(0, 3);
                sortLabels[field].color = Paper;
                sortLabels[field].fontStyle = FontStyle.Bold;
            }

            Button FilterChip(string caption, float x, float y, float width, HashSet<int> group, int index)
            {
                var chip = Button(caption, x, y, width, () =>
                {
                    if (!group.Remove(index)) group.Add(index);
                    Render();
                }, side.transform, rectangularFeedback: false);
                chip.image.sprite = HudArt("CatalogChip");
                chip.GetComponent<RectTransform>().sizeDelta = new Vector2(width, 32);
                var label = chip.GetComponentInChildren<Text>();
                label.fontSize = 16;
                label.rectTransform.anchoredPosition = new Vector2(0, 3);
                previews.Add((chip, group, index));
                return chip;
            }

            void PaintFilter(Button control, bool active)
            {
                control.image.color = active ? new Color32(255, 210, 145, 255) : Color.white;
                control.GetComponentInChildren<Text>().color = active ? new Color32(255, 221, 153, 255) : Paper;
            }

            void Render()
            {
                bool Allows(HashSet<int> filter, int value) => filter.Count == 0 || filter.Contains(value);
                string search = query.text.Trim();
                var listing = (selectedCharacter == 0 ? cards : Array.Empty<Card>())
                    .Select(card => upgraded && !card.upgraded && card.effect != "curse" ? card.Upgrade() : card)
                    .Where(card =>
                    Allows(groups[0], ArchiveType(card)) && Allows(groups[1], ArchiveRarity(card)) && Allows(groups[2], ArchiveCost(card)) &&
                    (search.Length == 0 || card.name.Contains(search) || CardThemeName(card.theme).Contains(search) || catalog.Describe(card, false).Contains(search)));
                var priority = new[] { primarySort }.Concat(Enumerable.Range(0, sortNames.Length).Where(field => field != primarySort)).ToArray();
                var ordered = listing.OrderBy(card => card, Comparer<Card>.Create((left, right) =>
                {
                    foreach (int field in priority)
                    {
                        int order = field switch
                        {
                            0 => ArchiveType(left).CompareTo(ArchiveType(right)),
                            1 => ArchiveRarity(left).CompareTo(ArchiveRarity(right)),
                            2 => (left.cost < 0 ? int.MaxValue : left.cost).CompareTo(right.cost < 0 ? int.MaxValue : right.cost),
                            _ => Pinyin.Compare(left.name, right.name)
                        };
                        if (order != 0) return field == primarySort && !ascending ? -order : order;
                    }
                    return 0;
                }));
                var shown = ordered.ToArray();
                number.text = $"{shown.Length} 张牌";
                for (int i = 0; i < sortLabels.Length; i++)
                    sortLabels[i].text = sortNames[i] + (i == primarySort ? (ascending ? "  ↑" : "  ↓") : "");
                for (int i = 0; i < portraits.Length; i++)
                    if (portraits[i] != null)
                        portraits[i].color = i == selectedCharacter ? Color.white : new Color(.59f, .54f, .49f);
                for (int i = 0; i < typeIcons.Length; i++)
                    typeIcons[i].color = groups[0].Count == 0 || groups[0].Contains(availableTypes[i])
                        ? Color.white : new Color(.49f, .46f, .43f);
                foreach (var chip in previews) PaintFilter(chip.button, chip.group.Contains(chip.index));
                Clear(gridHost);
                if (shown.Length == 0)
                {
                    hint.text = "";
                    Label(gridHost, "没有找到符合条件的牌", 0, 5, 630, 56, 27, Paper);
                    return;
                }
                CardGrid(gridHost, shown, 2, 480, 1, hint, "", choose: (index, _) => PreviewArchiveCard(parent, shown[index]),
                    width: 912, columns: 4, translucentBackground: true);
            }
        }

        void SetActiveColor(Button button, bool active)
        {
            button.GetComponent<Image>().color = active ? Brass : Ink;
            button.GetComponentInChildren<Text>().color = active ? Ink : Paper;
        }

        Action closeCardPreview;

        void PreviewArchiveCard(Transform parent, Card card)
        {
            if (closeCardPreview != null) return;
            var focus = EventSystem.current.currentSelectedGameObject;
            EventSystem.current.SetSelectedGameObject(null);
            var overlay = Panel(parent, "Archive Card Preview", 0, 0, 1280, 720, ModalShade);
            bool closed = false;
            var face = CardFace(overlay.transform, card, 0, 8, 0, false);
            face.parent.localScale = Vector3.one * 2.35f;
            RoomArrive((RectTransform)face.parent, Vector2.down * 18, .015f, .20f);
            // Keep the enlarged face still. The hit area also prevents the backdrop from dismissing it.
            face.GetComponent<EventTrigger>().triggers.Clear();
            ArchiveBackButton(overlay.transform, "关闭卡牌", Close);
            AddEvent(overlay.gameObject, EventTriggerType.PointerClick, _ => Close(), clickFeedback: false);
            closeCardPreview = Close;
            RevealSurface(overlay.rectTransform);

            void Close()
            {
                if (closed) return;
                closed = true;
                RetireSurface(overlay.rectTransform);
                closeCardPreview = null;
                if (focus != null && focus.activeInHierarchy)
                    EventSystem.current.SetSelectedGameObject(focus);
            }

        }

        Image RelicArtwork(Transform parent, Relic id, float x, float y, float size)
        {
            var art = Panel(parent, "Relic " + id, x, y, size, size, Color.white);
            art.sprite = HudArt("Relic" + id);
            art.preserveAspect = true;
            return art;
        }

        void ArchiveRelics(Transform parent)
        {
            Cursor.SetCursor(null, Vector2.zero, CursorMode.Auto);
            ArchivePage(parent, "遗物收藏", "返回档案", () => ArchiveHub(parent));

            var section = Label(parent, $"宝箱遗物 · {RelicCatalog.Length} 件", -244, 205, 630, 35, 19, Brass);
            section.alignment = TextAnchor.MiddleLeft;

            var preview = Panel(parent, "Relic Preview", 369, 20, 390, 340, Color.white);
            preview.sprite = HudArt("RelicDisplayCase");
            preview.raycastTarget = false;
            var artwork = RelicArtwork(preview.transform, RelicCatalog[0].id, 0, 64, 112);
            artwork.raycastTarget = false;
            var title = Label(preview.transform, "", 0, -19, 322, 42, 27, Brass);
            title.fontStyle = FontStyle.Bold;
            var detail = Label(preview.transform, "", 0, -75, 310, 58, 20, Paper);
            var source = Label(preview.transform, "获取途径 · 宝箱", 0, -127, 310, 31, 16, ArchiveMuted);
            source.alignByGeometry = true;

            var tiles = new Image[RelicCatalog.Length];
            for (int i = 0; i < RelicCatalog.Length; i++)
            {
                int index = i;
                var item = RelicCatalog[i];
                float x = -483 + (i % 4) * 161;
                float y = 104 - (i / 4) * 154;
                var button = Button(item.name, x, y, 148, () => ArchiveRelicDetail(parent, index), parent,
                    rectangularFeedback: false);
                var tile = button.image;
                tile.sprite = HudArt("RelicDisplayTile");
                tile.rectTransform.sizeDelta = new Vector2(148, 132);
                button.transition = Selectable.Transition.None;
                tiles[i] = tile;
                var label = button.GetComponentInChildren<Text>();
                label.color = Paper;
                label.fontSize = 18;
                label.rectTransform.anchoredPosition = new Vector2(0, -46);
                label.alignByGeometry = true;
                RelicArtwork(button.transform, item.id, 0, 14, 67).raycastTarget = false;
                AddEvent(button.gameObject, EventTriggerType.PointerEnter, _ => Inspect(index));
                AddEvent(button.gameObject, EventTriggerType.Select, _ => Inspect(index));
            }
            Inspect(0);

            void Inspect(int index)
            {
                var item = RelicCatalog[index];
                var sprite = HudArt("Relic" + item.id);
                bool changed = artwork.sprite != sprite;
                artwork.sprite = sprite;
                if (changed && !quietMotion) PulseHud(artwork.rectTransform, .10f);
                title.text = item.name;
                detail.text = item.description;
                for (int i = 0; i < tiles.Length; i++)
                    if (tiles[i] != null)
                        tiles[i].color = i == index ? Color.white : new Color32(184, 164, 142, 255);
            }
        }

        void ArchiveRelicDetail(Transform parent, int index, Action returnToReplay = null)
        {
            Cursor.SetCursor(null, Vector2.zero, CursorMode.Auto);
            var item = RelicCatalog[index];
            var header = ArchivePage(parent, item.name, returnToReplay == null ? "返回遗物收藏" : "返回回顾",
                returnToReplay ?? (() => ArchiveRelics(parent)));
            header.color = Color.clear;
            header.rectTransform.anchoredPosition = new Vector2(0, 278);
            var title = header.GetComponentInChildren<Text>();
            title.fontSize = 27;
            title.color = Brass;
            var ticket = Panel(parent, "Relic File", 0, 16, 478, 392, Color.white);
            ticket.sprite = HudArt("RelicDisplayCase");
            RoomArrive(ticket.rectTransform, Vector2.down * 10, 0);
            ticket.raycastTarget = false;
            RelicArtwork(ticket.transform, item.id, 0, 93, 133).raycastTarget = false;
            Label(ticket.transform, "获取途径 · 宝箱", 0, -19, 490, 38, 20, Brass);
            Label(ticket.transform, item.description, 0, -102, 508, 96, 24, Paper);
            if (returnToReplay != null) return;
            ReplayButton("上一件", -333, 16, 138, () => ArchiveRelicDetail(parent, index - 1), parent).interactable = index > 0;
            ReplayButton("下一件", 333, 16, 138, () => ArchiveRelicDetail(parent, index + 1), parent).interactable = index + 1 < RelicCatalog.Length;
        }

        static string MoveEffects(EnemyMove move, int damage)
        {
            var actions = new List<string>();
            if (move.damage > 0) actions.Add($"攻击 {damage}" + (move.hits > 1 ? $" × {move.hits}" : ""));
            if (move.block > 0) actions.Add($"格挡 {move.block}");
            if (move.suppression > 0) actions.Add($"压制玩家 {move.suppression}");
            if (move.strength > 0) actions.Add($"自身力量 +{move.strength}");
            return string.Join("  ·  ", actions);
        }

        void ArchiveEnemies(Transform parent)
        {
            ArchivePage(parent, "怪物图鉴", "返回档案", () => ArchiveHub(parent));
            const float listHeight = 468;
            const float groupHeight = 238;
            const float viewportHeight = 432;
            var index = Panel(parent, "Encounter Index", -477, 18, 245, listHeight, Color.white);
            index.sprite = HudArt("EncounterCatalogRail");
            var scroll = index.gameObject.AddComponent<ScrollRect>();
            var viewport = Rect(index.transform, "Encounter Viewport", -5, 0, 210, viewportHeight);
            viewport.gameObject.AddComponent<RectMask2D>();
            float contentHeight = Mathf.Max(viewportHeight, ActNames.Length * groupHeight);
            var list = Rect(viewport, "Encounter Entries", 0, 0, 210, contentHeight);
            list.anchorMin = list.anchorMax = list.pivot = new Vector2(.5f, 1);
            list.anchoredPosition = Vector2.zero;
            scroll.viewport = viewport;
            scroll.content = list;
            scroll.horizontal = false;
            scroll.vertical = contentHeight > viewportHeight;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = 40;
            if (scroll.vertical)
            {
                var rail = Panel(index.transform, "Encounter Scroll Track", 105, 0, 4, viewportHeight - 6, new Color32(77, 60, 48, 255));
                var bar = rail.gameObject.AddComponent<Scrollbar>();
                var slidingArea = Rect(rail.transform, "Sliding Area", 0, 0, 4, viewportHeight - 6);
                var thumb = Panel(slidingArea, "Handle", 0, 0, 4, 0, Brass);
                bar.handleRect = thumb.rectTransform;
                bar.targetGraphic = thumb;
                bar.direction = Scrollbar.Direction.BottomToTop;
                scroll.verticalScrollbar = bar;
            }

            var sheet = Rect(parent, "Enemy Sheet", 123, 0, 926, 526);
            var entries = new Button[encounters.Length];
            for (int i = 0; i < encounters.Length; i++)
            {
                int encounter = i;
                int act = EncounterAct(i);
                int step = i < RunBattleCount ? i % BattlesPerAct : 4 + (i - RunBattleCount) % VariantsPerAct;
                float top = contentHeight * .5f - act * groupHeight;
                if (step == 0)
                {
                    var chapter = Label(list, ActNames[act], 0, top - 15, 174, 25, 16, Brass);
                    chapter.alignment = TextAnchor.MiddleLeft;
                    chapter.fontStyle = FontStyle.Bold;
                }
                var button = Button(encounters[i].name, 0, top - 46 - step * 31, 197,
                    () => ShowEnemy(encounter), list, rectangularFeedback: false);
                button.image.sprite = HudArt("CatalogFilter");
                button.transition = Selectable.Transition.None;
                button.GetComponent<RectTransform>().sizeDelta = new Vector2(197, 28);
                var name = button.GetComponentInChildren<Text>();
                name.color = Paper;
                name.rectTransform.sizeDelta = new Vector2(174, 28);
                name.alignment = TextAnchor.MiddleLeft;
                name.alignByGeometry = true;
                name.fontSize = 17;
                AddEvent(button.gameObject, EventTriggerType.PointerEnter, _ => name.color = Brass);
                AddEvent(button.gameObject, EventTriggerType.PointerExit, _ => name.color = Paper);
                entries[i] = button;
            }
            Canvas.ForceUpdateCanvases();
            scroll.verticalNormalizedPosition = 1;
            ShowEnemy(0);

            void ShowEnemy(int selected)
            {
                Clear(sheet);
                for (int i = 0; i < entries.Length; i++)
                    entries[i].image.color = selected == i ? Color.white : Color.clear;
                var enemy = encounters[selected];
                int tierSlot = selected < RunBattleCount ? selected % BattlesPerAct : (selected - RunBattleCount) % VariantsPerAct == 0 ? 0 : 2;
                string tier = tierSlot == 3 ? "首领" : tierSlot == 2 ? "精英" : "普通";
                Label(sheet, enemy.name, -158, 217, 530, 57, 39, Paper);
                Label(sheet, $"{ActNames[EncounterAct(selected)]}  ·  {tier}  ·  生命 {enemy.health}", -158, 171, 530, 36, 20, Brass);
                if (!string.IsNullOrEmpty(enemy.art))
                {
                    var portrait = Picture(sheet, enemy.art, 318, 164, 196, 119, FullArtwork, Color.white);
                    FitEnemyTexture(portrait, 196, 119);
                    if (portrait != null) RoomArrive(portrait.rectTransform, Vector2.right * 13, .015f, .20f);
                }
                var graph = Panel(sheet, "Enemy Intent Graph", 0, -57, 900, 307, new Color32(27, 22, 21, 235));
                graph.raycastTarget = false;
                var caption = Label(graph.transform, "行动状态", -310, 124, 200, 32, 22, Brass);
                caption.alignment = TextAnchor.MiddleLeft;
                bool finale = enemy.finale != null && enemy.finale.Length > 0;
                DrawLane(enemy.moves, finale ? 57 : 32, "开场", enemy.randomMoves);
                if (finale)
                {
                    Label(graph.transform, $"生命降至 {enemy.finaleAt} 或以下时，立即进入终幕", 0, -27, 660, 26, 17, Brass);
                    Arrow(new Vector2(-352, 37), new Vector2(-352, -62));
                    DrawLane(enemy.finale, -83, "终幕", false);
                }
                else
                {
                    Label(graph.transform, enemy.randomMoves
                        ? "% 为符合条件后等概率抽取 · N 为当前符合条件的招式数"
                        : "沿箭头推进 · 最后一招结束后回到第一招", 0, -91, 810, 30, 17, ArchiveMuted);
                }

                void DrawLane(EnemyMove[] moves, float y, string start, bool random)
                {
                    var host = graph.transform;
                    const float left = -266, right = 407;
                    float spacing = (right - left) / moves.Length;
                    float cardWidth = Mathf.Min(180, spacing - 25);
                    float first = left + spacing * .5f;
                    float last = first + (moves.Length - 1) * spacing;
                    var entry = Panel(host, "Intent Entry", -352, y, 111, 41, new Color32(77, 53, 36, 255));
                    entry.raycastTarget = false;
                    Label(entry.transform, start, 0, 1, 108, 33, 19, Paper);
                    if (random)
                    {
                        var edge = Panel(host, "Intent Group Border", 70, y, 682, 124, new Color32(100, 161, 177, 255));
                        edge.raycastTarget = false;
                        Panel(edge.transform, "Intent Group", 0, 0, 678, 120, new Color32(29, 44, 47, 255)).raycastTarget = false;
                        Label(edge.transform, "每回合抽取 · 100% / N", 0, 45, 652, 24, 17, new Color32(177, 219, 226, 255));
                        Arrow(new Vector2(-295, y), new Vector2(-273, y));
                        DrawLink(host, new Vector2(70, y - 62), new Vector2(70, y - 74), Brass);
                        DrawLink(host, new Vector2(70, y - 74), new Vector2(-352, y - 74), Brass);
                        Arrow(new Vector2(-352, y - 74), new Vector2(-352, y - 21));
                    }
                    else
                    {
                        Arrow(new Vector2(-295, y), new Vector2(first - cardWidth * .5f, y));
                        DrawLink(host, new Vector2(last + cardWidth * .5f, y), new Vector2(421, y), Brass);
                        DrawLink(host, new Vector2(421, y), new Vector2(421, y - 54), Brass);
                        DrawLink(host, new Vector2(421, y - 54), new Vector2(first, y - 54), Brass);
                        Arrow(new Vector2(first, y - 54), new Vector2(first, y - 38));
                    }
                    for (int i = 0; i < moves.Length; i++)
                    {
                        var move = moves[i];
                        float x = first + i * spacing;
                        if (!random && i > 0)
                            Arrow(new Vector2(x - spacing + cardWidth * .5f, y), new Vector2(x - cardWidth * .5f, y));
                        var tile = Panel(host, $"Intent Node · {move.name}", x, random ? y - 10 : y, cardWidth, 76,
                            random ? new Color32(42, 63, 67, 255) : new Color32(59, 41, 33, 255));
                        string effects = MoveEffects(move, move.damage + move.strength);
                        string limits = random ? string.Join(" · ", new[]
                        {
                            move.firstTurn > 1 ? $"第 {move.firstTurn} 回合起" : "",
                            move.noRepeat ? "连用 ≤ 1" : "",
                            move.cooldown > 0 ? $"间隔 ≥ {move.cooldown + 1}" : ""
                        }.Where(rule => rule.Length > 0)) : "";
                        Label(tile.transform, move.name, 0, 22, cardWidth - 12, 24, 19, Paper).fontStyle = FontStyle.Bold;
                        var effectsLabel = Label(tile.transform, effects, 0, random ? 0 : -8, cardWidth - 12, 31, 15, Brass);
                        effectsLabel.resizeTextForBestFit = true;
                        effectsLabel.resizeTextMinSize = 12;
                        effectsLabel.resizeTextMaxSize = 15;
                        if (limits.Length > 0)
                        {
                            var conditions = Label(tile.transform, limits, 0, -24, cardWidth - 10, 22, 13, Paper);
                            conditions.resizeTextForBestFit = true;
                            conditions.resizeTextMinSize = 11;
                            conditions.resizeTextMaxSize = 13;
                        }
                    }
                }

                void Arrow(Vector2 from, Vector2 to)
                {
                    DrawLink(graph.transform, from, to, Brass);
                    var back = (from - to).normalized;
                    var normal = new Vector2(-back.y, back.x);
                    DrawLink(graph.transform, to, to + back * 8 + normal * 5, Brass);
                    DrawLink(graph.transform, to, to + back * 8 - normal * 5, Brass);
                }
            }
        }

        static string Duration(float seconds)
        {
            var time = TimeSpan.FromSeconds(Mathf.Max(0, seconds));
            return time.TotalHours >= 1 ? $"{(int)time.TotalHours}:{time.Minutes:00}:{time.Seconds:00}" :
                $"{time.Minutes}:{time.Seconds:00}";
        }

        static string Outcome(RunOutcome outcome) => outcome == RunOutcome.Won ? "三幕通关" :
            outcome == RunOutcome.Lost ? "放映中断" : "中途退场";

        static Color OutcomeColor(RunOutcome outcome) => outcome == RunOutcome.Won ? new Color32(172, 200, 148, 255) :
            outcome == RunOutcome.Lost ? new Color32(226, 130, 115, 255) : ArchiveMuted;

        void ArchiveStatistics(Transform parent)
        {
            ArchivePage(parent, "角色记录", "返回档案", () => ArchiveHub(parent));
            var runs = RunHistory();
            int won = runs.Count(entry => entry.outcome == RunOutcome.Won);
            int lost = runs.Count(entry => entry.outcome == RunOutcome.Lost);
            int streak = 0, best = 0;
            foreach (var entry in runs)
            {
                streak = entry.outcome == RunOutcome.Won ? streak + 1 : 0;
                best = Mathf.Max(best, streak);
            }
            var fastest = runs.Where(entry => entry.outcome == RunOutcome.Won && entry.seconds > 0)
                .Select(entry => entry.seconds).DefaultIfEmpty(-1).Min();
            Block("总体数据", -289, "StatsLedger", new[]
            {
                ("记录局数", runs.Count.ToString()),
                ("游玩时间", Duration(runs.Sum(entry => entry.seconds))),
                ("通关 / 失败 / 放弃", $"{won} / {lost} / {runs.Count - won - lost}"),
                ("战斗胜场", runs.Sum(entry => entry.wins).ToString()),
                ("经过回合", runs.Sum(entry => entry.rounds).ToString())
            });
            Block(ProjectionistName, 289, "StatsProjectionist", new[]
            {
                ("通关 / 失败", $"{won} / {lost}"),
                ("最快通关", fastest < 0 ? "暂无记录" : Duration(fastest)),
                ("当前连胜", streak.ToString()),
                ("最高连胜", best.ToString()),
                ("合计造成伤害", runs.Sum(entry => entry.dealt).ToString())
            });

            void Block(string name, float x, string artwork, (string caption, string value)[] lines)
            {
                var block = Panel(parent, name, x, 22, 526, 398, Color.white);
                block.sprite = HudArt(artwork);
                block.raycastTarget = false;
                RoomArrive(block.rectTransform, Vector2.down * 11, x > 0 ? .065f : .01f, .24f);

                bool character = artwork == "StatsProjectionist";
                var icon = Panel(block.transform, "Stats Emblem", -179, 139, 52, 46, Color.white);
                if (character)
                {
                    icon.color = Color.clear;
                    Picture(icon.transform, "Actors/ProjectionistPortrait", 0, 0, 46, 46,
                        new Rect(0, 0, 1, 1), Color.white);
                }
                else
                {
                    icon.sprite = HudArt("Statistics");
                    icon.preserveAspect = true;
                }
                icon.raycastTarget = false;

                var title = Label(block.transform, name, 29, 141, 352, 55, 29, Brass);
                title.alignment = TextAnchor.MiddleLeft;
                title.fontStyle = FontStyle.Bold;
                Panel(block.transform, "Stats Heading Rule", 0, 105, 424, 1,
                    new Color32(174, 128, 73, 190)).raycastTarget = false;
                for (int i = 0; i < lines.Length; i++)
                {
                    float y = 76 - 53 * i;
                    var caption = Label(block.transform, lines[i].caption, -75, y + 2, 268, 42, 20, Paper);
                    caption.alignment = TextAnchor.MiddleLeft;
                    var value = Label(block.transform, lines[i].value, 116, y + 2, 185, 42, 22, Brass);
                    value.alignment = TextAnchor.MiddleRight;
                    value.fontStyle = FontStyle.Bold;
                    if (i < lines.Length - 1)
                        Panel(block.transform, "Stat Rule", 0, y - 25, 424, 1,
                            new Color32(151, 115, 88, 123)).raycastTarget = false;
                }
            }
        }

        void ArchiveHistory(Transform parent, int offset = 0, bool filterCharacter = false)
        {
            var runs = RunHistory().Where(run => !filterCharacter || RunCharacter(run) == "手枪手").ToList();
            if (runs.Count == 0)
            {
                ArchivePage(parent, "历史记录", "返回档案", () => ArchiveHub(parent));
                var empty = Label(parent, "暂无放映记录", 0, -49, 520, 56, 25, ArchiveMuted);
                var icon = Picture(parent, "UI/Screening/History", 0, 32, 81, 66, FullArtwork,
                    new Color(.83f, .73f, .63f, .80f));
                if (icon != null) RoomArrive(icon.rectTransform, Vector2.down * 7, 0);
                RoomArrive(empty.rectTransform, Vector2.down * 7, .04f);
                if (filterCharacter) Button("显示全部角色", 472, 246, 185, () => ArchiveHistory(parent), parent);
                return;
            }
            ArchiveRun(parent, runs[runs.Count - 1 - offset], offset, runs.Count, filterCharacter);
        }

        static string RunCharacter(RunEntry run) => string.IsNullOrEmpty(run.character) ? "手枪手" : run.character;
        static string FinishTime(RunEntry run) => new DateTime(run.finishedUtc, DateTimeKind.Utc).ToLocalTime().ToString("yyyy-MM-dd HH:mm");

        void ArchiveRun(Transform parent, RunEntry run, int offset, int count, bool filterCharacter, int selectedRoom = -1)
        {
            ArchivePage(parent, "历史记录", "返回档案", () => ArchiveHub(parent));

            var name = RunCharacter(run) == "手枪手" ? ProjectionistName : RunCharacter(run);
            var character = Button(name, -499, 250, 52,
                () => ArchiveHistory(parent, 0, !filterCharacter), parent, rectangularFeedback: false);
            character.image.color = Color.clear;
            character.transition = Selectable.Transition.None;
            character.GetComponentInChildren<Text>().gameObject.SetActive(false);
            var avatar = Picture(character.transform, "Actors/ProjectionistPortrait", 0, 1, 43, 43,
                new Rect(0, 0, 1, 1), filterCharacter ? Color.white : new Color(.72f, .68f, .64f));
            var (filterTip, filterTitle, filterDetail) = HudTooltip(parent, "History Character Filter", -409, 174, 223, 98);
            filterTitle.text = name;
            filterDetail.text = filterCharacter ? "点击显示全部角色" : "点击只看该角色";
            AddEvent(character.gameObject, EventTriggerType.PointerEnter, _ =>
            {
                if (avatar != null) avatar.color = Color.white;
                filterTip.transform.SetAsLastSibling();
                filterTip.gameObject.SetActive(true);
            });
            AddEvent(character.gameObject, EventTriggerType.PointerExit, _ =>
            {
                if (avatar != null) avatar.color = filterCharacter ? Color.white : new Color(.72f, .68f, .64f);
                filterTip.gameObject.SetActive(false);
            });

            int act = run.encounter / BattlesPerAct;
            string finish = run.outcome == RunOutcome.Won ? "已完成全部三幕" :
                run.outcome == RunOutcome.Lost ? "败于 " +
                    (run.timeline?.LastOrDefault()?.enemyName is string enemy && enemy.Length > 0 ? enemy : encounters[run.encounter].name) :
                    "在" + ActNames[act] + "退场";
            Label(parent, $"{Outcome(run.outcome)} · {finish}", -155, 255, 620, 31, 22, OutcomeColor(run.outcome));
            Label(parent, $"{FinishTime(run)}  ·  {Duration(run.seconds)}", 395, 255, 325, 29, 18, Paper);
            HistoryHealth(parent, -205, 227, $"{run.health}/48");
            Label(parent, $"胜场 {run.wins}   ·   回合 {run.rounds}   ·   伤害 {run.dealt} / 承伤 {run.taken}",
                61, 227, 500, 26, 17, Paper);
            DrawRunReplay(parent, run.timeline, Outcome(run.outcome), "", null, animate: selectedRoom < 0,
                selectedRoom: selectedRoom, restore: index => ArchiveRun(parent, run, offset, count, filterCharacter, index));

            ReplayButton("‹ 更早记录", -178, -304, 130, () => ArchiveHistory(parent, offset + 1, filterCharacter), parent).interactable = offset + 1 < count;
            ReplayButton("更新记录 ›", 178, -304, 130, () => ArchiveHistory(parent, offset - 1, filterCharacter), parent).interactable = offset > 0;
            Label(parent, $"{offset + 1} / {count}", 0, -304, 130, 36, 17, ArchiveMuted);

            var deck = run.deck ?? Array.Empty<HistoryCard>();
            var deckButton = ReplayButton($"终局牌组 · {deck.Sum(card => card.copies)} 张", 454, -288, 203, InspectDeck, parent);
            var (deckTip, deckTitle, deckDetail) = HudTooltip(parent, "Final Deck Tooltip", 421, -205, 245, 98);
            deckTitle.text = "终局牌组";
            deckDetail.text = "查看卡牌和遗物";
            AddEvent(deckButton.gameObject, EventTriggerType.PointerEnter, _ =>
            {
                deckTip.transform.SetAsLastSibling();
                deckTip.gameObject.SetActive(true);
            });
            AddEvent(deckButton.gameObject, EventTriggerType.PointerExit, _ => deckTip.gameObject.SetActive(false));

            void InspectDeck()
            {
                ArchivePage(parent, "终局牌组", "返回记录", () => ArchiveRun(parent, run, offset, count,
                    filterCharacter, Mathf.Max(0, (run.timeline?.Length ?? 1) - 1)));

                var relics = RelicCatalog.Where(item => run.relics.HasFlag(item.id)).ToArray();
                const float labelWidth = 44;
                const float iconSize = 42;
                const float gap = 12;
                float groupWidth = labelWidth + (relics.Length == 0 ? 0 : gap + 1 + gap +
                    relics.Length * iconSize + (relics.Length - 1) * gap);
                var summary = Rect(parent, "Final Relics", 0, 237, groupWidth, 48);
                if (relics.Length == 0)
                    Label(summary, "无遗物", 0, 1, 110, 36, 17, ArchiveMuted);
                else
                {
                    float left = -groupWidth * .5f;
                    Label(summary, "遗物", left + labelWidth * .5f, 1, labelWidth, 32, 18, Brass);
                    var separator = Panel(summary, "Relic Divider", left + labelWidth + gap, 0, 1, 21,
                        new Color32(181, 137, 84, 110));
                    separator.raycastTarget = false;
                    for (int i = 0; i < relics.Length; i++)
                    {
                        var item = relics[i];
                        float x = left + labelWidth + gap * 2 + 1 + iconSize * .5f + i * (iconSize + gap);
                        var icon = RelicArtwork(summary, item.id, x, 0, iconSize);
                        var (tip, title, description) = HudTooltip(parent, "Final Relic Tooltip", x, 166, 280, 96);
                        title.text = item.name;
                        description.text = item.description;
                        AddEvent(icon.gameObject, EventTriggerType.PointerEnter, _ =>
                        {
                            icon.color = new Color32(255, 232, 186, 255);
                            tip.transform.SetAsLastSibling();
                            tip.gameObject.SetActive(true);
                        }, clickFeedback: false);
                        AddEvent(icon.gameObject, EventTriggerType.PointerExit, _ =>
                        {
                            icon.color = Color.white;
                            tip.gameObject.SetActive(false);
                        }, clickFeedback: false);
                    }
                }

                var displayCards = deck.Select(entry =>
                {
                    if (entry.snapshot != null && !string.IsNullOrEmpty(entry.snapshot.id)) return entry.snapshot;
                    string recordedName = entry.name ?? "未知卡牌";
                    string baseName = recordedName.TrimEnd('+', '＋').TrimEnd();
                    var original = cards.FirstOrDefault(card => card.name == baseName);
                    if (original == null) return new Card { name = recordedName, rarity = entry.rarity };
                    return baseName == recordedName ? original : original.Upgrade();
                }).ToArray();
                CardGrid(parent, displayCards, -8, 424, 1, choose: (index, _) => PreviewArchiveCard(parent, displayCards[index]),
                    width: 890, columns: 5,
                    translucentBackground: true, copies: deck.Select(entry => entry.copies).ToArray(), cardScale: .82f);
            }
        }
    }
}

using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Midnight
{
    public sealed partial class Theatre : MonoBehaviour
    {
        static readonly Color Ink = new Color32(20, 18, 19, 255);
        static readonly Color Paper = new Color32(232, 222, 200, 255);
        static readonly Color Brass = new Color32(188, 143, 85, 255);
        static readonly Color Blue = new Color32(56, 111, 157, 255);
        const float FloorY = -76;
        const float HealthBarY = FloorY - 35;
        const float HealthLabelY = FloorY - 16;
        const float HealthFillWidth = 234;
        static readonly Color HealthRed = new Color32(176, 66, 57, 255);
        static readonly Color BlockBlue = new Color32(83, 142, 174, 255);
        static readonly Color HealthFrame = new Color32(106, 83, 75, 255);
        static readonly Color BlockFrame = new Color32(161, 202, 217, 255);
        Texture2D contactShadow, shieldBadge;
        RectTransform stage, target, hand, turnCue;
        Font font;
        readonly Image[] shellIcons = new Image[Combat.Capacity];
        Image aimedShell;
        RectTransform discardPrompt, discardStack, discardSource, stackedDiscard;
        Coroutine stackingDiscard;
        static readonly Vector2 DiscardStackOffset = new Vector2(0, -66);
        GameObject discardShade;
        int discardChoice = -1;
        Image recentDamage;
        Card[] cards;
        Combat combat;
        Encounter[] encounters;
        List<Card> runDeck;
        const int BattlesPerAct = 4;
        int encounterIndex, runHealth;
        int BattleInAct => encounterIndex % BattlesPerAct;
        int Act => encounterIndex / BattlesPerAct;
        static readonly string[] ActNames = { "前厅", "放映室", "银幕" };
        string ActName => ActNames[Act];
        ShopStock shop;
        CardPack battlePack;
        CardPack[] shopPacks;
        GameObject inspection;
        Action cancelAim;
        RawImage playerArt, enemyArt;
        Button endTurnButton;
        string shopReceipt;
        Action closeBrowser;
        Text turnLabel, headerHealth;
        Relic relic;
        static readonly (Relic id, string name, string description)[] RelicCatalog =
        {
            (Relic.TicketClip, "金属票夹", "每场首回合多抽 1 张牌"),
            (Relic.Apron, "幕后围裙", "每场开局获得 7 格挡"),
            (Relic.SpareTicket, "备用票根", "每场首回合多 1 能量"),
            (Relic.Medkit, "补片药盒", "每次战斗胜利回复 3 生命"),
            (Relic.OpeningBell, "片头铃", "每场首回合每段射击伤害 +1"),
            (Relic.PiercingCase, "硬壳弹盒", "每场开局第一发是穿甲弹"),
            (Relic.Sandbag, "沙包手提袋", "每场首次主动弃牌获得 5 格挡")
        };
        readonly Combat catalog = new Combat(Array.Empty<Card>(), 0);
        bool busy, inComic;
        Coroutine reel;
        Text enemyText, enemyShieldText, playerText, ammoText, statusText, drawText, discardText, exhaustText, shieldText;
        Text handCounter;
        RawImage battleScenery;
        Image playerHealth, enemyHealth;
        Image playerHealthFrame, enemyHealthFrame;
        readonly HashSet<Card> picks = new HashSet<Card>();
        Card[] offers;
        readonly Dictionary<string, Texture2D> art = new Dictionary<string, Texture2D>();

        [RuntimeInitializeOnLoadMethod]
        static void Launch() => new GameObject("午夜开映").AddComponent<Theatre>();

        void Start()
        {
            if (Camera.main == null)
            {
                var camera = new GameObject("Stage Camera", typeof(Camera)).GetComponent<Camera>();
                camera.tag = "MainCamera";
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = Ink;
                camera.cullingMask = 0;
            }
            LoadPreferences();
            font = Resources.Load<Font>("Fonts/NotoSansSC-Regular");
            encounters = JsonUtility.FromJson<EncounterList>(Resources.Load<TextAsset>("Encounters").text).encounters;
            cards = JsonUtility.FromJson<CardPool>(Resources.Load<TextAsset>("Cards").text).cards;
            var canvas = new GameObject("Theatre Canvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            canvas.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = canvas.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
            scaler.referenceResolution = new Vector2(1280, 720);
            if (EventSystem.current == null)
                new GameObject("Event System", typeof(EventSystem), typeof(StandaloneInputModule));
            EventSystem.current.sendNavigationEvents = false;
            stage = Rect(canvas.transform, "Stage", 0, 0, 1280, 720);
            Screen.GetDisplayLayout(displays);
            ApplyFrameRate();
            ApplyVideo(true);
            InitializeAudio();
            Lobby();
        }

        RectTransform Rect(Transform parent, string name, float x, float y, float w, float h)
        {
            var rt = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rt.SetParent(parent, false);
            rt.anchorMin = rt.anchorMax = new Vector2(.5f, .5f);
            rt.anchoredPosition = new Vector2(x, y);
            rt.sizeDelta = new Vector2(w, h);
            return rt;
        }

        Image Panel(Transform parent, string name, float x, float y, float w, float h, Color color)
        {
            var image = Rect(parent, name, x, y, w, h).gameObject.AddComponent<Image>();
            image.color = color;
            return image;
        }

        Text Label(Transform parent, string content, float x, float y, float w, float h, int size, Color color)
        {
            var label = Rect(parent, "Text", x, y, w, h).gameObject.AddComponent<Text>();
            label.font = font;
            label.text = content;
            label.fontSize = size;
            label.color = color;
            label.alignment = TextAnchor.MiddleCenter;
            // Fixed-height labels can be shorter than the font's line box.
            if (h <= size * 1.5f) label.verticalOverflow = VerticalWrapMode.Overflow;
            label.raycastTarget = false;
            return label;
        }

        Button Button(string title, float x, float y, float width, Action action, Transform parent = null, bool rectangularFeedback = true)
        {
            var image = Panel(parent ?? stage, title, x, y, width, 48, Paper);
            var button = image.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            button.onClick.AddListener(() => { PlayCue("UiClick", .48f); action(); });
            Label(image.transform, title, 0, 0, width, 46, 19, Ink);
            if (rectangularFeedback) AddControlFeedback(button);
            return button;
        }

        void AddControlFeedback(Selectable control)
        {
            var rect = (RectTransform)control.transform;
            var tint = Panel(rect, "Control Tint", 0, 0, 0, 0, Color.clear);
            tint.raycastTarget = false;
            tint.rectTransform.anchorMin = Vector2.zero;
            tint.rectTransform.anchorMax = Vector2.one;
            tint.transform.SetAsFirstSibling();
            bool pointer = false, pressed = false;
            AddEvent(control.gameObject, EventTriggerType.PointerEnter, _ => { pointer = true; if (control.IsInteractable()) PlayCue("UiHover", .23f, spacing: .11f); UpdateFrame(); });
            AddEvent(control.gameObject, EventTriggerType.PointerExit, _ => { pointer = pressed = false; UpdateFrame(); });
            AddEvent(control.gameObject, EventTriggerType.PointerDown, _ => { pressed = true; UpdateFrame(); });
            AddEvent(control.gameObject, EventTriggerType.PointerUp, _ => { pressed = false; UpdateFrame(); });

            void UpdateFrame()
            {
                bool active = control.IsInteractable() && pointer;
                tint.color = !active ? Color.clear :
                    pressed ? new Color(.27f, .12f, .07f, .32f) :
                    new Color(1f, .71f, .29f, .45f);
            }
        }

        void Clear(Transform parent)
        {
            for (int i = parent.childCount - 1; i >= 0; i--)
            {
                var child = parent.GetChild(i).gameObject;
                child.SetActive(false);
                Destroy(child);
            }
        }

        RawImage Picture(Transform parent, string key, float x, float y, float width, float height, Rect uv, Color tint)
        {
            if (!art.TryGetValue(key, out var texture))
            {
                texture = Resources.Load<Texture2D>(key);
                art.Add(key, texture);
            }
            if (texture == null) return null;
            var image = Rect(parent, key, x, y, width, height).gameObject.AddComponent<RawImage>();
            image.texture = texture;
            image.uvRect = uv;
            image.color = tint;
            image.raycastTarget = false;
            return image;
        }

        void Backdrop(string key, Color tint, Rect? crop = null)
        {
            closeCardPreview?.Invoke();
            EventSystem.current.SetSelectedGameObject(null);
            inspection = null;
            closeBrowser = null;
            cancelAim = null;
            updateEnemyHover = null;
            readActorTooltip = null;
            ResetAimVisuals();
            StopHudMotion();
            relicCues = null;
            discardPrompt = discardStack = discardSource = stackedDiscard = null;
            stackingDiscard = null;
            roomAction = null;
            readyToEndTurn = false;
            isBattle = false;
            room = RunRoom.None;
            Clear(stage);
            Panel(stage, "Background", 0, 0, 1280, 720, Ink);
            Picture(stage, key, 0, 0, 1280, 720, crop ?? new Rect(0, 0, 1, 1), tint);
        }

        void BattleBackdrop()
        {
            string plate = Act switch
            {
                0 => "UI/Battlefields/FrontHall",
                2 => "UI/Battlefields/Screen",
                _ => "backdrop"
            };
            var projectionCrop = new Rect(.15f, 0, .70f, .70f);
            bool projectionRoom = plate == "backdrop";
            Backdrop(plate, projectionRoom ? new Color(.68f, .68f, .68f) : Color.white,
                projectionRoom ? projectionCrop : FullArtwork);
            battleScenery = stage.GetChild(stage.childCount - 1).GetComponent<RawImage>();
            if (battleScenery == null)
                battleScenery = Picture(stage, "backdrop", 0, 0, 1280, 720, projectionCrop,
                    new Color(.68f, .68f, .68f));

            if (battleScenery == null || battleScenery.texture.name == "backdrop") return;
            float ratio = (float)battleScenery.texture.width / battleScenery.texture.height / (1280f / 720f);
            // Trim the upper edge to put the floor behind the actors' existing foot positions.
            const float frame = .88f;
            float width = frame * Mathf.Min(1, 1 / ratio);
            float height = frame * Mathf.Min(1, ratio);
            battleScenery.uvRect = new Rect((1 - width) * .5f, 0, width, height);
        }

        RawImage DrawPlayer()
        {
            GroundShadow(-345, 115);
            var actor = Picture(stage, "Actors/Projectionist", -330, FloorY + 105, 218, 230,
                new Rect(0, 0, 1, 1), Color.white);
            FitEnemyTexture(actor, 218, 230);
            return actor;
        }

        void GroundShadow(float x, float width)
        {
            if (contactShadow == null)
            {
                const int size = 32;
                contactShadow = new Texture2D(size, size, TextureFormat.RGBA32, false);
                contactShadow.wrapMode = TextureWrapMode.Clamp;
                var pixels = new Color[size * size];
                for (int i = 0; i < pixels.Length; i++)
                {
                    float dx = (i % size + .5f) / size * 2 - 1;
                    float dy = (i / size + .5f) / size * 2 - 1;
                    float opacity = Mathf.Clamp01(1 - dx * dx - dy * dy);
                    pixels[i] = new Color(0, 0, 0, opacity * opacity);
                }
                contactShadow.SetPixels(pixels);
                contactShadow.Apply(false, true);
            }
            var shadow = Rect(stage, "Contact Shadow", x, FloorY, width, 25).gameObject.AddComponent<RawImage>();
            shadow.texture = contactShadow;
            shadow.color = new Color(1, 1, 1, .78f);
            shadow.raycastTarget = false;
        }

        void OnDestroy()
        {
            if (contactShadow != null) Destroy(contactShadow);
            if (experimentStripes != null) Destroy(experimentStripes);
            if (shieldBadge != null) Destroy(shieldBadge);
        }

        (Image frame, Image fill, Text value, Text shield) CreateHealthReadout(Transform parent, float x, bool enemy = false)
        {
            var frame = Panel(parent, enemy ? "Enemy Health Background" : "Player Health Background",
                x, HealthBarY, 242, 17, HealthFrame);
            frame.raycastTarget = false;
            Panel(frame.transform, "Track", 0, 0, 238, 13, Ink).raycastTarget = false;
            if (enemy)
            {
                recentDamage = Panel(parent, "Recent Damage", x, HealthBarY, HealthFillWidth, 11, new Color32(231, 125, 62, 255));
                recentDamage.raycastTarget = false;
                recentDamage.gameObject.SetActive(false);
            }
            if (!enemy)
            {
                playerDamageTrail = Panel(frame.transform, "Player Damage Trail", 0, 0, 0, 11, Color.clear);
                playerDamageTrail.raycastTarget = false;
                playerDamageTrail.gameObject.SetActive(false);
            }
            var fill = Panel(parent, enemy ? "Enemy Health" : "Player Health", x, HealthBarY, HealthFillWidth, 11, HealthRed);
            fill.raycastTarget = false;
            var value = Label(parent, "", x, HealthBarY + 3, 96, 22, 16, Paper);
            value.fontStyle = FontStyle.Bold;
            OutlineText(value);
            if (shieldBadge == null) shieldBadge = HudArt("Guard").texture;
            var badge = Rect(parent, enemy ? "Enemy Shield" : "Shield", x - 124, HealthBarY, 38, 34).gameObject.AddComponent<RawImage>();
            badge.texture = shieldBadge;
            badge.raycastTarget = false;
            var shield = Label(badge.transform, "", 0, 4, 34, 28, 16, Color.white);
            shield.fontStyle = FontStyle.Bold;
            OutlineText(shield);
            return (frame, fill, value, shield);
        }

        void OutlineText(Text value)
        {
            var outline = value.gameObject.AddComponent<Outline>();
            outline.effectColor = Ink;
            outline.effectDistance = new Vector2(1.2f, -1.2f);
        }

        void UpdateHealthReadout(Image frame, Image fill, Text value, Text shield, int health, int maxHealth, int block)
        {
            float width = HealthFillWidth * Mathf.Clamp01((float)health / maxHealth);
            string next = $"{health}/{maxHealth}";
            EaseHealthBar(frame, fill, value, next, width);
            bool guarded = health > 0 && block > 0;
            frame.color = guarded ? BlockFrame : HealthFrame;
            fill.color = guarded ? BlockBlue : HealthRed;
            bool shieldChanged = !string.IsNullOrEmpty(shield.text) && shield.text != block.ToString();
            value.text = next;
            shield.text = block.ToString();
            shield.transform.parent.gameObject.SetActive(guarded);
            if (isBattle && guarded && shieldChanged) PulseHud((RectTransform)shield.transform.parent);
        }

        void Lobby()
        {
            SetSoundscape("Lobby", "Lobby");
            developerRun = false;
            Backdrop("UI/Screening/LobbyBackdrop", new Color(.84f, .77f, .68f));
            Action exit = () => OpenRunConfirmation("退出游戏？", "已保存的放映可在下次继续。", "退出游戏", Application.Quit, null);
            var title = Panel(stage, "Midnight Title", -346, 144, 408, 132, Color.white);
            title.sprite = HudArt("MidnightTitle");
            title.preserveAspect = true;
            title.raycastTarget = false;
            LightLobby(title.rectTransform);
            bool hasSave = GameData.HasKey(RunSaveKey);
            float y = 34;
            if (hasSave) AddResumePreview(MenuEntry("继续放映", ResumeSavedRun));
            MenuEntry(hasSave ? "开始新一局" : "开始放映", BeginNewRun);
            if (developerMode) MenuEntry("开发者试映", StartDeveloperRun);
            MenuEntry("界面设置", OpenPreferences);
            MenuEntry("放映档案", OpenArchive);
            MenuEntry("退出游戏", exit);

            Button MenuEntry(string caption, Action action)
            {
                var button = Button(caption, -346, y, 246, action, rectangularFeedback: false);
                button.image.color = Color.clear;
                button.transition = Selectable.Transition.None;
                var label = button.GetComponentInChildren<Text>();
                label.color = Paper;
                label.fontSize = 25;
                label.fontStyle = FontStyle.Bold;
                OutlineText(label);
                StyleLobbyEntry(button, label);
                y -= 51;
                return button;
            }
        }

        const int CharacterSlotCount = 4;
        const string ProjectionistName = "闻霁";
        const string ProjectionistCharacterId = "Projectionist";
        string runCharacterId = ProjectionistCharacterId;
        Texture2D experimentStripes;

        static readonly (string id, string name, string role, string weapon, string story, string playStyle)[] CharacterPreviews =
        {
            (ProjectionistCharacterId, ProjectionistName, "手枪手", "左轮手枪",
                "闻霁替老影院守末场。散场后，她总要再数一遍空座。\n那晚，售票窗递来一张旧票，圈着她从不卖的座位。",
                "射击消耗子弹，普通装填补满弹匣。\n特殊弹改变命中效果。"),
            ("Cutter", "沈剪秋", "剪辑师", "连帧冲锋枪",
                "沈剪秋专替人剪掉不愿重看的片段。\n有卷废片怎么也剪不净，每一帧都是她。",
                "主动弃牌，攒下剪辑片段。\n接回片段，让下一次扫射多打一段。"),
            ("Mechanic", "陆照", "机修师", "双管霰弹枪",
                "老放映机停转后，陆照仍每天给它上油。\n某夜，他听见机器在空转里报出了自己的名字。",
                "先用零件加固，争取装填的时间。\n两管装满，可以留一发，也可以一齐打出。"),
            ("Usher", "许晚声", "狙击手", "照影长枪",
                "许晚声提灯领观众找座。\n最后一位客人撕下半张票，请她别照向银幕。",
                "提灯照出破绽，给目标留下光记。\n稳住准星，再用长枪打中标记。")
        };

        void ChooseCharacter() => ShowCharacterPreview(0, true);

        void ShowCharacterPreview(int selected, bool animate)
        {
            var character = CharacterPreviews[selected];
            SetSoundscape("Lobby", "Lobby");
            Backdrop("backdrop", new Color(.48f, .37f, .34f));
            var standing = Picture(stage, "Actors/" + character.id + "Select", 244, 41, 475, 492,
                new Rect(0, 0, 1, 1), Color.white);
            FitEnemyTexture(standing, 475, 492);
            var heading = Label(stage, "选择角色", -311, 251, 425, 57, 35, Paper);
            heading.fontStyle = FontStyle.Bold;
            if (animate && !quietMotion)
            {
                if (standing != null) StartCoroutine(OpeningReveal(standing.rectTransform, Vector2.right * 29, .40f, startAlpha: .16f));
                StartCoroutine(OpeningReveal(heading.rectTransform, Vector2.down * 7, .24f));
            }

            var profile = Panel(stage, "Character Profile", -311, 60, 458, 235, Color.white);
            profile.sprite = HudArt("CharacterProfileArtwork");
            profile.raycastTarget = false;
            Label(profile.transform, character.name, 0, 74, 380, 50, 39, Brass).fontStyle = FontStyle.Bold;
            Label(profile.transform, selected == 0 ? $"手枪手  ·  生命 48  ·  弹匣容量 {Combat.Capacity}" : $"{character.role}  ·  {character.weapon}", 0, 33, 380, 27, 18, Paper);
            Label(profile.transform, character.story, 0, -9, 406, 54, 16, Paper);
            Label(profile.transform, character.playStyle, 0, -64, 406, 47, 16, Paper);

            if (animate && !quietMotion) StartCoroutine(OpeningReveal(profile.rectTransform, Vector2.down * 12, .31f, .055f));
            Image portrait = null;
            for (int i = 0; i < CharacterSlotCount; i++)
            {
                float x = -311 + (i - (CharacterSlotCount - 1) * .5f) * 102;
                int index = i;
                var entry = CharacterPreviews[i];
                bool active = i == selected;
                var slot = Panel(stage, entry.name + "头像", x, -130, 88, 82,
                    active ? Color.white : new Color32(161, 141, 123, 238));
                slot.sprite = HudArt("RelicDisplayTile");
                if (animate && !quietMotion)
                    StartCoroutine(OpeningReveal(slot.rectTransform, Vector2.down * 9, .24f, .12f + i * .037f));
                var icon = Picture(slot.transform, "Actors/" + entry.id + "Portrait", 0, -3, 66, 66, FullArtwork, Color.white);
                if (icon != null) icon.raycastTarget = false;
                Label(stage, entry.name, x, -184, 88, 29, 16, active ? Brass : Paper);
                if (active) portrait = slot;
                else AddEvent(slot.gameObject, EventTriggerType.PointerClick, _ =>
                {
                    if (!inComic) ShowCharacterPreview(index, false);
                });
            }

            ArchiveBackButton(stage, "返回主菜单", Lobby);
            if (selected != 0)
            {
                ShowExperimentBanner();
                return;
            }
            TicketIconButton(stage, "确认" + ProjectionistName, () =>
            {
                if (inComic) return;
                runCharacterId = ProjectionistCharacterId;
                inComic = true;
                EventSystem.current.SetSelectedGameObject(null);
                foreach (var control in stage.GetComponentsInChildren<Selectable>())
                    control.interactable = false;
                reel = StartCoroutine(EnterComic(portrait));
            }, 519, "CharacterConfirm", "Confirm Artwork");
        }

        void ShowExperimentBanner()
        {
            var banner = Panel(stage, "Character Experiment Banner", 244, 36, 438, 70,
                new Color32(25, 21, 17, 245));
            banner.raycastTarget = false;
            if (experimentStripes == null)
            {
                const int width = 32, height = 9;
                experimentStripes = new Texture2D(width, height, TextureFormat.RGBA32, false)
                {
                    name = "Experiment caution stripes", wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Point
                };
                var pixels = new Color32[width * height];
                for (int y = 0; y < height; y++)
                for (int x = 0; x < width; x++)
                    pixels[y * width + x] = ((x + 2 * y) % width) < width / 2 ?
                        new Color32(207, 159, 60, 255) : new Color32(30, 25, 19, 255);
                experimentStripes.SetPixels32(pixels);
                experimentStripes.Apply(false, true);
            }
            foreach (float y in new[] { -30f, 30f })
            {
                var stripe = Rect(banner.transform, "Caution Stripe", 0, y, 438, 9).gameObject.AddComponent<RawImage>();
                stripe.texture = experimentStripes;
                stripe.uvRect = new Rect(0, 0, 438f / 32, 1);
                stripe.raycastTarget = false;
            }
            Label(banner.transform, "此角色实验中", 0, 0, 385, 44, 25, Paper).fontStyle = FontStyle.Bold;
        }

        IEnumerator EnterComic(Image portrait)
        {
            if (!quietMotion)
            {
                if (!quietFlash && portrait != null)
                {
                    var rim = portrait.gameObject.AddComponent<Outline>();
                    rim.effectDistance = new Vector2(2, -2);
                    rim.effectColor = new Color(1, .73f, .38f, .90f);
                    yield return new WaitForSecondsRealtime(.08f);
                }
                var screen = Panel(stage, "Film Break", 0, 0, 1280, 720, Color.clear);
                var cuts = new (float x, float y, float angle, float width)[]
                {
                    (-205, 140, 29, 190), (137, 158, -37, 248), (-203, -92, -14, 196),
                    (177, -153, 38, 236), (5, 12, 69, 162)
                };
                var strips = cuts.Select(cut =>
                {
                    var strip = Panel(screen.transform, "Film Cut", cut.x, cut.y, 1700, 0, Ink);
                    strip.rectTransform.localRotation = Quaternion.Euler(0, 0, cut.angle);
                    strip.raycastTarget = false;
                    return strip.rectTransform;
                }).ToArray();
                for (float elapsed = 0; elapsed < .42f; elapsed += Time.unscaledDeltaTime)
                {
                    float progress = elapsed / .42f;
                    for (int i = 0; i < strips.Length; i++)
                    {
                        float open = Mathf.SmoothStep(0, 1, (progress - i * .05f) / .8f);
                        strips[i].sizeDelta = new Vector2(1700, cuts[i].width * open);
                    }
                    screen.color = new Color(Ink.r, Ink.g, Ink.b, Mathf.SmoothStep(0, 1, (progress - .45f) / .55f));
                    yield return null;
                }
                screen.color = Ink;
                yield return null;
            }
            yield return ProjectionistComic();
        }

        IEnumerator ProjectionistComic()
        {
            SetSoundscape("Opening", "Projector");
            Backdrop("", Color.white);
            var page = Picture(stage, "Actors/ProjectionistOpeningComic", 0, 54, 1110, 548,
                new Rect(0, 0, 1, 1), Color.white);
            FitEnemyTexture(page, 1110, 548);
            TicketIconButton(stage, "跳过", SkipComic, 519, "CharacterConfirm", "Continue Artwork");

            if (page != null)
            {
                page.enabled = false;
                // Points follow the torn gutters of ProjectionistOpeningComic, from the top left.
                var topCut = new Vector2(.683f, 0);
                var rightJunction = new Vector2(.587f, .418f);
                var leftEdge = new Vector2(0, .525f);
                var rightEdge = new Vector2(1, .365f);
                var leftJunction = new Vector2(.433f, .443f);
                var bottomCut = new Vector2(.328f, 1);
                var outlines = new[]
                {
                    new[] { Vector2.zero, topCut, rightJunction, leftJunction, leftEdge },
                    new[] { topCut, Vector2.right, rightEdge, rightJunction },
                    new[] { leftEdge, leftJunction, bottomCut, Vector2.up },
                    new[] { leftJunction, rightJunction, rightEdge, Vector2.one, bottomCut }
                };
                var dwell = new[] { .8f, .62f, 1.05f, .9f };
                var panels = new ComicPanel[outlines.Length];
                var size = page.rectTransform.sizeDelta;
                for (int i = 0; i < outlines.Length; i++)
                {
                    var panel = Rect(page.transform, $"Comic Panel {i + 1}", 0, 0, size.x, size.y)
                        .gameObject.AddComponent<ComicPanel>();
                    panels[i] = panel;
                    panel.Outline = outlines[i];
                    PlayCue("Page", .62f, i % 2 == 0 ? -.17f : .17f);
                    panel.texture = page.texture;
                    panel.raycastTarget = false;
                    if (!quietMotion)
                    {
                        const float appearTime = .28f;
                        var offset = new Vector2(i % 2 == 0 ? -16 : 16, i < 2 ? 10 : -10);
                        for (float elapsed = 0; elapsed < appearTime; elapsed += Time.unscaledDeltaTime)
                        {
                            float progress = Mathf.SmoothStep(0, 1, elapsed / appearTime);
                            panel.color = new Color(1, 1, 1, progress);
                            panel.rectTransform.anchoredPosition = offset * (1 - progress);
                            yield return null;
                        }
                        panel.color = Color.white;
                        panel.rectTransform.anchoredPosition = Vector2.zero;
                    }
                    yield return new WaitForSecondsRealtime(dwell[i]);
                }
                foreach (var panel in panels) panel.enabled = false;
                page.enabled = true;
            }
            yield return HoldOpeningComic(page);
            FinishComic();
        }

        void SkipComic()
        {
            if (!inComic) return;
            StopCoroutine(reel);
            FinishComic();
        }

        void ChooseCards()
        {
            SetSoundscape("Lobby", "Projector");
            picks.Clear();
            offers = ScreeningRewards.Opening(cards, RewardRandom());
            RenderChoices();
        }

        void RenderChoices()
        {
            Backdrop("backdrop", new Color(.37f, .31f, .29f));
            var title = Label(stage, "开场牌包", 0, 253, 740, 67, 40, Paper);
            title.fontStyle = FontStyle.Bold;
            if (!quietMotion) StartCoroutine(OpeningReveal(title.rectTransform, Vector2.down * 8, .26f));
            var pickCount = Label(stage, "选择 3 张加入牌组   0/3", 0, 190, 550, 39, 22, Brass);
            var mat = Panel(stage, "Draft Mat", 0, 0, 1134, 328, Color.white);
            mat.sprite = HudArt("OpeningDraftArtwork");
            mat.raycastTarget = false;
            var enter = ReplayButton("进入前厅", 0, -236, 210, StartRun, stage);
            enter.interactable = false;
            enter.image.sprite = HudArt("SettingsTabRest");
            ArchiveBackButton(stage, "返回选角", ChooseCharacter);
            foreach (var card in offers)
            {
                int index = Array.IndexOf(offers, card);
                float x = (index - 2.5f) * 181;
                var entrance = Rect(stage, "Opening Card", x, 16, 158, 205);
                var pane = CardFace(entrance, card, 0, 0, index, false);
                var slot = (RectTransform)pane.parent;
                if (!quietMotion)
                    StartCoroutine(OpeningReveal(entrance, new Vector2(index % 2 == 0 ? -7 : 7, -21),
                        .26f, .045f * index, index % 2 == 0 ? 6 : -6, .06f));
                var border = slot.GetChild(0).gameObject.AddComponent<Outline>();
                border.effectColor = Brass;
                border.effectDistance = new Vector2(2, -2);
                border.enabled = false;
                var tag = Label(stage, "已选择", x, -127, 130, 28, 17, Brass);
                tag.gameObject.SetActive(false);
                Coroutine settle = null;
                AddEvent(pane.gameObject, EventTriggerType.PointerClick, _ =>
                {
                    bool selected = !picks.Remove(card);
                    if (selected)
                    {
                        if (picks.Count == 3) return;
                        picks.Add(card);
                    }
                    border.enabled = selected;
                    tag.gameObject.SetActive(selected);
                    if (!quietMotion)
                    {
                        if (settle != null) StopCoroutine(settle);
                        settle = StartCoroutine(SettleDraftPick(slot, selected));
                    }
                    pickCount.text = $"选择 3 张加入牌组   {picks.Count}/3";
                    enter.interactable = picks.Count == 3;
                    enter.image.sprite = HudArt(enter.interactable ? "SettingsTabFocused" : "SettingsTabRest");
                });
            }
        }

        void StartRun()
        {
            ClearRunSave();
            InitializeRun(offers.Where(picks.Contains));
            foreach (var card in offers.Where(picks.Contains)) TrackDecision("开场选牌", card);
        }

        void InitializeRun(IEnumerable<Card> drafted)
        {
            var starterIds = new[] { "B01", "B01", "B01", "B02", "B02", "B02", "B03", "B03", "B04", "B05" };
            runDeck = starterIds.Select(id => cards.First(c => c.id == id)).Concat(drafted).ToList();
            encounterIndex = 0;
            lastRouteAct = -1;
            runHealth = 48;
            relic = Relic.None;
            ResetRunReport();
            runId = Guid.NewGuid().ToString("N");
            runSeconds = 0;
            roomRecords.Clear();
            RollRoute();
            StartFight();
        }

        void StartFight()
        {
            combat = new Combat(runDeck, Environment.TickCount, CurrentEncounter, runHealth, relic);
            discardChoice = -1;
            runRounds++;
            RenderFight();
            DealNewCards(0);
            if (BattleInAct == BattlesPerAct - 1) CueBossArrival();
            else TurnCue("玩家回合", Brass, 1);
            CueStartingRelics();
        }

        void RenderFight()
        {
            BattleBackdrop();
            isBattle = true;
            AddRoomHeader(RunRoom.Combat);
            playerArt = DrawPlayer();
            bool reelSprite = combat.Enemy.art == "Actors/ScrappedReel";
            float enemyHeight = BattleInAct == BattlesPerAct - 1 ? 190 : BattleInAct == 2 ? 167 : 147;
            GroundShadow(reelSprite ? 302 : 325, reelSprite ? 148 : enemyHeight * .78f);
            enemyArt = Picture(stage, combat.Enemy.art, 325, FloorY + (reelSprite ? 76 : enemyHeight * .5f - 10),
                reelSprite ? 266 : enemyHeight + 32, reelSprite ? 177 : enemyHeight, new Rect(0, 0, 1, 1), Color.white);
            if (!reelSprite && enemyArt != null)
            {
                FitEnemyTexture(enemyArt, enemyHeight + 32, enemyHeight);
                enemyArt.rectTransform.anchoredPosition = new Vector2(325, FloorY + enemyArt.rectTransform.sizeDelta.y * .5f - 10);
            }
            StartBattleAtmosphere();
            target = Panel(stage, "Target", 325, FloorY + 80, 244, 170, Color.clear).rectTransform;
            var healthHud = Rect(stage, "Health Readouts", 0, 0, 1280, 720);
            (playerHealthFrame, playerHealth, playerText, shieldText) = CreateHealthReadout(healthHud, -345);
            (enemyHealthFrame, enemyHealth, enemyText, enemyShieldText) = CreateHealthReadout(healthHud, 325, true);
            var enemyName = Label(healthHud, combat.Enemy.name, 325, HealthLabelY, 270, 22, 17, Paper);
            OutlineText(enemyName);
            enemyName.gameObject.SetActive(false);
            WireBattleHover(target.gameObject, true, visible =>
                enemyName.gameObject.SetActive(visible && combat.EnemyHealth > 0));
            playerOrder.Clear();
            enemyOrder.Clear();
            badges.Clear();
            badgeCounts.Clear();
            shownStatusCounts.Clear();
            badgeTips.Clear();
            readActorTooltip = null;
            WireActorHover(target.gameObject, true);
            var playerHit = Panel(stage, "Player Hover", -345, FloorY + 102, 128, 203, Color.clear);
            WireActorHover(playerHit.gameObject, false);
            BuildEnemyIntent();
            BuildEnergyDisplay();
            var magazine = Panel(stage, "Magazine", -557, -121, 138, 54, Color.clear);
            magazineHud = magazine.rectTransform;
            magazine.raycastTarget = false;
            var shellHint = Label(stage, "", -503, -67, 220, 24, 16, Paper);
            OutlineText(shellHint);
            aimedShell = Panel(magazine.transform, "Aimed Chamber", -52.5f, 0, 21, 45, new Color32(245, 183, 97, 125));
            aimedShell.raycastTarget = false;
            aimedShell.gameObject.SetActive(false);
            for (int i = 0; i < shellIcons.Length; i++)
            {
                var well = Panel(magazine.transform, "Shell Slot", -52.5f + 21 * i, 0, 21, 48, Color.clear);
                var casing = Panel(well.transform, "Cartridge", 0, 0, 19, 43, Color.white);
                casing.preserveAspect = true;
                casing.raycastTarget = false;
                shellIcons[i] = casing;
                int chamber = i;
                AddEvent(well.gameObject, EventTriggerType.PointerEnter, _ =>
                {
                    if (busy || combat.ChoosingDiscard) return;
                    shellHint.text = chamber >= combat.Ammo.Count ? "空弹位" :
                        (chamber == 0 ? "下一发 · " : $"第 {chamber + 1} 发 · ") + Combat.ShellName(combat.Ammo[chamber]);
                });
                AddEvent(well.gameObject, EventTriggerType.PointerExit, _ => shellHint.text = "");
            }
            drawText = Pile("摸牌堆", -570, -310, "DrawPile", DrawPileListing);
            discardText = Pile("弃牌堆", 570, -310, "DiscardPile", () => combat.Discard.AsEnumerable().Reverse());
            exhaustText = Pile("消耗牌堆", 570, -139, "ExhaustPile", () => combat.Exhausted.AsEnumerable().Reverse());
            statusText = Label(stage, "", 0, -119, 365, 36, 19, Paper);
            handCounter = Label(stage, "", 0, -119, 180, 26, 18, Paper);
            hand = Rect(stage, "Fan", 0, -247, 940, 200);
            endTurnButton = Button("结束回合", 548, -219, 138, () => { if (!longConfirm) EndTurn(); }, rectangularFeedback: false);
            turnLabel = endTurnButton.GetComponentInChildren<Text>();
            turnLabel.fontStyle = FontStyle.Bold;
            OutlineText(turnLabel);
            endTurnButton.image.sprite = HudArt("EndTurn");
            endTurnButton.GetComponent<RectTransform>().sizeDelta = new Vector2(163, 57);
            turnLabel.rectTransform.anchoredPosition = new Vector2(0, 1);
            turnLabel.alignByGeometry = true;
            InstallTurnHold();
            Refresh();
            if (combat.ChoosingDiscard) ShowDiscard();
        }

        static void FitEnemyTexture(RawImage image, float width, float height)
        {
            if (image == null) return;
            float aspect = (float)image.texture.width / image.texture.height;
            image.rectTransform.sizeDelta = new Vector2(Mathf.Min(width, height * aspect), Mathf.Min(height, width / aspect));
        }

        Text Pile(string label, float x, float y, string artwork, Func<IEnumerable<Card>> listing)
        {
            bool exhausted = artwork == "ExhaustPile";
            var tray = Panel(stage, label, x, y + 7, 106, 92, Color.clear);
            AddEvent(tray.gameObject, EventTriggerType.PointerClick, _ => InspectCards(label, listing()), clickFeedback: false);
            var idle = new Color(.88f, .86f, .82f);
            var icon = Panel(tray.transform, "Pile Artwork", 0, 1, exhausted ? 59 : 74, exhausted ? 59 : 74, idle);
            icon.sprite = HudArt(artwork);
            icon.preserveAspect = true;
            icon.raycastTarget = false;
            AddEvent(tray.gameObject, EventTriggerType.PointerEnter, _ => icon.color = Color.white);
            AddEvent(tray.gameObject, EventTriggerType.PointerExit, _ => icon.color = idle);

            Transform countParent = icon.transform;
            if (!exhausted)
            {
                var badge = Panel(tray.transform, "Pile Count Badge", 26, -17, 34, 34, Color.white);
                badge.sprite = HudArt("PileCounter");
                badge.preserveAspect = true;
                badge.raycastTarget = false;
                countParent = badge.transform;
            }
            var count = Label(countParent, "", 0, 3, exhausted ? 42 : 30, 26, exhausted ? 23 : 19, Paper);
            count.fontStyle = FontStyle.Bold;
            count.resizeTextForBestFit = true;
            count.resizeTextMinSize = 14;
            count.resizeTextMaxSize = count.fontSize;
            OutlineText(count);
            return count;
        }

        void Update()
        {
            TickAudio(Time.unscaledDeltaTime);
            if (room != RunRoom.None && inspection == null && Application.isFocused) runSeconds += Time.unscaledDeltaTime;
            FitStage();
            if (Input.GetMouseButtonDown(1))
            {
                if (closeCardPreview != null) { closeCardPreview(); return; }
                if (cancelAim != null) { cancelAim(); return; }
                if (ClearDiscardSelection()) return;
            }
            UpdateTurnHold();
        }

        void InspectCards(string title, IEnumerable<Card> source, bool duringBattle = true)
        {
            if (inspection != null || (duringBattle && (busy || combat.ChoosingDiscard))) return;
            var listing = source.ToArray();
            var previousFocus = EventSystem.current.currentSelectedGameObject;
            EventSystem.current.SetSelectedGameObject(null);
            bool deck = title == "本局牌组";
            var (iconName, help, emptyMessage) = title switch
            {
                "摸牌堆" => ("DrawPile", "按牌名展示剩余牌，不显示实际抽牌顺序。", "摸牌堆已空"),
                "弃牌堆" => ("DiscardPile", "最近弃掉的牌排在前面。", "还没有弃牌"),
                "消耗牌堆" => ("ExhaustPile", "已消耗的牌本场不会再抽到。", "还没有消耗牌"),
                _ => ("Deck", "", "")
            };
            var window = Panel(stage, title + "预览", 0, 0, 1280, 720, ModalShade);
            inspection = window.gameObject;
            RevealSurface(window.rectTransform);
            updateEnemyHover?.Invoke();
            closeBrowser = () =>
            {
                RetireSurface(window.rectTransform);
                inspection = null;
                closeBrowser = null;
                if (previousFocus != null && previousFocus.activeInHierarchy)
                    EventSystem.current.SetSelectedGameObject(previousFocus);
            };
            Picture(window.transform, "UI/Screening/DeckRegisterArtwork", 0, 0, 1170, 658,
                new Rect(0, 0, 1, 1), Color.white);
            var icon = Panel(window.transform, "Card Browser Icon", -144, 280, 42, 42, Color.white);
            icon.sprite = HudArt(iconName);
            icon.preserveAspect = true;
            icon.raycastTarget = false;
            Label(window.transform, $"{title} · {listing.Length} 张", 17, 280, 580, 55, 32, Paper).fontStyle = FontStyle.Bold;
            var hint = Label(window.transform, help, 0, deck ? -241 : 226, 1040, 24, 17, Brass);
            var gridTint = new Color32(15, 11, 12, 155);
            int sort = 0;
            bool ascending = true, previewUpgrades = false;
            ScrollRect current = null;
            Card[] previousOrder = null;
            var names = new[] { "获得顺序", "类型", "耗能", "拼音顺序" };
            var sortButtons = new Button[names.Length];
            Button preview = null;
            void Render(bool preservePosition = false)
            {
                float position = preservePosition && current != null ? current.verticalNormalizedPosition : 1;
                bool hadGrid = current != null;
                Dictionary<Card, Queue<Vector2>> homes = null;
                if (!quietMotion && hadGrid && !preservePosition &&
                    (!current.vertical || current.verticalNormalizedPosition > .98f))
                {
                    homes = new Dictionary<Card, Queue<Vector2>>();
                    for (int i = 0; i < previousOrder.Length; i++)
                    {
                        var card = previousOrder[i];
                        if (!homes.TryGetValue(card, out var slots)) homes.Add(card, slots = new Queue<Vector2>());
                        slots.Enqueue(stage.InverseTransformPoint(current.content.GetChild(i).position));
                    }
                }
                if (current != null)
                {
                    current.gameObject.SetActive(false);
                    Destroy(current.gameObject);
                }
                IEnumerable<Card> ordered = listing;
                switch (sort)
                {
                    case 1: ordered = listing.OrderBy(ArchiveType).ThenBy(card => card.cost); break;
                    case 2: ordered = listing.OrderBy(card => card.cost); break;
                    case 3: ordered = listing.OrderBy(card => card.name, StringComparer.Create(new System.Globalization.CultureInfo("zh-CN"), false)); break;
                }
                if (!ascending) ordered = ordered.Reverse();
                previousOrder = ordered.ToArray();
                var shown = previousOrder.Select(card => previewUpgrades && !card.upgraded && card.effect != "curse" ? card.Upgrade() : card).ToArray();
                current = CardGrid(window.transform, shown, -15, 426, position, hint, help,
                    choose: (index, _) => PreviewArchiveCard(window.transform, shown[index]),
                    width: 1090, cardScale: .91f, firstRowCenter: 106);
                current.GetComponent<Image>().color = gridTint;
                if (homes != null)
                {
                    for (int i = 0; i < previousOrder.Length; i++)
                    {
                        var slot = (RectTransform)current.content.GetChild(i);
                        Vector2 previous = homes[previousOrder[i]].Dequeue();
                        var home = (Vector2)stage.InverseTransformPoint(slot.position);
                        if (Mathf.Abs(home.y + 15) > 245 || Mathf.Abs(previous.y + 15) > 245) continue;
                        var face = (RectTransform)slot.GetChild(0);
                        Vector2 offset = slot.InverseTransformPoint(stage.TransformPoint(previous));
                        if (offset.sqrMagnitude > 4)
                            AnimateHud(face, .22f, t => face.anchoredPosition = offset * Mathf.Pow(1 - t, 3));
                    }
                }
                else if (hadGrid) RevealSurface(current.viewport);
                if (!deck) return;
                for (int i = 0; i < sortButtons.Length; i++)
                {
                    bool active = sort == i;
                    DecorateBrowserButton(sortButtons[i], names[i] + (active ? ascending ? " ↑" : " ↓" : ""), active);
                }
                DecorateBrowserButton(preview, previewUpgrades ? "查看原牌" : "预览升级", previewUpgrades);
            }
            if (deck)
            {
                for (int i = 0; i < names.Length; i++)
                {
                    int option = i;
                    sortButtons[i] = Button(names[i], (i - 1.5f) * 171, 226, 150, () =>
                    {
                        ascending = sort != option || !ascending;
                        sort = option;
                        Render();
                    }, window.transform, rectangularFeedback: false);
                }
                preview = Button("预览升级", 448, -280, 172, () =>
                {
                    previewUpgrades = !previewUpgrades;
                    Render(true);
                }, window.transform, rectangularFeedback: false);
            }
            string backLabel = duringBattle ? "返回战斗" : "返回";
            ArchiveBackButton(window.transform, backLabel, () => closeBrowser());
            if (!deck && listing.Length == 0)
            {
                var empty = Panel(window.transform, "Empty Pile", 0, -15, 1090, 426, gridTint);
                empty.raycastTarget = false;
                var artwork = Picture(empty.transform, "UI/Screening/EmptyPileArtwork", 0, 21, 204, 153,
                    new Rect(0, 0, 1, 1), Color.white);
                FitEnemyTexture(artwork, 204, 153);
                Label(empty.transform, emptyMessage, 0, -84, 440, 38, 23, Paper);
                RoomArrive(empty.rectTransform, Vector2.down * 9, .025f);
            }
            else Render();

            void DecorateBrowserButton(Button button, string caption, bool active)
            {
                button.image.sprite = HudArt(active ? "SettingsTabFocused" : "SettingsTabRest");
                button.image.color = Color.white;
                var colors = button.colors;
                colors.highlightedColor = new Color32(255, 227, 186, 255);
                colors.pressedColor = new Color32(188, 155, 127, 255);
                button.colors = colors;
                var label = button.GetComponentInChildren<Text>();
                label.text = caption;
                label.color = active ? Paper : new Color32(208, 190, 170, 255);
                label.fontStyle = active ? FontStyle.Bold : FontStyle.Normal;
            }
        }


        ScrollRect CardGrid(Transform parent, IReadOnlyList<Card> listing, float y, float height, float position,
            Text hint = null, string help = "", Action<int, float> choose = null, int selected = -1,
            Func<int, bool> selectable = null, float width = 1060, int columns = 5, bool translucentBackground = false,
            IReadOnlyList<int> copies = null, float cardScale = 1, float? firstRowCenter = null)
        {
            var grid = Panel(parent, "Scrollable Cards", 0, y, width, height, new Color32(29, 24, 23, translucentBackground ? (byte)128 : (byte)250));
            var scroll = grid.gameObject.AddComponent<ScrollRect>();
            float viewWidth = width - 50;
            var view = Rect(grid.transform, "Viewport", -13, 0, viewWidth, height);
            view.gameObject.AddComponent<RectMask2D>();
            var background = view.gameObject.AddComponent<Image>();
            background.color = new Color(0, 0, 0, 0);
            int rows = (listing.Count + columns - 1) / columns;
            float rowHeight = 234 * cardScale;
            float top = firstRowCenter ?? (cardScale < 1 ? 127 : 123);
            float bottom = firstRowCenter ?? 123 * cardScale;
            float contentHeight = Mathf.Max(height, top + (rows - 1) * rowHeight + bottom);
            var content = Rect(view, "Grid Content", 0, 0, viewWidth, contentHeight);
            content.anchorMin = content.anchorMax = new Vector2(.5f, 1);
            content.pivot = new Vector2(.5f, 1);
            content.anchoredPosition = Vector2.zero;
            scroll.viewport = view;
            scroll.content = content;
            scroll.horizontal = false;
            scroll.vertical = contentHeight > height;
            scroll.scrollSensitivity = 47;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            if (scroll.vertical)
            {
                var track = Panel(grid.transform, "Scroll Track", width / 2 - 19, 0, 12, height - 12, Ink);
                var bar = track.gameObject.AddComponent<Scrollbar>();
                var slide = Rect(track.transform, "Slide Area", 0, 0, 12, height - 12);
                slide.anchorMin = Vector2.zero;
                slide.anchorMax = Vector2.one;
                slide.offsetMin = Vector2.zero;
                slide.offsetMax = Vector2.zero;
                var handle = Panel(slide, "Handle", 0, 0, 12, 0, Brass);
                handle.rectTransform.anchorMin = Vector2.zero;
                handle.rectTransform.anchorMax = Vector2.one;
                handle.rectTransform.offsetMin = Vector2.zero;
                handle.rectTransform.offsetMax = Vector2.zero;
                bar.handleRect = handle.rectTransform;
                bar.targetGraphic = handle;
                bar.direction = Scrollbar.Direction.BottomToTop;
                scroll.verticalScrollbar = bar;
            }
            if (hint != null) hint.text = help;
            if (listing.Count == 0) Label(content, "这里还没有牌", 0, 0, 480, 53, 24, Paper);
            for (int i = 0; i < listing.Count; i++)
            {
                int index = i;
                var card = listing[index];
                float spacing = Mathf.Min(191, viewWidth / columns);
                var positionInGrid = new Vector2((i % columns - (columns - 1) / 2f) * spacing, -top - i / columns * rowHeight);
                var hit = CardFace(content, card, 0, 0, i, false, index == selected, view);
                var slot = (RectTransform)hit.parent;
                slot.anchorMin = slot.anchorMax = new Vector2(.5f, 1);
                slot.anchoredPosition = positionInGrid;
                slot.localScale = Vector3.one * cardScale;
                if (copies != null && copies[i] > 1)
                {
                    var badge = Panel(slot.GetChild(0), "History Card Copies", 60, -84, 29, 29, Color.white);
                    badge.sprite = HudArt("PileCounter");
                    badge.raycastTarget = false;
                    var count = Label(badge.transform, copies[i].ToString(), 0, 2, 25, 21, 16, Paper);
                    count.fontStyle = FontStyle.Bold;
                    OutlineText(count);
                }
                bool allowed = selectable == null || selectable(index);
                if (!allowed)
                    Label(hit.parent, card.upgraded ? "已升级" : "无法升级", 0, -107, 150, 20, 15, Brass);
                AddEvent(hit.gameObject, EventTriggerType.Scroll, e => scroll.OnScroll((PointerEventData)e));
                AddEvent(hit.gameObject, EventTriggerType.InitializePotentialDrag, e => scroll.OnInitializePotentialDrag((PointerEventData)e));
                AddEvent(hit.gameObject, EventTriggerType.BeginDrag, e => scroll.OnBeginDrag((PointerEventData)e));
                AddEvent(hit.gameObject, EventTriggerType.Drag, e => scroll.OnDrag((PointerEventData)e));
                AddEvent(hit.gameObject, EventTriggerType.EndDrag, e => scroll.OnEndDrag((PointerEventData)e));
                AddEvent(hit.gameObject, EventTriggerType.PointerEnter, _ =>
                {
                    hit.parent.SetAsLastSibling();
                    if (hint != null)
                    {
                        string keyword = card.expose > 0 ? ExplainStatuses("易伤") :
                            card.effect == "fire" ? ExplainStatuses("灼烧") :
                            card.effect == "pierce" ? "穿甲 · 每次命中无视至多 4 格挡" : help;
                        hint.text = keyword;
                    }
                });
                AddEvent(hit.gameObject, EventTriggerType.PointerExit, _ => { if (hint != null) hint.text = help; });
                if (choose != null && allowed)
                    AddEvent(hit.gameObject, EventTriggerType.PointerClick, _ => choose(index, scroll.verticalNormalizedPosition));
            }
            Canvas.ForceUpdateCanvases();
            scroll.verticalNormalizedPosition = position;
            return scroll;
        }

        void Readout()
        {
            endTurnButton.interactable = !busy && !combat.ChoosingDiscard;
            bool ready = endTurnButton.interactable && combat.Hand.Count > 0 &&
                !combat.Hand.Any(combat.CanPlay);
            endTurnButton.image.color = ready ? new Color32(255, 220, 145, 255) : Color.white;
            if (ready && !readyToEndTurn) PulseHud(endTurnButton.image.rectTransform, .045f);
            readyToEndTurn = ready;
            turnLabel.color = Paper;
            turnLabel.text = combat.ChoosingDiscard ? "请先确认弃牌" : busy ? "结算中" : $"结束第 {combat.Turn} 回合";
            headerHealth.text = $"{combat.Health}/48";
            ReadIntent();
            ReadStatuses(false);
            ReadStatuses(true);
            readActorTooltip?.Invoke();
            UpdateHealthReadout(playerHealthFrame, playerHealth, playerText, shieldText, combat.Health, 48, combat.Block);
            UpdateHealthReadout(enemyHealthFrame, enemyHealth, enemyText, enemyShieldText,
                combat.EnemyHealth, combat.Enemy.health, combat.EnemyBlock);
            int capacity = combat.EnergyAtTurnStart;
            string energy = $"{combat.Energy}/{capacity}";
            if (!string.IsNullOrEmpty(ammoText.text) && ammoText.text != energy) PulseHud(ammoText.rectTransform);
            ammoText.text = energy;
            for (int i = 0; i < shellIcons.Length; i++)
            {
                bool loaded = i < combat.Ammo.Count;
                var shell = loaded ? combat.Ammo[i] : Shell.Normal;
                var casing = shellIcons[i];
                var sprite = HudArt(shell == Shell.Fire ? "CartridgeFire" :
                    shell == Shell.Pierce ? "CartridgePierce" : "Cartridge");
                Color tint = loaded ? Color.white : new Color32(96, 89, 84, 100);
                if (casing.sprite != null && (casing.sprite != sprite || casing.color != tint))
                    PulseHud(casing.rectTransform, loaded ? .16f : -.15f);
                casing.sprite = sprite;
                casing.color = tint;
            }
            drawText.text = combat.DrawPile.Count.ToString();
            discardText.text = combat.Discard.Count.ToString();
            exhaustText.text = combat.Exhausted.Count.ToString();
            statusText.text = "";
            handCounter.text = $"手牌 {combat.Hand.Count}/{Combat.HandLimit}";
            handCounter.gameObject.SetActive(handCount && !busy && !combat.ChoosingDiscard);
        }

        void Refresh()
        {
            Readout();
            foreach (var face in handFaces)
                if (face != null && face.parent == stage)
                {
                    face.gameObject.SetActive(false);
                    Destroy(face.gameObject);
                }
            Clear(hand);
            handFaces.Clear();
            for (int i = 0; i < combat.Hand.Count; i++)
            {
                var position = HandSlotPosition(i, combat.Hand.Count);
                CardFace(hand, combat.Hand[i], position.x, position.y, i, true);
            }
        }

        static Vector2 HandSlotPosition(int index, int count)
        {
            float offset = index - (count - 1) * .5f;
            float step = count < 2 ? 0 : Mathf.Min(136, 790f / (count - 1));
            float edge = 2 * offset / Mathf.Max(1, count - 1);
            return new Vector2(offset * step, -12 * edge * edge);
        }

        static readonly Color32 ProjectionistCardColor = new Color32(207, 105, 83, 255);

        RectTransform CardFace(Transform parent, Card card, float x, float y, int index, bool inFight, bool chosen = false, RectTransform viewport = null)
        {
            Color rarity = (card.type is "诅咒" or "事件" or "任务" or "状态" ? card.type : card.Rarity) switch
            {
                "罕见" => new Color32(139, 198, 221, 255),
                "稀有" => new Color32(238, 192, 95, 255),
                "诅咒" or "特殊" => new Color32(190, 146, 218, 255),
                "事件" => new Color32(137, 190, 133, 255),
                "任务" => new Color32(234, 142, 99, 255),
                "状态" => new Color32(177, 174, 123, 255),
                _ => new Color32(225, 220, 209, 255)
            };
            bool special = inFight && card.effect == "shot" && combat.Ammo.Count > 0 && combat.Ammo[0] != Shell.Normal;
            var slot = Rect(parent, card.name + " Slot", x, y, 158, 205);
            var pane = Panel(slot, card.name, 0, 0, 158, 205, ProjectionistCardColor);
            pane.sprite = HudArt("UnifiedCardTemplate");
            pane.raycastTarget = false;
            if (chosen || special)
            {
                var edgeHighlight = pane.gameObject.AddComponent<Outline>();
                edgeHighlight.effectColor = Brass;
                edgeHighlight.effectDistance = new Vector2(2, -2);
            }
            var inlay = Panel(pane.transform, "Card Rarity Inlay", 0, 0, 158, 205, rarity);
            inlay.sprite = HudArt("CardTemplateInlay");
            inlay.raycastTarget = false;
            var body = Rect(pane.transform, "Card Content", 0, 0, 146, 193);
            var cost = Panel(body, "Energy Cost", -56, 78, 26, 25, Color.white);
            cost.sprite = HudArt("CatalogCost");
            cost.raycastTarget = false;
            bool unavailable = inFight && !combat.ChoosingDiscard && !combat.CanPlay(card);
            var costText = Label(cost.transform, string.IsNullOrEmpty(card.id) ? "—" : card.cost.ToString(),
                0, 1, 26, 23, 17, unavailable ? new Color32(201, 186, 180, 255) : Paper);
            costText.fontStyle = FontStyle.Bold;
            costText.alignByGeometry = true;
            if (unavailable)
            {
                var slash = Panel(cost.transform, "Unplayable", 0, 0, 31, 3, new Color32(218, 80, 65, 255));
                slash.raycastTarget = false;
                slash.rectTransform.localRotation = Quaternion.Euler(0, 0, 37);
            }
            var name = Label(body, card.name, 0, 77, 84, 18, 16, Ink);
            name.fontStyle = FontStyle.Bold;
            name.alignByGeometry = true;
            name.resizeTextForBestFit = true;
            name.resizeTextMinSize = 11;
            name.resizeTextMaxSize = 16;
            int category = ArchiveType(card);
            string type = category == 0 ? "◆" : category == 1 ? "✦" : category == 5 ? "◇" : "×";
            if (!string.IsNullOrEmpty(card.id)) Picture(body, card.id, 0, 33, 130, 65, new Rect(0, 0, 1, 1), Color.white);
            if (string.IsNullOrEmpty(card.id) || !art.TryGetValue(card.id, out var illustration) || illustration == null)
                Label(body, type, 0, 33, 90, 57, 32, rarity);
            var typeLabel = Label(body, CardCategoryNames[category], 0, -10, 57, 17, 13, Ink);
            typeLabel.gameObject.name = "Card Type";
            typeLabel.alignByGeometry = true;
            bool battlePreview = inFight || parent == discardPrompt;
            string description = string.IsNullOrEmpty(card.id) ? "旧记录未保存这张牌的资料。" :
                (battlePreview ? combat : catalog).Describe(card, battlePreview);
            description = description.Replace("消耗 1 发子弹", "耗弹 1 发")
                .Replace("张牌，然后弃 1 张", "张牌，弃 1 张")
                .Replace("，可替换普通弹", "。\n可替换普通弹")
                .Replace("用普通弹填满空位", "用普通弹填满弹匣")
                .Replace("。获得", "。\n获得")
                .Replace("。消耗", "。\n消耗")
                .Replace("对燃烧目标伤害", "敌灼烧时伤害")
                .Replace("使用穿甲弹时伤害", "穿甲弹伤害")
                .Replace("本回合主动弃牌：每段", "本回合弃牌后每段")
                .Replace("主动弃此牌：格挡 ", "主动弃此牌：格挡")
                .Replace("。\n", "\n").TrimEnd('。');
            description = System.Text.RegularExpressions.Regex.Replace(description, @"点伤害 ([0-9]+) 次", "点伤害×$1");
            description = System.Text.RegularExpressions.Regex.Replace(description, @" +(?=[0-9+])|(?<=[0-9]) (?=[发张层点格])", "");
            description = System.Text.RegularExpressions.Regex.Replace(description, @"\+?[0-9]+",
                match => $"<color=#F2D099>{match.Value}</color>");
            if (card.discardBlock > 0 && card.discardDraw > 0)
                description = description.Replace("主动弃此牌：", "主动弃此牌：\n");
            var rules = Label(body, description, 2, -53, 122, 65, 15, Paper);
            rules.gameObject.name = "Card Rules";
            rules.alignment = description.Contains('\n') ? TextAnchor.MiddleLeft : TextAnchor.MiddleCenter;
            rules.horizontalOverflow = HorizontalWrapMode.Wrap;
            rules.lineSpacing = .92f;
            rules.resizeTextForBestFit = true;
            rules.resizeTextMinSize = 11;
            rules.resizeTextMaxSize = 15;
            var hit = Panel(slot, "Hit Area", 0, 0, 158, 205, Color.clear);
            var face = pane.rectTransform;
            bool inHand = inFight && parent == hand;
            if (inHand)
            {
                slot.localRotation = Quaternion.Euler(0, 0, Mathf.Clamp(-x / 48f, -9, 9));
                if (combat.Hand.Count >= 8)
                {
                    float step = HandSlotPosition(1, combat.Hand.Count).x - HandSlotPosition(0, combat.Hand.Count).x;
                    float left = index == 0 ? -79 : -step / 2;
                    float right = index == combat.Hand.Count - 1 ? 79 : step / 2;
                    hit.rectTransform.localRotation = Quaternion.Inverse(slot.localRotation);
                    hit.rectTransform.localPosition = Quaternion.Inverse(slot.localRotation) * new Vector3((left + right) / 2, 0);
                    hit.rectTransform.sizeDelta = new Vector2(right - left, 205);
                }
                var edge = SoftCardSurface();
                foreach (var surface in pane.GetComponentsInChildren<Image>())
                {
                    if (surface.sprite != null) continue;
                    surface.sprite = edge;
                    surface.type = Image.Type.Sliced;
                }
                handFaces.Add(face);
            }

            bool dragging = false, draggedSincePress = false;
            Matrix4x4 originalFaceFromWorld = Matrix4x4.identity;
            Coroutine cardMotion = null;
            void StopFaceMotion()
            {
                if (cardMotion == null) return;
                StopCoroutine(cardMotion);
                cardMotion = null;
            }

            void MoveFace(Vector2 to, float time, float scale)
            {
                StopFaceMotion();
                StopHudMotion(face);
                if (quietMotion)
                {
                    face.anchoredPosition = to;
                    face.localScale = Vector3.one * scale;
                }
                else cardMotion = StartCoroutine(MoveCard(face, to, time, scale));
            }

            void Return()
            {
                StopFaceMotion();
                face.SetParent(slot, false);
                face.localRotation = Quaternion.identity;
                face.localScale = Vector3.one;
                face.anchoredPosition = Vector2.zero;
                rules.text = description;
                rules.color = Paper;
            }
            AddEvent(hit.gameObject, EventTriggerType.PointerEnter, _ =>
            {
                if (busy || dragging || (inHand && combat.ChoosingDiscard && discardChoice == index)) return;
                if (inHand)
                {
                    StopFaceMotion();
                    face.SetParent(stage, true);
                    face.SetAsLastSibling();
                    face.localRotation = Quaternion.identity;
                    Vector2 slotPoint = stage.InverseTransformPoint(slot.position);
                    MoveFace(slotPoint + Vector2.up * 59, .13f, 1.20f);
                    SpaceHandNeighbors(index, true);
                    return;
                }
                StopHudMotion(face);
                face.SetAsLastSibling();
                face.localRotation = Quaternion.identity;
                face.localScale = Vector3.one * 1.23f;
                face.anchoredPosition = new Vector2(0, 22);
                if (viewport != null)
                {
                    var top = face.TransformPoint(0, face.rect.yMax, 0);
                    float overflow = viewport.InverseTransformPoint(top).y - (viewport.rect.yMax - 2);
                    if (overflow > 0)
                        face.anchoredPosition += (Vector2)slot.InverseTransformVector(viewport.TransformVector(0, -overflow, 0));
                }
            });
            AddEvent(hit.gameObject, EventTriggerType.PointerExit, _ =>
            {
                if (dragging || (inHand && combat.ChoosingDiscard && discardChoice == index)) return;
                if (inHand)
                {
                    face.SetParent(slot, true);
                    face.localRotation = Quaternion.identity;
                    MoveFace(Vector2.zero, .15f, 1);
                    SpaceHandNeighbors(index, false);
                }
                else Return();
            });
            if (!inFight) return hit.rectTransform;
            AddEvent(hit.gameObject, EventTriggerType.PointerDown, e =>
            {
                if (((PointerEventData)e).button == PointerEventData.InputButton.Left && !dragging)
                    draggedSincePress = false;
            });
            AddEvent(hit.gameObject, EventTriggerType.BeginDrag, e =>
            {
                var pointer = (PointerEventData)e;
                if (pointer.button != PointerEventData.InputButton.Left) return;
                // The same hit area receives both click and drag events in uGUI.
                draggedSincePress = true;
                pointer.eligibleForClick = false;
                if (busy || combat.ChoosingDiscard || cancelAim != null) return;
                if (!combat.CanPlay(card)) { CueRejectedCard(card, face); return; }
                StopFaceMotion();
                originalFaceFromWorld = face.worldToLocalMatrix;
                dragging = true;
                PlayCue("CardGrab", .62f);
                face.SetParent(stage, true);
                face.SetAsLastSibling();
                cancelAim = () => EndAim(false);
                updateEnemyHover?.Invoke();
            });
            AddEvent(hit.gameObject, EventTriggerType.Drag, e =>
            {
                if (!dragging) return;
                RectTransformUtility.ScreenPointToLocalPointInRectangle(stage, ((PointerEventData)e).position, null, out var pos);
                if (card.effect != "shot")
                {
                    face.anchoredPosition = pos;
                    return;
                }
                var start = face.anchoredPosition + Vector2.up * 60;
                bool locked = RectTransformUtility.RectangleContainsScreenPoint(target, ((PointerEventData)e).position);
                DrawAim(start, pos, locked);
            });
            void EndAim(bool commit)
            {
                dragging = false;
                cancelAim = null;
                SpaceHandNeighbors(index, false);
                ResetAimVisuals();
                if (commit)
                {
                    Return();
                    TryPlay(index);
                }
                else
                {
                    rules.text = description;
                    rules.color = Paper;
                    face.SetParent(slot, true);
                    face.localRotation = Quaternion.identity;
                    MoveFace(Vector2.zero, .17f, 1);
                }
                updateEnemyHover?.Invoke();
            }

            AddEvent(hit.gameObject, EventTriggerType.EndDrag, e =>
            {
                if (!dragging) return;
                var pointer = ((PointerEventData)e).position;
                RectTransformUtility.ScreenPointToLocalPointInRectangle(stage, pointer, null, out var pos);
                if (card.effect == "shot")
                {
                    EndAim(RectTransformUtility.RectangleContainsScreenPoint(target, pointer));
                    return;
                }
                var originalFacePoint = originalFaceFromWorld.MultiplyPoint3x4(stage.TransformPoint(pos));
                bool returnedToHand = RectTransformUtility.RectangleContainsScreenPoint(hand, pointer) ||
                    RectTransformUtility.RectangleContainsScreenPoint(hit.rectTransform, pointer) ||
                    face.rect.Contains(originalFacePoint);
                EndAim(!returnedToHand && IsSkillDrop(pos));
            });
            AddEvent(hit.gameObject, EventTriggerType.PointerClick, _ =>
            {
                if (busy || dragging || draggedSincePress) return;
                Return();
                if (combat.ChoosingDiscard)
                {
                    discardChoice = index;
                    ShowDiscard();
                }
                else if (!combat.CanPlay(card)) CueRejectedCard(card, face);
                else if (card.effect != "shot") TryPlay(index);
            }, clickFeedback: false);
            return slot;
        }

        void AddEvent(GameObject obj, EventTriggerType type, Action<BaseEventData> callback, bool clickFeedback = true)
        {
            var events = obj.GetComponent<EventTrigger>() ?? obj.AddComponent<EventTrigger>();
            var entry = new EventTrigger.Entry { eventID = type };
            entry.callback.AddListener(e =>
            {
                if (type == EventTriggerType.PointerClick && e is PointerEventData pointer &&
                    pointer.button != PointerEventData.InputButton.Left) return;
                if (clickFeedback && type == EventTriggerType.PointerClick)
                    PlayCue("UiClick", .48f);
                callback(e);
            });
            events.triggers.Add(entry);
            if (clickFeedback && type == EventTriggerType.PointerClick && obj.GetComponent<Selectable>() == null)
            {
                var control = obj.AddComponent<Selectable>();
                AddControlFeedback(control);
            }
        }

        void TryPlay(int index)
        {
            if (busy) return;
            var card = combat.Hand[index];
            if (!combat.CanPlay(card)) { ShowPlayBlocked(card); return; }
            StartCoroutine(PlayCard(index));
        }

        Image playNotice;

        void ShowPlayBlocked(Card card)
        {
            string message = combat.PlayBlockedReason(card);
            if (string.IsNullOrEmpty(message)) return;
            PlayCue(message == "弹匣已空" ? "Empty" : "Reject", .80f, -.20f);
            if (playNotice != null)
            {
                playNotice.gameObject.SetActive(false);
                Destroy(playNotice.gameObject);
            }
            playNotice = TipBubble(stage, "Play Blocked", -223, 124, 270, 42);
            var text = Label(playNotice.transform, message, 0, TipTextLift, 238, 38, 18, Paper);
            playNotice.rectTransform.sizeDelta = new Vector2(Mathf.Clamp(text.preferredWidth + 40, 120, 270), 42);
            RevealBattleTip(playNotice);
            PointToBlockedResource(card, message);
            StartCoroutine(Dismiss(playNotice));

            IEnumerator Dismiss(Image notice)
            {
                yield return new WaitForSecondsRealtime(1.37f);
                if (notice == null) yield break;
                var group = notice.GetComponent<CanvasGroup>();
                AnimateHud(notice.rectTransform, .19f, t =>
                {
                    group.alpha = 1 - t;
                    if (t >= 1) Destroy(notice.gameObject);
                });
            }
        }

        void ShowDiscard(RectTransform played = null)
        {
            if (discardPrompt == null)
            {
                discardShade = Panel(stage, "Dim Stage", 0, 0, 1280, 720, new Color(0, 0, 0, .68f)).gameObject;
                hand.SetAsLastSibling();
                discardPrompt = Rect(stage, "Discard Prompt", 0, 0, 1280, 720);
                Picture(discardPrompt, "UI/Screening/DiscardPromptArtwork", -40, 265, 266, 46,
                    new Rect(0, .24f, 1, .52f), Color.white);
                discardCount = Label(discardPrompt, "", 129, 265, 66, 45, 26, new Color32(242, 216, 173, 255));
                discardCount.fontStyle = FontStyle.Bold;
                OutlineText(discardCount);
                discardConfirm = TicketIconButton(discardPrompt, "确认弃牌", ConfirmDiscard, 520,
                    "CharacterConfirm", "Discard Confirm Artwork", y: -66);
                discardStack = Rect(discardPrompt, "Discard Stack", 0, 97, 158, 205);
                if (played == null && combat.Discard.LastOrDefault() is Card waiting && waiting.effect == "draw")
                    played = FlightCard(waiting, Vector2.zero);
                if (played != null)
                {
                    discardSource = played;
                    discardSource.SetParent(discardStack, false);
                    discardSource.anchoredPosition = Vector2.zero;
                    var sourceShade = discardSource.gameObject.AddComponent<CanvasGroup>();
                    sourceShade.alpha = .46f;
                    sourceShade.blocksRaycasts = false;
                }
            }

            if (stackedDiscard != null)
            {
                if (stackingDiscard != null) StopCoroutine(stackingDiscard);
                stackingDiscard = null;
                stackedDiscard.gameObject.SetActive(false);
                Destroy(stackedDiscard.gameObject);
                stackedDiscard = null;
            }
            if (discardChoice >= 0)
            {
                var selectedFace = handFaces[discardChoice];
                var origin = discardStack.InverseTransformPoint(selectedFace.position);
                stackedDiscard = CardFace(discardStack, combat.Hand[discardChoice], origin.x, origin.y, 0, true);
                stackedDiscard.GetComponentInChildren<EventTrigger>().gameObject.SetActive(false);
                var returnHit = Panel(stackedDiscard, "Return Selected Discard", 0, 0, 158, 205, Color.clear);
                AddEvent(returnHit.gameObject, EventTriggerType.PointerClick, _ => ClearDiscardSelection(), clickFeedback: false);
                stackingDiscard = StartCoroutine(MoveCard(stackedDiscard, DiscardStackOffset, .16f));
            }

            var remaining = handFaces.Count - (discardChoice < 0 ? 0 : 1);
            for (int i = 0, visible = 0; i < handFaces.Count; i++)
            {
                var slot = (RectTransform)handFaces[i].parent;
                bool keep = i != discardChoice;
                slot.gameObject.SetActive(keep);
                if (!keep) continue;
                var from = slot.anchoredPosition;
                var to = HandSlotPosition(visible++, remaining);
                var rotation = Quaternion.Euler(0, 0, Mathf.Clamp(-to.x / 48f, -9, 9));
                var startRotation = slot.localRotation;
                AnimateHud(slot, .12f, t =>
                {
                    float progress = Mathf.SmoothStep(0, 1, t);
                    slot.anchoredPosition = Vector2.Lerp(from, to, progress);
                    slot.localRotation = Quaternion.Slerp(startRotation, rotation, progress);
                });
            }

            discardCount.text = discardChoice < 0 ? "0 / 1" : "1 / 1";
            discardConfirm.gameObject.SetActive(discardChoice >= 0);
        }
        void ConfirmDiscard()
        {
            if (busy || !combat.ChoosingDiscard || discardChoice < 0) return;
            StartCoroutine(FinishDiscard());
        }

        IEnumerator FinishDiscard()
        {
            busy = true;
            PlayCue("Confirm", .65f);
            int previousBlock = combat.Block;
            var source = discardSource;
            var selection = stackedDiscard;
            if (stackingDiscard != null) StopCoroutine(stackingDiscard);
            stackingDiscard = null;
            selection.anchoredPosition = DiscardStackOffset;
            selection.SetParent(stage, true);
            if (source != null)
            {
                source.SetParent(stage, true);
                source.GetComponent<CanvasGroup>().alpha = 1;
            }
            int cardDiscardBlock = combat.Hand[discardChoice].discardBlock;
            int firstDrawn = combat.Hand.Count - 1;
            int recycles = combat.Recycles;
            int recycleCount = combat.Discard.Count + 1;
            combat.Play(discardChoice);
            discardChoice = -1;
            discardPrompt.gameObject.SetActive(false);
            discardShade.SetActive(false);
            Destroy(discardPrompt.gameObject);
            Destroy(discardShade);
            discardPrompt = discardStack = discardSource = stackedDiscard = null;
            Refresh();
            if (combat.Block > previousBlock)
            {
                int relicBlock = combat.Block - previousBlock - cardDiscardBlock;
                if (relicBlock > 0) CueRelic(Relic.Sandbag, $"格挡 +{relicBlock}");
                CueGuardGain(combat.Block - previousBlock);
            }
            if (source != null)
                StartCoroutine(FlyCard(source, DiscardPilePoint, CardFlight.Discard, bend: 109));
            yield return FlyCard(selection, DiscardPilePoint, CardFlight.Discard, bend: 169);
            if (combat.Hand.Count > firstDrawn)
            {
                float delay = CueRecycle(recycles, recycleCount) ? .25f : 0;
                DealNewCards(firstDrawn, delay);
                StartCoroutine(CueDrawSkill(delay));
            }
            busy = false;
            Readout();
        }

        IEnumerator MoveCard(RectTransform card, Vector2 destination, float duration, float scale = 1, Action completed = null)
        {
            duration = quietMotion ? 0 : duration / tempo;
            var start = card.anchoredPosition;
            var initialScale = card.localScale;
            for (float elapsed = 0; elapsed < duration; elapsed += Time.unscaledDeltaTime)
            {
                if (card == null || !card.gameObject.activeInHierarchy) yield break;
                float t = 1 - Mathf.Pow(1 - elapsed / duration, 3);
                card.anchoredPosition = Vector2.Lerp(start, destination, t);
                card.localScale = Vector3.Lerp(initialScale, Vector3.one * scale, t);
                yield return null;
            }
            if (card == null || !card.gameObject.activeInHierarchy) yield break;
            card.anchoredPosition = destination;
            card.localScale = Vector3.one * scale;
            completed?.Invoke();
        }

        IEnumerator PlayCard(int index)
        {
            PlayCue("CardPlay", .67f);
            busy = true;
            updateEnemyHover?.Invoke();
            var start = hand.Cast<RectTransform>().Where(slot => slot.gameObject.activeSelf).ElementAt(index).anchoredPosition + hand.anchoredPosition;
            var preview = CardFace(stage, combat.Hand[index], start.x, start.y, 0, true);
            preview.localRotation = Quaternion.identity;
            preview.GetComponentInChildren<EventTrigger>().gameObject.SetActive(false);
            endTurnButton.interactable = false;
            yield return MoveCard(preview, new Vector2(0, 106), .16f);
            int recycles = combat.Recycles;
            int firstDrawn = combat.Hand.Count - 1;
            int recycleCount = combat.Discard.Count;
            int loaded = combat.LoadAmount(combat.Hand[index]);
            int previousBurn = combat.Burn;
            int previousBlock = combat.Block;
            var card = combat.Play(index);
            bool recycled = CueRecycle(recycles, recycleCount);
            Refresh();
            float dealDelay = recycled ? .25f : 0;
            DealNewCards(firstDrawn, dealDelay);
            if (card != null)
            {
                CueGuardGain(combat.Block - previousBlock);
                if (combat.Burn > previousBurn) CueStatus("灼烧", true);
                if (loaded > 0)
                    CueReload(loaded, card.effect == "fire" ? Shell.Fire : card.effect == "pierce" ? Shell.Pierce : Shell.Normal);
                if (combat.Hand.Count > firstDrawn) StartCoroutine(CueDrawSkill(dealDelay));
            }
            if (card != null && card.effect == "shot")
            {
                var firedShell = combat.Ammo[0];
                if (combat.Turn == 1 && relic.HasFlag(Relic.OpeningBell))
                    CueRelic(Relic.OpeningBell, "每段伤害 +1");
                runAmmo++;
                for (int i = 0; i < card.amount && combat.EnemyHealth > 0; i++)
                {
                    int before = combat.EnemyHealth;
                    bool wasFinale = combat.InFinale;
                    var contact = ActorPoint(enemyArt, new Vector2(325, 10), new Vector2(.43f, .54f));
                    CueShot(firedShell, contact, preview);
                    yield return new WaitForSecondsRealtime(ShotTravel / tempo);
                    var hit = combat.Fire(card, i == 0 ? (Shell?)null : firedShell);
                    float width = HealthFillWidth * hit.lost / (float)combat.Enemy.health;
                    recentDamage.gameObject.SetActive(hit.lost > 0);
                    recentDamage.rectTransform.sizeDelta = new Vector2(width, 11);
                    float fillLeft = enemyHealthFrame.rectTransform.anchoredPosition.x - HealthFillWidth / 2;
                    recentDamage.rectTransform.anchoredPosition = new Vector2(fillLeft + HealthFillWidth * before / combat.Enemy.health - width / 2, HealthBarY);
                    Refresh();
                    CueImpact(enemyArt, contact, Vector2.right, hit.lost, hit.blocked, ShellLight(firedShell));
                    Pop(325, hit.lost, hit.blocked);
                    if (!wasFinale && combat.InFinale) CueEnemyFinale();
                    yield return new WaitForSecondsRealtime((.28f - ShotTravel) / tempo);
                }
            }
            if (card != null && card.expose > 0 && combat.EnemyHealth > 0)
            {
                combat.Vulnerable += card.expose;
                Readout();
                StartCoroutine(Float(Label(stage, $"易伤 +{card.expose}", 325, 104, 135, 36, 22, Brass)));
            }
            recentDamage.gameObject.SetActive(false);
            if (combat.ChoosingDiscard) ShowDiscard(preview);
            else if (card == null) Destroy(preview.gameObject);
            else
            {
                var flight = card.ExhaustsOnPlay ? CardFlight.Exhaust : CardFlight.Discard;
                var destination = card.ExhaustsOnPlay ? ExhaustPilePoint : DiscardPilePoint;
                yield return FlyCard(preview, destination, flight);
            }
            busy = false;
            if (combat.EnemyHealth <= 0) yield return PresentFightEnd(true);
            else Readout();
        }

        void EndTurn()
        {
            if (busy || combat.ChoosingDiscard || inspection != null || cancelAim != null) return;
            PulseHud(endTurnButton.image.rectTransform, -.045f);
            StartCoroutine(ResolveEnemy());
        }

        IEnumerator ResolveEnemy()
        {
            busy = true;
            updateEnemyHover?.Invoke();
            TurnCue("敌方回合", new Color32(226, 117, 96, 255));
            combat.BeginEnemyTurn();
            Readout();
            bool wasFinale = combat.InFinale;
            int burn = combat.TickBurn();
            if (!wasFinale && combat.InFinale) CueEnemyFinale();
            if (burn > 0)
            {
                Readout();
                CueStatus("灼烧", true);
                if (!quietFlash && enemyArt != null)
                    StartCoroutine(RecoverActor(enemyArt, Vector2.zero, .10f, 0, ShellLight(Shell.Fire)));
                Pop(325, burn, 0);
                yield return new WaitForSecondsRealtime(.32f / tempo);
            }
            if (combat.EnemyHealth <= 0) { yield return PresentFightEnd(true); yield break; }
            var intent = combat.Intent;
            statusText.text = $"{combat.Enemy.name} · {intent.name}";
            yield return new WaitForSecondsRealtime(.24f / tempo);
            if (intent.block > 0 || intent.strength > 0 || intent.suppression > 0)
                CueEnemyStance(intent.block, intent.strength, intent.suppression);
            if (intent.block > 0)
            {
                combat.EnemyBlock = intent.block;
                Readout();
                statusText.text = $"{intent.name} · 获得 {intent.block} 格挡";
                CueGuardGain(intent.block, true);
                yield return new WaitForSecondsRealtime(.32f / tempo);
            }
            if (intent.strength > 0 || intent.suppression > 0)
            {
                combat.ApplyEnemyStatus();
                Readout();
                statusText.text = intent.name;
                if (intent.strength > 0)
                    StartCoroutine(Float(Label(stage, $"力量 +{intent.strength}", 325, 104, 135, 36, 22, Brass)));
                if (intent.suppression > 0)
                    StartCoroutine(Float(Label(stage, $"压制 {intent.suppression}", -345, 104, 135, 36, 22, new Color32(238, 114, 88, 255))));
                yield return new WaitForSecondsRealtime(.35f / tempo);
            }
            for (int i = 0; i < intent.hits && combat.Health > 0; i++)
                yield return EnemyStrike(i);
            if (intent.hits == 0) yield return new WaitForSecondsRealtime(.12f / tempo);
            if (combat.Health <= 0) { yield return PresentFightEnd(false); yield break; }
            int recycles = combat.Recycles;
            int recycleCount = combat.Discard.Count + combat.Hand.Count;
            DiscardRemainingHand();
            combat.NextTurn();
            bool recycled = CueRecycle(recycles, recycleCount, .12f);
            runRounds++;
            busy = false;
            Refresh();
            DealNewCards(0, recycled ? .35f : .10f);
            TurnCue("玩家回合", Brass, combat.Turn);
            CueGuardGain(combat.Block);
        }

        void TurnCue(string phrase, Color color, int turn = 0)
        {
            PlayCue(turn > 0 ? "Turn" : "Intent", .65f);
            if (turnCue != null)
            {
                turnCue.gameObject.SetActive(false);
                Destroy(turnCue.gameObject);
            }
            turnCue = Rect(stage, "Turn Cue", 0, 42, 450, 136);
            var title = Label(turnCue, phrase, 0, 0, 410, 64, 44, color);
            title.fontStyle = FontStyle.Bold;
            OutlineText(title);
            Text subtitle = null;
            if (turn > 0)
            {
                subtitle = Label(turnCue, $"第 {turn} 回合", 0, 0, 280, 32, 22, Paper);
                OutlineText(subtitle);
            }
            StartCoroutine(FadeCue(turnCue, title, subtitle));
        }

        IEnumerator FadeCue(RectTransform cue, Text title, Text subtitle)
        {
            var group = cue.gameObject.AddComponent<CanvasGroup>();
            group.blocksRaycasts = false;
            const float duration = .90f;
            for (float elapsed = 0; elapsed < duration && group != null; elapsed += Time.unscaledDeltaTime * tempo)
            {
                float spread = quietMotion ? 1 : Mathf.SmoothStep(0, 1, elapsed / .19f);
                if (subtitle != null)
                {
                    title.rectTransform.anchoredPosition = new Vector2(0, spread * 23);
                    subtitle.rectTransform.anchoredPosition = new Vector2(0, -spread * 26);
                }
                group.alpha = Mathf.Clamp01(elapsed / .12f) * Mathf.Clamp01((duration - elapsed) / .24f);
                yield return null;
            }
            if (group != null) Destroy(group.gameObject);
        }

        void Pop(float x, int lost, int blocked)
        {
            if (x > 0) runDamageDealt += lost;
            else runDamageTaken += lost;
            if (lost > 0 || blocked > 0)
            {
                PlayCue(lost > 0 ? "Impact" : "Block", lost > 0 && blocked > 0 ? .76f : .92f,
                    x > 0 ? .27f : -.27f, duck: x < 0 && lost > 0);
                if (lost > 0 && blocked > 0) PlayCue("Block", .30f, x > 0 ? .27f : -.27f);
                if (lost >= 6 && screenShake && !quietMotion && battleScenery != null)
                    StartCoroutine(ShakeScenery(battleScenery.rectTransform));
            }
            if (lost > 0 || blocked > 0) ShowImpactReadout(x, lost, blocked);
        }

        IEnumerator ShakeScenery(RectTransform scenery)
        {
            for (float elapsed = 0; elapsed < .12f && scenery != null; elapsed += Time.unscaledDeltaTime * tempo)
            {
                float progress = elapsed / .12f;
                scenery.anchoredPosition = Vector2.right * (Mathf.Sin(progress * Mathf.PI * 6) * (1 - progress) * 5);
                yield return null;
            }
            if (scenery != null) scenery.anchoredPosition = Vector2.zero;
        }

        IEnumerator Float(Text label)
        {
            for (float t = 0; t < .65f && label != null; t += Time.unscaledDeltaTime)
            {
                if (!quietMotion) label.rectTransform.anchoredPosition += Vector2.up * 34 * Time.unscaledDeltaTime;
                var color = label.color;
                color.a = Mathf.Clamp01((.65f - t) / .26f);
                label.color = color;
                yield return null;
            }
            if (label != null) Destroy(label.gameObject);
        }

        void ShowClearedStage()
        {
            BattleBackdrop();
            DrawPlayer();
            var (frame, fill, value, shield) = CreateHealthReadout(stage, -345);
            UpdateHealthReadout(frame, fill, value, shield, runHealth, 48, 0);
        }

        void ShowReward()
        {
            ShowClearedStage();
            var shade = Panel(stage, "Dim Battle", 0, 0, 1280, 720, new Color(0, 0, 0, .67f));
            if (!quietMotion)
                AnimateHud(shade.rectTransform, .27f, t => shade.color = new Color(0, 0, 0, .67f * t));
            AddRoomHeader(RunRoom.Reward);
            var list = Panel(stage, "Rewards", 0, -25, 400, 500, Color.white);
            list.sprite = HudArt("PauseCabinetArtwork");
            list.raycastTarget = false;
            Label(list.transform, "战后奖励", 0, 157, 340, 52, 36, Paper).fontStyle = FontStyle.Bold;
            var pack = Picture(list.transform, "UI/Screening/RewardPackArtwork", 0, 45, 172, 153,
                new Rect(0, 0, 1, 1), Color.white);
            FitEnemyTexture(pack, 172, 153);
            RoomArrive(list.rectTransform, Vector2.down * 20, 0);
            if (pack != null) RoomArrive(pack.rectTransform, Vector2.down * 17, .085f);
            if (battlePack.Claimed)
            {
                Label(list.transform, "已领取 · 卡牌已加入牌组", 0, -49, 330, 34, 22, Paper);
                ReplayButton("前进", 0, -117, 232, ContinueRun, list.transform).image.sprite = HudArt("SettingsTabFocused");
                return;
            }
            string reward = BattleInAct == BattlesPerAct - 1 ? "从稀有牌中选 1 张" : "从候选牌中选 1 张";
            Label(list.transform, reward, 0, -46, 330, 34, 20, Brass);
            ReplayButton("打开牌包", 0, -102, 232, OpenBattlePack, list.transform).image.sprite = HudArt("SettingsTabFocused");
            ReplayButton("跳过战后奖励", 0, -161, 232, () =>
            {
                if (roomAction != null) return;
                if (pack != null) RoomRetract(pack.rectTransform, Vector2.down * 17, .20f, true);
                RunRoomAction(.21f, ContinueRun);
            }, list.transform).image.sprite = HudArt("SettingsTabRest");
        }

        void OpenBattlePack()
        {
            ShowClearedStage();
            AddRoomHeader(RunRoom.Reward);
            ShowPack("战后卡牌奖励", battlePack, card =>
            {
                if (!battlePack.Claim(card)) return;
                runDeck.Add(card);
                runAdded++;
                TrackDecision("战后选牌", card);
                ShowReward();
            }, ShowReward);
        }

        void ContinueRun()
        {
            if (!battlePack.Claimed) TrackDecision("跳过战后奖励");
            encounterIndex++;
            if (BattleInAct == 0)
            {
                ShowIntermission();
                return;
            }
            if (BattleInAct == 2)
            {
                EnterShop();
            }
            else if (BattleInAct == BattlesPerAct - 1)
            {
                if (eventAct == encounterIndex / BattlesPerAct) { ShowRouteEvent(); return; }
                EnterTreasure();
            }
            else StartFight();
        }

        void EnterShop()
        {
            var random = RewardRandom();
            shopProfile = random.Next(3);
            shopCurseTrade = random.Next(100) < 15;
            shop = new ShopStock(new bool[6], shopProfile == 2 ? 4 : shopProfile == 1 ? 2 : 3);
            shopReceipt = "";
            shopPacks = ScreeningRewards.Shop(cards, runDeck, Act, random);
            ShowShop();
        }

        void EnterTreasure()
        {
            var random = RewardRandom();
            treasureProfile = random.Next(1, 4);
            var focus = treasureProfile == 1 ? Relic.Apron | Relic.Medkit | Relic.Sandbag :
                treasureProfile == 2 ? Relic.PiercingCase | Relic.OpeningBell : Relic.TicketClip | Relic.SpareTicket;
            var pool = RelicCatalog.Select(item => item.id).Where(item => !relic.HasFlag(item))
                .OrderBy(_ => random.Next()).ToArray();
            var featured = pool.Where(item => (focus & item) != 0).Take(1).ToArray();
            treasureOffers = featured.Concat(pool.Except(featured).Take(3 - featured.Length)).ToArray();
            ShowTreasure();
        }

        RawImage DrawRoomScene(RunRoom current, string artwork, string title)
        {
            Backdrop("backdrop", new Color(.30f, .30f, .30f));
            AddRoomHeader(current);
            Picture(stage, "UI/Screening/DeckRegisterArtwork", 0, -30, 1160, 596,
                new Rect(0, 0, 1, 1), Color.white);
            var scene = Picture(stage, "UI/Rooms/" + artwork, -372, -30, 306, 489,
                new Rect(0, 0, 1, 1), Color.white);
            FitEnemyTexture(scene, 306, 489);
            if (scene != null && !quietMotion && (artwork == "EditingRoom" || artwork == "EquipmentRoom" || artwork == "RestRoom"))
                StartCoroutine(RoomAtmosphere(scene, artwork));
            var heading = Label(stage, title, 156, 205, 660, 54, 37, Paper);
            heading.fontStyle = FontStyle.Bold;
            if (current == RunRoom.Intermission)
            {
                RoomArrive(heading.rectTransform, new Vector2(36, 0), .03f, .31f);
                RoomFlash(RoomLight, new Vector2(-270, 65), new Vector2(600, 240), new Color(1, .82f, .54f), .63f, -13);
            }
            return scene;
        }

        void ShowIntermission()
        {
            DrawRoomScene(RunRoom.Intermission, "IntermissionRoom", "幕间休整");
            int healing = (48 - runHealth + 1) / 2;
            var vitals = DrawRoomVitals(156, 96);
            Label(stage, $"回复 {healing} 点生命，携带牌组和遗物进入{ActName}。", 156, 22, 620, 56, 22, Brass);
            ReplayButton($"进入{ActName}", 156, -97, 235, () =>
            {
                if (roomAction != null) return;
                RefillRoomVitals(runHealth, runHealth + healing, new Vector2(156, 96), vitals.value, vitals.fill);
                RunRoomAction(.44f, () =>
                {
                    runHealth += healing;
                    runHealing += healing;
                    TrackDecision($"幕间回复 {healing} 生命");
                    StartFight();
                });
            }, stage).image.sprite = HudArt("SettingsTabFocused");
        }

        void ShowShop() => RenderShop(-1);

        string SpecialServiceName => shopCurseTrade ? "诅咒交易" : shopProfile switch
        {
            1 => "应急包扎",
            2 => "弹匣保养",
            _ => "换入样片"
        };

        string SpecialServiceIcon => shopCurseTrade ? "Burn" : shopProfile switch
        {
            1 => "ShopBandage",
            2 => "ShopMaintenance",
            _ => "ShopPrintSwap"
        };

        int SpecialServiceTarget => runDeck.FindIndex(card => !card.upgraded && card.id == (shopProfile == 2 ? "B04" : "B01"));

        string SpecialServiceDescription => shopCurseTrade ? "加入「废片」，增加1次兑换" : shopProfile switch
        {
            1 => $"回复 {Math.Min(5, 48 - runHealth)} 点生命",
            2 => "普通装填 → 安全换卷",
            _ => "单点 → 测光点"
        };

        void RenderShop(int stampedService)
        {
            DrawRoomScene(RunRoom.Shop, "EquipmentRoom", shopProfile == 1 ? "器材桌 · 医疗补给" : shopProfile == 2 ? "器材桌 · 清仓兑换" : "器材桌");
            var names = new[] { "补给牌包", "精制牌包", "升级", "移除", "整备", SpecialServiceName };
            bool pendingPack = Enumerable.Range(0, shopPacks.Length).Any(i => shop.Used(i) && !shopPacks[i].Claimed);
            Label(stage, shop.Remaining == 0 ? "兑换次数已用完" : $"还可选择 {shop.Remaining} 次",
                156, 163, 420, 33, 19, Brass);
            var counter = Panel(stage, "Equipment Counter", 156, -42, 694, 358, new Color32(17, 11, 11, 145));
            counter.raycastTarget = false;
            var details = new[] { "从 3 张牌中选 1 张", "从 3 张升级牌中选 1 张", "升级牌组中的 1 张牌",
                "从牌组移除 1 张牌", $"回复 {Math.Min(ShopRecovery, 48 - runHealth)} 点生命", SpecialServiceDescription };
            var icons = new[] { "RewardPackArtwork", "RewardPackArtwork", "HistoryUpgrade", "HistoryRemove", "HistoryHeal", SpecialServiceIcon };
            Action[] actions = { () => OpenShopPack(0), () => OpenShopPack(1), () => ShowUpgrade(1, -1, true),
                () => ShowRemoval(1, -1), () => Purchase(4), () => Purchase(5) };
            for (int i = 0; i < names.Length; i++)
            {
                int option = i;
                bool eligible = i != 2 || runDeck.Any(card => !card.upgraded && card.effect != "curse");
                if (i == 3) eligible = runDeck.Count > 1;
                if (i == 4) eligible = runHealth < 48;
                if (i == 5 && !shopCurseTrade)
                    eligible = shopProfile == 1 ? runHealth < 48 : SpecialServiceTarget >= 0;
                bool heldPack = i < shopPacks.Length && shop.Used(i) && !shopPacks[i].Claimed;
                bool available = (shop.Available(i) || heldPack) && eligible;
                float x = (i % 3 - 1) * 222;
                float y = i < 3 ? 89 : -89;
                Color idle = available ? Color.white : new Color32(142, 132, 123, 255);
                var item = Panel(counter.transform, names[i], x, y, 202, 160, idle);
                item.sprite = HudArt("RelicDisplayCase");
                bool completed = shop.Used(i) && !heldPack;
                Color artTint = i == 0 && available ? new Color32(217, 211, 207, 255) : idle;
                if (completed) artTint.a = .20f;
                var goods = Panel(item.transform, "Goods Artwork", 0, 24, 76, 76, artTint);
                goods.sprite = HudArt(icons[i]);
                goods.preserveAspect = true;
                goods.raycastTarget = false;
                if (completed) DrawServiceStamp(item.transform, new Vector2(0, 14), i == stampedService);
                Label(item.transform, names[i], 0, completed ? -34 : -25, 174, 30, completed ? 17 : 20,
                    available ? Paper : ArchiveMuted).fontStyle = FontStyle.Bold;
                string caption = heldPack ? "待领取 · 继续选牌" : completed ? (i < 2 ? "已领取" : "已完成") :
                    !eligible ? (i == 4 || i == 5 && shopProfile == 1 ? "不可用 · 生命已满" : "不可用 · 无目标") : !available ? "选择次数已用完" : details[i];
                Label(item.transform, caption, 0, completed ? -54 : -55, 176, completed ? 21 : 40, 15,
                    available ? Brass : ArchiveMuted);

                if (!available) continue;
                AddEvent(item.gameObject, EventTriggerType.PointerEnter, _ => item.color = new Color32(255, 225, 170, 255));
                AddEvent(item.gameObject, EventTriggerType.PointerExit, _ => item.color = idle);
                AddEvent(item.gameObject, EventTriggerType.PointerClick, _ => actions[option]());
            }

            if (shopReceipt.Length > 0) Label(stage, shopReceipt, 82, -258, 492, 40, 17, Brass);
            ReplayButton(shop.Remaining == 0 && !pendingPack ? "前进" : "离开器材桌", 414, -261, 172, () =>
            {
                if (!pendingPack) { StartFight(); return; }
                OpenRunConfirmation("还有已打开的牌包", "继续前进会放弃尚未领取的卡牌。", "继续前进", StartFight, null);
            }, stage).image.sprite = HudArt("SettingsTabRest");
        }

        void OpenShopPack(int option)
        {
            var pack = shopPacks[option];
            bool firstOpen = !shop.Used(option);
            if (pack.Claimed || !shop.ReservePack(option)) return;
            if (firstOpen) runPurchased++;
            ShowShop();
            ShowPack(option == 0 ? "补给牌包" : "精制牌包", pack, card =>
            {
                if (!pack.Claim(card)) return;
                runDeck.Add(card);
                runAdded++;
                TrackDecision(option == 0 ? "补给牌包" : "精制牌包", card);
                shopReceipt = $"已领取 · {card.name}";
                RenderShop(option);
            }, ShowShop);
        }

        void ShowPack(string title, CardPack pack, Action<Card> claim, Action back)
        {
            PlayCue("Pack", .78f);
            OpenOverlay("Open Pack", panel =>
            {
                var closePack = closeBrowser;
                closeBrowser = () => { closePack(); back(); };
                Picture(panel, "UI/Screening/DeckRegisterArtwork", 0, 0, 1050, 590,
                    new Rect(0, 0, 1, 1), Color.white);
                Label(panel, title, 0, 237, 620, 52, 35, Paper).fontStyle = FontStyle.Bold;
                string help = room == RunRoom.Shop ? $"选 1 张牌 · 本次兑换已扣除 · 剩余 {shop.Remaining} 次" : "选 1 张牌加入本局牌组";
                var hint = Label(panel, help, 0, 190, 740, 34, 19, Brass);
                if (!quietMotion)
                    RoomFlash(PackSeal, new Vector2(0, -19), new Vector2(300, 214),
                        Color.white, .33f, -6, .90f, 1.14f);
                var candidates = new List<RectTransform>();
                for (int i = 0; i < pack.Candidates.Length; i++)
                {
                    var card = pack.Candidates[i];
                    float x = (i - (pack.Candidates.Length - 1) / 2f) * 262;
                    var well = Panel(panel, "Pack Card Well", x, -18, 226, 290, new Color32(18, 12, 12, 150));
                    well.raycastTarget = false;
                    var pick = CardFace(panel, card, x, -18, i, false);
                    var slot = (RectTransform)pick.parent;
                    slot.localScale = Vector3.one * 1.27f;
                    candidates.Add(slot);
                    RoomArrive(well.rectTransform, Vector2.down * 19, .09f + i * .05f);
                    RoomArrive(slot, new Vector2(-x, -56), .105f + i * .065f, .25f);
                    AddEvent(pick.gameObject, EventTriggerType.PointerClick, _ =>
                    {
                        if (roomAction != null) return;
                        hint.text = "已选中 · " + card.name;
                        foreach (var other in candidates)
                            if (other != slot) RoomRetract(other, Vector2.down * 33, .22f);
                        BringPackCardToDeck(card, slot, () => { closePack(); claim(card); });
                    });
                }
                ReplayButton("查看牌组", -315, -222, 176, () =>
                {
                    closePack();
                    InspectCards("本局牌组", runDeck, false);
                    var closeDeck = closeBrowser;
                    closeBrowser = () => { closeDeck(); ShowPack(title, pack, claim, back); };
                }, panel).image.sprite = HudArt("SettingsTabRest");
                ReplayButton("返回", 315, -222, 176, () => closeBrowser(), panel).image.sprite = HudArt("SettingsTabRest");
            });
        }

        void Purchase(int option)
        {
            bool special = option == 5 && !shopCurseTrade;
            int target = special && shopProfile != 1 ? SpecialServiceTarget : -1;
            if (special && (shopProfile == 1 ? runHealth >= 48 : target < 0)) return;
            if (!shop.Spend(option, shopCurseTrade)) return;
            int previousHealth = runHealth;
            runPurchased++;
            if (option == 4 || special && shopProfile == 1)
            {
                int healed = Math.Min(special ? 5 : ShopRecovery, 48 - runHealth);
                runHealth += healed;
                runHealing += healed;
                shopReceipt = $"已回复 {healed} 生命";
                TrackDecision(shopReceipt);
            }
            if (special && target >= 0)
            {
                var replacement = cards.Single(card => card.id == (shopProfile == 2 ? "C27" : "C79"));
                shopReceipt = $"已将「{runDeck[target].name}」换成「{replacement.name}」";
                TrackDecision(SpecialServiceName, replacement);
                runDeck[target] = replacement;
                runAdded++;
                runRemoved++;
            }
            if (option == 5 && shopCurseTrade)
            {
                var curse = cards.Single(card => card.effect == "curse");
                runDeck.Add(curse);
                runAdded++;
                TrackDecision("换取追加选择", curse);
                shopReceipt = "已加入「废片」并增加选择次数";
            }
            RenderShop(option);
            if (runHealth > previousHealth)
                RefillRoomVitals(previousHealth, runHealth, new Vector2(126, -173));
            else if (option == 5 && shopCurseTrade && !quietMotion)
                StartCoroutine(FlyCard(RoomCard(runDeck.Last(), new Vector2(368, -113), .79f),
                    DeckRegisterPoint, CardFlight.ToDraw, bend: -44));
        }

        void ShowRemoval(float position, int selected)
        {
            RenderDeckChoice("选择一张牌移除", position, selected, true, () => ShowShop(), true);
            if (selected < 0) return;
            var preview = CardFace(stage, runDeck[selected], 356, 22, 0, false, true);
            preview.parent.localScale = Vector3.one * .90f;
            preview.gameObject.SetActive(false);
            Label(stage, "消耗 1 次器材桌选择", 356, -141, 334, 48, 18, Brass);
            ReplayButton("确认移除", 356, -259, 186, () =>
            {
                if (roomAction != null) return;
                var removed = runDeck[selected];
                preview.parent.gameObject.SetActive(false);
                RoomCardRemoved(removed, new Vector2(356, 22), .90f, false, () =>
                {
                    if (!shop.Spend(3)) return;
                    shopReceipt = $"已移除 · {removed.name}";
                    TrackDecision("移除", removed);
                    runDeck.RemoveAt(selected);
                    runPurchased++;
                    runRemoved++;
                    RenderShop(3);
                });
            }, stage).image.sprite = HudArt("SettingsResetArt");
        }

        string RelicList() => string.Join(" · ", RelicCatalog.Where(item => relic.HasFlag(item.id)).Select(item => item.name));

        void ShowTreasure()
        {
            string focus = treasureProfile switch { 1 => "防护宝箱", 2 => "武备宝箱", 3 => "开场器材箱", _ => "宝箱" };
            var chest = DrawRoomScene(RunRoom.Treasure, "TreasureRoom", $"{ActName} · {focus}");
            var options = treasureOffers.Select(id => RelicCatalog.First(item => item.id == id)).ToArray();
            if (options.Length == 0)
            {
                Label(stage, "遗物已全部收集", 156, 54, 510, 50, 23, Paper);
                ReplayButton("前往休息", 156, -74, 190, ShowRest, stage).image.sprite = HudArt("SettingsTabFocused");
                return;
            }
            Label(stage, "选择一件遗物", 156, 158, 440, 40, 21, Brass);
            ShowChestOpening(chest);
            for (int i = 0; i < options.Length; i++)
            {
                var option = options[i];
                float x = 156 + (i - (options.Length - 1) / 2f) * 220;
                var card = Panel(stage, "Treasure Display", x, -26, 204, 274, Color.white);
                card.sprite = HudArt("RelicDisplayCase");
                card.raycastTarget = false;
                var icon = RelicArtwork(card.transform, option.id, 0, 65, 75);
                icon.raycastTarget = false;
                RoomArrive(card.rectTransform, Vector2.down * 23, .19f + i * .06f);
                RoomArrive(icon.rectTransform, Vector2.down * 14, .24f + i * .06f);
                var description = Label(card.transform, option.description, 0, -6, 174, 64, 17, Paper);
                description.resizeTextForBestFit = true;
                description.resizeTextMinSize = 14;
                description.resizeTextMaxSize = 17;
                ReplayButton(option.name, 0, -89, 170, () =>
                {
                    if (roomAction != null) return;
                    if (!quietMotion)
                    {
                        var origin = stage.InverseTransformPoint(icon.transform.position);
                        var pickup = RelicArtwork(stage, option.id, origin.x, origin.y, 75);
                        pickup.raycastTarget = false;
                        icon.enabled = false;
                        int slot = RelicCatalog.TakeWhile(item => item.id != option.id).Count(item => relic.HasFlag(item.id));
                        StartCoroutine(FlyCard(pickup.rectTransform, new Vector2(-601 + 36 * slot, 262),
                            CardFlight.ToDraw, bend: -53));
                        RoomFlash(RoomLight, origin, new Vector2(210, 98), new Color(1, .82f, .49f), .25f);
                    }
                    RunRoomAction(.36f, () =>
                    {
                        relic |= option.id;
                        CurrentRoomRecord.relics |= option.id;
                        ShowRest();
                    });
                }, card.transform).image.sprite = HudArt("SettingsTabFocused");
            }
        }

        void ShowRest()
        {
            DrawRoomScene(RunRoom.Rest, "RestRoom", "开映前休息");
            int recovery = Math.Min(12, 48 - runHealth);
            var vitals = DrawRoomVitals(156, 121);
            var choices = Panel(stage, "Rest Choices", 156, -11, 642, 188, new Color32(17, 11, 11, 145));
            choices.raycastTarget = false;
            var medkit = Panel(choices.transform, "Rest Icon", -149, 38, 58, 58, Color.white);
            medkit.sprite = HudArt("HistoryHeal");
            medkit.preserveAspect = true;
            medkit.raycastTarget = false;
            var upgrade = Panel(choices.transform, "Upgrade Icon", 149, 38, 58, 58, Color.white);
            upgrade.sprite = HudArt("HistoryUpgrade");
            upgrade.preserveAspect = true;
            upgrade.raycastTarget = false;
            ReplayButton($"休息 · 回复 {recovery} 生命", -149, -37, 247, () =>
            {
                if (roomAction != null) return;
                RefillRoomVitals(runHealth, runHealth + recovery, new Vector2(156, 120), vitals.value, vitals.fill);
                RunRoomAction(.44f, () =>
                {
                    runHealth += recovery;
                    runHealing += recovery;
                    TrackDecision($"休息回复 {recovery} 生命");
                    StartFight();
                });
            }, choices.transform).image.sprite = HudArt("SettingsTabFocused");
            ReplayButton("升级一张牌", 149, -37, 247, () => ShowUpgrade(1, -1), choices.transform).image.sprite = HudArt("SettingsTabRest");
        }

        void RenderDeckChoice(string title, float position, int selected, bool shopService, Action back, bool removing = false)
        {
            Backdrop("backdrop", new Color(.29f, .29f, .29f));
            AddRoomHeader(shopService ? RunRoom.Shop : RunRoom.Rest);
            Picture(stage, "UI/Screening/DeckRegisterArtwork", 0, -30, 1160, 596,
                new Rect(0, 0, 1, 1), Color.white);
            Label(stage, title, -192, 214, 660, 52, 33, Paper).fontStyle = FontStyle.Bold;
            var browser = Rect(stage, "Service Deck", -187, 0, 718, 420);
            CardGrid(browser, runDeck, -28, 400, position, choose: (choice, scrollPosition) =>
            {
                if (removing) ShowRemoval(scrollPosition, choice);
                else ShowUpgrade(scrollPosition, choice, shopService);
            }, selected: selected, selectable: i => removing || (!runDeck[i].upgraded && runDeck[i].effect != "curse"),
                width: 718, columns: 4, cardScale: .84f, firstRowCenter: 100);
            var pane = Panel(stage, "Service Preview", 356, -27, 348, 398, new Color32(17, 11, 11, 173));
            pane.raycastTarget = false;
            Label(pane.transform, removing ? "移除预览" : "升级对比", 0, 168, 300, 38, 23, Brass).fontStyle = FontStyle.Bold;
            if (selected < 0)
            {
                var artwork = Picture(pane.transform, "UI/Screening/CardServiceArtwork", 0, 15, 198, 148,
                    new Rect(0, 0, 1, 1), Color.white);
                FitEnemyTexture(artwork, 198, 148);
                Label(pane.transform, "从左侧牌组选择一张牌", 0, -101, 290, 43, 18, Paper);
            }
            ReplayButton("返回", -447, -259, 160, back, stage).image.sprite = HudArt("SettingsTabRest");
        }

        void ShowUpgrade(float position, int selected, bool shopService = false)
        {
            RenderDeckChoice("选择一张牌升级", position, selected, shopService, shopService ? (Action)ShowShop : ShowRest);
            if (selected < 0) return;
            var before = runDeck[selected];
            var after = before.Upgrade();
            Label(stage, "升级前", 277, 101, 130, 29, 16, Paper);
            Label(stage, "升级后", 435, 101, 130, 29, 16, Brass);
            var original = CardFace(stage, before, 277, 8, 0, false);
            original.parent.localScale = Vector3.one * .75f;
            original.gameObject.SetActive(false);
            var modified = CardFace(stage, after, 435, 8, 0, false, true);
            modified.parent.localScale = Vector3.one * .75f;
            modified.gameObject.SetActive(false);
            RevealUpgrade((RectTransform)modified.parent);
            Label(stage, "→", 356, 8, 34, 42, 24, Brass);
            var changes = Label(stage, UpgradeChanges(before, after), 356, -151, 304, 110, 17, Paper);
            changes.resizeTextForBestFit = true;
            changes.resizeTextMinSize = 14;
            changes.resizeTextMaxSize = 17;
            ReplayButton("确认升级", 356, -259, 186, () =>
            {
                if (roomAction != null) return;
                if (!quietMotion)
                {
                    modified.parent.gameObject.SetActive(false);
                    StartCoroutine(FlyCard(RoomCard(after, new Vector2(435, 8), .75f),
                        DeckRegisterPoint, CardFlight.ToDraw, bend: -43));
                    RoomFlash(RoomLight, new Vector2(435, 19), new Vector2(210, 155), new Color(1, .79f, .50f), .32f);
                }
                RunRoomAction(.36f, () =>
                {
                    if (shopService && !shop.Spend(2)) return;
                    runDeck[selected] = after;
                    runUpgraded++;
                    TrackDecision("升级", after);
                    if (shopService)
                    {
                        runPurchased++;
                        shopReceipt = $"已升级 · {after.name}";
                        RenderShop(2);
                    }
                    else StartFight();
                });
            }, stage).image.sprite = HudArt("SettingsTabFocused");
        }

        void FinishFight(bool won)
        {
            int healed = 0;
            busy = false;
            Backdrop("backdrop", new Color(.28f, .28f, .28f));
            if (won)
            {
                runWins++;
                if (BattleInAct == 2) runElites++;
                if (BattleInAct == BattlesPerAct - 1) runBosses++;
                if (relic.HasFlag(Relic.Medkit))
                {
                    healed = Math.Min(3, 48 - combat.Health);
                    combat.Health += healed;
                    runHealing += healed;
                }
            }
            if (won && encounterIndex + 1 < RunBattleCount)
            {
                runHealth = combat.Health;
                EnterBattleReward();
            }
            else
            {
                RecordRun(won ? RunOutcome.Won : RunOutcome.Lost, combat.Health);
                ClearRunSave();
                ShowEnding(won);
            }
            if (healed > 0) CueRelic(Relic.Medkit, $"回复 {healed} 生命");
        }

        static System.Random RewardRandom() => new System.Random(UnityEngine.Random.Range(0, int.MaxValue));

        void EnterBattleReward()
        {
            battlePack = ScreeningRewards.Battle(cards, runDeck, Act, BattleInAct, RewardRandom());
            ShowReward();
        }
    }
}

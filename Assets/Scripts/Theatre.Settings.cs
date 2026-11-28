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
        static readonly string[] AspectNames = { "16:9", "16:10", "4:3", "21:9" };
        static readonly float[] Aspects = { 16f/9, 16f/10, 4f/3, 21f/9 };
        static readonly int[] WindowWidths = { 960, 1280, 1600, 1920, 2560 };
        static readonly int[] FrameCaps = { 30, 60, 120, 144, 240, 360, -1 };
        static readonly string[] AudioLabels = { "全局音量", "音乐音量", "音效音量", "环境音量" };
        const float FastTempo = 1.35f;
        static readonly float[] DefaultVolumes = { 1f, .8f, 1f, 1f };
        readonly float[] volumes = new float[DefaultVolumes.Length];
        readonly List<DisplayInfo> displays = new List<DisplayInfo>();
        bool screenShake, handCount, longConfirm, backgroundMute;
        bool fullscreen, vSync;
        int monitor, aspect, windowSize = 1, frameCap = 1;
        Image holdMeter;
        bool holdingPointer, holdConsumed;
        float holdTime;

        bool ReadFlag(string name, bool defaultValue = false) => GameData.GetInt(SettingsPrefix + name, defaultValue ? 1 : 0) != 0;
        void WriteFlag(string name, bool value) => GameData.SetInt(SettingsPrefix + name, value ? 1 : 0);
        void LoadPreferences()
        {
            quietMotion = ReadFlag("LowMotion");
            quietFlash = ReadFlag("LowFlash");
            tempo = GameData.GetFloat(SettingsPrefix + "Tempo", FastTempo) > 1 ? FastTempo : 1;
            screenShake = ReadFlag("Shake", true);
            handCount = ReadFlag("HandCount");
            longConfirm = ReadFlag("LongConfirm");
            backgroundMute = ReadFlag("BackgroundMute");
            developerMode = ReadFlag("DeveloperMode");
            fullscreen = ReadFlag("Fullscreen");
            vSync = ReadFlag("VSync");
            monitor = Mathf.Max(0, GameData.GetInt(SettingsPrefix + "Monitor"));
            aspect = Mathf.Clamp(GameData.GetInt(SettingsPrefix + "Aspect"), 0, Aspects.Length - 1);
            windowSize = Mathf.Clamp(GameData.GetInt(SettingsPrefix + "Window", 1), 0, WindowWidths.Length - 1);
            frameCap = Mathf.Clamp(GameData.GetInt(SettingsPrefix + "FrameCap", 1), 0, FrameCaps.Length - 1);
            for (int i = 0; i < volumes.Length; i++) volumes[i] = Mathf.Clamp01(GameData.GetFloat(SettingsPrefix + "Volume" + i, DefaultVolumes[i]));
            GameData.GetInt(TutorialSeenKey);
            GameData.GetString(RunSaveKey);
            GameData.Save();
        }

        void SavePreferences()
        {
            WriteFlag("LowMotion", quietMotion);
            WriteFlag("LowFlash", quietFlash);
            WriteFlag("Shake", screenShake);
            WriteFlag("HandCount", handCount);
            WriteFlag("LongConfirm", longConfirm);
            WriteFlag("BackgroundMute", backgroundMute);
            WriteFlag("DeveloperMode", developerMode);
            WriteFlag("Fullscreen", fullscreen);
            WriteFlag("VSync", vSync);
            GameData.SetFloat(SettingsPrefix + "Tempo", tempo);
            GameData.SetInt(SettingsPrefix + "Monitor", monitor);
            GameData.SetInt(SettingsPrefix + "Aspect", aspect);
            GameData.SetInt(SettingsPrefix + "Window", windowSize);
            GameData.SetInt(SettingsPrefix + "FrameCap", frameCap);
            for (int i = 0; i < volumes.Length; i++) GameData.SetFloat(SettingsPrefix + "Volume" + i, volumes[i]);
            GameData.Save();
        }

        void OnApplicationFocus(bool focused)
        {
            ApplyAudio(focused);
            if (!focused)
            {
                cancelAim?.Invoke();
                ResetTurnHold();
            }
        }

        (int width, int height) WindowResolution => (WindowWidths[windowSize],
            Mathf.RoundToInt(WindowWidths[windowSize] / Aspects[aspect]));

        void ApplyFrameRate()
        {
            QualitySettings.vSyncCount = vSync ? 1 : 0;
            Application.targetFrameRate = FrameCaps[frameCap];
        }

        void ApplyVideo(bool moveWindow = false)
        {
            if (Application.isEditor) return;
            if (moveWindow && displays.Count > 1)
            {
                var display = displays[Mathf.Clamp(monitor, 0, displays.Count - 1)];
                StartCoroutine(MoveDisplay(display));
            }
            else ResizeGameWindow();
        }

        System.Collections.IEnumerator MoveDisplay(DisplayInfo display)
        {
            yield return Screen.MoveMainWindowTo(in display, new Vector2Int(32, 32));
            ResizeGameWindow();
        }

        void ResizeGameWindow()
        {
            var (width, height) = WindowResolution;
            if (fullscreen)
            {
                var display = Screen.mainWindowDisplayInfo;
                Screen.SetResolution(display.width, display.height, FullScreenMode.FullScreenWindow);
            }
            else Screen.SetResolution(width, height, FullScreenMode.Windowed);
        }

        void FitStage()
        {
            if (!fullscreen || Application.isEditor) { stage.localScale = Vector3.one; return; }
            var canvas = ((RectTransform)stage.parent).rect;
            float wanted = Aspects[aspect];
            float width = Mathf.Min(canvas.width, canvas.height * wanted);
            float height = Mathf.Min(canvas.height, canvas.width / wanted);
            stage.localScale = Vector3.one * Mathf.Min(width / 1280, height / 720);
        }

        void OpenPreferences()
        {
            bool wasEnabled = developerMode;
            ShowPreferences("返回");
            var close = closeBrowser;
            if (close != null)
                closeBrowser = () => { close(); if (wasEnabled != developerMode) Lobby(); };
        }

        void ShowPreferences(string backLabel)
        {
            if (busy || cancelAim != null) return;
            OpenOverlay("Settings", parent =>
            {
                Screen.GetDisplayLayout(displays);
                var (screenShake, handCount, longConfirm, quietMotion, quietFlash, tempo) =
                    (this.screenShake, this.handCount, this.longConfirm, this.quietMotion, this.quietFlash, this.tempo);
                var (fullscreen, vSync, monitor, aspect, windowSize, frameCap) =
                    (this.fullscreen, this.vSync, this.monitor, this.aspect, this.windowSize, this.frameCap);
                bool backgroundMute = this.backgroundMute;
                bool developerMode = this.developerMode;
                Button apply = null;

                void UpdateApply()
                {
                    bool changed =
                        (screenShake, handCount, longConfirm, quietMotion, quietFlash, tempo) !=
                        (this.screenShake, this.handCount, this.longConfirm, this.quietMotion, this.quietFlash, this.tempo) ||
                        (fullscreen, vSync, monitor, aspect, windowSize, frameCap, backgroundMute) !=
                        (this.fullscreen, this.vSync, this.monitor, this.aspect, this.windowSize, this.frameCap, this.backgroundMute) ||
                        developerMode != this.developerMode;
                    apply.gameObject.SetActive(changed);
                }

                void Apply()
                {
                    bool moveWindow = monitor != this.monitor;
                    bool videoChanged = moveWindow || (fullscreen, aspect, windowSize) != (this.fullscreen, this.aspect, this.windowSize);
                    bool rateChanged = (vSync, frameCap) != (this.vSync, this.frameCap);
                    (this.screenShake, this.handCount, this.longConfirm, this.quietMotion, this.quietFlash, this.tempo) =
                        (screenShake, handCount, longConfirm, quietMotion, quietFlash, tempo);
                    (this.fullscreen, this.vSync, this.monitor, this.aspect, this.windowSize, this.frameCap, this.backgroundMute) =
                        (fullscreen, vSync, monitor, aspect, windowSize, frameCap, backgroundMute);
                    this.developerMode = developerMode;
                    SavePreferences();
                    if (videoChanged) ApplyVideo(moveWindow);
                    if (rateChanged) ApplyFrameRate();
                    ApplyAudio(Application.isFocused);
                    UpdateApply();
                    var receipt = Label(parent, "设置已应用", 0, -279, 270, 29, 19, Brass);
                    receipt.gameObject.name = "Settings Applied";
                    StartCoroutine(Float(receipt));
                }

                var surface = Panel(parent, "Settings Cabinet", 0, 27.5f, 1032, 591, Color.white);
                surface.sprite = HudArt("SettingsCabinetArtwork");
                surface.raycastTarget = false;
                var heading = Label(parent, "界面设置", 0, 269, 460, 49, 32, Paper);
                heading.fontStyle = FontStyle.Bold;
                heading.alignByGeometry = true;
                const float rowHeight = 51;
                const float listHeight = 410;
                var tabs = new[] { "游戏设置", "视频设置", "音频设置" };
                var tabBar = Rect(parent, "Settings Tabs", 0, 208, 860, 52);
                var scroll = Panel(parent, "Settings List", 0, -38, 930, listHeight, new Color32(18, 14, 14, 116)).gameObject.AddComponent<ScrollRect>();
                var view = Rect(scroll.transform, "Settings Viewport", 0, 0, 896, listHeight);
                view.gameObject.AddComponent<RectMask2D>();
                var body = Rect(view, "Settings Rows", 0, 0, 896, listHeight);
                body.anchorMin = body.anchorMax = body.pivot = new Vector2(.5f, 1);
                scroll.viewport = view;
                scroll.content = body;
                scroll.horizontal = false;
                scroll.movementType = ScrollRect.MovementType.Clamped;
                scroll.scrollSensitivity = 50;
                var track = Panel(scroll.transform, "Settings Scroll Track", 449, 0, 5, listHeight - 14, Ink);
                var bar = track.gameObject.AddComponent<Scrollbar>();
                var slide = Rect(track.transform, "Slide", 0, 0, 5, listHeight - 14);
                var thumb = Panel(slide, "Thumb", 0, 0, 5, 20, Brass);
                thumb.rectTransform.anchorMin = Vector2.zero;
                thumb.rectTransform.anchorMax = Vector2.one;
                thumb.rectTransform.offsetMin = thumb.rectTransform.offsetMax = Vector2.zero;
                bar.handleRect = thumb.rectTransform;
                bar.targetGraphic = thumb;
                bar.direction = Scrollbar.Direction.BottomToTop;
                scroll.verticalScrollbar = bar;
                int tab = 0, rows = 0;

                RectTransform Row(string caption)
                {
                    var row = Rect(body, caption, 0, 0, 862, rowHeight);
                    row.anchorMin = row.anchorMax = new Vector2(.5f, 1);
                    row.anchoredPosition = new Vector2(0, -30 - rows++ * rowHeight);
                    var label = Label(row, caption, -200, 2, 433, 43, 20, Paper);
                    label.alignment = TextAnchor.MiddleLeft;
                    label.alignByGeometry = true;
                    Panel(row, "Rule", 0, -25, 832, 1, new Color32(163, 123, 86, 100)).raycastTarget = false;
                    return row;
                }

                void Change(Action change)
                {
                    change();
                    UpdateApply();
                    Render(false);
                }

                void Check(string title, bool value, Action<bool> set, bool redraw = false)
                {
                    var row = Row(title);
                    var hitArea = Panel(row, "Checkbox", 286, 0, 52, 46, Color.clear);
                    var frame = Panel(hitArea.transform, "Check Frame", 0, 0, 34, 34, Color.white);
                    frame.sprite = HudArt(value ? "SettingsChecked" : "SettingsUnchecked");
                    frame.preserveAspect = true;
                    frame.raycastTarget = false;
                    var check = hitArea.gameObject.AddComponent<Toggle>();
                    check.targetGraphic = frame;
                    check.colors = ControlColors();
                    check.SetIsOnWithoutNotify(value);
                    check.onValueChanged.AddListener(enabled =>
                    {
                        frame.sprite = HudArt(enabled ? "SettingsChecked" : "SettingsUnchecked");
                        set(enabled);
                        PlayCue("UiClick", .48f);
                        UpdateApply();
                        if (redraw) Render(false);
                        else if (!this.quietMotion) PulseHud(frame.rectTransform, .12f);
                    });
                }

                void Choose(string title, string value, Action<int> change, bool enabled = true)
                {
                    var row = Row(title);
                    Label(row, value, 286, 2, 206, 42, 19, enabled ? Paper : ArchiveMuted).alignByGeometry = true;
                    if (change == null) return;
                    Arrow(-1, 170);
                    Arrow(1, 402);

                    void Arrow(int direction, float x)
                    {
                        var button = SettingsButton(direction < 0 ? "‹" : "›", x, 0, 38,
                            () => Change(() => change(direction)), row);
                        button.image.color = Color.clear;
                        button.GetComponentInChildren<Text>().gameObject.SetActive(false);
                        var arrow = Panel(button.transform, "Selector Arrow", 0, 0, 19, 19, Color.white);
                        arrow.sprite = HudArt("SettingsSelector");
                        arrow.preserveAspect = true;
                        arrow.raycastTarget = false;
                        if (direction > 0) arrow.rectTransform.localScale = new Vector3(-1, 1, 1);
                        button.targetGraphic = arrow;
                        button.interactable = enabled;
                    }
                }

                void ActionRow(string title, string action, Action click, string artwork = "SettingsResetArt")
                {
                    var button = SettingsButton(action, 286, 0, 210, click, Row(title));
                    button.image.sprite = HudArt(artwork);
                    button.image.color = Color.white;
                }

                Button SettingsButton(string title, float x, float y, float width, Action action, Transform host, Color? tone = null)
                {
                    var button = Button(title, x, y, width, action, host, rectangularFeedback: false);
                    button.image.color = tone ?? new Color32(65, 48, 44, 255);
                    button.colors = ControlColors();
                    var caption = button.GetComponentInChildren<Text>();
                    caption.color = Paper;
                    caption.fontStyle = FontStyle.Bold;
                    caption.rectTransform.anchoredPosition = new Vector2(0, 2);
                    caption.alignByGeometry = true;
                    return button;
                }

                ColorBlock ControlColors()
                {
                    var colors = ColorBlock.defaultColorBlock;
                    colors.highlightedColor = new Color32(255, 222, 176, 255);
                    colors.pressedColor = new Color32(200, 155, 122, 255);
                    colors.selectedColor = Color.white;
                    colors.disabledColor = new Color32(117, 108, 103, 160);
                    return colors;
                }

                void Render(bool top)
                {
                    float position = top ? 1 : scroll.verticalNormalizedPosition;
                    Clear(body);
                    rows = 0;
                    switch (tab)
                    {
                        case 0:
                            Check("屏幕抖动", screenShake, enabled => screenShake = enabled);
                            Check("加速模式", tempo > 1, enabled => tempo = enabled ? FastTempo : 1);
                            Check("显示手牌计数", handCount, enabled => handCount = enabled);
                            Check("长按确认结束回合", longConfirm, enabled => longConfirm = enabled);
                            Check("简化位移动效", quietMotion, enabled => quietMotion = enabled);
                            Check("减少闪烁与弹道", quietFlash, enabled => quietFlash = enabled);
                            Check("开发者模式", developerMode, enabled => developerMode = enabled);
                            ActionRow("新手指引", "查看", () => OpenTutorial(parent), "SettingsGuideArt");
                            ActionRow("恢复游戏设置", "重置为默认", () => Change(() =>
                            {
                                screenShake = true;
                                handCount = longConfirm = quietMotion = quietFlash = developerMode = false;
                                tempo = FastTempo;
                            }));
                            break;
                        case 1:
                            Check("全屏模式", fullscreen, enabled => fullscreen = enabled, redraw: true);
                            Choose("显示器选择", displays.Count > 0 ? $"显示器 {monitor + 1}" : "默认显示器", step =>
                            {
                                monitor = Cycle(monitor, step, displays.Count);
                            }, displays.Count > 1 && !Application.isEditor);
                            var size = (width: WindowWidths[windowSize], height: Mathf.RoundToInt(WindowWidths[windowSize] / Aspects[aspect]));
                            Choose("窗口化分辨率", fullscreen ? "全屏中" : $"{size.width} × {size.height}", step =>
                            {
                                windowSize = Cycle(windowSize, step, WindowWidths.Length);
                            }, !fullscreen);
                            Choose("画面宽高比", AspectNames[aspect], step => aspect = Cycle(aspect, step, Aspects.Length));
                            Check("垂直同步", vSync, enabled => vSync = enabled, redraw: true);
                            Choose("帧数上限", vSync ? "随显示器刷新率" : FrameCaps[frameCap] < 0 ? "不限" : $"{FrameCaps[frameCap]} FPS", step =>
                            {
                                frameCap = Cycle(frameCap, step, FrameCaps.Length);
                            }, !vSync);
                            ActionRow("恢复视频设置", "重置为默认", () => Change(() =>
                            {
                                fullscreen = vSync = false;
                                monitor = aspect = 0;
                                windowSize = frameCap = 1;
                            }));
                            break;
                        case 2:
                            for (int i = 0; i < volumes.Length; i++)
                            {
                                int channel = i;
                                var audioRow = Row(AudioLabels[i]);
                                var percent = Label(audioRow, $"{Mathf.RoundToInt(volumes[i] * 100)}%", 151, 2, 72, 34, 18, Brass);
                                percent.alignByGeometry = true;
                                var rail = Panel(audioRow, "Volume Control", 293, 0, 244, 42, Color.clear);
                                var trackArt = Panel(rail.transform, "Volume Rail", 0, 0, 220, 5, new Color32(105, 84, 72, 255));
                                trackArt.raycastTarget = false;
                                var fill = Panel(trackArt.transform, "Volume Fill", 0, 0, 0, 5, Brass);
                                fill.raycastTarget = false;
                                fill.rectTransform.offsetMin = fill.rectTransform.offsetMax = Vector2.zero;
                                var slider = rail.gameObject.AddComponent<Slider>();
                                slider.fillRect = fill.rectTransform;
                                slider.colors = ControlColors();
                                var handleArea = Rect(rail.transform, "Handle Area", 0, 0, 220, 30);
                                // Slider stretches its handle vertically to the height of Handle Area.
                                var handle = Panel(handleArea, "Volume Handle", 0, 0, 19, 0, Color.white);
                                handle.sprite = HudArt("SettingsSliderClean");
                                slider.handleRect = handle.rectTransform;
                                slider.targetGraphic = handle;
                                slider.value = volumes[i];
                                if (channel == 2)
                                    AddEvent(slider.gameObject, EventTriggerType.PointerUp, _ => PlayCue("Confirm", .65f));
                                slider.onValueChanged.AddListener(value =>
                                {
                                    volumes[channel] = value;
                                    percent.text = $"{Mathf.RoundToInt(value * 100)}%";
                                    ApplyAudio(Application.isFocused);
                                    GameData.SetFloat(SettingsPrefix + "Volume" + channel, value);
                                    GameData.Save();
                                });
                            }
                            Check("在后台时静音", backgroundMute, enabled => backgroundMute = enabled);
                            break;
                    }
                    ResizeList(position);
                }

                void ResizeList(float position)
                {
                    body.sizeDelta = new Vector2(896, Mathf.Max(listHeight, rows * rowHeight + 12));
                    scroll.vertical = body.sizeDelta.y > listHeight;
                    scroll.verticalScrollbar = scroll.vertical ? bar : null;
                    track.gameObject.SetActive(scroll.vertical);
                    Canvas.ForceUpdateCanvases();
                    scroll.verticalNormalizedPosition = position;
                }

                void SelectTab(int next)
                {
                    tab = next;
                    Clear(tabBar);
                    for (int i = 0; i < tabs.Length; i++)
                    {
                        int choice = i;
                        var button = SettingsButton(tabs[i], (i - (tabs.Length - 1) * .5f) * 224, 0, 208,
                            () => SelectTab(choice), tabBar, Color.white);
                        button.image.sprite = HudArt(i == tab ? "SettingsTabFocused" : "SettingsTabRest");
                        button.GetComponentInChildren<Text>().color = i == tab ? Paper : new Color32(201, 183, 163, 255);
                    }
                    Render(true);
                    RevealSurface(body);
                }

                apply = TicketIconButton(parent, "应用设置", Apply, 519, "CharacterConfirm", "Confirm Artwork");
                UpdateApply();
                SelectTab(0);
                ArchiveBackButton(parent, backLabel, () => closeBrowser());
            });
        }

        static int Cycle(int current, int step, int count) => (current + step + count) % count;

        void InstallTurnHold()
        {
            ResetTurnHold();
            holdMeter = Panel(endTurnButton.transform, "Hold Progress", 0, -20, 0, 4, Brass);
            holdMeter.raycastTarget = false;
            AddEvent(endTurnButton.gameObject, EventTriggerType.PointerDown, e =>
                holdingPointer = longConfirm && endTurnButton.interactable && ((PointerEventData)e).button == PointerEventData.InputButton.Left);
            AddEvent(endTurnButton.gameObject, EventTriggerType.PointerUp, _ => holdingPointer = false);
            AddEvent(endTurnButton.gameObject, EventTriggerType.PointerExit, _ => holdingPointer = false);
        }

        void ResetTurnHold()
        {
            holdingPointer = holdConsumed = false;
            holdTime = 0;
            if (holdMeter != null) holdMeter.rectTransform.sizeDelta = new Vector2(0, 4);
        }

        void UpdateTurnHold()
        {
            if (!longConfirm || !isBattle || busy || combat.ChoosingDiscard || inspection != null || cancelAim != null)
            {
                ResetTurnHold();
                return;
            }
            if (!holdingPointer) { ResetTurnHold(); return; }
            if (holdConsumed) return;
            holdTime += Time.unscaledDeltaTime;
            holdMeter.rectTransform.sizeDelta = new Vector2(126 * Mathf.Clamp01(holdTime / .5f), 4);
            if (holdTime < .5f) return;
            holdConsumed = true;
            EndTurn();
        }
    }
}

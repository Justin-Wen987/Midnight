using System;
using UnityEngine;
using UnityEngine.UI;

namespace Midnight
{
    public sealed partial class Theatre
    {
        const string TutorialSeenKey = "Midnight.TutorialSeen.v1";
        static readonly string[] TutorialTitles = { "出牌", "弹匣", "三种弹药", "主动弃牌" };

        void FinishComic()
        {
            inComic = false;
            if (GameData.GetInt(TutorialSeenKey) != 0)
            {
                ChooseCards();
                return;
            }
            OpenTutorial(stage, ChooseCards);
        }

        void OpenTutorial(Transform parent, Action after = null)
        {
            var returnToParent = closeBrowser;
            var curtain = Panel(parent, "Tutorial Comic", 0, 0, 1280, 720, new Color(.035f, .022f, .025f, .98f));
            var frame = Picture(curtain.transform, "UI/Screening/DeckRegisterArtwork", 0, 0, 1174, 655,
                FullArtwork, Color.white);
            if (frame != null) frame.raycastTarget = false;
            var imagePage = Rect(curtain.transform, "Tutorial Page", 0, 0, 920, 550);
            var browser = inspection;
            inspection = curtain.gameObject;
            closeBrowser = Exit;
            var title = Label(curtain.transform, "", 0, 265, 600, 56, 35, Paper);
            title.fontStyle = FontStyle.Bold;
            var number = Label(curtain.transform, "", 0, -278, 110, 30, 19, Brass);
            int page = 0;
            Button next = null;
            Button previous = null;
            previous = ReplayButton("上一页", -380, -278, 153, () => Render(page - 1), curtain.transform);
            next = ReplayButton("下一页", 380, -278, 153, () =>
            {
                if (page + 1 < TutorialTitles.Length) Render(page + 1);
                else Exit();
            }, curtain.transform);
            next.image.sprite = HudArt("SettingsTabFocused");
            ReplayButton(after == null ? "返回设置" : "跳过", -380, 265, 153, Exit, curtain.transform);
            Render(0);

            void Exit()
            {
                if (!curtain.gameObject.activeSelf) return;
                curtain.gameObject.SetActive(false);
                Destroy(curtain.gameObject);
                closeBrowser = returnToParent;
                inspection = browser;
                GameData.SetInt(TutorialSeenKey, 1);
                GameData.Save();
                after?.Invoke();
            }

            void Render(int index)
            {
                page = index;
                Clear(imagePage);
                title.text = TutorialTitles[index];
                number.text = $"{index + 1} / {TutorialTitles.Length}";
                previous.gameObject.SetActive(index > 0);
                next.GetComponentInChildren<Text>().text = index == TutorialTitles.Length - 1 ? "完成" : "下一页";
                PlayCue("Page", .57f);
                var plate = Panel(imagePage, "Comic Border", 0, 40, 914, 384, new Color32(153, 117, 77, 255));
                if (index == 0)
                {
                    Picture(plate.transform, "UI/Battlefields/FrontHall", 0, 0, 908, 378, FullArtwork,
                        new Color(.83f, .78f, .73f));
                    var actor = Picture(plate.transform, "Actors/Projectionist", -266, 4, 148, 177, FullArtwork, Color.white);
                    FitEnemyTexture(actor, 148, 177);
                    var enemy = Picture(plate.transform, "Enemies/CurtainGuard", 281, 8, 141, 165, FullArtwork, Color.white);
                    FitEnemyTexture(enemy, 141, 165);
                    var cue = CardFace(plate.transform, cards[0], -74, -72, 0, false);
                    cue.parent.localScale = Vector3.one * .68f;
                    cue.GetComponent<Image>().raycastTarget = false;
                    var arrow = Label(plate.transform, "→", 87, -31, 170, 84, 74, Brass);
                    arrow.rectTransform.localRotation = Quaternion.Euler(0, 0, 14);
                    OutlineText(arrow);
                }
                else
                {
                    const float visibleHeight = 378f * 2f / 908f;
                    Picture(plate.transform, $"UI/Tutorial/Guide{index + 1}", 0, 0, 908, 378,
                        new Rect(0, (1 - visibleHeight) / 2, 1, visibleHeight), Color.white);
                }
                if (!quietMotion) RoomArrive(plate.rectTransform, Vector2.right * 14, 0, .20f);

                switch (index)
                {
                    case 0:
                        TutorialStep(imagePage, -305, "B01", "攻击牌拖向敌人");
                        TutorialStep(imagePage, 0, "Guard", "技能牌拖入场内");
                        TutorialStep(imagePage, 305, "Back", "拖回手牌区可取消");
                        break;
                    case 1:
                        TutorialStep(imagePage, -305, "B01", "攻击牌耗弹 1 发");
                        TutorialStep(imagePage, 0, "Cartridge", "普通装填只补空位");
                        TutorialStep(imagePage, 305, "B04", "满匣不能普通装填");
                        break;
                    case 2:
                        TutorialStep(imagePage, -305, "Cartridge", "普通弹 · 直接伤害");
                        TutorialStep(imagePage, 0, "CartridgeFire", "燃烧弹 · 附加灼烧");
                        TutorialStep(imagePage, 305, "CartridgePierce", "穿甲弹 · 绕过 4 格挡");
                        Label(imagePage, "特殊弹可替换普通弹", 0, -235, 400, 26, 15, Brass);
                        break;
                    case 3:
                        TutorialStep(imagePage, -305, "DrawPile", "打出「换手」，先抽牌");
                        TutorialStep(imagePage, 0, "B02", "选 1 张手牌");
                        TutorialStep(imagePage, 305, "CharacterConfirm", "点对勾，送入弃牌堆");
                        break;
                }
            }
        }

        void TutorialStep(Transform parent, float x, string key, string caption)
        {
            var step = Panel(parent, "Tutorial Step", x, -191, 294, 68, new Color32(26, 19, 17, 210));
            step.raycastTarget = false;
            Icon(step.transform, key, -108, 0, 47);
            Label(step.transform, caption, 29, 0, 183, 37, 17, Paper).alignment = TextAnchor.MiddleLeft;
        }

        void Icon(Transform parent, string key, float x, float y, float size)
        {
            if (key.StartsWith("B0", StringComparison.Ordinal) || key.StartsWith("Enemies/", StringComparison.Ordinal))
            {
                var card = Picture(parent, key, x, y, size + 14, size * .76f, FullArtwork, Color.white);
                FitEnemyTexture(card, size + 14, size * .76f);
                return;
            }
            var icon = Panel(parent, "Tutorial " + key, x, y, size, size, Color.white);
            icon.sprite = HudArt(key);
            icon.preserveAspect = true;
            icon.raycastTarget = false;
        }
    }
}


using AIArena.Core;
using AIArena.Data;
using AIArena.UI;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace AIArena.Editor
{
    /// <summary>
    /// Builds all Dark Fantasy RPG uGUI prefabs and centered modal overlays using the paired
    /// Vietnamese RPG fonts (Palatino Linotype for titles/serif + Segoe UI for crisp UI/stats),
    /// including the 4-tab Settings Modal with '?' Help Popover & External AI Configuration.
    /// </summary>
    public static class FantasyUIPrefabBuilder
    {
        private const string PrefabRoot = UrpAndVfxPrefabBuilder.PrefabRoot;
        private const string SpriteRoot = UrpAndVfxPrefabBuilder.SpriteRoot;

        public static ChatTabButtonView BuildChatTabButtonPrefab(TMP_FontAsset uiFont, FantasyThemeConfig theme)
        {
            var go = new GameObject("ChatTabButton", typeof(RectTransform));
            go.GetComponent<RectTransform>().sizeDelta = new Vector2(64f, 21f);

            var le = go.AddComponent<LayoutElement>();
            le.minWidth = 42f;
            le.preferredWidth = 64f;
            le.preferredHeight = 21f;

            var img = go.AddComponent<Image>();
            img.sprite = LoadSprite($"{SpriteRoot}/UI/UI_FantasyBtn9Slice.png");
            img.type = Image.Type.Sliced;
            img.color = theme != null ? theme.TabIdleTint : new Color(0.70f, 0.65f, 0.78f, 0.95f);

            var btn = go.AddComponent<Button>();
            btn.targetGraphic = img;
            go.AddComponent<FantasyButtonFeedback>();

            Color parchment = theme != null ? theme.ParchmentText : new Color(0.965f, 0.925f, 0.847f);
            var lblGo = CreateTextObject("Label", go.transform, uiFont, 9.4f, TextAlignmentOptions.Center, parchment);
            lblGo.GetComponent<TMP_Text>().overflowMode = TextOverflowModes.Ellipsis;
            StretchFull(lblGo.GetComponent<RectTransform>(), 5, 2, 5, 2);

            var view = go.AddComponent<ChatTabButtonView>();
            view.Wire(btn, img, lblGo.GetComponent<TMP_Text>());

            GameObject saved = PrefabUtility.SaveAsPrefabAsset(go, $"{PrefabRoot}/UI/ChatTabButton.prefab");
            Object.DestroyImmediate(go);
            return saved.GetComponent<ChatTabButtonView>();
        }

        public static ChatMessageItemView BuildChatMessageItemPrefab(TMP_FontAsset uiFont, FantasyThemeConfig theme)
        {
            var go = new GameObject("ChatMessageItem", typeof(RectTransform));
            var vlg = go.AddComponent<VerticalLayoutGroup>();
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;
            vlg.spacing = 2f;
            vlg.padding = new RectOffset(6, 6, 3, 3);

            var csf = go.AddComponent<ContentSizeFitter>();
            csf.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            var bg = go.AddComponent<Image>();
            bg.color = theme != null ? theme.ChatRowBg : new Color(0.095f, 0.080f, 0.145f, 0.64f);
            var peekBtn = go.AddComponent<Button>();
            peekBtn.targetGraphic = bg;
            peekBtn.transition = Selectable.Transition.None;

            Color parchment = theme != null ? theme.ParchmentText : new Color(0.965f, 0.925f, 0.847f);
            var bodyGo = CreateTextObject("BodyText", go.transform, uiFont, 10.6f, TextAlignmentOptions.Left, parchment);
            var bodyTmp = bodyGo.GetComponent<TMP_Text>();
            bodyTmp.textWrappingMode = TextWrappingModes.Normal;

            var cardGo = new GameObject("TradeCard", typeof(RectTransform));
            cardGo.transform.SetParent(go.transform, false);
            cardGo.AddComponent<Image>().color = theme != null ? theme.TradeCardBg : new Color(0.24f, 0.165f, 0.065f, 0.94f);
            var cardLayout = cardGo.AddComponent<VerticalLayoutGroup>();
            cardLayout.padding = new RectOffset(6, 6, 3, 3);
            cardLayout.childControlHeight = true;
            cardLayout.childControlWidth = true;

            Color goldHi = theme != null ? theme.GoldHighlight : new Color(0.969f, 0.843f, 0.455f);
            var cardTxtGo = CreateTextObject("TradeText", cardGo.transform, uiFont, 9.8f, TextAlignmentOptions.Left, goldHi);
            cardTxtGo.GetComponent<TMP_Text>().textWrappingMode = TextWrappingModes.Normal;
            cardGo.SetActive(false);

            var view = go.AddComponent<ChatMessageItemView>();
            view.Wire(bodyTmp, cardGo, cardTxtGo.GetComponent<TMP_Text>(), peekBtn, bg);

            GameObject saved = PrefabUtility.SaveAsPrefabAsset(go, $"{PrefabRoot}/UI/ChatMessageItem.prefab");
            Object.DestroyImmediate(go);
            return saved.GetComponent<ChatMessageItemView>();
        }

        public static Sprite LoadRpgFrameSprite()
        {
            return LoadSprite($"{PixelsmithAssetPipeline.UiDir}/UI_RpgFrame9Slice.png")
                   ?? LoadSprite($"{SpriteRoot}/UI/UI_FantasyPanel9Slice.png");
        }

        public static Sprite LoadRpgCardSprite()
        {
            return LoadSprite($"{PixelsmithAssetPipeline.UiDir}/UI_RpgCard9Slice.png")
                   ?? LoadRpgFrameSprite();
        }

        public static Sprite LoadScrollRibbonSprite()
        {
            return LoadSprite($"{PixelsmithAssetPipeline.UiDir}/UI_ScrollRibbon9Slice.png")
                   ?? LoadRpgCardSprite();
        }

        public static Sprite LoadSkillSlotFrameSprite()
        {
            return LoadSprite($"{PixelsmithAssetPipeline.UiDir}/UI_SkillSlotFrame.png")
                   ?? LoadSprite($"{SpriteRoot}/UI/UI_FantasyBtn9Slice.png");
        }

        public static CornerHUDView BuildCornerHudCardPrefab(TMP_FontAsset uiFont, TMP_FontAsset serifFont, FantasyThemeConfig theme)
        {
            Sprite panelSpr = LoadRpgCardSprite();
            Sprite slotFrameSpr = LoadSkillSlotFrameSprite();
            Sprite wingedHeartSpr = LoadSprite($"{PixelsmithAssetPipeline.UiDir}/Icon_WingedHeart.png");
            Sprite barFrameSpr = LoadSprite($"{SpriteRoot}/UI/UI_BarFrame9Slice.png");
            Sprite whiteBar = LoadSprite($"{SpriteRoot}/UI/UI_WhiteBar.png");
            Sprite warnSpr = LoadSprite($"{SpriteRoot}/UI/Icon_Warning.png");

            Color parchment = theme != null ? theme.ParchmentText : new Color(0.984f, 0.953f, 0.706f);
            Color trackBg = theme != null ? theme.BarTrackBg : new Color(0.06f, 0.05f, 0.095f, 1f);
            Color hpCol = theme != null ? theme.HpFill : new Color(0.851f, 0.220f, 0.282f, 1f);
            Color ghostCol = theme != null ? theme.HpGhostTrail : new Color(0.969f, 0.843f, 0.455f, 0.92f);
            Color manaCol = theme != null ? theme.ManaFill : new Color(0.231f, 0.510f, 0.965f, 1f);

            var go = new GameObject("CornerHUDCard", typeof(RectTransform));
            go.GetComponent<RectTransform>().sizeDelta = new Vector2(210f, 74f);

            var bg = go.AddComponent<Image>();
            bg.sprite = panelSpr;
            bg.type = Image.Type.Sliced;
            bg.color = theme != null ? theme.InactiveCardTint : new Color(0.94f, 0.94f, 0.97f, 0.99f);

            // Portrait Button
            var avtGo = new GameObject("AvatarBtn", typeof(RectTransform));
            avtGo.transform.SetParent(go.transform, false);
            var avtRt = avtGo.GetComponent<RectTransform>();
            avtRt.anchorMin = new Vector2(0f, 0.5f);
            avtRt.anchorMax = new Vector2(0f, 0.5f);
            avtRt.pivot = new Vector2(0f, 0.5f);
            avtRt.anchoredPosition = new Vector2(8f, 0f);
            avtRt.sizeDelta = new Vector2(46f, 46f);
            var avtImg = avtGo.AddComponent<Image>();
            avtImg.preserveAspect = true;
            var avtBtn = avtGo.AddComponent<Button>();
            avtBtn.targetGraphic = avtImg;
            avtGo.AddComponent<FantasyButtonFeedback>();

            // Info Stack
            var infoGo = new GameObject("Info", typeof(RectTransform));
            infoGo.transform.SetParent(go.transform, false);
            var infoRt = infoGo.GetComponent<RectTransform>();
            infoRt.anchorMin = Vector2.zero;
            infoRt.anchorMax = Vector2.one;
            infoRt.offsetMin = new Vector2(60f, 5f);
            infoRt.offsetMax = new Vector2(-7f, -5f);

            var nameGo = CreateTextObject("NameClass", infoGo.transform, serifFont ?? uiFont, 10.2f, TextAlignmentOptions.Left, parchment);
            var nameTmp = nameGo.GetComponent<TMP_Text>();
            nameTmp.enableAutoSizing = true;
            nameTmp.fontSizeMin = 7.4f;
            nameTmp.fontSizeMax = 10.2f;
            nameTmp.overflowMode = TextOverflowModes.Ellipsis;
            SetAnchoredRect(nameGo.GetComponent<RectTransform>(), 0f, 0.73f, 0.93f, 1f);

            var warnGo = new GameObject("WarningIcon", typeof(RectTransform));
            warnGo.transform.SetParent(infoGo.transform, false);
            var warnRt = warnGo.GetComponent<RectTransform>();
            warnRt.anchorMin = new Vector2(1f, 1f); warnRt.anchorMax = new Vector2(1f, 1f); warnRt.pivot = new Vector2(1f, 1f);
            warnRt.anchoredPosition = Vector2.zero; warnRt.sizeDelta = new Vector2(12f, 12f);
            var warnImg = warnGo.AddComponent<Image>();
            warnImg.sprite = warnSpr; warnImg.preserveAspect = true; warnImg.raycastTarget = false; warnImg.enabled = false;

            // HP Bar + Dungeon-Meshi Winged Heart Emblem!
            var hpBg = CreateSmoothHpBar("HpBar", infoGo.transform, whiteBar, barFrameSpr, trackBg, hpCol, ghostCol, out Image hpFill, out SmoothBarView smoothBar);
            var hpRt = hpBg.GetComponent<RectTransform>();
            SetAnchoredRect(hpRt, wingedHeartSpr != null ? 0.14f : 0f, 0.51f, 1f, 0.73f);
            var hpTxtGo = CreateTextObject("HpText", hpBg.transform, uiFont, 8.2f, TextAlignmentOptions.Center, parchment);
            StretchFull(hpTxtGo.GetComponent<RectTransform>(), 0, 0, 0, 0);

            if (wingedHeartSpr != null)
            {
                var whGo = new GameObject("WingedHeartIcon", typeof(RectTransform));
                whGo.transform.SetParent(infoGo.transform, false);
                var whRt = whGo.GetComponent<RectTransform>();
                whRt.anchorMin = new Vector2(0f, 0.50f);
                whRt.anchorMax = new Vector2(0.14f, 0.74f);
                whRt.offsetMin = new Vector2(-2f, -1f);
                whRt.offsetMax = new Vector2(2f, 1f);
                var whImg = whGo.AddComponent<Image>();
                whImg.sprite = wingedHeartSpr;
                whImg.preserveAspect = true;
                whImg.raycastTarget = false;
            }

            var secBg = CreateBar("SecondaryBar", infoGo.transform, whiteBar, trackBg, manaCol, out Image secFill);
            SetAnchoredRect(secBg.GetComponent<RectTransform>(), 0f, 0.43f, 1f, 0.50f);

            var wIconGo = new GameObject("WeaponIcon", typeof(RectTransform));
            wIconGo.transform.SetParent(infoGo.transform, false);
            SetAnchoredRect(wIconGo.GetComponent<RectTransform>(), 0f, 0.22f, 0.12f, 0.41f);
            var wIcon = wIconGo.AddComponent<Image>();
            wIcon.preserveAspect = true;

            var wTxtGo = CreateTextObject("WeaponText", infoGo.transform, uiFont, 8.2f, TextAlignmentOptions.Left, parchment);
            wTxtGo.GetComponent<TMP_Text>().overflowMode = TextOverflowModes.Ellipsis;
            SetAnchoredRect(wTxtGo.GetComponent<RectTransform>(), 0.14f, 0.21f, 1f, 0.42f);

            var currGo = CreateTextObject("CurrencyWins", infoGo.transform, uiFont, 8.2f, TextAlignmentOptions.Left, parchment);
            currGo.GetComponent<TMP_Text>().overflowMode = TextOverflowModes.Overflow;
            SetAnchoredRect(currGo.GetComponent<RectTransform>(), 0f, 0f, 1f, 0.21f);

            // RPG Skill Icon Cooldown Bar + Mini Debuff Icons (ONLY visible in GĐ3 Combat, tucked cleanly along inner edge!)
            var stripGo = new GameObject("CombatSkillStrip", typeof(RectTransform));
            stripGo.transform.SetParent(go.transform, false);
            var sRt = stripGo.GetComponent<RectTransform>();
            sRt.anchorMin = new Vector2(0f, 0f); sRt.anchorMax = new Vector2(1f, 0f); sRt.pivot = new Vector2(0.5f, 1f);
            sRt.anchoredPosition = new Vector2(0f, -2f); sRt.sizeDelta = new Vector2(0f, 24f);
            var sBg = stripGo.AddComponent<Image>();
            sBg.color = new Color(0.068f, 0.086f, 0.132f, 0.92f);
            sBg.raycastTarget = false;

            var slotsRow = new GameObject("SkillSlotsRow", typeof(RectTransform));
            slotsRow.transform.SetParent(stripGo.transform, false);
            StretchFull(slotsRow.GetComponent<RectTransform>(), 5, 2, 5, 2);
            var hlg = slotsRow.AddComponent<HorizontalLayoutGroup>();
            hlg.spacing = 4f;
            hlg.childAlignment = TextAnchor.MiddleLeft;
            hlg.childControlWidth = false; hlg.childControlHeight = false;
            hlg.childForceExpandWidth = false; hlg.childForceExpandHeight = false;

            var skillSlots = new CornerSkillSlotRefs[4];
            for (int k = 0; k < 4; k++)
            {
                var slotGo = new GameObject($"SkillSlot_{k}", typeof(RectTransform));
                slotGo.transform.SetParent(slotsRow.transform, false);
                slotGo.GetComponent<RectTransform>().sizeDelta = new Vector2(20f, 20f);
                var frameImg = slotGo.AddComponent<Image>();
                frameImg.sprite = slotFrameSpr;
                frameImg.type = Image.Type.Sliced;
                frameImg.raycastTarget = false;

                var icGo = new GameObject("Icon", typeof(RectTransform));
                icGo.transform.SetParent(slotGo.transform, false);
                StretchFull(icGo.GetComponent<RectTransform>(), 2, 2, 2, 2);
                var icImg = icGo.AddComponent<Image>();
                icImg.preserveAspect = true;
                icImg.raycastTarget = false;

                var dimGo = new GameObject("Dim", typeof(RectTransform));
                dimGo.transform.SetParent(slotGo.transform, false);
                StretchFull(dimGo.GetComponent<RectTransform>(), 2, 2, 2, 2);
                var dimImg = dimGo.AddComponent<Image>();
                dimImg.color = new Color(0.05f, 0.06f, 0.10f, 0.65f);
                dimImg.raycastTarget = false;
                dimImg.enabled = false;

                var cdGo = CreateTextObject("CdText", slotGo.transform, uiFont, 9.5f, TextAlignmentOptions.Center, Color.white);
                var cdTmp = cdGo.GetComponent<TMP_Text>();
                cdTmp.raycastTarget = false;
                cdTmp.enabled = false;
                StretchFull(cdGo.GetComponent<RectTransform>(), 0, 0, 0, 0);

                slotGo.SetActive(false);
                skillSlots[k] = new CornerSkillSlotRefs
                {
                    SlotRoot = slotGo,
                    IconImage = icImg,
                    DimOverlay = dimImg,
                    CooldownText = cdTmp
                };
            }

            // Flexible spacer pushing active debuff mini-icons neatly to the right edge of the strip!
            var spacer = new GameObject("Spacer", typeof(RectTransform));
            spacer.transform.SetParent(slotsRow.transform, false);
            var spLe = spacer.AddComponent<LayoutElement>();
            spLe.flexibleWidth = 1f; spLe.preferredHeight = 16f;

            var debuffSlots = new Image[3];
            for (int d = 0; d < 3; d++)
            {
                var dbGo = new GameObject($"DebuffIcon_{d}", typeof(RectTransform));
                dbGo.transform.SetParent(slotsRow.transform, false);
                dbGo.GetComponent<RectTransform>().sizeDelta = new Vector2(16f, 16f);
                var dbImg = dbGo.AddComponent<Image>();
                dbImg.preserveAspect = true;
                dbImg.raycastTarget = false;
                dbGo.SetActive(false);
                debuffSlots[d] = dbImg;
            }

            var sTxtGo = CreateTextObject("SkillStripText", stripGo.transform, uiFont, 8.0f, TextAlignmentOptions.Center, parchment);
            var sTmp = sTxtGo.GetComponent<TMP_Text>();
            sTmp.enableAutoSizing = true;
            sTmp.fontSizeMin = 6.6f;
            sTmp.fontSizeMax = 8.0f;
            sTmp.overflowMode = TextOverflowModes.Ellipsis;
            sTmp.raycastTarget = false;
            StretchFull(sTxtGo.GetComponent<RectTransform>(), 4, 1, 4, 1);
            sTxtGo.SetActive(false);
            stripGo.SetActive(false);

            var view = go.AddComponent<CornerHUDView>();
            view.Wire(0, avtImg, avtBtn, nameGo.GetComponent<TMP_Text>(), hpFill, hpTxtGo.GetComponent<TMP_Text>(),
                      secFill, wIcon, wTxtGo.GetComponent<TMP_Text>(), currGo.GetComponent<TMP_Text>(),
                      bg, null, smoothBar, warnImg, stripGo, sTmp, skillSlots, debuffSlots);

            GameObject saved = PrefabUtility.SaveAsPrefabAsset(go, $"{PrefabRoot}/UI/CornerHUDCard.prefab");
            Object.DestroyImmediate(go);
            return saved.GetComponent<CornerHUDView>();
        }

        public static void BuildTopBar(Transform parent, TMP_FontAsset uiFont, TMP_FontAsset serifFont, FantasyThemeConfig theme, ChatWindowView chatWindow, SettingsPanelView settings, ResponsiveLayoutController layoutCtrl)
        {
            Sprite panelSpr = LoadRpgFrameSprite();
            Sprite btnSpr = LoadSprite($"{SpriteRoot}/UI/UI_FantasyBtn9Slice.png");
            Sprite chatIcon = LoadSprite($"{SpriteRoot}/UI/Icon_Chat.png");
            Sprite speedIcon = LoadSprite($"{SpriteRoot}/UI/Icon_Speed.png");
            Sprite gearIcon = LoadSprite($"{SpriteRoot}/UI/Icon_Gear.png");

            Color parchment = theme != null ? theme.ParchmentText : new Color(0.965f, 0.925f, 0.847f);
            Color goldHi = theme != null ? theme.GoldHighlight : new Color(0.969f, 0.843f, 0.455f);

            var bar = new GameObject("TopSectionBar", typeof(RectTransform));
            bar.transform.SetParent(parent, false);
            SetAnchoredRect(bar.GetComponent<RectTransform>(), 0f, 0.942f, 1f, 1f);
            var bg = bar.AddComponent<Image>();
            bg.sprite = panelSpr; bg.type = Image.Type.Sliced; bg.color = Color.white;

            var hlg = bar.AddComponent<HorizontalLayoutGroup>();
            hlg.padding = new RectOffset(10, 8, 5, 5);
            hlg.spacing = 6f;
            hlg.childAlignment = TextAnchor.MiddleLeft;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = false;

            var secGo = CreateTextObject("SectionPhaseText", bar.transform, serifFont ?? uiFont, 11.8f, TextAlignmentOptions.Left, parchment);
            secGo.GetComponent<TMP_Text>().overflowMode = TextOverflowModes.Ellipsis;
            secGo.AddComponent<LayoutElement>().flexibleWidth = 1f;

            var timerGo = CreateTextObject("TimerText", bar.transform, uiFont, 11.8f, TextAlignmentOptions.Center, goldHi);
            timerGo.AddComponent<LayoutElement>().preferredWidth = 48f;

            var chatBtn = CreateIconUiButton("ChatToggleBtn", bar.transform, btnSpr, chatIcon, uiFont, "Chat", 70f, goldHi, out TMP_Text chatLbl);
            var speedBtn = CreateIconUiButton("SpeedBtn", bar.transform, btnSpr, speedIcon, uiFont, "1x", 44f, parchment, out TMP_Text speedLbl);
            var skipBtn = CreateUiButton("SkipBtn", bar.transform, btnSpr, uiFont, "Qua", 38f, parchment, out _);
            var setBtn = CreateIconUiButton("SettingsBtn", bar.transform, btnSpr, gearIcon, uiFont, "Cài đặt", 72f, goldHi, out _);

            var view = bar.AddComponent<TopBarView>();
            view.Wire(secGo.GetComponent<TMP_Text>(), timerGo.GetComponent<TMP_Text>(), null,
                      chatBtn, chatLbl, chatWindow, speedBtn, speedLbl, skipBtn, setBtn, settings, layoutCtrl);
        }

        public static PhaseBannerToastView BuildPhaseBannerToast(Transform parent, TMP_FontAsset serifFont, FantasyThemeConfig theme)
        {
            Sprite panelSpr = LoadRpgFrameSprite();
            Color goldHi = theme != null ? theme.GoldHighlight : new Color(0.969f, 0.843f, 0.455f);

            var go = new GameObject("PhaseBannerToast", typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var rt = go.GetComponent<RectTransform>();
            SetAnchoredRect(rt, 0.335f, 0.866f, 0.665f, 0.924f);

            var cg = go.AddComponent<CanvasGroup>();
            cg.alpha = 0f; cg.blocksRaycasts = false; cg.interactable = false;

            var bg = go.AddComponent<Image>();
            bg.sprite = panelSpr; bg.type = Image.Type.Sliced;
            bg.color = theme != null ? theme.ActiveCardTint : new Color(1f, 0.93f, 0.68f, 1f);
            bg.raycastTarget = false;

            var txtGo = CreateTextObject("BannerText", go.transform, serifFont, 10.8f, TextAlignmentOptions.Center, goldHi);
            txtGo.GetComponent<TMP_Text>().overflowMode = TextOverflowModes.Ellipsis;
            StretchFull(txtGo.GetComponent<RectTransform>(), 8, 2, 8, 2);
            txtGo.GetComponent<TMP_Text>().raycastTarget = false;

            var view = go.AddComponent<PhaseBannerToastView>();
            view.Wire(cg, rt, txtGo.GetComponent<TMP_Text>());
            return view;
        }

        /// <summary>
        /// Centered NAM-PIXEL Tactical RPG Character Sheet Modal inside ModalOverlayLayer (560 x 368).
        /// Left column showcases the full-body 3.5-head hero on an isometric diamond tile + core vitals + 4 Skill Icons.
        /// Right column provides 3 scrollable tabs (Tổng quan · Nhận định & Thù · Quan hệ & Ký ức) that never overflow at 640x640.
        /// </summary>
        public static AIInspectorView BuildAIInspectorModal(Transform modalLayer, TMP_FontAsset uiFont, TMP_FontAsset serifFont, FantasyThemeConfig theme)
        {
            Sprite panelSpr = LoadRpgFrameSprite();
            Sprite btnSpr = LoadSprite($"{SpriteRoot}/UI/UI_FantasyBtn9Slice.png");
            Sprite slotFrameSpr = LoadSkillSlotFrameSprite();
            Sprite isoTileSpr = PixelsmithAssetPipeline.LoadSprite($"{PixelsmithAssetPipeline.UiDir}/UI_IsoTileDiamond.png");
            Color parchment = theme != null ? theme.ParchmentText : new Color(0.965f, 0.925f, 0.847f);
            Color goldHi = theme != null ? theme.GoldHighlight : new Color(0.969f, 0.843f, 0.455f);
            Color scrimCol = theme != null ? theme.ModalScrim : new Color(0.025f, 0.020f, 0.045f, 0.66f);

            var overlay = CreateCenteredModalOverlay("AIInspectorModal", modalLayer, scrimCol, out Button scrimBtn);
            var card = CreateCenteredModalCard("InspectorCard", overlay.transform, new Vector2(560f, 368f), panelSpr);

            var vlg = card.AddComponent<VerticalLayoutGroup>();
            vlg.padding = new RectOffset(12, 12, 10, 10);
            vlg.spacing = 8f;
            vlg.childControlWidth = true; vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true; vlg.childForceExpandHeight = false;

            // Header row
            var hdr = CreateHorizontalRow("Header", card.transform, 40f, 8f);
            var avtGo = new GameObject("Avatar", typeof(RectTransform));
            avtGo.transform.SetParent(hdr.transform, false);
            var avtLe = avtGo.AddComponent<LayoutElement>();
            avtLe.preferredWidth = 38f; avtLe.preferredHeight = 38f;
            var avtImg = avtGo.AddComponent<Image>(); avtImg.preserveAspect = true;

            var titleGo = CreateTextObject("Title", hdr.transform, serifFont ?? uiFont, 12.6f, TextAlignmentOptions.Left, goldHi);
            titleGo.GetComponent<TMP_Text>().overflowMode = TextOverflowModes.Ellipsis;
            titleGo.AddComponent<LayoutElement>().flexibleWidth = 1f;

            var closeBtn = CreateUiButton("CloseBtn", hdr.transform, btnSpr, uiFont, "X", 26f, goldHi, out _);

            // Body: Left NAM-PIXEL Hero Showcase (176px) + Right 3-Tab Scrollable Sheet
            var body = new GameObject("CharacterSheetBody", typeof(RectTransform));
            body.transform.SetParent(card.transform, false);
            body.AddComponent<LayoutElement>().flexibleHeight = 1f;
            var chlg = body.AddComponent<HorizontalLayoutGroup>();
            chlg.spacing = 9f;
            chlg.childControlWidth = true; chlg.childControlHeight = true;
            chlg.childForceExpandWidth = false; chlg.childForceExpandHeight = true;

            // --- Left Showcase Box ---
            var leftBox = CreateSubCard("HeroShowcaseCol", body.transform, new Color(0.10f, 0.085f, 0.165f, 0.94f));
            var leftLe = leftBox.AddComponent<LayoutElement>();
            leftLe.minWidth = 176f; leftLe.preferredWidth = 176f; leftLe.flexibleWidth = 0f;
            var lvlg = leftBox.AddComponent<VerticalLayoutGroup>();
            lvlg.padding = new RectOffset(8, 8, 6, 8);
            lvlg.spacing = 5f;
            lvlg.childControlWidth = true; lvlg.childControlHeight = true;
            lvlg.childForceExpandWidth = true; lvlg.childForceExpandHeight = false;

            // Isometric Hero Diorama Stage inside left column
            var stageGo = new GameObject("IsoHeroStage", typeof(RectTransform));
            stageGo.transform.SetParent(leftBox.transform, false);
            var stageLe = stageGo.AddComponent<LayoutElement>();
            stageLe.preferredHeight = 122f; stageLe.flexibleHeight = 0f;

            if (isoTileSpr != null)
            {
                var tileImg = UiBuilderKit.CreatePanel("IsoTilePedestal", stageGo.transform, Color.white, isoTileSpr, sliced: false);
                tileImg.preserveAspect = true; tileImg.raycastTarget = false;
                var trt = tileImg.rectTransform;
                trt.anchorMin = new Vector2(0.5f, 0f); trt.anchorMax = new Vector2(0.5f, 0f); trt.pivot = new Vector2(0.5f, 0f);
                trt.anchoredPosition = new Vector2(0f, 4f); trt.sizeDelta = new Vector2(114f, 56f);
            }

            var heroImgGo = new GameObject("HeroFullBody", typeof(RectTransform));
            heroImgGo.transform.SetParent(stageGo.transform, false);
            var hrt = heroImgGo.GetComponent<RectTransform>();
            hrt.anchorMin = new Vector2(0.5f, 0f); hrt.anchorMax = new Vector2(0.5f, 0f); hrt.pivot = new Vector2(0.5f, 0f);
            hrt.anchoredPosition = new Vector2(0f, 18f); hrt.sizeDelta = new Vector2(102f, 102f);
            var heroFullBodyImg = heroImgGo.AddComponent<Image>();
            heroFullBodyImg.preserveAspect = true; heroFullBodyImg.raycastTarget = false;

            // 4 Skill Icons Row right beneath pedestal
            var skillRow = CreateHorizontalRow("SkillIconsRow", leftBox.transform, 24f, 6f);
            skillRow.GetComponent<HorizontalLayoutGroup>().childAlignment = TextAnchor.MiddleCenter;
            var skillImgs = new Image[4];
            for (int s = 0; s < 4; s++)
            {
                var frameImg = UiBuilderKit.CreatePanel($"SkillSlot_{s}", skillRow.transform, Color.white, slotFrameSpr, sliced: slotFrameSpr != null);
                var sle = frameImg.gameObject.AddComponent<LayoutElement>();
                sle.preferredWidth = 24f; sle.preferredHeight = 24f;
                var iconRt = UiBuilderKit.CreateRect("Icon", frameImg.transform);
                UiBuilderKit.StretchFill(iconRt, 2f, 2f, 2f, 2f);
                var iconImg = iconRt.gameObject.AddComponent<Image>();
                iconImg.preserveAspect = true; iconImg.raycastTarget = false;
                skillImgs[s] = iconImg;
            }

            // Vitals summary text
            var leftTxt = UiBuilderKit.CreateText("VitalsText", leftBox.transform, uiFont, 9.4f, parchment, TextAlignmentOptions.TopLeft);
            leftTxt.textWrappingMode = TextWrappingModes.Normal;
            leftTxt.gameObject.AddComponent<LayoutElement>().flexibleHeight = 1f;

            // --- Right 3-Tab Scrollable Column ---
            var rightBox = CreateSubCard("TabbedDetailsCol", body.transform, new Color(0.10f, 0.085f, 0.165f, 0.94f));
            rightBox.AddComponent<LayoutElement>().flexibleWidth = 1f;
            var rvlg = rightBox.AddComponent<VerticalLayoutGroup>();
            rvlg.padding = new RectOffset(6, 6, 6, 6);
            rvlg.spacing = 6f;
            rvlg.childControlWidth = true; rvlg.childControlHeight = true;
            rvlg.childForceExpandWidth = true; rvlg.childForceExpandHeight = false;

            var tabBar = CreateHorizontalRow("TabBar", rightBox.transform, 24f, 4f);
            tabBar.GetComponent<HorizontalLayoutGroup>().childForceExpandWidth = true;
            string[] tabLabels = { "Tổng quan", "Nhận định & Thù", "Quan hệ & Ký ức" };
            var tabBtns = new Button[3];
            var tabImgs = new Image[3];
            for (int t = 0; t < 3; t++)
            {
                tabBtns[t] = UiBuilderKit.CreateTabButton($"Tab_{t}", tabBar.transform, uiFont, tabLabels[t], new Color(0.18f, 0.14f, 0.28f, 1f), goldHi, 9.2f, btnSpr);
                tabBtns[t].gameObject.AddComponent<LayoutElement>().flexibleWidth = 1f;
                tabImgs[t] = tabBtns[t].GetComponent<Image>();
            }

            var rightScroll = UiBuilderKit.CreateVerticalScrollArea("RightTabScroll", rightBox.transform, out RectTransform rightContent, padding: 6f, spacing: 4f);
            rightScroll.gameObject.AddComponent<LayoutElement>().flexibleHeight = 1f;
            var rightTxt = UiBuilderKit.CreateText("TabBodyText", rightContent, uiFont, 9.6f, parchment, TextAlignmentOptions.TopLeft);
            rightTxt.textWrappingMode = TextWrappingModes.Normal;

            var view = overlay.AddComponent<AIInspectorView>();
            view.Wire(avtImg, titleGo.GetComponent<TMP_Text>(), leftTxt, rightTxt, closeBtn, scrimBtn,
                heroFullBodyImg, skillImgs, tabBtns, tabImgs, rightScroll);

            PrefabUtility.SaveAsPrefabAsset(overlay, $"{PrefabRoot}/UI/AIInspectorModal.prefab");
            overlay.SetActive(false);
            return view;
        }

        /// <summary>
        /// Centered 4-tab Settings Modal inside ModalOverlayLayer (anchored dead-center 0.5, 0.5)
        /// with dedicated 'Não AI' tab, '?' contextual help popover, and Local/External API configuration.
        /// </summary>
        public static SettingsPanelView BuildSettingsModal(Transform modalLayer, TMP_FontAsset uiFont, TMP_FontAsset serifFont, FantasyThemeConfig theme, GameBootstrapper boot)
        {
            Sprite panelSpr = LoadRpgFrameSprite();
            Sprite btnSpr = LoadSprite($"{SpriteRoot}/UI/UI_FantasyBtn9Slice.png");
            Sprite gearIcon = LoadSprite($"{SpriteRoot}/UI/Icon_Gear.png");

            Color parchment = theme != null ? theme.ParchmentText : new Color(0.965f, 0.925f, 0.847f);
            Color goldHi = theme != null ? theme.GoldHighlight : new Color(0.969f, 0.843f, 0.455f);
            Color muted = theme != null ? theme.MutedParchment : new Color(0.725f, 0.663f, 0.549f);
            Color scrimCol = theme != null ? theme.ModalScrim : new Color(0.025f, 0.020f, 0.045f, 0.66f);

            var overlay = CreateCenteredModalOverlay("SettingsModal", modalLayer, scrimCol, out Button scrimBtn);

            // Dead-center card (564 x 452)
            var modal = CreateCenteredModalCard("SettingsCard", overlay.transform, new Vector2(564f, 452f), panelSpr);

            var vlg = modal.AddComponent<VerticalLayoutGroup>();
            vlg.padding = new RectOffset(13, 13, 10, 10);
            vlg.spacing = 7f;
            vlg.childControlWidth = true; vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true; vlg.childForceExpandHeight = false;

            // Header Title Row
            var headerRow = new GameObject("HeaderRow", typeof(RectTransform));
            headerRow.transform.SetParent(modal.transform, false);
            var headerLe = headerRow.AddComponent<LayoutElement>();
            headerLe.minHeight = 22f; headerLe.preferredHeight = 22f; headerLe.flexibleHeight = 0f;
            var hhlg = headerRow.AddComponent<HorizontalLayoutGroup>();
            hhlg.spacing = 6f; hhlg.childAlignment = TextAnchor.MiddleLeft;
            hhlg.childControlWidth = true; hhlg.childControlHeight = true;
            hhlg.childForceExpandWidth = false; hhlg.childForceExpandHeight = false;

            var gearGo = new GameObject("GearIcon", typeof(RectTransform));
            gearGo.transform.SetParent(headerRow.transform, false);
            var gearLe = gearGo.AddComponent<LayoutElement>();
            gearLe.preferredWidth = 16f; gearLe.preferredHeight = 16f;
            var gearImg = gearGo.AddComponent<Image>(); gearImg.sprite = gearIcon; gearImg.preserveAspect = true;

            var titleGo = CreateTextObject("Title", headerRow.transform, serifFont ?? uiFont, 13.5f, TextAlignmentOptions.Left, goldHi);
            titleGo.GetComponent<TMP_Text>().text = "<b>CÀI ĐẶT</b>";
            titleGo.AddComponent<LayoutElement>().flexibleWidth = 1f;

            // 4-Tab Strip
            var tabRow = new GameObject("SettingsTabBar", typeof(RectTransform));
            tabRow.transform.SetParent(modal.transform, false);
            var tabRowLe = tabRow.AddComponent<LayoutElement>();
            tabRowLe.minHeight = 24f; tabRowLe.preferredHeight = 24f; tabRowLe.flexibleHeight = 0f;
            var thlg = tabRow.AddComponent<HorizontalLayoutGroup>();
            thlg.spacing = 6f;
            thlg.childControlWidth = true; thlg.childControlHeight = true;
            thlg.childForceExpandWidth = true; thlg.childForceExpandHeight = false;

            var tabWinBtn = CreateUiButton("TabBtn_Window", tabRow.transform, btnSpr, uiFont, "Cửa sổ", 100f, parchment, out _);
            var tabAiBtn = CreateUiButton("TabBtn_Ai", tabRow.transform, btnSpr, uiFont, "Não AI", 100f, parchment, out _);
            var tabGfxBtn = CreateUiButton("TabBtn_Graphics", tabRow.transform, btnSpr, uiFont, "Đồ họa", 100f, parchment, out _);
            var tabSaveBtn = CreateUiButton("TabBtn_SaveAudio", tabRow.transform, btnSpr, uiFont, "Lưu & Âm", 100f, parchment, out _);

            // Tab Pages Body
            var body = new GameObject("TabPagesRoot", typeof(RectTransform));
            body.transform.SetParent(modal.transform, false);
            var bodyLe = body.AddComponent<LayoutElement>();
            bodyLe.minHeight = 320f; bodyLe.flexibleHeight = 1f;
            body.AddComponent<Image>().color = new Color(0.110f, 0.092f, 0.172f, 0.96f);

            // --- TAB 0: CỬA SỔ ---
            var pageWin = CreateTabPage("Page_Window", body.transform, spacing: 8f);
            var winDd = CreateDropdownRow("Kích thước cửa sổ:", pageWin.transform, uiFont, btnSpr, parchment, 240f);
            var ancDd = CreateDropdownRow("Vị trí neo màn hình:", pageWin.transform, uiFont, btnSpr, parchment, 240f);
            var topToggle = CreateToggleRow("Ghim cửa sổ luôn nổi trên cùng", pageWin.transform, uiFont, parchment, goldHi);
            var borderToggle = CreateToggleRow("Chế độ không viền", pageWin.transform, uiFont, parchment, goldHi);
            var dragToggle = CreateToggleRow("Cho phép kéo di chuyển cửa sổ (giữ kéo vùng trống)", pageWin.transform, uiFont, parchment, goldHi);

            var popupRow = CreateHorizontalRow("PopupChatRow", pageWin.transform, 24f, 10f);
            var popoutChatBtn = CreateUiButton("OpenPopupChatBtn", popupRow.transform, btnSpr, uiFont, "Bật / Tắt Chat bên trái", 172f, goldHi, out _);
            var hintGo = CreateTextObject("WindowHint", popupRow.transform, uiFont, 9.0f, TextAlignmentOptions.Left, muted);
            hintGo.GetComponent<TMP_Text>().text = "Khung chat gắn bên trái scene, kéo viền phải để chỉnh rộng.";
            hintGo.AddComponent<LayoutElement>().flexibleWidth = 1f;

            // --- TAB 1: NÃO AI (OFFLINE / MODEL TRÊN MÁY / KEY API + NÚT ?) ---
            var pageAi = CreateTabPage("Page_AiMind", body.transform, spacing: 6f);

            var chatDd = CreateDropdownRowWithHelp("Chế độ AI:", pageAi.transform, uiFont, btnSpr, parchment, goldHi, 256f, out Button aiModeHelpBtn);

            // Dynamic Subpanel Slot (only 1 active at a time)
            var aiSlot = new GameObject("AiConfigSlot", typeof(RectTransform));
            aiSlot.transform.SetParent(pageAi.transform, false);
            var aiSlotLe = aiSlot.AddComponent<LayoutElement>();
            aiSlotLe.flexibleHeight = 1f; aiSlotLe.minHeight = 205f;

            // 1A. Offline Info Box
            var offlineBox = CreateSubCard("OfflineInfoBox", aiSlot.transform, new Color(0.085f, 0.072f, 0.135f, 0.92f));
            StretchFull(offlineBox.GetComponent<RectTransform>(), 0, 0, 0, 0);
            var offTxt = CreateTextObject("OfflineDesc", offlineBox.transform, uiFont, 10.2f, TextAlignmentOptions.TopLeft, parchment);
            offTxt.GetComponent<TMP_Text>().textWrappingMode = TextWrappingModes.Normal;
            offTxt.GetComponent<TMP_Text>().text =
                "<color=#F7D774><b>Chế độ Nội bộ (Offline — Tích hợp sẵn)</b></color>\n\n" +
                "• Chạy trực tiếp 100% trong game — 0% VRAM, không gọi mạng hay cổng ngoài.\n" +
                "• 4 AI tự tích lũy ký ức sự kiện, học thói quen đối thủ, tự vấn nội tâm và chọn nói hoặc im lặng.\n" +
                "• Khi muốn đổi sang <b>Model trên máy</b> hoặc <b>Key API ngoài</b>, chỉ cần chọn ở mục trên — toàn bộ ký ức và diễn biến được giữ nguyên.";
            StretchFull(offTxt.GetComponent<RectTransform>(), 12, 10, 12, 12);

            // 1B. Local Model Config Box
            var localBox = CreateSubCard("LocalConfigBox", aiSlot.transform, new Color(0.085f, 0.072f, 0.135f, 0.92f));
            StretchFull(localBox.GetComponent<RectTransform>(), 0, 0, 0, 0);
            var locVlg = localBox.AddComponent<VerticalLayoutGroup>();
            locVlg.padding = new RectOffset(10, 10, 8, 8); locVlg.spacing = 6f;
            locVlg.childControlWidth = true; locVlg.childControlHeight = true; locVlg.childForceExpandHeight = false;

            var locHdr = CreateSectionHeaderWithHelp("Cấu hình Model trên máy", localBox.transform, uiFont, btnSpr, goldHi, out Button localHelpBtn);
            var localProtoDd = CreateDropdownRow("Chuẩn kết nối:", localBox.transform, uiFont, btnSpr, parchment, 260f);
            var localUrlIn = CreateInputRow("Địa chỉ URL:", localBox.transform, uiFont, parchment, "http://localhost:11434/api/generate");
            var localModelIn = CreateInputRow("Tên Model:", localBox.transform, uiFont, parchment, "qwen2.5:3b");
            var locSliders = CreateHorizontalRow("LocalSliders", localBox.transform, 22f, 12f);
            var localTimeoutSl = CreateCompactLabeledSlider("Chờ tối đa:", locSliders.transform, uiFont, parchment, goldHi, 3f, 20f, 8f, true, out TMP_Text localTimeoutLbl);
            var localTempSl = CreateCompactLabeledSlider("Sáng tạo:", locSliders.transform, uiFont, parchment, goldHi, 0.2f, 1.2f, 0.85f, false, out TMP_Text localTempLbl);

            // 1C. External API Key Config Box
            var extBox = CreateSubCard("ExternalConfigBox", aiSlot.transform, new Color(0.085f, 0.072f, 0.135f, 0.92f));
            StretchFull(extBox.GetComponent<RectTransform>(), 0, 0, 0, 0);
            var extVlg = extBox.AddComponent<VerticalLayoutGroup>();
            extVlg.padding = new RectOffset(10, 10, 7, 7); extVlg.spacing = 5f;
            extVlg.childControlWidth = true; extVlg.childControlHeight = true; extVlg.childForceExpandHeight = false;

            CreateSectionHeaderWithHelp("Cấu hình Key API ngoài", extBox.transform, uiFont, btnSpr, goldHi, out Button extHelpBtn);
            var extPresetDd = CreateDropdownRow("Nhà cung cấp:", extBox.transform, uiFont, btnSpr, parchment, 260f);
            var extUrlIn = CreateInputRow("Endpoint URL:", extBox.transform, uiFont, parchment, "https://...");
            var extModelIn = CreateInputRow("Tên Model:", extBox.transform, uiFont, parchment, "gemini-flash-lite-latest");
            var extKeyIn = CreateSecretInputRow("Khóa API:", extBox.transform, uiFont, btnSpr, parchment, goldHi, out Button toggleKeyBtn, out TMP_Text toggleKeyLbl);

            var extSliders1 = CreateHorizontalRow("ExtSliders1", extBox.transform, 20f, 12f);
            var extIntervalSl = CreateCompactLabeledSlider("Giãn cách:", extSliders1.transform, uiFont, parchment, goldHi, 3f, 20f, 6f, true, out TMP_Text extIntervalLbl);
            var extTimeoutSl = CreateCompactLabeledSlider("Chờ tối đa:", extSliders1.transform, uiFont, parchment, goldHi, 3f, 20f, 10f, true, out TMP_Text extTimeoutLbl);

            var extSliders2 = CreateHorizontalRow("ExtSliders2", extBox.transform, 20f, 12f);
            var extTempSl = CreateCompactLabeledSlider("Sáng tạo:", extSliders2.transform, uiFont, parchment, goldHi, 0.2f, 1.2f, 0.85f, false, out TMP_Text extTempLbl);
            var extSpacer = new GameObject("Spacer", typeof(RectTransform));
            extSpacer.transform.SetParent(extSliders2.transform, false);
            extSpacer.AddComponent<LayoutElement>().flexibleWidth = 1f;

            localBox.SetActive(false);
            extBox.SetActive(false);

            // AI Footer Controls inside Tab 1
            var fallbackToggle = CreateToggleRow("Tự lùi về Offline nếu AI ngoài lỗi hoặc quá giờ", pageAi.transform, uiFont, parchment, goldHi);

            var testRow = CreateHorizontalRow("TestConnRow", pageAi.transform, 24f, 8f);
            var testConnBtn = CreateUiButton("TestConnBtn", testRow.transform, btnSpr, uiFont, "Kiểm tra kết nối", 118f, goldHi, out _);
            var connStatusGo = CreateTextObject("ConnStatus", testRow.transform, uiFont, 9.6f, TextAlignmentOptions.Left, muted);
            connStatusGo.GetComponent<TMP_Text>().overflowMode = TextOverflowModes.Ellipsis;
            connStatusGo.AddComponent<LayoutElement>().flexibleWidth = 1f;

            // --- TAB 2: ĐỒ HỌA ---
            var pageGfx = CreateTabPage("Page_Graphics", body.transform, spacing: 8f);
            var hwGo = CreateTextObject("HardwareInfo", pageGfx.transform, uiFont, 9.8f, TextAlignmentOptions.Left, goldHi);
            hwGo.AddComponent<LayoutElement>().preferredHeight = 18f;
            var gpuDd = CreateDropdownRow("Mức đồ họa:", pageGfx.transform, uiFont, btnSpr, parchment, 240f);
            var powerToggle = CreateToggleRow("Tiết kiệm tài nguyên khi thu nhỏ / treo nền", pageGfx.transform, uiFont, parchment, goldHi);
            var gpuAiToggle = CreateToggleRow("Hỗ trợ tính toán chiến thuật bằng GPU", pageGfx.transform, uiFont, parchment, goldHi);
            var shortenToggle = CreateToggleRow("Rút ngắn GĐ2 còn 5s khi cả 4 AI chốt trang bị", pageGfx.transform, uiFont, parchment, goldHi);
            var specToggle = CreateToggleRow("Cho phép xem bản gốc tin đã thu hồi / xóa", pageGfx.transform, uiFont, parchment, goldHi);

            // --- TAB 3: LƯU & ÂM ---
            var pageSave = CreateTabPage("Page_SaveAudio", body.transform, spacing: 6f);
            var masterSl = CreateSliderRow("Âm lượng tổng:", pageSave.transform, uiFont, parchment, goldHi);
            var bgmSl = CreateSliderRow("Nhạc nền:", pageSave.transform, uiFont, parchment, goldHi);
            var sfxSl = CreateSliderRow("Hiệu ứng:", pageSave.transform, uiFont, parchment, goldHi);

            var storageDd = CreateDropdownRowWithHelp("Nơi lưu:", pageSave.transform, uiFont, btnSpr, parchment, goldHi, 256f, out Button storageHelpBtn);

            var customStorageRow = CreateHorizontalRow("CustomStorageRow", pageSave.transform, 22f, 6f);
            var csLbl = CreateTextObject("Label", customStorageRow.transform, uiFont, 9.6f, TextAlignmentOptions.Left, parchment);
            csLbl.GetComponent<TMP_Text>().text = "Đường dẫn:";
            csLbl.AddComponent<LayoutElement>().preferredWidth = 76f;
            var customStorageInput = CreateInputFieldControl(customStorageRow.transform, uiFont, parchment, @"vd: E:\AIArenaData", flexibleWidth: 1f);
            customStorageRow.SetActive(false);

            var saveChatToggle = CreateToggleRow("Lưu lịch sử trò chuyện & nội tâm vào Nhật ký trọn đời", pageSave.transform, uiFont, parchment, goldHi);

            var chronicleStatsGo = CreateTextObject("ChronicleStats", pageSave.transform, uiFont, 9.5f, TextAlignmentOptions.Left, new Color(0.84f, 0.79f, 0.94f));
            chronicleStatsGo.AddComponent<LayoutElement>().preferredHeight = 16f;

            var saveInfoGo = CreateTextObject("SaveInfo", pageSave.transform, uiFont, 9.2f, TextAlignmentOptions.Left, goldHi);
            saveInfoGo.GetComponent<TMP_Text>().overflowMode = TextOverflowModes.Ellipsis;
            saveInfoGo.AddComponent<LayoutElement>().preferredHeight = 16f;

            var saveActions = CreateHorizontalRow("SaveActionsRow", pageSave.transform, 24f, 6f);
            var openSaveBtn = CreateUiButton("OpenSaveBtn", saveActions.transform, btnSpr, uiFont, "Mở thư mục", 92f, parchment, out _);
            var migrateBtn = CreateUiButton("MigrateStorageBtn", saveActions.transform, btnSpr, uiFont, "Chuyển dữ liệu", 104f, goldHi, out _);
            var backupBtn = CreateUiButton("BackupBtn", saveActions.transform, btnSpr, uiFont, "Sao lưu", 72f, goldHi, out _);
            var resetBtn = CreateUiButton("ResetAiBtn", saveActions.transform, btnSpr, uiFont, "Đặt lại ký ức", 96f, new Color(1f, 0.55f, 0.55f), out _);
            migrateBtn.gameObject.SetActive(false);

            pageAi.SetActive(false);
            pageGfx.SetActive(false);
            pageSave.SetActive(false);

            // Always-visible Modal Footer
            var footer = new GameObject("Footer", typeof(RectTransform));
            footer.transform.SetParent(modal.transform, false);
            var footerLe = footer.AddComponent<LayoutElement>();
            footerLe.minHeight = 26f; footerLe.preferredHeight = 26f; footerLe.flexibleHeight = 0f;
            var fhlg = footer.AddComponent<HorizontalLayoutGroup>();
            fhlg.spacing = 8f; fhlg.childAlignment = TextAnchor.MiddleRight;
            fhlg.childControlWidth = true; fhlg.childControlHeight = true;
            fhlg.childForceExpandWidth = false; fhlg.childForceExpandHeight = false;

            var activeSummaryGo = CreateTextObject("ActiveSummaryText", footer.transform, uiFont, 8.6f, TextAlignmentOptions.Left, muted);
            activeSummaryGo.GetComponent<TMP_Text>().overflowMode = TextOverflowModes.Ellipsis;
            var asLe = activeSummaryGo.AddComponent<LayoutElement>();
            asLe.flexibleWidth = 1f; asLe.preferredHeight = 20f;

            var quitBtn = CreateUiButton("QuitGameBtn", footer.transform, btnSpr, uiFont, "Thoát game", 78f, new Color(1.00f, 0.48f, 0.48f), out _);
            var closeBtn = CreateUiButton("CloseBtn", footer.transform, btnSpr, uiFont, "Đóng", 56f, parchment, out _);
            var applyBtn = CreateUiButton("ApplyBtn", footer.transform, btnSpr, uiFont, "Áp dụng & Lưu", 108f, goldHi, out _);

            // Centered '?' Help Popover (child of overlay so it renders cleanly above SettingsCard)
            var helpPopover = BuildHelpPopover(overlay.transform, uiFont, serifFont, panelSpr, btnSpr, parchment, goldHi);

            var view = overlay.AddComponent<SettingsPanelView>();
            view.WireNavigation(
                boot,
                new[] { tabWinBtn, tabAiBtn, tabGfxBtn, tabSaveBtn },
                new[] { tabWinBtn.GetComponent<Image>(), tabAiBtn.GetComponent<Image>(), tabGfxBtn.GetComponent<Image>(), tabSaveBtn.GetComponent<Image>() },
                new[] { pageWin, pageAi, pageGfx, pageSave },
                applyBtn, closeBtn, scrimBtn, helpPopover, activeSummaryGo.GetComponent<TMP_Text>(), quitBtn);
            view.WireWindowTab(winDd, ancDd, topToggle, borderToggle, dragToggle, popoutChatBtn);
            view.WireAiTab(
                chatDd, aiModeHelpBtn,
                offlineBox, localBox, extBox,
                localHelpBtn, localProtoDd, localUrlIn, localModelIn,
                localTimeoutSl, localTimeoutLbl, localTempSl, localTempLbl,
                extHelpBtn, extPresetDd, extUrlIn, extModelIn,
                extKeyIn, toggleKeyBtn, toggleKeyLbl,
                extIntervalSl, extIntervalLbl, extTimeoutSl, extTimeoutLbl, extTempSl, extTempLbl,
                fallbackToggle, testConnBtn, connStatusGo.GetComponent<TMP_Text>());
            view.WireGraphicsTab(hwGo.GetComponent<TMP_Text>(), gpuDd, powerToggle, gpuAiToggle, shortenToggle, specToggle);
            view.WireSaveAudioTab(
                masterSl, bgmSl, sfxSl, saveInfoGo.GetComponent<TMP_Text>(), openSaveBtn, backupBtn, resetBtn,
                storageDd, storageHelpBtn, customStorageRow, customStorageInput, migrateBtn, saveChatToggle, chronicleStatsGo.GetComponent<TMP_Text>());

            PrefabUtility.SaveAsPrefabAsset(overlay, $"{PrefabRoot}/UI/SettingsModal.prefab");
            overlay.SetActive(false);
            return view;
        }

        private static SettingsHelpPopoverView BuildHelpPopover(
            Transform parent, TMP_FontAsset uiFont, TMP_FontAsset serifFont,
            Sprite panelSpr, Sprite btnSpr, Color parchment, Color goldHi)
        {
            var popOverlay = CreateCenteredModalOverlay("HelpPopoverOverlay", parent, new Color(0.015f, 0.012f, 0.030f, 0.65f), out Button backdropBtn);
            var card = CreateCenteredModalCard("HelpCard", popOverlay.transform, new Vector2(456f, 290f), panelSpr);

            var vlg = card.AddComponent<VerticalLayoutGroup>();
            vlg.padding = new RectOffset(14, 14, 12, 10);
            vlg.spacing = 8f;
            vlg.childControlWidth = true; vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true; vlg.childForceExpandHeight = false;

            var titleGo = CreateTextObject("HelpTitle", card.transform, serifFont ?? uiFont, 12.8f, TextAlignmentOptions.Left, goldHi);
            titleGo.AddComponent<LayoutElement>().preferredHeight = 22f;

            var bodyGo = CreateTextObject("HelpBody", card.transform, uiFont, 10.0f, TextAlignmentOptions.TopLeft, parchment);
            bodyGo.GetComponent<TMP_Text>().textWrappingMode = TextWrappingModes.Normal;
            var bodyLe = bodyGo.AddComponent<LayoutElement>();
            bodyLe.flexibleHeight = 1f;

            var ftr = CreateHorizontalRow("HelpFooter", card.transform, 24f, 6f);
            ftr.GetComponent<HorizontalLayoutGroup>().childAlignment = TextAnchor.MiddleRight;
            var okBtn = CreateUiButton("CloseHelpBtn", ftr.transform, btnSpr, uiFont, "Đã hiểu", 80f, goldHi, out _);

            var view = popOverlay.AddComponent<SettingsHelpPopoverView>();
            view.Wire(titleGo.GetComponent<TMP_Text>(), bodyGo.GetComponent<TMP_Text>(), okBtn, backdropBtn);
            popOverlay.SetActive(false);
            return view;
        }

        public static VictoryBannerView BuildVictoryBanner(Transform parent, TMP_FontAsset uiFont, TMP_FontAsset serifFont, FantasyThemeConfig theme)
        {
            Sprite panelSpr = LoadRpgFrameSprite();
            Sprite crownSpr = LoadSprite($"{SpriteRoot}/UI/Icon_Crown.png");
            Color parchment = theme != null ? theme.ParchmentText : new Color(0.965f, 0.925f, 0.847f);
            Color goldHi = theme != null ? theme.GoldHighlight : new Color(0.969f, 0.843f, 0.455f);

            var container = new GameObject("SectionVictoryBanner", typeof(RectTransform));
            container.transform.SetParent(parent, false);
            StretchFull(container.GetComponent<RectTransform>(), 0, 0, 0, 0);

            var panel = new GameObject("PanelRoot", typeof(RectTransform));
            panel.transform.SetParent(container.transform, false);
            var prt = panel.GetComponent<RectTransform>();
            prt.anchorMin = new Vector2(0.5f, 0.5f); prt.anchorMax = new Vector2(0.5f, 0.5f); prt.pivot = new Vector2(0.5f, 0.5f);
            prt.anchoredPosition = Vector2.zero; prt.sizeDelta = new Vector2(440f, 180f);

            var bg = panel.AddComponent<Image>();
            bg.sprite = panelSpr; bg.type = Image.Type.Sliced;
            bg.color = theme != null ? theme.ActiveCardTint : new Color(1f, 0.93f, 0.68f, 1f);

            var avtGo = new GameObject("ChampAvatar", typeof(RectTransform));
            avtGo.transform.SetParent(panel.transform, false);
            var avtRt = avtGo.GetComponent<RectTransform>();
            avtRt.anchorMin = new Vector2(0f, 0.5f); avtRt.anchorMax = new Vector2(0f, 0.5f); avtRt.pivot = new Vector2(0f, 0.5f);
            avtRt.anchoredPosition = new Vector2(14f, 0f); avtRt.sizeDelta = new Vector2(56f, 56f);
            var avtImg = avtGo.AddComponent<Image>();

            var crownGo = new GameObject("CrownIcon", typeof(RectTransform));
            crownGo.transform.SetParent(panel.transform, false);
            var crownRt = crownGo.GetComponent<RectTransform>();
            crownRt.anchorMin = new Vector2(0f, 1f); crownRt.anchorMax = new Vector2(0f, 1f); crownRt.pivot = new Vector2(0f, 1f);
            crownRt.anchoredPosition = new Vector2(80f, -14f); crownRt.sizeDelta = new Vector2(18f, 18f);
            var crownImg = crownGo.AddComponent<Image>(); crownImg.sprite = crownSpr; crownImg.preserveAspect = true;

            var titleGo = CreateTextObject("Title", panel.transform, serifFont ?? uiFont, 13f, TextAlignmentOptions.Left, goldHi);
            SetAnchoredRect(titleGo.GetComponent<RectTransform>(), 0.24f, 0.58f, 0.96f, 0.90f);

            var statsGo = CreateTextObject("Stats", panel.transform, uiFont, 10.2f, TextAlignmentOptions.TopLeft, parchment);
            statsGo.GetComponent<TMP_Text>().textWrappingMode = TextWrappingModes.Normal;
            SetAnchoredRect(statsGo.GetComponent<RectTransform>(), 0.20f, 0.10f, 0.96f, 0.54f);

            var view = container.AddComponent<VictoryBannerView>();
            view.Wire(panel, avtImg, titleGo.GetComponent<TMP_Text>(), statsGo.GetComponent<TMP_Text>());
            panel.SetActive(false);

            PrefabUtility.SaveAsPrefabAsset(container, $"{PrefabRoot}/UI/SectionVictoryBanner.prefab");
            return view;
        }

        // ---- Shared Dark Fantasy UI Factory Helpers ----
        public static Sprite LoadSprite(string path) => AssetDatabase.LoadAssetAtPath<Sprite>(path);

        private static GameObject CreateCenteredModalOverlay(string name, Transform parent, Color scrimColor, out Button scrimBtn)
        {
            var overlay = new GameObject(name, typeof(RectTransform));
            overlay.transform.SetParent(parent, false);
            StretchFull(overlay.GetComponent<RectTransform>(), 0, 0, 0, 0);

            var scrimGo = new GameObject("ModalScrim", typeof(RectTransform));
            scrimGo.transform.SetParent(overlay.transform, false);
            StretchFull(scrimGo.GetComponent<RectTransform>(), 0, 0, 0, 0);
            var scrimImg = scrimGo.AddComponent<Image>();
            scrimImg.color = scrimColor;
            scrimBtn = scrimGo.AddComponent<Button>();
            scrimBtn.targetGraphic = scrimImg;
            scrimBtn.transition = Selectable.Transition.None;
            return overlay;
        }

        private static GameObject CreateCenteredModalCard(string name, Transform parent, Vector2 size, Sprite panelSpr)
        {
            var card = new GameObject(name, typeof(RectTransform));
            card.transform.SetParent(parent, false);
            var rt = card.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0.5f, 0.5f);
            rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = Vector2.zero;
            rt.sizeDelta = size;

            var frame = card.AddComponent<Image>();
            frame.sprite = panelSpr; frame.type = Image.Type.Sliced; frame.color = Color.white;

            var solid = new GameObject("SolidBackdrop", typeof(RectTransform));
            solid.transform.SetParent(card.transform, false);
            StretchFull(solid.GetComponent<RectTransform>(), 3, 3, 3, 3);
            solid.AddComponent<LayoutElement>().ignoreLayout = true;
            var sImg = solid.AddComponent<Image>();
            sImg.color = new Color(0.068f, 0.055f, 0.112f, 0.985f);
            sImg.raycastTarget = false;
            return card;
        }

        private static GameObject CreateSubCard(string name, Transform parent, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            go.AddComponent<Image>().color = color;
            return go;
        }

        private static GameObject CreateHorizontalRow(string name, Transform parent, float height, float spacing)
        {
            var row = new GameObject(name, typeof(RectTransform));
            row.transform.SetParent(parent, false);
            var le = row.AddComponent<LayoutElement>();
            le.minHeight = height; le.preferredHeight = height; le.flexibleHeight = 0f;
            var hlg = row.AddComponent<HorizontalLayoutGroup>();
            hlg.spacing = spacing; hlg.childAlignment = TextAnchor.MiddleLeft;
            hlg.childControlWidth = true; hlg.childControlHeight = true;
            hlg.childForceExpandWidth = false; hlg.childForceExpandHeight = false;
            return row;
        }

        private static GameObject CreateSectionHeaderWithHelp(string title, Transform parent, TMP_FontAsset font, Sprite btnSpr, Color goldHi, out Button helpBtn)
        {
            var row = CreateHorizontalRow($"Hdr_{title}", parent, 20f, 6f);
            var lbl = CreateTextObject("Title", row.transform, font, 10.2f, TextAlignmentOptions.Left, goldHi);
            lbl.GetComponent<TMP_Text>().text = $"<b>{title}</b>";
            lbl.AddComponent<LayoutElement>().preferredWidth = 175f;
            helpBtn = CreateHelpButton("HelpBtn", row.transform, btnSpr, font, goldHi);
            return row;
        }

        private static Button CreateHelpButton(string name, Transform parent, Sprite btnSpr, TMP_FontAsset font, Color goldHi)
        {
            var btn = CreateUiButton(name, parent, btnSpr, font, "?", 20f, goldHi, out TMP_Text lbl);
            var le = btn.GetComponent<LayoutElement>();
            le.minWidth = 20f; le.preferredWidth = 20f; le.preferredHeight = 19f;
            lbl.fontSize = 10.2f;
            lbl.fontStyle = FontStyles.Bold;
            return btn;
        }

        private static GameObject CreateTabPage(string name, Transform parent, float spacing)
        {
            var page = new GameObject(name, typeof(RectTransform));
            page.transform.SetParent(parent, false);
            StretchFull(page.GetComponent<RectTransform>(), 0, 0, 0, 0);
            var vlg = page.AddComponent<VerticalLayoutGroup>();
            vlg.padding = new RectOffset(10, 10, 8, 8);
            vlg.spacing = spacing;
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.childForceExpandHeight = false;
            return page;
        }

        public static GameObject CreateTextObject(string name, Transform parent, TMP_FontAsset font, float size, TextAlignmentOptions align, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var tmp = go.AddComponent<TextMeshProUGUI>();
            tmp.font = font;
            tmp.fontSize = size;
            tmp.alignment = align;
            tmp.color = color;
            tmp.textWrappingMode = TextWrappingModes.NoWrap;
            return go;
        }

        public static Button CreateUiButton(string name, Transform parent, Sprite sprite, TMP_FontAsset font, string text, float width, Color textColor, out TMP_Text label)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var le = go.AddComponent<LayoutElement>();
            le.preferredWidth = width;
            le.preferredHeight = 21f;

            var img = go.AddComponent<Image>();
            img.sprite = sprite; img.type = Image.Type.Sliced; img.color = Color.white;
            var btn = go.AddComponent<Button>();
            btn.targetGraphic = img;
            go.AddComponent<FantasyButtonFeedback>();

            var lblGo = CreateTextObject("Text", go.transform, font, 10f, TextAlignmentOptions.Center, textColor);
            StretchFull(lblGo.GetComponent<RectTransform>(), 3, 1, 3, 1);
            label = lblGo.GetComponent<TMP_Text>();
            label.text = text;
            return btn;
        }

        public static Button CreateIconUiButton(string name, Transform parent, Sprite btnSprite, Sprite iconSprite, TMP_FontAsset font, string text, float width, Color textColor, out TMP_Text label)
        {
            var btn = CreateUiButton(name, parent, btnSprite, font, text, width, textColor, out label);
            if (iconSprite != null)
            {
                var iconGo = new GameObject("Icon", typeof(RectTransform));
                iconGo.transform.SetParent(btn.transform, false);
                var irt = iconGo.GetComponent<RectTransform>();
                irt.anchorMin = new Vector2(0f, 0.5f); irt.anchorMax = new Vector2(0f, 0.5f); irt.pivot = new Vector2(0f, 0.5f);
                irt.anchoredPosition = new Vector2(4f, 0f); irt.sizeDelta = new Vector2(12f, 12f);
                var img = iconGo.AddComponent<Image>();
                img.sprite = iconSprite; img.preserveAspect = true; img.raycastTarget = false;

                var lrt = label.GetComponent<RectTransform>();
                lrt.offsetMin = new Vector2(18f, 1f);
                lrt.offsetMax = new Vector2(-3f, -1f);
            }
            return btn;
        }

        public static GameObject CreateSmoothHpBar(
            string name, Transform parent, Sprite whiteBar, Sprite frameSprite,
            Color bgColor, Color fillColor, Color ghostColor,
            out Image fillImg, out SmoothBarView smoothView)
        {
            var bgGo = new GameObject(name, typeof(RectTransform));
            bgGo.transform.SetParent(parent, false);
            var bgImg = bgGo.AddComponent<Image>();
            bgImg.sprite = whiteBar; bgImg.color = bgColor;

            var ghostGo = new GameObject("GhostFill", typeof(RectTransform));
            ghostGo.transform.SetParent(bgGo.transform, false);
            StretchFull(ghostGo.GetComponent<RectTransform>(), 1, 1, 1, 1);
            var ghostImg = ghostGo.AddComponent<Image>();
            ghostImg.sprite = whiteBar; ghostImg.type = Image.Type.Filled; ghostImg.fillMethod = Image.FillMethod.Horizontal;
            ghostImg.color = ghostColor; ghostImg.raycastTarget = false;

            var fillGo = new GameObject("Fill", typeof(RectTransform));
            fillGo.transform.SetParent(bgGo.transform, false);
            StretchFull(fillGo.GetComponent<RectTransform>(), 1, 1, 1, 1);
            fillImg = fillGo.AddComponent<Image>();
            fillImg.sprite = whiteBar; fillImg.type = Image.Type.Filled; fillImg.fillMethod = Image.FillMethod.Horizontal;
            fillImg.color = fillColor; fillImg.raycastTarget = false;

            if (frameSprite != null)
            {
                var frameGo = new GameObject("BarFrame", typeof(RectTransform));
                frameGo.transform.SetParent(bgGo.transform, false);
                StretchFull(frameGo.GetComponent<RectTransform>(), 0, 0, 0, 0);
                var frameImg = frameGo.AddComponent<Image>();
                frameImg.sprite = frameSprite; frameImg.type = Image.Type.Sliced; frameImg.color = Color.white; frameImg.raycastTarget = false;
            }

            smoothView = bgGo.AddComponent<SmoothBarView>();
            smoothView.Wire(fillImg, ghostImg);
            return bgGo;
        }

        public static GameObject CreateBar(string name, Transform parent, Sprite whiteBar, Color bgColor, Color fillColor, out Image fillImg)
        {
            var bgGo = new GameObject(name, typeof(RectTransform));
            bgGo.transform.SetParent(parent, false);
            var bgImg = bgGo.AddComponent<Image>();
            bgImg.sprite = whiteBar; bgImg.color = bgColor;

            var fillGo = new GameObject("Fill", typeof(RectTransform));
            fillGo.transform.SetParent(bgGo.transform, false);
            StretchFull(fillGo.GetComponent<RectTransform>(), 1, 1, 1, 1);
            fillImg = fillGo.AddComponent<Image>();
            fillImg.sprite = whiteBar; fillImg.type = Image.Type.Filled; fillImg.fillMethod = Image.FillMethod.Horizontal;
            fillImg.color = fillColor;
            return bgGo;
        }

        private static TMP_Dropdown CreateDropdownRowWithHelp(
            string labelText, Transform parent, TMP_FontAsset font, Sprite btnSpr,
            Color textColor, Color goldHi, float dropdownWidth, out Button helpBtn)
        {
            var row = CreateHorizontalRow($"Row_{labelText}", parent, 23f, 6f);
            var lbl = CreateTextObject("Label", row.transform, font, 10.2f, TextAlignmentOptions.Left, textColor);
            lbl.GetComponent<TMP_Text>().text = labelText;
            var lblLe = lbl.AddComponent<LayoutElement>();
            lblLe.preferredWidth = 64f; lblLe.preferredHeight = 20f;

            helpBtn = CreateHelpButton("HelpBtn", row.transform, btnSpr, font, goldHi);

            var spacer = new GameObject("Spacer", typeof(RectTransform));
            spacer.transform.SetParent(row.transform, false);
            spacer.AddComponent<LayoutElement>().flexibleWidth = 1f;

            return CreateDropdownControl(row.transform, font, btnSpr, textColor, dropdownWidth);
        }

        public static TMP_Dropdown CreateDropdownRow(string labelText, Transform parent, TMP_FontAsset font, Sprite btnSpr, Color textColor, float dropdownWidth = 230f)
        {
            var row = CreateHorizontalRow($"Row_{labelText}", parent, 22f, 8f);
            var lbl = CreateTextObject("Label", row.transform, font, 10.0f, TextAlignmentOptions.Left, textColor);
            lbl.GetComponent<TMP_Text>().text = labelText;
            var lblLe = lbl.AddComponent<LayoutElement>();
            lblLe.flexibleWidth = 1f; lblLe.preferredHeight = 20f;

            return CreateDropdownControl(row.transform, font, btnSpr, textColor, dropdownWidth);
        }

        private static TMP_Dropdown CreateDropdownControl(Transform parent, TMP_FontAsset font, Sprite btnSpr, Color textColor, float width)
        {
            var ddGo = new GameObject("Dropdown", typeof(RectTransform));
            ddGo.transform.SetParent(parent, false);
            var ddLe = ddGo.AddComponent<LayoutElement>();
            ddLe.preferredWidth = width; ddLe.preferredHeight = 20f; ddLe.minHeight = 20f;
            var ddBg = ddGo.AddComponent<Image>();
            ddBg.sprite = btnSpr; ddBg.type = Image.Type.Sliced; ddBg.color = Color.white;

            var capGo = CreateTextObject("Label", ddGo.transform, font, 9.6f, TextAlignmentOptions.Left, textColor);
            capGo.GetComponent<TMP_Text>().overflowMode = TextOverflowModes.Ellipsis;
            StretchFull(capGo.GetComponent<RectTransform>(), 6, 2, 16, 2);

            var tmpl = new GameObject("Template", typeof(RectTransform));
            tmpl.transform.SetParent(ddGo.transform, false);
            var tRt = tmpl.GetComponent<RectTransform>();
            tRt.anchorMin = new Vector2(0f, 0f); tRt.anchorMax = new Vector2(1f, 0f); tRt.pivot = new Vector2(0.5f, 1f);
            tRt.sizeDelta = new Vector2(0f, 114f);
            tmpl.AddComponent<Image>().color = new Color(0.08f, 0.067f, 0.13f, 0.99f);
            var sr = tmpl.AddComponent<ScrollRect>(); sr.horizontal = false;

            var vp = new GameObject("Viewport", typeof(RectTransform));
            vp.transform.SetParent(tmpl.transform, false);
            StretchFull(vp.GetComponent<RectTransform>(), 0, 0, 0, 0);
            vp.AddComponent<Image>().color = new Color(0f, 0f, 0f, 0.01f);
            vp.AddComponent<Mask>().showMaskGraphic = false;
            sr.viewport = vp.GetComponent<RectTransform>();

            var content = new GameObject("Content", typeof(RectTransform));
            content.transform.SetParent(vp.transform, false);
            var cRt = content.GetComponent<RectTransform>();
            cRt.anchorMin = new Vector2(0f, 1f); cRt.anchorMax = new Vector2(1f, 1f); cRt.pivot = new Vector2(0.5f, 1f);
            cRt.sizeDelta = new Vector2(0f, 22f);
            sr.content = cRt;

            var item = new GameObject("Item", typeof(RectTransform));
            item.transform.SetParent(content.transform, false);
            var iRt = item.GetComponent<RectTransform>();
            iRt.anchorMin = new Vector2(0f, 0.5f); iRt.anchorMax = new Vector2(1f, 0.5f); iRt.sizeDelta = new Vector2(0f, 20f);
            var itemTog = item.AddComponent<Toggle>();
            var itemBg = item.AddComponent<Image>(); itemBg.color = new Color(0.20f, 0.16f, 0.30f, 1f);
            itemTog.targetGraphic = itemBg;

            var itemLbl = CreateTextObject("Item Label", item.transform, font, 9.6f, TextAlignmentOptions.Left, textColor);
            StretchFull(itemLbl.GetComponent<RectTransform>(), 6, 1, 6, 1);

            tmpl.SetActive(false);

            var dd = ddGo.AddComponent<TMP_Dropdown>();
            dd.targetGraphic = ddBg;
            dd.captionText = capGo.GetComponent<TMP_Text>();
            dd.itemText = itemLbl.GetComponent<TMP_Text>();
            dd.template = tRt;
            return dd;
        }

        private static TMP_InputField CreateInputRow(string labelText, Transform parent, TMP_FontAsset font, Color textColor, string placeholder)
        {
            var row = CreateHorizontalRow($"In_{labelText}", parent, 22f, 8f);
            var lbl = CreateTextObject("Label", row.transform, font, 9.8f, TextAlignmentOptions.Left, textColor);
            lbl.GetComponent<TMP_Text>().text = labelText;
            var lLe = lbl.AddComponent<LayoutElement>();
            lLe.preferredWidth = 96f; lLe.preferredHeight = 20f;

            return CreateInputFieldControl(row.transform, font, textColor, placeholder, flexibleWidth: 1f);
        }

        private static TMP_InputField CreateSecretInputRow(
            string labelText, Transform parent, TMP_FontAsset font, Sprite btnSpr,
            Color textColor, Color goldHi, out Button toggleBtn, out TMP_Text toggleLbl)
        {
            var row = CreateHorizontalRow($"Secret_{labelText}", parent, 22f, 6f);
            var lbl = CreateTextObject("Label", row.transform, font, 9.8f, TextAlignmentOptions.Left, textColor);
            lbl.GetComponent<TMP_Text>().text = labelText;
            var lLe = lbl.AddComponent<LayoutElement>();
            lLe.preferredWidth = 96f; lLe.preferredHeight = 20f;

            var field = CreateInputFieldControl(row.transform, font, textColor, "Dán khóa API của bạn…", flexibleWidth: 1f);
            field.contentType = TMP_InputField.ContentType.Password;
            toggleBtn = CreateUiButton("ToggleKeyBtn", row.transform, btnSpr, font, "Hiện", 44f, goldHi, out toggleLbl);
            return field;
        }

        private static TMP_InputField CreateInputFieldControl(Transform parent, TMP_FontAsset font, Color textColor, string placeholder, float flexibleWidth)
        {
            var go = new GameObject("InputField", typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var le = go.AddComponent<LayoutElement>();
            le.flexibleWidth = flexibleWidth; le.preferredHeight = 20f; le.minHeight = 20f;
            var bg = go.AddComponent<Image>();
            bg.color = new Color(0.055f, 0.045f, 0.095f, 1f);

            var textArea = new GameObject("TextArea", typeof(RectTransform));
            textArea.transform.SetParent(go.transform, false);
            StretchFull(textArea.GetComponent<RectTransform>(), 6, 2, 6, 2);
            textArea.AddComponent<RectMask2D>();

            var phGo = CreateTextObject("Placeholder", textArea.transform, font, 9.4f, TextAlignmentOptions.Left, new Color(0.55f, 0.50f, 0.45f, 0.85f));
            phGo.GetComponent<TMP_Text>().text = placeholder;
            StretchFull(phGo.GetComponent<RectTransform>(), 0, 0, 0, 0);

            var txtGo = CreateTextObject("Text", textArea.transform, font, 9.5f, TextAlignmentOptions.Left, textColor);
            StretchFull(txtGo.GetComponent<RectTransform>(), 0, 0, 0, 0);

            var input = go.AddComponent<TMP_InputField>();
            input.targetGraphic = bg;
            input.textViewport = textArea.GetComponent<RectTransform>();
            input.textComponent = txtGo.GetComponent<TMP_Text>();
            input.placeholder = phGo.GetComponent<TMP_Text>();
            input.caretColor = new Color(0.97f, 0.84f, 0.45f, 1f);
            return input;
        }

        private static Slider CreateCompactLabeledSlider(
            string labelText, Transform parent, TMP_FontAsset font, Color textColor, Color fillColor,
            float min, float max, float val, bool wholeNumbers, out TMP_Text valueLabel)
        {
            var holder = new GameObject($"CompactSlider_{labelText}", typeof(RectTransform));
            holder.transform.SetParent(parent, false);
            holder.AddComponent<LayoutElement>().flexibleWidth = 1f;
            var hlg = holder.AddComponent<HorizontalLayoutGroup>();
            hlg.spacing = 4f; hlg.childAlignment = TextAnchor.MiddleLeft;
            hlg.childControlWidth = true; hlg.childControlHeight = true; hlg.childForceExpandHeight = false;

            var lbl = CreateTextObject("Lbl", holder.transform, font, 9.2f, TextAlignmentOptions.Left, textColor);
            lbl.GetComponent<TMP_Text>().text = labelText;
            lbl.AddComponent<LayoutElement>().preferredWidth = 54f;

            var slGo = new GameObject("Slider", typeof(RectTransform));
            slGo.transform.SetParent(holder.transform, false);
            var slLe = slGo.AddComponent<LayoutElement>();
            slLe.flexibleWidth = 1f; slLe.preferredHeight = 12f; slLe.minHeight = 12f;
            slGo.AddComponent<Image>().color = new Color(0.055f, 0.045f, 0.095f, 1f);

            var fillArea = new GameObject("FillArea", typeof(RectTransform));
            fillArea.transform.SetParent(slGo.transform, false);
            StretchFull(fillArea.GetComponent<RectTransform>(), 2, 2, 2, 2);

            var fill = new GameObject("Fill", typeof(RectTransform));
            fill.transform.SetParent(fillArea.transform, false);
            StretchFull(fill.GetComponent<RectTransform>(), 0, 0, 0, 0);
            fill.AddComponent<Image>().color = fillColor;

            var sl = slGo.AddComponent<Slider>();
            sl.fillRect = fill.GetComponent<RectTransform>();
            sl.minValue = min; sl.maxValue = max; sl.wholeNumbers = wholeNumbers; sl.value = val;

            var valGo = CreateTextObject("Val", holder.transform, font, 9.2f, TextAlignmentOptions.Right, fillColor);
            valGo.AddComponent<LayoutElement>().preferredWidth = 28f;
            valueLabel = valGo.GetComponent<TMP_Text>();
            valueLabel.text = wholeNumbers ? $"{val:0}s" : $"{val:0.00}";
            return sl;
        }

        public static Toggle CreateToggleRow(string labelText, Transform parent, TMP_FontAsset font, Color textColor, Color checkColor)
        {
            var row = CreateHorizontalRow($"Toggle_{labelText}", parent, 19f, 8f);

            var box = new GameObject("Box", typeof(RectTransform));
            box.transform.SetParent(row.transform, false);
            var boxLe = box.AddComponent<LayoutElement>();
            boxLe.preferredWidth = 14f; boxLe.preferredHeight = 14f;
            var bg = box.AddComponent<Image>(); bg.color = new Color(0.22f, 0.17f, 0.34f, 1f);

            var check = new GameObject("Check", typeof(RectTransform));
            check.transform.SetParent(box.transform, false);
            StretchFull(check.GetComponent<RectTransform>(), 3, 3, 3, 3);
            var chkImg = check.AddComponent<Image>(); chkImg.color = checkColor;

            var lbl = CreateTextObject("Label", row.transform, font, 10.0f, TextAlignmentOptions.Left, textColor);
            lbl.GetComponent<TMP_Text>().text = labelText;
            var lblLe = lbl.AddComponent<LayoutElement>();
            lblLe.flexibleWidth = 1f; lblLe.preferredHeight = 18f;

            var tog = row.AddComponent<Toggle>();
            tog.targetGraphic = bg; tog.graphic = chkImg;
            return tog;
        }

        public static Slider CreateSliderRow(string labelText, Transform parent, TMP_FontAsset font, Color textColor, Color fillColor)
        {
            var row = CreateHorizontalRow($"Slider_{labelText}", parent, 20f, 8f);
            var lbl = CreateTextObject("Label", row.transform, font, 10.0f, TextAlignmentOptions.Left, textColor);
            lbl.GetComponent<TMP_Text>().text = labelText;
            var sLblLe = lbl.AddComponent<LayoutElement>();
            sLblLe.preferredWidth = 128f; sLblLe.preferredHeight = 18f;

            var slGo = new GameObject("Slider", typeof(RectTransform));
            slGo.transform.SetParent(row.transform, false);
            var slLe = slGo.AddComponent<LayoutElement>();
            slLe.flexibleWidth = 1f; slLe.preferredHeight = 14f; slLe.minHeight = 14f;
            slGo.AddComponent<Image>().color = new Color(0.08f, 0.067f, 0.13f, 1f);

            var fillArea = new GameObject("FillArea", typeof(RectTransform));
            fillArea.transform.SetParent(slGo.transform, false);
            StretchFull(fillArea.GetComponent<RectTransform>(), 2, 3, 2, 3);

            var fill = new GameObject("Fill", typeof(RectTransform));
            fill.transform.SetParent(fillArea.transform, false);
            StretchFull(fill.GetComponent<RectTransform>(), 0, 0, 0, 0);
            fill.AddComponent<Image>().color = fillColor;

            var sl = slGo.AddComponent<Slider>();
            sl.fillRect = fill.GetComponent<RectTransform>();
            sl.minValue = 0f; sl.maxValue = 1f; sl.value = 0.7f;
            return sl;
        }

        public static void StretchFull(RectTransform rt, float l, float b, float r, float t)
        {
            rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(l, b); rt.offsetMax = new Vector2(-r, -t);
        }

        public static void SetAnchoredRect(RectTransform rt, float minX, float minY, float maxX, float maxY)
        {
            rt.anchorMin = new Vector2(minX, minY); rt.anchorMax = new Vector2(maxX, maxY);
            rt.offsetMin = Vector2.zero; rt.offsetMax = Vector2.zero;
        }
    }
}

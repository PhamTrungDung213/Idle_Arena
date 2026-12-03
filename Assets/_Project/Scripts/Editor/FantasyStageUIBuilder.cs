using AIArena.Data;
using AIArena.UI;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace AIArena.Editor
{
    /// <summary>
    /// Builds the 4 dedicated Dark Fantasy Phase Stage Views (symmetrically centered inside ArenaViewportRegion)
    /// and the Floating Draggable/Resizable Chat Window with Spectator 'Nội tâm' AI filter bar.
    /// Uses paired Vietnamese RPG fonts (Palatino Serif for titles + Segoe UI for crisp body/stats).
    /// </summary>
    public static class FantasyStageUIBuilder
    {
        private const string PrefabRoot = UrpAndVfxPrefabBuilder.PrefabRoot;
        private const string SpriteRoot = UrpAndVfxPrefabBuilder.SpriteRoot;

        public static Phase1DraftStageView BuildPhase1DraftStage(Transform parent, TMP_FontAsset uiFont, TMP_FontAsset serifFont, FantasyThemeConfig theme)
        {
            Sprite panelSpr = FantasyUIPrefabBuilder.LoadRpgFrameSprite();
            Sprite warnSpr = FantasyUIPrefabBuilder.LoadSprite($"{SpriteRoot}/UI/Icon_Warning.png");
            Color parchment = theme != null ? theme.ParchmentText : new Color(0.965f, 0.925f, 0.847f);
            Color goldHi = theme != null ? theme.GoldHighlight : new Color(0.969f, 0.843f, 0.455f);
            Color muted = theme != null ? theme.MutedParchment : new Color(0.725f, 0.663f, 0.549f);

            // Perfectly symmetric vertical margins (14.5% top & bottom) -> dead-center between all 4 Corner HUD cards!
            var root = CreateStageRoot("Stage_Phase1Draft", parent, 0.045f, 0.145f, 0.955f, 0.855f, panelSpr);
            var vlg = root.AddComponent<VerticalLayoutGroup>();
            vlg.padding = new RectOffset(12, 12, 10, 10);
            vlg.spacing = 8f;
            vlg.childControlWidth = true; vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true; vlg.childForceExpandHeight = false;

            // Cozy Dungeon-Meshi Parchment Scroll Ribbon header!
            var hdrBanner = new GameObject("HeaderRibbon", typeof(RectTransform));
            hdrBanner.transform.SetParent(root.transform, false);
            var hLe = hdrBanner.AddComponent<LayoutElement>();
            hLe.preferredHeight = 26f; hLe.flexibleHeight = 0f;
            var hbImg = hdrBanner.AddComponent<Image>();
            hbImg.sprite = FantasyUIPrefabBuilder.LoadScrollRibbonSprite();
            hbImg.type = Image.Type.Sliced;
            hbImg.color = Color.white;
            Color inkCol = theme != null ? theme.InkOnParchment : new Color(0.059f, 0.071f, 0.114f, 1f);
            var headerGo = FantasyUIPrefabBuilder.CreateTextObject("HeaderText", hdrBanner.transform, serifFont ?? uiFont, 12.6f, TextAlignmentOptions.Center, inkCol);
            FantasyUIPrefabBuilder.StretchFull(headerGo.GetComponent<RectTransform>(), 14, 2, 14, 2);

            var gridGo = new GameObject("ClassCardsGrid", typeof(RectTransform));
            gridGo.transform.SetParent(root.transform, false);
            var gridLe = gridGo.AddComponent<LayoutElement>();
            gridLe.flexibleHeight = 1f; gridLe.minHeight = 260f;

            var grid = gridGo.AddComponent<GridLayoutGroup>();
            grid.cellSize = new Vector2(270f, 152f);
            grid.spacing = new Vector2(10f, 10f);
            grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            grid.constraintCount = 2;
            grid.childAlignment = TextAnchor.MiddleCenter;

            var specs = new (HeroClassType cls, string role)[]
            {
                (HeroClassType.Warrior, "Phá Giáp · Hút máu · Cuồng Loạn dưới 50% HP"),
                (HeroClassType.Mage,    "Lửa/Nước/Sét kích Phản Ứng · Hồi máu · 1–2 chiêu/lượt"),
                (HeroClassType.Archer,  "Chí mạng cao · Tên Đánh Dấu (+18% ST) · Đa Tiễn / Bắn Tỉa"),
                (HeroClassType.Paladin, "Giáp dày · Đập Khiên giảm ATK · Khiên 3 vòng phản đòn")
            };

            Sprite isoTileSpr = PixelsmithAssetPipeline.LoadSprite($"{PixelsmithAssetPipeline.UiDir}/UI_IsoTileDiamond.png");
            var cardRefs = new DraftClassCardRefs[4];
            for (int i = 0; i < 4; i++)
            {
                var card = new GameObject($"DraftCard_{specs[i].cls}", typeof(RectTransform));
                card.transform.SetParent(gridGo.transform, false);
                var frame = card.AddComponent<Image>();
                frame.sprite = panelSpr; frame.type = Image.Type.Sliced; frame.color = Color.white;

                if (isoTileSpr != null)
                {
                    var tileGo = new GameObject("IsoPedestal", typeof(RectTransform));
                    tileGo.transform.SetParent(card.transform, false);
                    var tileRt = tileGo.GetComponent<RectTransform>();
                    tileRt.anchorMin = new Vector2(0f, 1f); tileRt.anchorMax = new Vector2(0f, 1f); tileRt.pivot = new Vector2(0f, 1f);
                    tileRt.anchoredPosition = new Vector2(6f, -44f); tileRt.sizeDelta = new Vector2(62f, 30f);
                    var tileImg = tileGo.AddComponent<Image>();
                    tileImg.sprite = isoTileSpr; tileImg.preserveAspect = true; tileImg.raycastTarget = false;
                }

                var heroGo = new GameObject("HeroSprite", typeof(RectTransform));
                heroGo.transform.SetParent(card.transform, false);
                var hRt = heroGo.GetComponent<RectTransform>();
                hRt.anchorMin = new Vector2(0f, 1f); hRt.anchorMax = new Vector2(0f, 1f); hRt.pivot = new Vector2(0f, 1f);
                hRt.anchoredPosition = new Vector2(8f, -6f); hRt.sizeDelta = new Vector2(58f, 58f);
                var heroImg = heroGo.AddComponent<Image>(); heroImg.preserveAspect = true;

                var warnGo = new GameObject("WarningIcon", typeof(RectTransform));
                warnGo.transform.SetParent(card.transform, false);
                var wRt = warnGo.GetComponent<RectTransform>();
                wRt.anchorMin = new Vector2(1f, 1f); wRt.anchorMax = new Vector2(1f, 1f); wRt.pivot = new Vector2(1f, 1f);
                wRt.anchoredPosition = new Vector2(-8f, -8f); wRt.sizeDelta = new Vector2(16f, 16f);
                var warnImg = warnGo.AddComponent<Image>();
                warnImg.sprite = warnSpr; warnImg.preserveAspect = true; warnImg.enabled = false;

                var titleGo = FantasyUIPrefabBuilder.CreateTextObject("ClassTitle", card.transform, serifFont ?? uiFont, 12.8f, TextAlignmentOptions.Left, goldHi);
                var tRt = titleGo.GetComponent<RectTransform>();
                tRt.anchorMin = new Vector2(0f, 1f); tRt.anchorMax = new Vector2(1f, 1f);
                tRt.offsetMin = new Vector2(72f, -30f); tRt.offsetMax = new Vector2(-28f, -10f);

                var roleGo = FantasyUIPrefabBuilder.CreateTextObject("RoleText", card.transform, uiFont, 8.6f, TextAlignmentOptions.TopLeft, muted);
                roleGo.GetComponent<TMP_Text>().text = specs[i].role;
                roleGo.GetComponent<TMP_Text>().textWrappingMode = TextWrappingModes.Normal;
                var rRt = roleGo.GetComponent<RectTransform>();
                rRt.anchorMin = new Vector2(0f, 1f); rRt.anchorMax = new Vector2(1f, 1f);
                rRt.offsetMin = new Vector2(72f, -66f); rRt.offsetMax = new Vector2(-10f, -30f);

                // Row of 4 real 20x20 RPG Skill Preview Icons right inside each Class Draft card!
                var skillRowGo = new GameObject("SkillPreviewRow", typeof(RectTransform));
                skillRowGo.transform.SetParent(card.transform, false);
                var skRt = skillRowGo.GetComponent<RectTransform>();
                skRt.anchorMin = new Vector2(0f, 1f); skRt.anchorMax = new Vector2(1f, 1f);
                skRt.offsetMin = new Vector2(72f, -90f); skRt.offsetMax = new Vector2(-10f, -68f);
                var skHlg = skillRowGo.AddComponent<HorizontalLayoutGroup>();
                skHlg.spacing = 4f; skHlg.childAlignment = TextAnchor.MiddleLeft;
                skHlg.childControlWidth = false; skHlg.childControlHeight = false;
                skHlg.childForceExpandWidth = false; skHlg.childForceExpandHeight = false;

                Sprite slotFrameSpr = FantasyUIPrefabBuilder.LoadSkillSlotFrameSprite();
                var skillPreviewImgs = new Image[4];
                for (int sk = 0; sk < 4; sk++)
                {
                    var sFrameGo = new GameObject($"SkillPreview_{sk}", typeof(RectTransform));
                    sFrameGo.transform.SetParent(skillRowGo.transform, false);
                    sFrameGo.GetComponent<RectTransform>().sizeDelta = new Vector2(20f, 20f);
                    var sfImg = sFrameGo.AddComponent<Image>();
                    sfImg.sprite = slotFrameSpr; sfImg.type = Image.Type.Sliced; sfImg.raycastTarget = false;

                    var sIcGo = new GameObject("Icon", typeof(RectTransform));
                    sIcGo.transform.SetParent(sFrameGo.transform, false);
                    FantasyUIPrefabBuilder.StretchFull(sIcGo.GetComponent<RectTransform>(), 2, 2, 2, 2);
                    var sIcImg = sIcGo.AddComponent<Image>();
                    sIcImg.preserveAspect = true; sIcImg.raycastTarget = false;
                    skillPreviewImgs[sk] = sIcImg;
                }

                var tokensGo = new GameObject("ClaimantTokens", typeof(RectTransform));
                tokensGo.transform.SetParent(card.transform, false);
                var tkRt = tokensGo.GetComponent<RectTransform>();
                tkRt.anchorMin = new Vector2(0f, 0f); tkRt.anchorMax = new Vector2(1f, 0f);
                tkRt.offsetMin = new Vector2(10f, 24f); tkRt.offsetMax = new Vector2(-10f, 58f);
                var tkHlg = tokensGo.AddComponent<HorizontalLayoutGroup>();
                tkHlg.spacing = 6f; tkHlg.childAlignment = TextAnchor.MiddleLeft;
                tkHlg.childControlWidth = false; tkHlg.childControlHeight = false;
                tkHlg.childForceExpandWidth = false; tkHlg.childForceExpandHeight = false;

                var avatarImgs = new Image[4];
                for (int a = 0; a < 4; a++)
                {
                    var av = new GameObject($"Token_{a}", typeof(RectTransform));
                    av.transform.SetParent(tokensGo.transform, false);
                    av.GetComponent<RectTransform>().sizeDelta = new Vector2(32f, 32f);
                    var avImg = av.AddComponent<Image>(); avImg.preserveAspect = true;
                    av.SetActive(false);
                    avatarImgs[a] = avImg;
                }

                var statusGo = FantasyUIPrefabBuilder.CreateTextObject("StatusText", card.transform, uiFont, 10.0f, TextAlignmentOptions.Left, parchment);
                statusGo.GetComponent<TMP_Text>().overflowMode = TextOverflowModes.Ellipsis;
                var sRt = statusGo.GetComponent<RectTransform>();
                sRt.anchorMin = new Vector2(0f, 0f); sRt.anchorMax = new Vector2(1f, 0f);
                sRt.offsetMin = new Vector2(10f, 6f); sRt.offsetMax = new Vector2(-10f, 23f);

                cardRefs[i] = new DraftClassCardRefs
                {
                    ClassType = specs[i].cls,
                    FrameImage = frame,
                    HeroIcon = heroImg,
                    WarningIcon = warnImg,
                    TitleText = titleGo.GetComponent<TMP_Text>(),
                    RoleText = roleGo.GetComponent<TMP_Text>(),
                    StatusText = statusGo.GetComponent<TMP_Text>(),
                    ClaimantAvatars = avatarImgs,
                    SkillPreviewIcons = skillPreviewImgs
                };
            }

            var tickerBg = new GameObject("LiveTicker", typeof(RectTransform));
            tickerBg.transform.SetParent(root.transform, false);
            var tkLe = tickerBg.AddComponent<LayoutElement>();
            tkLe.preferredHeight = 26f; tkLe.flexibleHeight = 0f;
            tickerBg.AddComponent<Image>().color = new Color(0.08f, 0.065f, 0.135f, 0.94f);
            var tickerTxt = FantasyUIPrefabBuilder.CreateTextObject("TickerText", tickerBg.transform, uiFont, 10.0f, TextAlignmentOptions.Left, parchment);
            tickerTxt.GetComponent<TMP_Text>().overflowMode = TextOverflowModes.Ellipsis;
            tickerTxt.GetComponent<TMP_Text>().text = "<color=#B9A98C><i>Bốn kẻ dự thi đang cân nhắc vị trí của mình…</i></color>";
            FantasyUIPrefabBuilder.StretchFull(tickerTxt.GetComponent<RectTransform>(), 8, 2, 8, 2);

            var view = root.AddComponent<Phase1DraftStageView>();
            view.Wire(headerGo.GetComponent<TMP_Text>(), tickerTxt.GetComponent<TMP_Text>(), cardRefs);
            root.SetActive(false);
            return view;
        }

        public static Phase2MarketStageView BuildPhase2MarketStage(Transform parent, TMP_FontAsset uiFont, TMP_FontAsset serifFont, FantasyThemeConfig theme)
        {
            Sprite panelSpr = FantasyUIPrefabBuilder.LoadRpgFrameSprite();
            Sprite btnSpr = FantasyUIPrefabBuilder.LoadSprite($"{SpriteRoot}/UI/UI_FantasyBtn9Slice.png");
            Sprite chestSpr = FantasyUIPrefabBuilder.LoadSprite($"{SpriteRoot}/UI/Icon_Chest.png");
            Sprite whiteBar = FantasyUIPrefabBuilder.LoadSprite($"{SpriteRoot}/UI/UI_WhiteBar.png");
            Sprite barFrameSpr = FantasyUIPrefabBuilder.LoadSprite($"{SpriteRoot}/UI/UI_BarFrame9Slice.png");
            Color parchment = theme != null ? theme.ParchmentText : new Color(0.965f, 0.925f, 0.847f);
            Color goldHi = theme != null ? theme.GoldHighlight : new Color(0.969f, 0.843f, 0.455f);
            Color muted = theme != null ? theme.MutedParchment : new Color(0.725f, 0.663f, 0.549f);
            Color trackBg = new Color(0.105f, 0.085f, 0.175f, 1f);

            var root = CreateStageRoot("Stage_Phase2Market", parent, 0.036f, 0.148f, 0.964f, 0.852f, panelSpr);
            var vlg = root.AddComponent<VerticalLayoutGroup>();
            vlg.padding = new RectOffset(10, 10, 8, 8);
            vlg.spacing = 5f;
            vlg.childControlWidth = true; vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true; vlg.childForceExpandHeight = false;

            var topRow = new GameObject("TopStepRow", typeof(RectTransform));
            topRow.transform.SetParent(root.transform, false);
            var trLe = topRow.AddComponent<LayoutElement>();
            trLe.preferredHeight = 22f; trLe.flexibleHeight = 0f;
            var trHlg = topRow.AddComponent<HorizontalLayoutGroup>();
            trHlg.spacing = 6f; trHlg.childAlignment = TextAnchor.MiddleLeft;
            trHlg.childControlWidth = true; trHlg.childControlHeight = true;
            trHlg.childForceExpandWidth = false; trHlg.childForceExpandHeight = false;

            var chestGo = new GameObject("ChestIcon", typeof(RectTransform));
            chestGo.transform.SetParent(topRow.transform, false);
            var chLe = chestGo.AddComponent<LayoutElement>();
            chLe.preferredWidth = 16f; chLe.preferredHeight = 16f;
            var chImg = chestGo.AddComponent<Image>(); chImg.sprite = chestSpr; chImg.preserveAspect = true;

            var stepTxt = FantasyUIPrefabBuilder.CreateTextObject("StepText", topRow.transform, serifFont ?? uiFont, 11.0f, TextAlignmentOptions.Left, parchment);
            var stepLe = stepTxt.AddComponent<LayoutElement>();
            stepLe.flexibleWidth = 1f; stepLe.preferredHeight = 20f;

            var toggleShopBtn = FantasyUIPrefabBuilder.CreateUiButton("ToggleShopBtn", topRow.transform, btnSpr, uiFont, "Cửa hàng", 78f, goldHi, out TMP_Text toggleShopLbl);
            toggleShopLbl.fontSize = 9.4f;
            var tsbLe = toggleShopBtn.GetComponent<LayoutElement>();
            if (tsbLe != null) tsbLe.preferredHeight = 20f;

            var pityBarGo = FantasyUIPrefabBuilder.CreateBar("PityGauge", root.transform, whiteBar, trackBg, new Color(0.831f, 0.608f, 0.208f, 1f), out Image pityFill);
            var pbLe = pityBarGo.AddComponent<LayoutElement>();
            pbLe.preferredHeight = 17f; pbLe.flexibleHeight = 0f;
            if (barFrameSpr != null)
            {
                var pFrameGo = new GameObject("GaugeFrame", typeof(RectTransform));
                pFrameGo.transform.SetParent(pityBarGo.transform, false);
                FantasyUIPrefabBuilder.StretchFull(pFrameGo.GetComponent<RectTransform>(), 0, 0, 0, 0);
                var pfImg = pFrameGo.AddComponent<Image>();
                pfImg.sprite = barFrameSpr; pfImg.type = Image.Type.Sliced; pfImg.color = Color.white; pfImg.raycastTarget = false;
            }
            var pityLbl = FantasyUIPrefabBuilder.CreateTextObject("PityLabel", pityBarGo.transform, uiFont, 9.0f, TextAlignmentOptions.Center, parchment);
            FantasyUIPrefabBuilder.StretchFull(pityLbl.GetComponent<RectTransform>(), 4, 0, 4, 0);

            // Shared middle container switching cleanly between MarketStallsGrid (2x2 overview) and ShopShowcasePanel (5+4 shop)
            var bodyRegion = new GameObject("MarketBodyRegion", typeof(RectTransform));
            bodyRegion.transform.SetParent(root.transform, false);
            var bodyLe = bodyRegion.AddComponent<LayoutElement>();
            bodyLe.flexibleHeight = 1f; bodyLe.minHeight = 262f;

            var gridGo = new GameObject("MarketStallsGrid", typeof(RectTransform));
            gridGo.transform.SetParent(bodyRegion.transform, false);
            FantasyUIPrefabBuilder.StretchFull(gridGo.GetComponent<RectTransform>(), 0, 0, 0, 0);

            var grid = gridGo.AddComponent<GridLayoutGroup>();
            grid.cellSize = new Vector2(276f, 124f);
            grid.spacing = new Vector2(10f, 8f);
            grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            grid.constraintCount = 2;
            grid.childAlignment = TextAnchor.MiddleCenter;

            var stalls = new MarketStallCardRefs[4];
            for (int i = 0; i < 4; i++)
            {
                var card = new GameObject($"MarketStall_{i}", typeof(RectTransform));
                card.transform.SetParent(gridGo.transform, false);
                var frame = card.AddComponent<Image>();
                frame.sprite = panelSpr; frame.type = Image.Type.Sliced; frame.color = Color.white;
                var stallBtn = card.AddComponent<Button>();
                stallBtn.targetGraphic = frame;

                var avGo = new GameObject("Avatar", typeof(RectTransform));
                avGo.transform.SetParent(card.transform, false);
                var avRt = avGo.GetComponent<RectTransform>();
                avRt.anchorMin = new Vector2(0f, 1f); avRt.anchorMax = new Vector2(0f, 1f); avRt.pivot = new Vector2(0f, 1f);
                avRt.anchoredPosition = new Vector2(8f, -7f); avRt.sizeDelta = new Vector2(30f, 30f);
                var avImg = avGo.AddComponent<Image>(); avImg.preserveAspect = true; avImg.raycastTarget = false;

                var hdrGo = FantasyUIPrefabBuilder.CreateTextObject("Header", card.transform, serifFont ?? uiFont, 10.8f, TextAlignmentOptions.Left, parchment);
                hdrGo.GetComponent<TMP_Text>().raycastTarget = false;
                var hdrRt = hdrGo.GetComponent<RectTransform>();
                hdrRt.anchorMin = new Vector2(0f, 1f); hdrRt.anchorMax = new Vector2(1f, 1f);
                hdrRt.offsetMin = new Vector2(44f, -34f); hdrRt.offsetMax = new Vector2(-8f, -8f);

                var dropIconGo = new GameObject("DropIcon", typeof(RectTransform));
                dropIconGo.transform.SetParent(card.transform, false);
                var diRt = dropIconGo.GetComponent<RectTransform>();
                diRt.anchorMin = new Vector2(0f, 1f); diRt.anchorMax = new Vector2(0f, 1f); diRt.pivot = new Vector2(0f, 1f);
                diRt.anchoredPosition = new Vector2(8f, -41f); diRt.sizeDelta = new Vector2(18f, 18f);
                var dropImg = dropIconGo.AddComponent<Image>(); dropImg.preserveAspect = true; dropImg.raycastTarget = false;

                var dropTxt = FantasyUIPrefabBuilder.CreateTextObject("DropText", card.transform, uiFont, 9.2f, TextAlignmentOptions.Left, parchment);
                dropTxt.GetComponent<TMP_Text>().overflowMode = TextOverflowModes.Ellipsis;
                dropTxt.GetComponent<TMP_Text>().raycastTarget = false;
                var dtRt = dropTxt.GetComponent<RectTransform>();
                dtRt.anchorMin = new Vector2(0f, 1f); dtRt.anchorMax = new Vector2(1f, 1f);
                dtRt.offsetMin = new Vector2(30f, -60f); dtRt.offsetMax = new Vector2(-8f, -40f);

                var shopTxt = FantasyUIPrefabBuilder.CreateTextObject("ShopText", card.transform, uiFont, 8.8f, TextAlignmentOptions.TopLeft, parchment);
                shopTxt.GetComponent<TMP_Text>().textWrappingMode = TextWrappingModes.Normal;
                shopTxt.GetComponent<TMP_Text>().overflowMode = TextOverflowModes.Ellipsis;
                shopTxt.GetComponent<TMP_Text>().raycastTarget = false;
                var shRt = shopTxt.GetComponent<RectTransform>();
                shRt.anchorMin = new Vector2(0f, 1f); shRt.anchorMax = new Vector2(1f, 1f);
                shRt.offsetMin = new Vector2(8f, -94f); shRt.offsetMax = new Vector2(-8f, -63f);

                var eqTxt = FantasyUIPrefabBuilder.CreateTextObject("EquipText", card.transform, uiFont, 8.8f, TextAlignmentOptions.Left, goldHi);
                eqTxt.GetComponent<TMP_Text>().overflowMode = TextOverflowModes.Ellipsis;
                eqTxt.GetComponent<TMP_Text>().raycastTarget = false;
                var eqRt = eqTxt.GetComponent<RectTransform>();
                eqRt.anchorMin = new Vector2(0f, 0f); eqRt.anchorMax = new Vector2(1f, 0f);
                eqRt.offsetMin = new Vector2(8f, 7f); eqRt.offsetMax = new Vector2(-8f, 25f);

                stalls[i] = new MarketStallCardRefs
                {
                    FrameImage = frame,
                    AvatarImage = avImg,
                    HeaderText = hdrGo.GetComponent<TMP_Text>(),
                    DropWeaponIcon = dropImg,
                    DropText = dropTxt.GetComponent<TMP_Text>(),
                    ShopText = shopTxt.GetComponent<TMP_Text>(),
                    EquipStatusText = eqTxt.GetComponent<TMP_Text>(),
                    StallButton = stallBtn
                };
            }

            // Visual 5+4 Private Shop Showcase Panel (same body slot!)
            var shopShowcase = BuildShopShowcasePanel(bodyRegion.transform, uiFont, serifFont, panelSpr, btnSpr, parchment, goldHi, muted);

            var feedBg = new GameObject("LiveMarketFeed", typeof(RectTransform));
            feedBg.transform.SetParent(root.transform, false);
            var fLe = feedBg.AddComponent<LayoutElement>();
            fLe.preferredHeight = 48f; fLe.flexibleHeight = 0f;
            feedBg.AddComponent<Image>().color = new Color(0.08f, 0.065f, 0.135f, 0.94f);
            var feedTxt = FantasyUIPrefabBuilder.CreateTextObject("FeedText", feedBg.transform, uiFont, 9.2f, TextAlignmentOptions.TopLeft, parchment);
            feedTxt.GetComponent<TMP_Text>().textWrappingMode = TextWrappingModes.Normal;
            FantasyUIPrefabBuilder.StretchFull(feedTxt.GetComponent<RectTransform>(), 8, 3, 8, 3);

            var view = root.AddComponent<Phase2MarketStageView>();
            view.Wire(
                stepTxt.GetComponent<TMP_Text>(),
                pityFill,
                pityLbl.GetComponent<TMP_Text>(),
                gridGo,
                stalls,
                shopShowcase,
                toggleShopBtn,
                toggleShopLbl,
                feedTxt.GetComponent<TMP_Text>());
            root.SetActive(false);
            return view;
        }

        private static ShopShowcaseView BuildShopShowcasePanel(
            Transform parent,
            TMP_FontAsset uiFont,
            TMP_FontAsset serifFont,
            Sprite panelSpr,
            Sprite btnSpr,
            Color parchment,
            Color goldHi,
            Color muted)
        {
            var shopRoot = new GameObject("ShopShowcasePanel", typeof(RectTransform));
            shopRoot.transform.SetParent(parent, false);
            FantasyUIPrefabBuilder.StretchFull(shopRoot.GetComponent<RectTransform>(), 0, 0, 0, 0);

            var vlg = shopRoot.AddComponent<VerticalLayoutGroup>();
            vlg.padding = new RectOffset(2, 2, 2, 2);
            vlg.spacing = 4f;
            vlg.childControlWidth = true; vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true; vlg.childForceExpandHeight = false;

            // Shop Header Row: Avatar + AI Name/Coin + 4 AI Tabs + Close button
            var hdrRow = new GameObject("ShopHeaderRow", typeof(RectTransform));
            hdrRow.transform.SetParent(shopRoot.transform, false);
            hdrRow.AddComponent<LayoutElement>().preferredHeight = 26f;
            var hdrBg = hdrRow.AddComponent<Image>();
            hdrBg.color = new Color(0.11f, 0.09f, 0.18f, 0.92f);
            var hlg = hdrRow.AddComponent<HorizontalLayoutGroup>();
            hlg.padding = new RectOffset(6, 5, 2, 2);
            hlg.spacing = 4f; hlg.childAlignment = TextAnchor.MiddleLeft;
            hlg.childControlWidth = true; hlg.childControlHeight = true;
            hlg.childForceExpandWidth = false; hlg.childForceExpandHeight = false;

            var avGo = new GameObject("ShopAvatar", typeof(RectTransform));
            avGo.transform.SetParent(hdrRow.transform, false);
            var avLe = avGo.AddComponent<LayoutElement>();
            avLe.preferredWidth = 22f; avLe.preferredHeight = 22f;
            var avImg = avGo.AddComponent<Image>(); avImg.preserveAspect = true;

            var hdrTxtGo = FantasyUIPrefabBuilder.CreateTextObject("ShopOwnerText", hdrRow.transform, serifFont ?? uiFont, 10.6f, TextAlignmentOptions.Left, parchment);
            hdrTxtGo.GetComponent<TMP_Text>().overflowMode = TextOverflowModes.Ellipsis;
            var htLe = hdrTxtGo.AddComponent<LayoutElement>();
            htLe.flexibleWidth = 1f; htLe.preferredHeight = 20f;

            string[] aiNames = { "Bíp", "Cọc", "Mưu", "Keo" };
            var tabBtns = new Button[4];
            var tabImgs = new Image[4];
            for (int i = 0; i < 4; i++)
            {
                var tb = FantasyUIPrefabBuilder.CreateUiButton($"ShopAiTab_{i}", hdrRow.transform, btnSpr, uiFont, aiNames[i], 44f, parchment, out TMP_Text tlbl);
                tlbl.fontSize = 8.8f;
                var tle = tb.GetComponent<LayoutElement>();
                if (tle != null) tle.preferredHeight = 20f;
                tabBtns[i] = tb;
                tabImgs[i] = tb.GetComponent<Image>();
            }

            // Row 1 Label: 5 Random Weapons
            var wLbl = FantasyUIPrefabBuilder.CreateTextObject("WeaponsRowLabel", shopRoot.transform, uiFont, 8.8f, TextAlignmentOptions.Left, goldHi);
            wLbl.GetComponent<TMP_Text>().text = "<b>Vũ khí ngẫu nhiên</b> <color=#B9A98C>(5 món · Tỉ lệ như thưởng · Tối đa 1 món)</color>";
            wLbl.AddComponent<LayoutElement>().preferredHeight = 14f;

            // Row 1: 5 Random Weapon Cards
            var wRow = new GameObject("WeaponsRow", typeof(RectTransform));
            wRow.transform.SetParent(shopRoot.transform, false);
            var wRowLe = wRow.AddComponent<LayoutElement>();
            wRowLe.preferredHeight = 124f; wRowLe.flexibleHeight = 1f;
            var wHlg = wRow.AddComponent<HorizontalLayoutGroup>();
            wHlg.spacing = 6f; wHlg.childAlignment = TextAnchor.MiddleCenter;
            wHlg.childControlWidth = true; wHlg.childControlHeight = true;
            wHlg.childForceExpandWidth = true; wHlg.childForceExpandHeight = true;

            var weaponCards = new ShopWeaponCardRefs[5];
            for (int i = 0; i < 5; i++)
            {
                var card = new GameObject($"ShopWeapon_{i}", typeof(RectTransform));
                card.transform.SetParent(wRow.transform, false);
                var frame = card.AddComponent<Image>();
                frame.sprite = panelSpr; frame.type = Image.Type.Sliced; frame.color = Color.white;

                var iconGo = new GameObject("Icon", typeof(RectTransform));
                iconGo.transform.SetParent(card.transform, false);
                var iRt = iconGo.GetComponent<RectTransform>();
                iRt.anchorMin = new Vector2(0.5f, 1f); iRt.anchorMax = new Vector2(0.5f, 1f); iRt.pivot = new Vector2(0.5f, 1f);
                iRt.anchoredPosition = new Vector2(0f, -8f); iRt.sizeDelta = new Vector2(30f, 30f);
                var iconImg = iconGo.AddComponent<Image>(); iconImg.preserveAspect = true;

                var nameGo = FantasyUIPrefabBuilder.CreateTextObject("Name", card.transform, uiFont, 8.4f, TextAlignmentOptions.Center, parchment);
                nameGo.GetComponent<TMP_Text>().textWrappingMode = TextWrappingModes.Normal;
                nameGo.GetComponent<TMP_Text>().overflowMode = TextOverflowModes.Ellipsis;
                var nRt = nameGo.GetComponent<RectTransform>();
                nRt.anchorMin = new Vector2(0f, 1f); nRt.anchorMax = new Vector2(1f, 1f);
                nRt.offsetMin = new Vector2(4f, -68f); nRt.offsetMax = new Vector2(-4f, -40f);

                var statsGo = FantasyUIPrefabBuilder.CreateTextObject("Stats", card.transform, uiFont, 7.8f, TextAlignmentOptions.Center, muted);
                statsGo.GetComponent<TMP_Text>().textWrappingMode = TextWrappingModes.Normal;
                statsGo.GetComponent<TMP_Text>().overflowMode = TextOverflowModes.Ellipsis;
                var stRt = statsGo.GetComponent<RectTransform>();
                stRt.anchorMin = new Vector2(0f, 1f); stRt.anchorMax = new Vector2(1f, 1f);
                stRt.offsetMin = new Vector2(4f, -99f); stRt.offsetMax = new Vector2(-4f, -69f);

                var priceGo = FantasyUIPrefabBuilder.CreateTextObject("Price", card.transform, uiFont, 8.6f, TextAlignmentOptions.Center, goldHi);
                var pRt = priceGo.GetComponent<RectTransform>();
                pRt.anchorMin = new Vector2(0f, 0f); pRt.anchorMax = new Vector2(1f, 0f);
                pRt.offsetMin = new Vector2(4f, 4f); pRt.offsetMax = new Vector2(-4f, 20f);

                var badgeGo = CreateBoughtBadge(card.transform, uiFont);

                weaponCards[i] = new ShopWeaponCardRefs
                {
                    FrameImage = frame,
                    IconImage = iconImg,
                    NameText = nameGo.GetComponent<TMP_Text>(),
                    StatsText = statsGo.GetComponent<TMP_Text>(),
                    PriceText = priceGo.GetComponent<TMP_Text>(),
                    BoughtBadge = badgeGo
                };
            }

            // Row 2 Label: 4 Default Items
            var cLbl = FantasyUIPrefabBuilder.CreateTextObject("ItemsRowLabel", shopRoot.transform, uiFont, 8.8f, TextAlignmentOptions.Left, goldHi);
            cLbl.GetComponent<TMP_Text>().text = "<b>Vật phẩm mặc định</b> <color=#B9A98C>(4 món · Hồi máu · +Dame · Đỡ 1 đòn · Eco +Coin)</color>";
            cLbl.AddComponent<LayoutElement>().preferredHeight = 14f;

            // Row 2: 4 Default Item Cards
            var cRow = new GameObject("DefaultItemsRow", typeof(RectTransform));
            cRow.transform.SetParent(shopRoot.transform, false);
            var cRowLe = cRow.AddComponent<LayoutElement>();
            cRowLe.preferredHeight = 90f; cRowLe.flexibleHeight = 0.72f;
            var cHlg = cRow.AddComponent<HorizontalLayoutGroup>();
            cHlg.spacing = 7f; cHlg.childAlignment = TextAnchor.MiddleCenter;
            cHlg.childControlWidth = true; cHlg.childControlHeight = true;
            cHlg.childForceExpandWidth = true; cHlg.childForceExpandHeight = true;

            var itemCards = new ShopItemCardRefs[4];
            for (int i = 0; i < 4; i++)
            {
                var card = new GameObject($"ShopItem_{i}", typeof(RectTransform));
                card.transform.SetParent(cRow.transform, false);
                var frame = card.AddComponent<Image>();
                frame.sprite = panelSpr; frame.type = Image.Type.Sliced; frame.color = Color.white;

                var iconGo = new GameObject("Icon", typeof(RectTransform));
                iconGo.transform.SetParent(card.transform, false);
                var iRt = iconGo.GetComponent<RectTransform>();
                iRt.anchorMin = new Vector2(0f, 1f); iRt.anchorMax = new Vector2(0f, 1f); iRt.pivot = new Vector2(0f, 1f);
                iRt.anchoredPosition = new Vector2(7f, -7f); iRt.sizeDelta = new Vector2(22f, 22f);
                var iconImg = iconGo.AddComponent<Image>(); iconImg.preserveAspect = true;

                var nameGo = FantasyUIPrefabBuilder.CreateTextObject("Name", card.transform, uiFont, 8.6f, TextAlignmentOptions.Left, parchment);
                nameGo.GetComponent<TMP_Text>().overflowMode = TextOverflowModes.Ellipsis;
                var nRt = nameGo.GetComponent<RectTransform>();
                nRt.anchorMin = new Vector2(0f, 1f); nRt.anchorMax = new Vector2(1f, 1f);
                nRt.offsetMin = new Vector2(33f, -29f); nRt.offsetMax = new Vector2(-6f, -7f);

                var descGo = FantasyUIPrefabBuilder.CreateTextObject("Desc", card.transform, uiFont, 7.9f, TextAlignmentOptions.TopLeft, muted);
                descGo.GetComponent<TMP_Text>().textWrappingMode = TextWrappingModes.Normal;
                descGo.GetComponent<TMP_Text>().overflowMode = TextOverflowModes.Ellipsis;
                var dRt = descGo.GetComponent<RectTransform>();
                dRt.anchorMin = new Vector2(0f, 1f); dRt.anchorMax = new Vector2(1f, 1f);
                dRt.offsetMin = new Vector2(7f, -66f); dRt.offsetMax = new Vector2(-7f, -32f);

                var priceGo = FantasyUIPrefabBuilder.CreateTextObject("Price", card.transform, uiFont, 8.6f, TextAlignmentOptions.Center, goldHi);
                var pRt = priceGo.GetComponent<RectTransform>();
                pRt.anchorMin = new Vector2(0f, 0f); pRt.anchorMax = new Vector2(1f, 0f);
                pRt.offsetMin = new Vector2(6f, 4f); pRt.offsetMax = new Vector2(-6f, 20f);

                itemCards[i] = new ShopItemCardRefs
                {
                    FrameImage = frame,
                    IconImage = iconImg,
                    NameText = nameGo.GetComponent<TMP_Text>(),
                    DescText = descGo.GetComponent<TMP_Text>(),
                    PriceText = priceGo.GetComponent<TMP_Text>(),
                    BoughtBadge = null
                };
            }

            var view = shopRoot.AddComponent<ShopShowcaseView>();
            view.Wire(avImg, hdrTxtGo.GetComponent<TMP_Text>(), tabBtns, tabImgs, null, weaponCards, itemCards);
            shopRoot.SetActive(false);
            return view;
        }

        private static GameObject CreateBoughtBadge(Transform cardParent, TMP_FontAsset uiFont)
        {
            var badge = new GameObject("BoughtBadge", typeof(RectTransform));
            badge.transform.SetParent(cardParent, false);
            var bRt = badge.GetComponent<RectTransform>();
            bRt.anchorMin = new Vector2(1f, 1f); bRt.anchorMax = new Vector2(1f, 1f); bRt.pivot = new Vector2(1f, 1f);
            bRt.anchoredPosition = new Vector2(-3f, -3f); bRt.sizeDelta = new Vector2(36f, 13f);
            var bg = badge.AddComponent<Image>();
            bg.color = new Color(0.11f, 0.56f, 0.25f, 0.96f);
            bg.raycastTarget = false;

            var lbl = FantasyUIPrefabBuilder.CreateTextObject("Lbl", badge.transform, uiFont, 7.2f, TextAlignmentOptions.Center, Color.white);
            lbl.GetComponent<TMP_Text>().text = "<b>MUA</b>";
            lbl.GetComponent<TMP_Text>().raycastTarget = false;
            FantasyUIPrefabBuilder.StretchFull(lbl.GetComponent<RectTransform>(), 1, 0, 1, 0);

            badge.SetActive(false);
            return badge;
        }

        public static CombatTurnStripView BuildCombatTurnStrip(Transform parent, TMP_FontAsset uiFont, FantasyThemeConfig theme)
        {
            Sprite panelSpr = FantasyUIPrefabBuilder.LoadRpgFrameSprite();
            Color parchment = theme != null ? theme.ParchmentText : new Color(0.965f, 0.925f, 0.847f);

            var go = new GameObject("CombatTurnStrip", typeof(RectTransform));
            go.transform.SetParent(parent, false);
            // Unified minimalist bottom-center Combat bar strictly nestled between CornerHUD_2 (204+6px) & CornerHUD_3 (204+6px)!
            // Fixed 74px height anchored at bottom y=6 matches CornerHUD_2/3 pixel-for-pixel at any canvas height!
            var stripRt = go.GetComponent<RectTransform>();
            stripRt.anchorMin = new Vector2(0f, 0f);
            stripRt.anchorMax = new Vector2(1f, 0f);
            stripRt.pivot = new Vector2(0.5f, 0f);
            stripRt.offsetMin = new Vector2(216f, 6f);
            stripRt.offsetMax = new Vector2(-216f, 80f);
            var bg = go.AddComponent<Image>();
            bg.sprite = panelSpr; bg.type = Image.Type.Sliced; bg.color = Color.white;
            bg.raycastTarget = false;

            var innerBg = new GameObject("InnerBackdrop", typeof(RectTransform));
            innerBg.transform.SetParent(go.transform, false);
            FantasyUIPrefabBuilder.StretchFull(innerBg.GetComponent<RectTransform>(), 3, 3, 3, 3);
            var ibImg = innerBg.AddComponent<Image>();
            ibImg.color = new Color(0.055f, 0.044f, 0.098f, 0.92f);
            ibImg.raycastTarget = false;

            // Top band: Live Skill Icon (20x20) + Live Skill Telegraph ("Sắp dùng: ..." -> "Đang tung: ...")
            var actIconGo = new GameObject("ActionSkillIcon", typeof(RectTransform));
            actIconGo.transform.SetParent(go.transform, false);
            var aiRt = actIconGo.GetComponent<RectTransform>();
            aiRt.anchorMin = new Vector2(0f, 0.71f); aiRt.anchorMax = new Vector2(0f, 0.71f); aiRt.pivot = new Vector2(0f, 0.5f);
            aiRt.anchoredPosition = new Vector2(7f, 0f); aiRt.sizeDelta = new Vector2(20f, 20f);
            var actIconImg = actIconGo.AddComponent<Image>();
            actIconImg.preserveAspect = true;
            actIconImg.raycastTarget = false;
            actIconImg.enabled = false;

            var actionGo = FantasyUIPrefabBuilder.CreateTextObject("ActionStatusText", go.transform, uiFont, 8.8f, TextAlignmentOptions.Center, parchment);
            var actTmp = actionGo.GetComponent<TMP_Text>();
            actTmp.textWrappingMode = TextWrappingModes.Normal;
            actTmp.enableAutoSizing = true;
            actTmp.fontSizeMin = 6.8f;
            actTmp.fontSizeMax = 8.8f;
            actTmp.overflowMode = TextOverflowModes.Ellipsis;
            actTmp.raycastTarget = false;
            var actRt = actionGo.GetComponent<RectTransform>();
            actRt.anchorMin = new Vector2(0f, 0.42f); actRt.anchorMax = new Vector2(1f, 1f);
            actRt.offsetMin = new Vector2(30f, 2f); actRt.offsetMax = new Vector2(-6f, -4f);

            // Subtle golden hairline divider between Action Bar and Turn Order
            var divGo = new GameObject("Divider", typeof(RectTransform));
            divGo.transform.SetParent(go.transform, false);
            var divRt = divGo.GetComponent<RectTransform>();
            divRt.anchorMin = new Vector2(0.06f, 0.41f); divRt.anchorMax = new Vector2(0.94f, 0.41f);
            divRt.sizeDelta = new Vector2(0f, 1f);
            var divImg = divGo.AddComponent<Image>();
            divImg.color = new Color(0.85f, 0.65f, 0.30f, 0.50f);
            divImg.raycastTarget = false;

            // Bottom band: Compact D6 Turn Order
            var txtGo = FantasyUIPrefabBuilder.CreateTextObject("TurnOrderText", go.transform, uiFont, 8.6f, TextAlignmentOptions.Center, parchment);
            var tmp = txtGo.GetComponent<TMP_Text>();
            tmp.enableAutoSizing = true;
            tmp.fontSizeMin = 6.6f;
            tmp.fontSizeMax = 8.6f;
            tmp.overflowMode = TextOverflowModes.Ellipsis;
            tmp.raycastTarget = false;
            var tRt = txtGo.GetComponent<RectTransform>();
            tRt.anchorMin = new Vector2(0f, 0f); tRt.anchorMax = new Vector2(1f, 0.40f);
            tRt.offsetMin = new Vector2(6f, 3f); tRt.offsetMax = new Vector2(-6f, -1f);

            var view = go.AddComponent<CombatTurnStripView>();
            view.Wire(tmp, actTmp, actIconImg);
            go.SetActive(false);
            return view;
        }

        public static Phase4VictoryStageView BuildPhase4VictoryStage(Transform parent, TMP_FontAsset uiFont, TMP_FontAsset serifFont, FantasyThemeConfig theme)
        {
            Sprite panelSpr = FantasyUIPrefabBuilder.LoadRpgFrameSprite();
            Sprite btnSpr = FantasyUIPrefabBuilder.LoadSprite($"{SpriteRoot}/UI/UI_FantasyBtn9Slice.png");
            Sprite crownSpr = FantasyUIPrefabBuilder.LoadSprite($"{SpriteRoot}/UI/Icon_Crown.png");
            Sprite whiteBar = FantasyUIPrefabBuilder.LoadSprite($"{SpriteRoot}/UI/UI_WhiteBar.png");

            Color parchment = theme != null ? theme.ParchmentText : new Color(0.965f, 0.925f, 0.847f);
            Color goldHi = theme != null ? theme.GoldHighlight : new Color(0.969f, 0.843f, 0.455f);
            Color trackBg = theme != null ? theme.BarTrackBg : new Color(0.06f, 0.05f, 0.095f, 1f);

            var root = CreateStageRoot("Stage_Phase4Victory", parent, 0.055f, 0.145f, 0.945f, 0.855f, panelSpr);
            var vlg = root.AddComponent<VerticalLayoutGroup>();
            vlg.padding = new RectOffset(14, 14, 12, 12);
            vlg.spacing = 9f;
            vlg.childControlWidth = true; vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true; vlg.childForceExpandHeight = false;

            // Golden Champion Showcase
            var champPanel = new GameObject("ChampionShowcase", typeof(RectTransform));
            champPanel.transform.SetParent(root.transform, false);
            var cpLe = champPanel.AddComponent<LayoutElement>();
            cpLe.preferredHeight = 104f; cpLe.flexibleHeight = 0f;
            var cpBg = champPanel.AddComponent<Image>();
            cpBg.sprite = panelSpr; cpBg.type = Image.Type.Sliced;
            cpBg.color = theme != null ? theme.ActiveCardTint : new Color(1f, 0.93f, 0.68f, 1f);

            Sprite isoTileSpr = PixelsmithAssetPipeline.LoadSprite($"{PixelsmithAssetPipeline.UiDir}/UI_IsoTileDiamond.png");
            if (isoTileSpr != null)
            {
                var tileGo = new GameObject("ChampIsoTile", typeof(RectTransform));
                tileGo.transform.SetParent(champPanel.transform, false);
                var tRt = tileGo.GetComponent<RectTransform>();
                tRt.anchorMin = new Vector2(0f, 0.5f); tRt.anchorMax = new Vector2(0f, 0.5f); tRt.pivot = new Vector2(0f, 0.5f);
                tRt.anchoredPosition = new Vector2(10f, -24f); tRt.sizeDelta = new Vector2(82f, 40f);
                var tImg = tileGo.AddComponent<Image>(); tImg.sprite = isoTileSpr; tImg.preserveAspect = true; tImg.raycastTarget = false;
            }

            var heroGo = new GameObject("ChampHero", typeof(RectTransform));
            heroGo.transform.SetParent(champPanel.transform, false);
            var hRt = heroGo.GetComponent<RectTransform>();
            hRt.anchorMin = new Vector2(0f, 0.5f); hRt.anchorMax = new Vector2(0f, 0.5f); hRt.pivot = new Vector2(0f, 0.5f);
            hRt.anchoredPosition = new Vector2(12f, 4f); hRt.sizeDelta = new Vector2(78f, 78f);
            var champHeroImg = heroGo.AddComponent<Image>(); champHeroImg.preserveAspect = true;

            var avGo = new GameObject("ChampAvatar", typeof(RectTransform));
            avGo.transform.SetParent(champPanel.transform, false);
            var avRt = avGo.GetComponent<RectTransform>();
            avRt.anchorMin = new Vector2(0f, 0.5f); avRt.anchorMax = new Vector2(0f, 0.5f); avRt.pivot = new Vector2(0f, 0.5f);
            avRt.anchoredPosition = new Vector2(96f, 0f); avRt.sizeDelta = new Vector2(54f, 54f);
            var champAvImg = avGo.AddComponent<Image>(); champAvImg.preserveAspect = true;

            var crownGo = new GameObject("CrownIcon", typeof(RectTransform));
            crownGo.transform.SetParent(champPanel.transform, false);
            var crRt = crownGo.GetComponent<RectTransform>();
            crRt.anchorMin = new Vector2(0f, 1f); crRt.anchorMax = new Vector2(0f, 1f); crRt.pivot = new Vector2(0f, 1f);
            crRt.anchoredPosition = new Vector2(162f, -14f); crRt.sizeDelta = new Vector2(20f, 20f);
            var crImg = crownGo.AddComponent<Image>(); crImg.sprite = crownSpr; crImg.preserveAspect = true;

            var titleGo = FantasyUIPrefabBuilder.CreateTextObject("ChampTitle", champPanel.transform, serifFont ?? uiFont, 14.0f, TextAlignmentOptions.Left, goldHi);
            var tiRt = titleGo.GetComponent<RectTransform>();
            tiRt.anchorMin = new Vector2(0f, 1f); tiRt.anchorMax = new Vector2(1f, 1f);
            tiRt.offsetMin = new Vector2(188f, -42f); tiRt.offsetMax = new Vector2(-12f, -12f);

            var rewardGo = FantasyUIPrefabBuilder.CreateTextObject("ChampReward", champPanel.transform, uiFont, 10.2f, TextAlignmentOptions.TopLeft, parchment);
            rewardGo.GetComponent<TMP_Text>().textWrappingMode = TextWrappingModes.Normal;
            var rwRt = rewardGo.GetComponent<RectTransform>();
            rwRt.anchorMin = new Vector2(0f, 0f); rwRt.anchorMax = new Vector2(1f, 1f);
            rwRt.offsetMin = new Vector2(162f, 12f); rwRt.offsetMax = new Vector2(-12f, -46f);

            var lbHdr = FantasyUIPrefabBuilder.CreateTextObject("LeaderboardHeader", root.transform, serifFont ?? uiFont, 11.4f, TextAlignmentOptions.Left, goldHi);
            lbHdr.GetComponent<TMP_Text>().text = "<b>Tổng kết</b>";
            var lbhLe = lbHdr.AddComponent<LayoutElement>();
            lbhLe.preferredHeight = 18f; lbhLe.flexibleHeight = 0f;

            var rowsContainer = new GameObject("LeaderboardRows", typeof(RectTransform));
            rowsContainer.transform.SetParent(root.transform, false);
            var rcLe = rowsContainer.AddComponent<LayoutElement>();
            rcLe.flexibleHeight = 0.65f; rcLe.minHeight = 112f;
            var rcVlg = rowsContainer.AddComponent<VerticalLayoutGroup>();
            rcVlg.spacing = 4f; rcVlg.childControlWidth = true; rcVlg.childControlHeight = true;
            rcVlg.childForceExpandWidth = true; rcVlg.childForceExpandHeight = true;

            var rows = new LeaderboardRowRefs[4];
            for (int i = 0; i < 4; i++)
            {
                var row = new GameObject($"RankRow_{i + 1}", typeof(RectTransform));
                row.transform.SetParent(rowsContainer.transform, false);
                var rowBg = row.AddComponent<Image>();
                rowBg.color = new Color(0.11f, 0.09f, 0.17f, 0.90f);
                var rhlg = row.AddComponent<HorizontalLayoutGroup>();
                rhlg.padding = new RectOffset(8, 10, 4, 4);
                rhlg.spacing = 8f; rhlg.childAlignment = TextAnchor.MiddleLeft;
                rhlg.childControlWidth = true; rhlg.childControlHeight = true;
                rhlg.childForceExpandWidth = false; rhlg.childForceExpandHeight = false;

                var av = new GameObject("Avatar", typeof(RectTransform));
                av.transform.SetParent(row.transform, false);
                var avLe = av.AddComponent<LayoutElement>();
                avLe.preferredWidth = 30f; avLe.preferredHeight = 30f;
                var avImg = av.AddComponent<Image>(); avImg.preserveAspect = true;

                var nameGo = FantasyUIPrefabBuilder.CreateTextObject("RankName", row.transform, serifFont ?? uiFont, 11.0f, TextAlignmentOptions.Left, parchment);
                var nLe = nameGo.AddComponent<LayoutElement>();
                nLe.preferredWidth = 176f; nLe.preferredHeight = 24f;

                var stGo = FantasyUIPrefabBuilder.CreateTextObject("Stats", row.transform, uiFont, 9.8f, TextAlignmentOptions.Right, parchment);
                var sLe = stGo.AddComponent<LayoutElement>();
                sLe.flexibleWidth = 1f; sLe.preferredHeight = 24f;

                rows[i] = new LeaderboardRowRefs
                {
                    Background = rowBg,
                    AvatarImage = avImg,
                    RankNameText = nameGo.GetComponent<TMP_Text>(),
                    StatsText = stGo.GetComponent<TMP_Text>()
                };
            }

            // Part 5: Compact Top-3 "Khoảnh khắc đáng nhớ" panel (fits cleanly from 640x640 -> 1280x1280, zero emojis!)
            var hlPanel = new GameObject("HighlightsPanel", typeof(RectTransform));
            hlPanel.transform.SetParent(root.transform, false);
            var hlpLe = hlPanel.AddComponent<LayoutElement>();
            hlpLe.preferredHeight = 76f; hlpLe.flexibleHeight = 0f;
            hlPanel.AddComponent<Image>().color = new Color(0.095f, 0.08f, 0.155f, 0.92f);
            var hlpVlg = hlPanel.AddComponent<VerticalLayoutGroup>();
            hlpVlg.padding = new RectOffset(8, 8, 4, 4); hlpVlg.spacing = 3f;
            hlpVlg.childControlWidth = true; hlpVlg.childControlHeight = true;
            hlpVlg.childForceExpandWidth = true; hlpVlg.childForceExpandHeight = false;

            var hlHdr = FantasyUIPrefabBuilder.CreateTextObject("HighlightsHeader", hlPanel.transform, serifFont ?? uiFont, 9.6f, TextAlignmentOptions.Left, goldHi);
            hlHdr.GetComponent<TMP_Text>().text = "<b>Khoảnh khắc đáng nhớ</b>";
            hlHdr.AddComponent<LayoutElement>().preferredHeight = 14f;

            var hlRows = new HighlightRowRefs[3];
            for (int h = 0; h < 3; h++)
            {
                var hRow = new GameObject($"HighlightRow_{h}", typeof(RectTransform));
                hRow.transform.SetParent(hlPanel.transform, false);
                hRow.AddComponent<LayoutElement>().preferredHeight = 16f;
                var hHlg = hRow.AddComponent<HorizontalLayoutGroup>();
                hHlg.spacing = 5f; hHlg.childAlignment = TextAnchor.MiddleLeft;
                hHlg.childControlWidth = true; hHlg.childControlHeight = true;
                hHlg.childForceExpandWidth = false; hHlg.childForceExpandHeight = false;

                var icGo = new GameObject("Icon", typeof(RectTransform));
                icGo.transform.SetParent(hRow.transform, false);
                var icLe = icGo.AddComponent<LayoutElement>();
                icLe.preferredWidth = 14f; icLe.preferredHeight = 14f;
                var icImg = icGo.AddComponent<Image>(); icImg.preserveAspect = true; icImg.raycastTarget = false;

                var descGo = FantasyUIPrefabBuilder.CreateTextObject("Desc", hRow.transform, uiFont, 8.4f, TextAlignmentOptions.Left, parchment);
                descGo.GetComponent<TMP_Text>().overflowMode = TextOverflowModes.Ellipsis;
                descGo.AddComponent<LayoutElement>().flexibleWidth = 1f;

                var stars = new Image[5];
                for (int s = 0; s < 5; s++)
                {
                    var stGo = new GameObject($"Star_{s}", typeof(RectTransform));
                    stGo.transform.SetParent(hRow.transform, false);
                    var stLe = stGo.AddComponent<LayoutElement>();
                    stLe.preferredWidth = 10f; stLe.preferredHeight = 10f;
                    var stImg = stGo.AddComponent<Image>(); stImg.preserveAspect = true; stImg.raycastTarget = false;
                    stars[s] = stImg;
                }

                hlRows[h] = new HighlightRowRefs { RowRoot = hRow, IconImage = icImg, DescriptionText = descGo.GetComponent<TMP_Text>(), StarImages = stars };
            }
            hlPanel.SetActive(false);

            var footer = new GameObject("VictoryFooter", typeof(RectTransform));
            footer.transform.SetParent(root.transform, false);
            var ftLe = footer.AddComponent<LayoutElement>();
            ftLe.preferredHeight = 26f; ftLe.flexibleHeight = 0f;
            var ftHlg = footer.AddComponent<HorizontalLayoutGroup>();
            ftHlg.spacing = 8f; ftHlg.childAlignment = TextAnchor.MiddleLeft;
            ftHlg.childControlWidth = true; ftHlg.childControlHeight = true;
            ftHlg.childForceExpandWidth = false; ftHlg.childForceExpandHeight = false;

            var cdBar = FantasyUIPrefabBuilder.CreateBar("NextSecBar", footer.transform, whiteBar, trackBg, new Color(0.831f, 0.608f, 0.208f, 0.9f), out Image cdFill);
            var cdLe = cdBar.AddComponent<LayoutElement>();
            cdLe.flexibleWidth = 1f; cdLe.preferredHeight = 22f;
            var cdTxt = FantasyUIPrefabBuilder.CreateTextObject("CountdownText", cdBar.transform, uiFont, 9.6f, TextAlignmentOptions.Center, parchment);
            FantasyUIPrefabBuilder.StretchFull(cdTxt.GetComponent<RectTransform>(), 4, 0, 4, 0);

            var nextBtn = FantasyUIPrefabBuilder.CreateUiButton("NextSectionBtn", footer.transform, btnSpr, uiFont, "Vòng mới", 86f, goldHi, out _);

            var view = root.AddComponent<Phase4VictoryStageView>();
            view.Wire(champHeroImg, champAvImg, titleGo.GetComponent<TMP_Text>(), rewardGo.GetComponent<TMP_Text>(), rows, cdFill, cdTxt.GetComponent<TMP_Text>(), nextBtn, hlPanel, hlRows);
            root.SetActive(false);
            return view;
        }

        /// <summary>
        /// Part 5: Minimal 1-line non-overlapping Commentary Ticker tucked cleanly between the top Corner HUDs.
        /// </summary>
        public static CommentaryTickerView BuildCommentaryTicker(Transform arenaRegion, TMP_FontAsset uiFont, FantasyThemeConfig theme)
        {
            Sprite panelSpr = FantasyUIPrefabBuilder.LoadRpgFrameSprite();
            Color parchment = theme != null ? theme.ParchmentText : new Color(0.965f, 0.925f, 0.847f);

            var go = new GameObject("CommentaryTicker", typeof(RectTransform));
            go.transform.SetParent(arenaRegion, false);
            var rt = go.GetComponent<RectTransform>();
            // Tucked strictly in top-center slot between CornerHUD_0 (204+6px) and CornerHUD_1 (204+6px) with fixed 32px height!
            rt.anchorMin = new Vector2(0f, 1f);
            rt.anchorMax = new Vector2(1f, 1f);
            rt.pivot = new Vector2(0.5f, 1f);
            rt.offsetMin = new Vector2(216f, -38f);
            rt.offsetMax = new Vector2(-216f, -6f);

            var cg = go.AddComponent<CanvasGroup>();
            cg.alpha = 0f; cg.blocksRaycasts = false; cg.interactable = false;

            var bg = go.AddComponent<Image>();
            bg.sprite = panelSpr; bg.type = Image.Type.Sliced; bg.raycastTarget = false;
            bg.color = new Color(0.86f, 0.80f, 0.56f, 0.94f);

            var hlg = go.AddComponent<HorizontalLayoutGroup>();
            hlg.padding = new RectOffset(6, 6, 2, 2); hlg.spacing = 5f;
            hlg.childAlignment = TextAnchor.MiddleLeft;
            hlg.childControlWidth = true; hlg.childControlHeight = true;
            hlg.childForceExpandWidth = false; hlg.childForceExpandHeight = false;

            var icGo = new GameObject("HighlightIcon", typeof(RectTransform));
            icGo.transform.SetParent(go.transform, false);
            var icLe = icGo.AddComponent<LayoutElement>();
            icLe.preferredWidth = 16f; icLe.preferredHeight = 16f;
            var icImg = icGo.AddComponent<Image>(); icImg.preserveAspect = true; icImg.raycastTarget = false;

            var txtGo = FantasyUIPrefabBuilder.CreateTextObject("TickerText", go.transform, uiFont, 8.8f, TextAlignmentOptions.Left, parchment);
            var tmp = txtGo.GetComponent<TMP_Text>();
            tmp.overflowMode = TextOverflowModes.Ellipsis;
            tmp.raycastTarget = false;
            txtGo.AddComponent<LayoutElement>().flexibleWidth = 1f;

            var view = go.AddComponent<CommentaryTickerView>();
            view.Wire(cg, bg, icImg, tmp);
            return view;
        }

        /// <summary>
        /// Part 4: Compact Season HUD Pill (tucked cleanly at y=[0.870..0.922] between top Corner HUDs),
        /// Season Opening Banner, and Scrollable Hall of Fame ("Đại Sảnh Danh Vọng") Modal in ModalOverlayLayer.
        /// Fits 640x640 -> 1280x1280 with zero overlap and zero emojis!
        /// </summary>
        public static SeasonHudAndHallView BuildSeasonHudAndHallOfFame(
            Transform arenaRegion,
            Transform modalLayer,
            TMP_FontAsset uiFont,
            TMP_FontAsset serifFont,
            FantasyThemeConfig theme)
        {
            Sprite panelSpr = FantasyUIPrefabBuilder.LoadRpgFrameSprite();
            Sprite btnSpr = FantasyUIPrefabBuilder.LoadSprite($"{SpriteRoot}/UI/UI_FantasyBtn9Slice.png");
            Color parchment = theme != null ? theme.ParchmentText : new Color(0.965f, 0.925f, 0.847f);
            Color goldHi = theme != null ? theme.GoldHighlight : new Color(0.969f, 0.843f, 0.455f);
            Color muted = theme != null ? theme.MutedParchment : new Color(0.76f, 0.72f, 0.62f);

            // 1. Compact HUD Season Pill (strictly between CornerHUD_0 & CornerHUD_1, cleanly below CommentaryTicker, fixed 28px height!)
            var pillGo = new GameObject("SeasonRulesPill", typeof(RectTransform));
            pillGo.transform.SetParent(arenaRegion, false);
            var pillRt = pillGo.GetComponent<RectTransform>();
            pillRt.anchorMin = new Vector2(0f, 1f);
            pillRt.anchorMax = new Vector2(1f, 1f);
            pillRt.pivot = new Vector2(0.5f, 1f);
            pillRt.offsetMin = new Vector2(216f, -72f);
            pillRt.offsetMax = new Vector2(-216f, -44f);
            var pillBg = pillGo.AddComponent<Image>();
            pillBg.sprite = panelSpr; pillBg.type = Image.Type.Sliced;
            pillBg.color = Color.white;
            var pillInner = new GameObject("InnerBackdrop", typeof(RectTransform));
            pillInner.transform.SetParent(pillGo.transform, false);
            FantasyUIPrefabBuilder.StretchFull(pillInner.GetComponent<RectTransform>(), 2, 2, 2, 2);
            pillInner.AddComponent<LayoutElement>().ignoreLayout = true;
            var pillInnerImg = pillInner.AddComponent<Image>();
            pillInnerImg.color = new Color(0.068f, 0.078f, 0.138f, 0.96f);
            pillInnerImg.raycastTarget = false;
            var pillBtn = pillGo.AddComponent<Button>();
            pillBtn.targetGraphic = pillBg;

            var phlg = pillGo.AddComponent<HorizontalLayoutGroup>();
            phlg.padding = new RectOffset(6, 6, 2, 2); phlg.spacing = 4f;
            phlg.childAlignment = TextAnchor.MiddleLeft;
            phlg.childControlWidth = true; phlg.childControlHeight = true;
            phlg.childForceExpandWidth = false; phlg.childForceExpandHeight = false;

            var pIcGo = new GameObject("SeasonIcon", typeof(RectTransform));
            pIcGo.transform.SetParent(pillGo.transform, false);
            var pIcLe = pIcGo.AddComponent<LayoutElement>(); pIcLe.preferredWidth = 14f; pIcLe.preferredHeight = 14f;
            var pIcImg = pIcGo.AddComponent<Image>(); pIcImg.preserveAspect = true; pIcImg.raycastTarget = false;

            var pTxtGo = FantasyUIPrefabBuilder.CreateTextObject("PillText", pillGo.transform, uiFont, 8.2f, TextAlignmentOptions.Left, parchment);
            var pTxt = pTxtGo.GetComponent<TMP_Text>();
            pTxt.overflowMode = TextOverflowModes.Ellipsis; pTxt.raycastTarget = false;
            pTxtGo.AddComponent<LayoutElement>().flexibleWidth = 1f;

            var evtIcGo = new GameObject("RoundEventDot", typeof(RectTransform));
            evtIcGo.transform.SetParent(pillGo.transform, false);
            var eIcLe = evtIcGo.AddComponent<LayoutElement>(); eIcLe.preferredWidth = 14f; eIcLe.preferredHeight = 14f;
            var eIcImg = evtIcGo.AddComponent<Image>(); eIcImg.preserveAspect = true; eIcImg.raycastTarget = false; eIcImg.enabled = false;

            // 2. Season Opening Banner (compact centered toast in ModalOverlayLayer, auto-fades or click dismiss)
            var bannerGo = new GameObject("SeasonOpeningBanner", typeof(RectTransform));
            bannerGo.transform.SetParent(modalLayer, false);
            var brt = bannerGo.GetComponent<RectTransform>();
            brt.anchorMin = new Vector2(0.5f, 0.78f); brt.anchorMax = new Vector2(0.5f, 0.78f); brt.pivot = new Vector2(0.5f, 0.5f);
            brt.sizeDelta = new Vector2(440f, 88f);
            var bCg = bannerGo.AddComponent<CanvasGroup>();
            var bBg = bannerGo.AddComponent<Image>();
            bBg.sprite = panelSpr; bBg.type = Image.Type.Sliced; bBg.color = Color.white;
            var bInner = new GameObject("InnerBackdrop", typeof(RectTransform));
            bInner.transform.SetParent(bannerGo.transform, false);
            FantasyUIPrefabBuilder.StretchFull(bInner.GetComponent<RectTransform>(), 3, 3, 3, 3);
            bInner.AddComponent<LayoutElement>().ignoreLayout = true;
            var bInnerImg = bInner.AddComponent<Image>();
            bInnerImg.color = new Color(0.068f, 0.078f, 0.145f, 0.985f);
            bInnerImg.raycastTarget = false;
            var bDismissBtn = bannerGo.AddComponent<Button>(); bDismissBtn.targetGraphic = bBg;

            var bhlg = bannerGo.AddComponent<HorizontalLayoutGroup>();
            bhlg.padding = new RectOffset(10, 10, 8, 8); bhlg.spacing = 10f;
            bhlg.childAlignment = TextAnchor.MiddleLeft;
            bhlg.childControlWidth = true; bhlg.childControlHeight = true;
            bhlg.childForceExpandWidth = false; bhlg.childForceExpandHeight = false;

            var bIcGo = new GameObject("BannerIcon", typeof(RectTransform));
            bIcGo.transform.SetParent(bannerGo.transform, false);
            var bIcLe = bIcGo.AddComponent<LayoutElement>(); bIcLe.preferredWidth = 36f; bIcLe.preferredHeight = 36f;
            var bIcImg = bIcGo.AddComponent<Image>(); bIcImg.preserveAspect = true; bIcImg.raycastTarget = false;

            var bCol = new GameObject("BannerTextCol", typeof(RectTransform));
            bCol.transform.SetParent(bannerGo.transform, false);
            bCol.AddComponent<LayoutElement>().flexibleWidth = 1f;
            var bvlg = bCol.AddComponent<VerticalLayoutGroup>();
            bvlg.spacing = 2f; bvlg.childControlWidth = true; bvlg.childControlHeight = true;
            bvlg.childForceExpandWidth = true; bvlg.childForceExpandHeight = false;

            var bTitle = FantasyUIPrefabBuilder.CreateTextObject("BannerTitle", bCol.transform, serifFont ?? uiFont, 12.0f, TextAlignmentOptions.Left, goldHi).GetComponent<TMP_Text>();
            bTitle.raycastTarget = false; bTitle.gameObject.AddComponent<LayoutElement>().preferredHeight = 18f;
            var bRules = FantasyUIPrefabBuilder.CreateTextObject("BannerRules", bCol.transform, uiFont, 9.2f, TextAlignmentOptions.Left, parchment).GetComponent<TMP_Text>();
            bRules.textWrappingMode = TextWrappingModes.Normal; bRules.overflowMode = TextOverflowModes.Ellipsis; bRules.raycastTarget = false;
            bRules.gameObject.AddComponent<LayoutElement>().preferredHeight = 28f;
            var bReason = FantasyUIPrefabBuilder.CreateTextObject("BannerReason", bCol.transform, uiFont, 8.4f, TextAlignmentOptions.Left, muted).GetComponent<TMP_Text>();
            bReason.overflowMode = TextOverflowModes.Ellipsis; bReason.raycastTarget = false;
            bReason.gameObject.AddComponent<LayoutElement>().preferredHeight = 16f;
            bannerGo.SetActive(false);

            // 3. Scrollable Hall of Fame ("Đại Sảnh Danh Vọng") Modal (520x360, fits 640x640 -> 1280x1280!)
            var modalGo = new GameObject("HallOfFameModal", typeof(RectTransform));
            modalGo.transform.SetParent(modalLayer, false);
            var mrt = modalGo.GetComponent<RectTransform>();
            mrt.anchorMin = new Vector2(0.5f, 0.5f); mrt.anchorMax = new Vector2(0.5f, 0.5f); mrt.pivot = new Vector2(0.5f, 0.5f);
            mrt.anchoredPosition = Vector2.zero; mrt.sizeDelta = new Vector2(520f, 360f);
            var mBg = modalGo.AddComponent<Image>();
            mBg.sprite = panelSpr; mBg.type = Image.Type.Sliced; mBg.color = Color.white;
            var mInner = new GameObject("InnerBackdrop", typeof(RectTransform));
            mInner.transform.SetParent(modalGo.transform, false);
            FantasyUIPrefabBuilder.StretchFull(mInner.GetComponent<RectTransform>(), 3, 3, 3, 3);
            mInner.AddComponent<LayoutElement>().ignoreLayout = true;
            var mInnerImg = mInner.AddComponent<Image>();
            mInnerImg.color = new Color(0.068f, 0.078f, 0.135f, 0.99f);
            mInnerImg.raycastTarget = false;

            var mvlg = modalGo.AddComponent<VerticalLayoutGroup>();
            mvlg.padding = new RectOffset(12, 12, 10, 10); mvlg.spacing = 6f;
            mvlg.childControlWidth = true; mvlg.childControlHeight = true;
            mvlg.childForceExpandWidth = true; mvlg.childForceExpandHeight = false;

            var hdrRow = new GameObject("HeaderRow", typeof(RectTransform));
            hdrRow.transform.SetParent(modalGo.transform, false);
            hdrRow.AddComponent<LayoutElement>().preferredHeight = 26f;
            var hhlg = hdrRow.AddComponent<HorizontalLayoutGroup>();
            hhlg.spacing = 6f; hhlg.childAlignment = TextAnchor.MiddleLeft;
            hhlg.childControlWidth = true; hhlg.childControlHeight = true;
            hhlg.childForceExpandWidth = false; hhlg.childForceExpandHeight = false;

            var hTitle = FantasyUIPrefabBuilder.CreateTextObject("HallTitle", hdrRow.transform, serifFont ?? uiFont, 12.2f, TextAlignmentOptions.Left, goldHi).GetComponent<TMP_Text>();
            hTitle.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1f;
            var closeBtn = FantasyUIPrefabBuilder.CreateUiButton("CloseHallBtn", hdrRow.transform, btnSpr, uiFont, "Đóng", 56f, parchment, out _);

            var scrollRect = UiBuilderKit.CreateVerticalScrollArea("HallScroll", modalGo.transform, out RectTransform scrollContent, padding: 8f, spacing: 4f);
            scrollRect.gameObject.AddComponent<Image>().color = new Color(0.055f, 0.062f, 0.115f, 0.94f);
            scrollRect.gameObject.AddComponent<LayoutElement>().flexibleHeight = 1f;

            var bodyTxt = FantasyUIPrefabBuilder.CreateTextObject("HallBodyText", scrollContent, uiFont, 9.6f, TextAlignmentOptions.TopLeft, parchment).GetComponent<TMP_Text>();
            bodyTxt.textWrappingMode = TextWrappingModes.Normal;
            bodyTxt.raycastTarget = false;
            modalGo.SetActive(false);

            var view = pillGo.AddComponent<SeasonHudAndHallView>();
            view.Wire(pillBtn, pIcImg, eIcImg, pTxt, bannerGo, bCg, bIcImg, bTitle, bRules, bReason, bDismissBtn, modalGo, hTitle, bodyTxt, closeBtn);
            return view;
        }

        public static ChatWindowView BuildFloatingChatWindow(
            Transform parent,
            TMP_FontAsset uiFont,
            TMP_FontAsset serifFont,
            FantasyThemeConfig theme,
            ChatTabButtonView tabBtnPrefab,
            ChatMessageItemView msgItemPrefab)
        {
            Sprite panelSpr = FantasyUIPrefabBuilder.LoadRpgFrameSprite();
            Sprite btnSpr = FantasyUIPrefabBuilder.LoadSprite($"{SpriteRoot}/UI/UI_FantasyBtn9Slice.png");
            Sprite chatIconSpr = FantasyUIPrefabBuilder.LoadSprite($"{SpriteRoot}/UI/Icon_Chat.png");
            Color parchment = theme != null ? theme.ParchmentText : new Color(0.965f, 0.925f, 0.847f);
            Color goldHi = theme != null ? theme.GoldHighlight : new Color(0.969f, 0.843f, 0.455f);

            var host = new GameObject("LeftChatDockHost", typeof(RectTransform));
            host.transform.SetParent(parent, false);
            FantasyUIPrefabBuilder.StretchFull(host.GetComponent<RectTransform>(), 0, 0, 0, 0);

            // Built-in Full-Height Left-Side Resizable Chat Panel (docked flush to left edge of entire scene below TopBar!)
            var win = new GameObject("LeftChatPanel", typeof(RectTransform));
            win.transform.SetParent(host.transform, false);
            var winRt = win.GetComponent<RectTransform>();
            winRt.anchorMin = new Vector2(0f, 0f);
            winRt.anchorMax = new Vector2(0f, 0.942f);
            winRt.pivot = new Vector2(0f, 0.5f);
            winRt.offsetMin = Vector2.zero;
            winRt.offsetMax = new Vector2(224f, 0f);

            var winBg = win.AddComponent<Image>();
            winBg.sprite = panelSpr; winBg.type = Image.Type.Sliced; winBg.color = Color.white;

            var underlay = new GameObject("SolidBg", typeof(RectTransform));
            underlay.transform.SetParent(win.transform, false);
            FantasyUIPrefabBuilder.StretchFull(underlay.GetComponent<RectTransform>(), 2, 2, 2, 2);
            var ulImg = underlay.AddComponent<Image>();
            ulImg.color = new Color(0.064f, 0.052f, 0.108f, 0.99f);
            ulImg.raycastTarget = true; // Blocks accidental window drags inside the chat area

            var floatCtrl = win.AddComponent<FloatingWindowController>();
            floatCtrl.Wire(winRt, new Vector2(172f, 200f), new Vector2(380f, 1200f), dockLeftFullHeight: true, defaultDockedWidth: 224f);

            // Header Title Bar (clean, zero web pop-out button!)
            var titleBar = new GameObject("ChatTitleBar", typeof(RectTransform));
            titleBar.transform.SetParent(win.transform, false);
            var tbRt = titleBar.GetComponent<RectTransform>();
            tbRt.anchorMin = new Vector2(0f, 1f); tbRt.anchorMax = new Vector2(1f, 1f); tbRt.pivot = new Vector2(0.5f, 1f);
            tbRt.anchoredPosition = new Vector2(-3f, -2f);
            tbRt.sizeDelta = new Vector2(-12f, 24f);
            titleBar.AddComponent<Image>().color = new Color(0.135f, 0.105f, 0.215f, 0.96f);

            var iconGo = new GameObject("ChatIcon", typeof(RectTransform));
            iconGo.transform.SetParent(titleBar.transform, false);
            var iRt = iconGo.GetComponent<RectTransform>();
            iRt.anchorMin = new Vector2(0f, 0.5f); iRt.anchorMax = new Vector2(0f, 0.5f); iRt.pivot = new Vector2(0f, 0.5f);
            iRt.anchoredPosition = new Vector2(7f, 0f); iRt.sizeDelta = new Vector2(13f, 13f);
            var iImg = iconGo.AddComponent<Image>(); iImg.sprite = chatIconSpr; iImg.preserveAspect = true; iImg.raycastTarget = false;

            var dragLbl = FantasyUIPrefabBuilder.CreateTextObject("Title", titleBar.transform, serifFont ?? uiFont, 11.0f, TextAlignmentOptions.Left, goldHi);
            dragLbl.GetComponent<TMP_Text>().text = "<b>TRÒ CHUYỆN</b>";
            dragLbl.GetComponent<TMP_Text>().raycastTarget = false;
            var dlRt = dragLbl.GetComponent<RectTransform>();
            dlRt.anchorMin = Vector2.zero; dlRt.anchorMax = Vector2.one;
            dlRt.offsetMin = new Vector2(24f, 0f); dlRt.offsetMax = new Vector2(-28f, 0f);

            var closeBtn = FantasyUIPrefabBuilder.CreateUiButton("CloseChatBtn", titleBar.transform, btnSpr, uiFont, "X", 22f, goldHi, out _);
            var cRt = closeBtn.GetComponent<RectTransform>();
            cRt.anchorMin = new Vector2(1f, 0.5f); cRt.anchorMax = new Vector2(1f, 0.5f); cRt.pivot = new Vector2(1f, 0.5f);
            cRt.anchoredPosition = new Vector2(-3f, 0f); cRt.sizeDelta = new Vector2(22f, 18f);

            // Horizontally Scrollable Channel Tabs Row with '<' and '>' buttons so private tabs are always reachable!
            var tabRowHost = new GameObject("TabsRowHost", typeof(RectTransform));
            tabRowHost.transform.SetParent(win.transform, false);
            var trhRt = tabRowHost.GetComponent<RectTransform>();
            trhRt.anchorMin = new Vector2(0f, 1f); trhRt.anchorMax = new Vector2(1f, 1f); trhRt.pivot = new Vector2(0.5f, 1f);
            trhRt.anchoredPosition = new Vector2(-3f, -29f);
            trhRt.sizeDelta = new Vector2(-14f, 22f);

            var tabsLeftBtn = FantasyUIPrefabBuilder.CreateUiButton("TabsLeftBtn", tabRowHost.transform, btnSpr, uiFont, "<", 16f, goldHi, out TMP_Text leftLbl);
            leftLbl.fontSize = 9.0f;
            var tlRt = tabsLeftBtn.GetComponent<RectTransform>();
            tlRt.anchorMin = new Vector2(0f, 0f); tlRt.anchorMax = new Vector2(0f, 1f); tlRt.pivot = new Vector2(0f, 0.5f);
            tlRt.offsetMin = Vector2.zero; tlRt.offsetMax = new Vector2(16f, 0f);

            var tabsRightBtn = FantasyUIPrefabBuilder.CreateUiButton("TabsRightBtn", tabRowHost.transform, btnSpr, uiFont, ">", 16f, goldHi, out TMP_Text rightLbl);
            rightLbl.fontSize = 9.0f;
            var trRt = tabsRightBtn.GetComponent<RectTransform>();
            trRt.anchorMin = new Vector2(1f, 0f); trRt.anchorMax = new Vector2(1f, 1f); trRt.pivot = new Vector2(1f, 0.5f);
            trRt.offsetMin = new Vector2(-16f, 0f); trRt.offsetMax = Vector2.zero;

            var tabScrollGo = new GameObject("TabsScroll", typeof(RectTransform));
            tabScrollGo.transform.SetParent(tabRowHost.transform, false);
            var tsRt = tabScrollGo.GetComponent<RectTransform>();
            tsRt.anchorMin = Vector2.zero; tsRt.anchorMax = Vector2.one;
            tsRt.offsetMin = new Vector2(18f, 0f); tsRt.offsetMax = new Vector2(-18f, 0f);
            tabScrollGo.AddComponent<RectMask2D>();

            var tabContainer = new GameObject("TabsContainer", typeof(RectTransform));
            tabContainer.transform.SetParent(tabScrollGo.transform, false);
            var tabRt = tabContainer.GetComponent<RectTransform>();
            tabRt.anchorMin = new Vector2(0f, 0f); tabRt.anchorMax = new Vector2(0f, 1f); tabRt.pivot = new Vector2(0f, 0.5f);
            tabRt.anchoredPosition = Vector2.zero; tabRt.sizeDelta = Vector2.zero;
            var tabHlg = tabContainer.AddComponent<HorizontalLayoutGroup>();
            tabHlg.spacing = 3f;
            tabHlg.childControlWidth = true; tabHlg.childControlHeight = true;
            tabHlg.childForceExpandWidth = false; tabHlg.childForceExpandHeight = false;
            tabContainer.AddComponent<ContentSizeFitter>().horizontalFit = ContentSizeFitter.FitMode.PreferredSize;

            var tabScroll = tabScrollGo.AddComponent<ScrollRect>();
            tabScroll.viewport = tsRt;
            tabScroll.content = tabRt;
            tabScroll.horizontal = true; tabScroll.vertical = false; tabScroll.scrollSensitivity = 16f;

            // Spectator Inner Thought Per-AI Filter Bar (shown only on 'Nội tâm' tab!)
            var filterBar = new GameObject("ThoughtFilterBar", typeof(RectTransform));
            filterBar.transform.SetParent(win.transform, false);
            var fbRt = filterBar.GetComponent<RectTransform>();
            fbRt.anchorMin = new Vector2(0f, 1f); fbRt.anchorMax = new Vector2(1f, 1f); fbRt.pivot = new Vector2(0.5f, 1f);
            fbRt.anchoredPosition = new Vector2(-3f, -56f);
            fbRt.sizeDelta = new Vector2(-14f, 20f);
            var fbHlg = filterBar.AddComponent<HorizontalLayoutGroup>();
            fbHlg.spacing = 3f; fbHlg.childAlignment = TextAnchor.MiddleLeft;
            fbHlg.childControlWidth = true; fbHlg.childControlHeight = true;
            fbHlg.childForceExpandWidth = true; fbHlg.childForceExpandHeight = false;

            string[] filterLabels = { "Tất cả", "Bíp", "Cọc", "Mưu", "Keo" };
            var filterBtns = new Button[filterLabels.Length];
            var filterImgs = new Image[filterLabels.Length];
            for (int f = 0; f < filterLabels.Length; f++)
            {
                float w = f == 0 ? 46f : 34f;
                var fb = FantasyUIPrefabBuilder.CreateUiButton($"Filter_{f}", filterBar.transform, btnSpr, uiFont, filterLabels[f], w, parchment, out TMP_Text flbl);
                flbl.fontSize = 8.4f;
                filterBtns[f] = fb;
                filterImgs[f] = fb.GetComponent<Image>();
            }
            filterBar.SetActive(false);

            // Recessed Full-Height ScrollRect for Messages (RectMask2D prevents top text bleed into tabs!)
            var scrollGo = new GameObject("MessagesScroll", typeof(RectTransform));
            scrollGo.transform.SetParent(win.transform, false);
            var scrollRt = scrollGo.GetComponent<RectTransform>();
            scrollRt.anchorMin = Vector2.zero; scrollRt.anchorMax = Vector2.one;
            scrollRt.offsetMin = new Vector2(5f, 6f);
            scrollRt.offsetMax = new Vector2(-11f, -58f);
            var scrollBg = scrollGo.AddComponent<Image>();
            scrollBg.color = new Color(0.045f, 0.036f, 0.080f, 0.92f);

            var viewport = new GameObject("Viewport", typeof(RectTransform));
            viewport.transform.SetParent(scrollGo.transform, false);
            FantasyUIPrefabBuilder.StretchFull(viewport.GetComponent<RectTransform>(), 2, 2, 2, 2);
            viewport.AddComponent<RectMask2D>();

            var content = new GameObject("Content", typeof(RectTransform));
            content.transform.SetParent(viewport.transform, false);
            var contentRt = content.GetComponent<RectTransform>();
            contentRt.anchorMin = new Vector2(0f, 1f); contentRt.anchorMax = new Vector2(1f, 1f); contentRt.pivot = new Vector2(0.5f, 1f);
            contentRt.anchoredPosition = Vector2.zero; contentRt.sizeDelta = Vector2.zero;

            var cvlg = content.AddComponent<VerticalLayoutGroup>();
            cvlg.spacing = 3f; cvlg.padding = new RectOffset(1, 1, 2, 4);
            cvlg.childControlWidth = true; cvlg.childControlHeight = true;
            cvlg.childForceExpandWidth = true; cvlg.childForceExpandHeight = false;
            content.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            var scroll = scrollGo.AddComponent<ScrollRect>();
            scroll.viewport = viewport.GetComponent<RectTransform>();
            scroll.content = contentRt;
            scroll.horizontal = false; scroll.vertical = true; scroll.scrollSensitivity = 22f;

            // Full-Height Right-Edge Horizontal Resize Splitter (drag left/right anywhere along right border!)
            var splitterGo = new GameObject("RightEdgeResizeSplitter", typeof(RectTransform));
            splitterGo.transform.SetParent(win.transform, false);
            var spRt = splitterGo.GetComponent<RectTransform>();
            spRt.anchorMin = new Vector2(1f, 0f); spRt.anchorMax = new Vector2(1f, 1f); spRt.pivot = new Vector2(1f, 0.5f);
            spRt.offsetMin = new Vector2(-9f, 2f); spRt.offsetMax = new Vector2(1f, -2f);
            var spHit = splitterGo.AddComponent<Image>();
            spHit.color = new Color(0.18f, 0.14f, 0.28f, 0.65f);
            spHit.raycastTarget = true;
            var resizeHandle = splitterGo.AddComponent<FloatingWindowResizeHandle>();
            resizeHandle.Wire(floatCtrl);

            // Visual golden vertical handle pill right in the center of the splitter
            var gripPill = new GameObject("ResizeGripPill", typeof(RectTransform));
            gripPill.transform.SetParent(splitterGo.transform, false);
            var gpRt = gripPill.GetComponent<RectTransform>();
            gpRt.anchorMin = new Vector2(0.5f, 0.5f); gpRt.anchorMax = new Vector2(0.5f, 0.5f); gpRt.pivot = new Vector2(0.5f, 0.5f);
            gpRt.anchoredPosition = Vector2.zero; gpRt.sizeDelta = new Vector2(3f, 44f);
            var gpImg = gripPill.AddComponent<Image>();
            gpImg.color = new Color(0.95f, 0.80f, 0.42f, 0.92f);
            gpImg.raycastTarget = false;

            var view = host.AddComponent<ChatWindowView>();
            view.Wire(floatCtrl, tabContainer.transform, content.transform, scroll, tabBtnPrefab, msgItemPrefab, closeBtn, null, filterBar, filterBtns, filterImgs, tabScroll, tabsLeftBtn, tabsRightBtn);
            win.SetActive(false);

            PrefabUtility.SaveAsPrefabAsset(host, $"{PrefabRoot}/UI/ChatWindow.prefab");
            return view;
        }

        private static GameObject CreateStageRoot(string name, Transform parent, float minX, float minY, float maxX, float maxY, Sprite panelSpr)
        {
            var root = new GameObject(name, typeof(RectTransform));
            root.transform.SetParent(parent, false);
            FantasyUIPrefabBuilder.SetAnchoredRect(root.GetComponent<RectTransform>(), minX, minY, maxX, maxY);

            var frame = root.AddComponent<Image>();
            frame.sprite = panelSpr; frame.type = Image.Type.Sliced; frame.color = Color.white;

            var solid = new GameObject("StageBackdrop", typeof(RectTransform));
            solid.transform.SetParent(root.transform, false);
            FantasyUIPrefabBuilder.StretchFull(solid.GetComponent<RectTransform>(), 3, 3, 3, 3);
            solid.AddComponent<LayoutElement>().ignoreLayout = true;
            var sImg = solid.AddComponent<Image>();
            sImg.color = new Color(0.078f, 0.098f, 0.145f, 0.945f);
            sImg.raycastTarget = false;

            return root;
        }
    }
}

using System;
using System.Collections.Generic;
using System.Globalization;
using HeroPlanner.Core.Calculation;
using HeroPlanner.Core.Models;
using TaleWorlds.CampaignSystem.ViewModelCollection.CharacterDeveloper;
using TaleWorlds.Engine.GauntletUI;
using TaleWorlds.GauntletUI;
using TaleWorlds.GauntletUI.BaseTypes;
using TaleWorlds.GauntletUI.Layout;
using TaleWorlds.Library;
using TaleWorlds.MountAndBlade.GauntletUI.Widgets.CharacterDeveloper;
using TaleWorlds.TwoDimension;

namespace HeroPlanner.UI.Anchoring
{
    /// <summary>
    /// Modifies vanilla CharacterDeveloper GauntletUI widgets directly in-place (brush swap on perk shields,
    /// brush swap on small/big focus pips, centered inline "3 +3" row on attribute tiles, and 3rd atmospheric blue
    /// planned progress zone on PerkSelectionBarWidget) so planned progression indicators blend seamlessly into
    /// Bannerlord's native screen without floating overlay boxes.
    /// Restores every modified vanilla widget cleanly on hero switch, deactivate, or dispose.
    /// </summary>
    internal sealed class NativeCharacterDeveloperPainter
    {
        private const string PlannedPerkBrushName = "HeroPlanner.PlannedPerkBrush";
        private const string ConflictPerkBrushName = "HeroPlanner.ConflictPerkBrush";
        private const string PlannedSmallPipBrushName = "HeroPlanner.SkillPoint.Small.Planned";
        private const string PlannedBigPipBrushName = "HeroPlanner.SkillPoint.Big.Planned";
        private const string PlannedBarFillBrushName = "HeroPlanner.ProgressBar.PlannedFill";
        private const string AttrInlineDeltaBrushName = "HeroPlanner.AttrInlineDelta.Text";
        private const string VanillaAttrLevelBrushName = "CharacterDeveloper.GridAttributeLevel.Text";
        private const string AttrRowWidgetId = "HeroPlannerAttrRow";
        private const string AttrBaseWidgetId = "HeroPlannerAttrBase";
        private const string AttrDeltaWidgetId = "HeroPlannerAttrDelta";
        private const string PlannedBarClipId = "HeroPlannerPlannedBarClip";
        private const string PlannedBarInnerId = "HeroPlannerPlannedBarInner";
        private const string PlannedBarLineId = "HeroPlannerPlannedBarLine";

        private sealed class SavedAttributeState
        {
            public TextWidget OriginalLevelWidget;
            public ListPanel InlineRow;
            public TextWidget BaseValueWidget;
            public TextWidget DeltaValueWidget;
            public bool IsModified;
        }

        private sealed class SavedBarState
        {
            public Widget ClipContainer;
            public BrushWidget InnerFill;
            public Widget CeilingLine;
        }

        private readonly Stack<Widget> _walkStack = new Stack<Widget>(256);
        private readonly Dictionary<PerkItemButtonWidget, Brush> _vanillaPerkBrushes =
            new Dictionary<PerkItemButtonWidget, Brush>();
        private readonly Dictionary<BrushWidget, Brush> _vanillaPipBrushes =
            new Dictionary<BrushWidget, Brush>();
        private readonly Dictionary<ButtonWidget, SavedAttributeState> _modifiedAttributes =
            new Dictionary<ButtonWidget, SavedAttributeState>();
        private readonly Dictionary<PerkSelectionBarWidget, SavedBarState> _modifiedBars =
            new Dictionary<PerkSelectionBarWidget, SavedBarState>();

        private UIContext _cachedUiContext;
        private Brush _plannedPerkBrush;
        private Brush _conflictPerkBrush;
        private Brush _plannedSmallPipBrush;
        private Brush _plannedBigPipBrush;
        private Brush _plannedBarFillBrush;
        private Brush _attrInlineDeltaBrush;
        private Brush _vanillaAttrLevelBrush;
        private Sprite _whiteSquareSprite;

        private DevelopmentPlan _activePlan;
        private HeroSnapshot _activeHeroSnapshot;
        private GameCatalog _activeCatalog;
        private bool _isPaintingEnabled;

        public void Sync(
            GauntletLayer vanillaLayer,
            HeroSnapshot heroSnapshot,
            IReadOnlyDictionary<string, int> displayedVanillaFocusBySkill,
            string inspectedSkillId,
            DevelopmentPlan activePlan,
            GameCatalog catalog,
            LearningProjection projection,
            ILearningRateEvaluator evaluator,
            bool shouldPaint)
        {
            if (!shouldPaint ||
                vanillaLayer == null ||
                heroSnapshot == null ||
                activePlan == null ||
                activePlan.IsEmpty ||
                catalog == null)
            {
                ClearAll();
                return;
            }

            var movieIdentifier = vanillaLayer.GetMovieIdentifier("CharacterDeveloper");
            Widget root = movieIdentifier?.Movie?.RootWidget;
            UIContext uiContext = vanillaLayer.UIContext;
            if (root == null || uiContext == null)
            {
                ClearAll();
                return;
            }

            EnsureBrushesResolved(uiContext);
            _activePlan = activePlan;
            _activeHeroSnapshot = heroSnapshot;
            _activeCatalog = catalog;
            _isPaintingEnabled = true;

            _walkStack.Clear();
            _walkStack.Push(root);

            while (_walkStack.Count > 0)
            {
                Widget current = _walkStack.Pop();
                if (current == null || current.IsHidden || !current.IsVisible)
                {
                    continue;
                }

                // 1. Native PerkSelectionBarWidget -> inject 3rd atmospheric blue planned zone after vanilla green bar
                // (Do NOT continue: must descend into children to also paint PerkItemButtonWidgets!)
                if (current is PerkSelectionBarWidget barWidget)
                {
                    if (current.IsRecursivelyVisible())
                    {
                        ApplyPlannedSkillBarZone(
                            barWidget,
                            inspectedSkillId,
                            heroSnapshot,
                            displayedVanillaFocusBySkill,
                            activePlan,
                            catalog,
                            projection,
                            evaluator);
                    }
                }

                // 2. Native PerkItemButtonWidget -> swap PerkVisualWidgetParent.Brush directly
                if (current is PerkItemButtonWidget perkWidget)
                {
                    if (current.IsRecursivelyVisible())
                    {
                        ApplySinglePerkWidget(perkWidget);
                    }

                    continue;
                }

                // 2. Native SkillGridItemButtonWidget -> swap small focus pip brushes inside its SkillPointsContainerListPanel
                if (current is SkillGridItemButtonWidget)
                {
                    if (current.IsRecursivelyVisible() &&
                        CharacterDeveloperWidgetInspector.TryGetBoundViewModel<SkillVM>(current, out SkillVM skillVm) &&
                        skillVm?.Skill != null &&
                        !string.IsNullOrEmpty(skillVm.Skill.StringId))
                    {
                        SkillPointsContainerListPanel pipPanel = FindFirstFocusPanelInSubtree(current);
                        if (pipPanel != null)
                        {
                            string skillId = skillVm.Skill.StringId;
                            int actualFocus = ResolveDisplayedFocus(skillId, heroSnapshot, displayedVanillaFocusBySkill, pipPanel);
                            int plannedTarget = activePlan.GetFocusTarget(skillId);
                            ApplyFocusPips(pipPanel, actualFocus, plannedTarget, _plannedSmallPipBrush);
                        }
                    }

                    // Do not descend into SkillGridItemButtonWidget so its panel is not confused with the center detail panel
                    continue;
                }

                // 3. Center detail SkillPointsContainerListPanel (not inside a SkillGridItemButtonWidget)
                if (current is SkillPointsContainerListPanel detailPanel)
                {
                    if (current.IsRecursivelyVisible())
                    {
                        int actualFocus = !string.IsNullOrEmpty(inspectedSkillId)
                            ? ResolveDisplayedFocus(inspectedSkillId, heroSnapshot, displayedVanillaFocusBySkill, detailPanel)
                            : detailPanel.CurrentFocusLevel;
                        int plannedTarget = !string.IsNullOrEmpty(inspectedSkillId)
                            ? activePlan.GetFocusTarget(inspectedSkillId)
                            : 0;
                        ApplyFocusPips(detailPanel, actualFocus, plannedTarget, _plannedBigPipBrush);
                    }

                    continue;
                }

                // 4. Native AttributeListItem ButtonWidget -> embed inline "2 +2" natively
                if (current is ButtonWidget attrButton &&
                    CharacterDeveloperWidgetInspector.TryGetBoundViewModel<CharacterAttributeItemVM>(current, out CharacterAttributeItemVM attrVm) &&
                    attrVm?.AttributeType != null &&
                    !string.IsNullOrEmpty(attrVm.AttributeType.StringId))
                {
                    if (current.IsRecursivelyVisible())
                    {
                        string attrId = attrVm.AttributeType.StringId;
                        int actualAttr = Math.Max(heroSnapshot.GetAttribute(attrId), attrVm.AttributeValue);
                        int plannedTarget = activePlan.GetAttributeTarget(attrId);
                        ApplyAttributeInlineDelta(attrButton, actualAttr, plannedTarget - actualAttr);
                    }

                    continue;
                }

                int childCount = current.ChildCount;
                for (int i = childCount - 1; i >= 0; i--)
                {
                    Widget child = current.GetChild(i);
                    if (child != null && !child.IsHidden && child.IsVisible)
                    {
                        _walkStack.Push(child);
                    }
                }
            }
        }

        /// <summary>
        /// Harmony postfix callback from PerkItemButtonWidget.UpdatePerkStateVisual(int).
        /// Records the fresh vanilla brush and immediately reapplies HeroPlanner's tint if active.
        /// </summary>
        public void OnVanillaPerkVisualUpdated(PerkItemButtonWidget perkWidget)
        {
            if (perkWidget == null || perkWidget.PerkVisualWidgetParent == null)
            {
                return;
            }

            Brush vanillaBrush = perkWidget.PerkVisualWidgetParent.ReadOnlyBrush;
            if (vanillaBrush != null && !IsHeroPlannerBrush(vanillaBrush))
            {
                _vanillaPerkBrushes[perkWidget] = vanillaBrush;
            }

            if (_isPaintingEnabled)
            {
                if (_cachedUiContext == null && perkWidget.Context != null)
                {
                    EnsureBrushesResolved(perkWidget.Context);
                }

                ApplySinglePerkWidget(perkWidget);
            }
        }

        public void ClearAll()
        {
            _isPaintingEnabled = false;
            _activePlan = null;
            _activeHeroSnapshot = null;
            _activeCatalog = null;

            foreach (var kvp in _vanillaPerkBrushes)
            {
                PerkItemButtonWidget perkWidget = kvp.Key;
                Brush origBrush = kvp.Value;
                if (perkWidget?.PerkVisualWidgetParent != null && origBrush != null)
                {
                    if (!ReferenceEquals(perkWidget.PerkVisualWidgetParent.ReadOnlyBrush, origBrush))
                    {
                        perkWidget.PerkVisualWidgetParent.Brush = origBrush;
                    }
                }
            }

            _vanillaPerkBrushes.Clear();

            foreach (var kvp in _vanillaPipBrushes)
            {
                BrushWidget pip = kvp.Key;
                Brush origBrush = kvp.Value;
                if (pip != null && origBrush != null)
                {
                    if (!ReferenceEquals(pip.ReadOnlyBrush, origBrush))
                    {
                        pip.Brush = origBrush;
                        pip.RegisterBrushStatesOfWidget();
                        RestorePipState(pip);
                    }
                }
            }

            _vanillaPipBrushes.Clear();

            foreach (var kvp in _modifiedAttributes)
            {
                RestoreAttributeState(kvp.Value);
            }

            _modifiedAttributes.Clear();

            foreach (var kvp in _modifiedBars)
            {
                HideBarOverlay(kvp.Value);
            }

            _modifiedBars.Clear();
        }

        private void EnsureBrushesResolved(UIContext uiContext)
        {
            if (ReferenceEquals(_cachedUiContext, uiContext) &&
                _plannedPerkBrush != null &&
                _conflictPerkBrush != null &&
                _plannedSmallPipBrush != null &&
                _plannedBigPipBrush != null &&
                _plannedBarFillBrush != null &&
                _attrInlineDeltaBrush != null &&
                _vanillaAttrLevelBrush != null &&
                _whiteSquareSprite != null)
            {
                return;
            }

            _cachedUiContext = uiContext;
            _plannedPerkBrush = uiContext.GetBrush(PlannedPerkBrushName);
            _conflictPerkBrush = uiContext.GetBrush(ConflictPerkBrushName);
            _plannedSmallPipBrush = uiContext.GetBrush(PlannedSmallPipBrushName);
            _plannedBigPipBrush = uiContext.GetBrush(PlannedBigPipBrushName);
            _plannedBarFillBrush = uiContext.GetBrush(PlannedBarFillBrushName);
            _attrInlineDeltaBrush = uiContext.GetBrush(AttrInlineDeltaBrushName);
            _vanillaAttrLevelBrush = uiContext.GetBrush(VanillaAttrLevelBrushName);
            _whiteSquareSprite = uiContext.SpriteData?.GetSprite("BlankWhiteSquare");
        }

        private bool IsHeroPlannerBrush(Brush brush)
        {
            if (brush == null)
            {
                return false;
            }

            if (ReferenceEquals(brush, _plannedPerkBrush) ||
                ReferenceEquals(brush, _conflictPerkBrush) ||
                ReferenceEquals(brush, _plannedSmallPipBrush) ||
                ReferenceEquals(brush, _plannedBigPipBrush) ||
                ReferenceEquals(brush, _attrInlineDeltaBrush))
            {
                return true;
            }

            string name = brush.Name;
            return !string.IsNullOrEmpty(name) &&
                   name.StartsWith("HeroPlanner.", StringComparison.Ordinal);
        }

        private void ApplySinglePerkWidget(PerkItemButtonWidget perkWidget)
        {
            BrushWidget visualParent = perkWidget?.PerkVisualWidgetParent;
            if (visualParent == null)
            {
                return;
            }

            Brush currentBrush = visualParent.ReadOnlyBrush;
            if (currentBrush != null && !IsHeroPlannerBrush(currentBrush))
            {
                _vanillaPerkBrushes[perkWidget] = currentBrush;
            }

            if (!CharacterDeveloperWidgetInspector.TryGetBoundViewModel<PerkVM>(perkWidget, out PerkVM perkVm) ||
                perkVm?.Perk == null ||
                string.IsNullOrEmpty(perkVm.Perk.StringId))
            {
                return;
            }

            string perkId = perkVm.Perk.StringId;
            bool shouldTint = _isPaintingEnabled &&
                              _activePlan != null &&
                              !_activePlan.IsEmpty &&
                              _activeHeroSnapshot != null &&
                              _activeCatalog != null &&
                              _activePlan.HasPerk(perkId) &&
                              !_activeHeroSnapshot.HasPerk(perkId);

            if (shouldTint)
            {
                PerkDefinition perkDef = _activeCatalog.GetPerk(perkId);
                bool isConflict = perkDef != null &&
                                  perkDef.HasAlternative &&
                                  _activeHeroSnapshot.HasPerk(perkDef.AlternativePerkId);

                Brush targetBrush = isConflict ? _conflictPerkBrush : _plannedPerkBrush;
                if (targetBrush != null && !ReferenceEquals(visualParent.ReadOnlyBrush, targetBrush))
                {
                    visualParent.Brush = targetBrush;
                }
            }
            else if (_vanillaPerkBrushes.TryGetValue(perkWidget, out Brush origBrush) &&
                     origBrush != null &&
                     !ReferenceEquals(visualParent.ReadOnlyBrush, origBrush))
            {
                visualParent.Brush = origBrush;
            }
        }

        private void ApplyFocusPips(
            SkillPointsContainerListPanel panel,
            int actualFocus,
            int plannedTarget,
            Brush plannedBrush)
        {
            int count = panel.ChildCount;
            for (int i = 0; i < count; i++)
            {
                if (!(panel.GetChild(i) is BrushWidget pip))
                {
                    continue;
                }

                Brush currentBrush = pip.ReadOnlyBrush;
                if (currentBrush != null && !IsHeroPlannerBrush(currentBrush) && !_vanillaPipBrushes.ContainsKey(pip))
                {
                    _vanillaPipBrushes[pip] = currentBrush;
                }

                bool isPlannedExtra = i >= actualFocus && i < plannedTarget;
                if (isPlannedExtra && plannedBrush != null)
                {
                    if (!ReferenceEquals(pip.ReadOnlyBrush, plannedBrush))
                    {
                        pip.Brush = plannedBrush;
                        pip.RegisterBrushStatesOfWidget();
                        pip.SetState("Empty");
                    }
                }
                else if (_vanillaPipBrushes.TryGetValue(pip, out Brush origBrush) &&
                         origBrush != null &&
                         !ReferenceEquals(pip.ReadOnlyBrush, origBrush))
                {
                    pip.Brush = origBrush;
                    pip.RegisterBrushStatesOfWidget();
                    pip.SetState(i < panel.CurrentFocusLevel ? "Full" : "Empty");
                }
            }
        }

        private void ApplyAttributeInlineDelta(ButtonWidget attrButton, int actualAttr, int delta)
        {
            if (!_modifiedAttributes.TryGetValue(attrButton, out SavedAttributeState state))
            {
                TextWidget levelWidget = FindAttributeLevelTextWidget(attrButton);
                if (levelWidget == null)
                {
                    return;
                }

                ListPanel existingRow = FindChildById<ListPanel>(attrButton, AttrRowWidgetId);
                TextWidget existingBase = existingRow != null
                    ? FindChildById<TextWidget>(existingRow, AttrBaseWidgetId)
                    : null;
                TextWidget existingDelta = existingRow != null
                    ? FindChildById<TextWidget>(existingRow, AttrDeltaWidgetId)
                    : null;

                state = new SavedAttributeState
                {
                    OriginalLevelWidget = levelWidget,
                    InlineRow = existingRow,
                    BaseValueWidget = existingBase,
                    DeltaValueWidget = existingDelta,
                    IsModified = false
                };
                _modifiedAttributes[attrButton] = state;
            }

            if (delta <= 0)
            {
                RestoreAttributeState(state);
                return;
            }

            if (state.InlineRow == null || state.BaseValueWidget == null || state.DeltaValueWidget == null)
            {
                var row = new ListPanel(attrButton.Context)
                {
                    Id = AttrRowWidgetId,
                    WidthSizePolicy = SizePolicy.CoverChildren,
                    HeightSizePolicy = SizePolicy.CoverChildren,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Bottom,
                    MarginBottom = 10f,
                    DoNotAcceptEvents = true,
                    DoNotPassEventsToChildren = true
                };
                row.StackLayout.LayoutMethod = LayoutMethod.HorizontalLeftToRight;

                var baseWidget = new TextWidget(attrButton.Context)
                {
                    Id = AttrBaseWidgetId,
                    WidthSizePolicy = SizePolicy.CoverChildren,
                    HeightSizePolicy = SizePolicy.CoverChildren,
                    VerticalAlignment = VerticalAlignment.Center,
                    MarginRight = 2f,
                    DoNotAcceptEvents = true
                };

                Brush baseBrush = _vanillaAttrLevelBrush ?? state.OriginalLevelWidget?.ReadOnlyBrush;
                if (baseBrush != null)
                {
                    baseWidget.Brush = baseBrush;
                }

                var deltaWidget = new TextWidget(attrButton.Context)
                {
                    Id = AttrDeltaWidgetId,
                    WidthSizePolicy = SizePolicy.CoverChildren,
                    HeightSizePolicy = SizePolicy.CoverChildren,
                    VerticalAlignment = VerticalAlignment.Center,
                    DoNotAcceptEvents = true
                };

                if (_attrInlineDeltaBrush != null)
                {
                    deltaWidget.Brush = _attrInlineDeltaBrush;
                }

                row.AddChild(baseWidget);
                row.AddChild(deltaWidget);
                attrButton.AddChild(row);

                state.InlineRow = row;
                state.BaseValueWidget = baseWidget;
                state.DeltaValueWidget = deltaWidget;
            }

            bool compact = actualAttr >= 10 || delta >= 10;
            int sharedFontSize = compact ? 22 : 28;

            if (state.OriginalLevelWidget.IsVisible)
            {
                state.OriginalLevelWidget.IsVisible = false;
            }

            TextWidget baseTxt = state.BaseValueWidget;
            string baseStr = actualAttr.ToString(CultureInfo.CurrentCulture);
            if (!string.Equals(baseTxt.Text, baseStr, StringComparison.Ordinal))
            {
                baseTxt.Text = baseStr;
            }

            if (baseTxt.IsDisabled != state.OriginalLevelWidget.IsDisabled)
            {
                baseTxt.IsDisabled = state.OriginalLevelWidget.IsDisabled;
            }

            if (baseTxt.ReadOnlyBrush.FontSize != sharedFontSize)
            {
                baseTxt.Brush.FontSize = sharedFontSize;
            }

            if (baseTxt.ReadOnlyBrush.TextHorizontalAlignment != TextHorizontalAlignment.Right)
            {
                baseTxt.Brush.TextHorizontalAlignment = TextHorizontalAlignment.Right;
            }

            if (baseTxt.ReadOnlyBrush.TextVerticalAlignment != TextVerticalAlignment.Center)
            {
                baseTxt.Brush.TextVerticalAlignment = TextVerticalAlignment.Center;
            }

            TextWidget deltaTxt = state.DeltaValueWidget;
            string deltaStr = "+" + delta.ToString(CultureInfo.CurrentCulture);
            if (!string.Equals(deltaTxt.Text, deltaStr, StringComparison.Ordinal))
            {
                deltaTxt.Text = deltaStr;
            }

            if (deltaTxt.ReadOnlyBrush.FontSize != sharedFontSize)
            {
                deltaTxt.Brush.FontSize = sharedFontSize;
            }

            if (deltaTxt.ReadOnlyBrush.TextHorizontalAlignment != TextHorizontalAlignment.Left)
            {
                deltaTxt.Brush.TextHorizontalAlignment = TextHorizontalAlignment.Left;
            }

            if (deltaTxt.ReadOnlyBrush.TextVerticalAlignment != TextVerticalAlignment.Center)
            {
                deltaTxt.Brush.TextVerticalAlignment = TextVerticalAlignment.Center;
            }

            if (!state.InlineRow.IsVisible)
            {
                state.InlineRow.IsVisible = true;
            }

            state.IsModified = true;
        }

        private static void RestoreAttributeState(SavedAttributeState state)
        {
            if (state == null)
            {
                return;
            }

            if (state.InlineRow != null && state.InlineRow.IsVisible)
            {
                state.InlineRow.IsVisible = false;
            }

            if (state.OriginalLevelWidget != null && !state.OriginalLevelWidget.IsVisible)
            {
                state.OriginalLevelWidget.IsVisible = true;
            }

            state.IsModified = false;
        }

        private static int ResolveDisplayedFocus(
            string skillId,
            HeroSnapshot heroSnapshot,
            IReadOnlyDictionary<string, int> displayedVanillaFocusBySkill,
            SkillPointsContainerListPanel panel)
        {
            int actualFocus = heroSnapshot.GetFocus(skillId);
            if (displayedVanillaFocusBySkill != null &&
                displayedVanillaFocusBySkill.TryGetValue(skillId, out int shownFocus) &&
                shownFocus > actualFocus)
            {
                actualFocus = shownFocus;
            }

            if (panel != null && panel.CurrentFocusLevel > actualFocus)
            {
                actualFocus = panel.CurrentFocusLevel;
            }

            return Math.Max(0, actualFocus);
        }

        private static SkillPointsContainerListPanel FindFirstFocusPanelInSubtree(Widget root)
        {
            var stack = new Stack<Widget>(16);
            stack.Push(root);
            while (stack.Count > 0)
            {
                Widget w = stack.Pop();
                if (w == null || w.IsHidden || !w.IsVisible)
                {
                    continue;
                }

                if (w is SkillPointsContainerListPanel panel)
                {
                    return panel;
                }

                int childCount = w.ChildCount;
                for (int i = childCount - 1; i >= 0; i--)
                {
                    Widget child = w.GetChild(i);
                    if (child != null && !child.IsHidden && child.IsVisible)
                    {
                        stack.Push(child);
                    }
                }
            }

            return null;
        }

        private static TextWidget FindAttributeLevelTextWidget(ButtonWidget attrButton)
        {
            TextWidget fallback = null;
            int seenCount = 0;
            int count = attrButton.ChildCount;
            for (int i = 0; i < count; i++)
            {
                if (!(attrButton.GetChild(i) is TextWidget tw) ||
                    string.Equals(tw.Id, AttrDeltaWidgetId, StringComparison.Ordinal))
                {
                    continue;
                }

                seenCount++;
                if (tw.VerticalAlignment == VerticalAlignment.Bottom)
                {
                    return tw;
                }

                if (seenCount == 2)
                {
                    fallback = tw;
                }
            }

            return fallback;
        }

        private static TWidget FindChildById<TWidget>(Widget parent, string id)
            where TWidget : Widget
        {
            int count = parent.ChildCount;
            for (int i = 0; i < count; i++)
            {
                if (parent.GetChild(i) is TWidget child &&
                    string.Equals(child.Id, id, StringComparison.Ordinal))
                {
                    return child;
                }
            }

            return null;
        }

        private void ApplyPlannedSkillBarZone(
            PerkSelectionBarWidget barWidget,
            string inspectedSkillId,
            HeroSnapshot heroSnapshot,
            IReadOnlyDictionary<string, int> displayedVanillaFocusBySkill,
            DevelopmentPlan activePlan,
            GameCatalog catalog,
            LearningProjection projection,
            ILearningRateEvaluator evaluator)
        {
            if (!_modifiedBars.TryGetValue(barWidget, out SavedBarState state))
            {
                Widget existingClip = FindChildById<Widget>(barWidget, PlannedBarClipId);
                BrushWidget existingInner = existingClip != null
                    ? FindChildById<BrushWidget>(existingClip, PlannedBarInnerId)
                    : null;
                Widget existingLine = FindChildById<Widget>(barWidget, PlannedBarLineId);

                state = new SavedBarState
                {
                    ClipContainer = existingClip,
                    InnerFill = existingInner,
                    CeilingLine = existingLine
                };
                _modifiedBars[barWidget] = state;
            }

            if (string.IsNullOrEmpty(inspectedSkillId) ||
                heroSnapshot == null ||
                activePlan == null ||
                catalog == null ||
                projection == null ||
                evaluator == null ||
                _plannedBarFillBrush == null)
            {
                HideBarOverlay(state);
                return;
            }

            var actualAttrs = new Dictionary<string, int>(catalog.Attributes.Count, StringComparer.Ordinal);
            for (int i = 0; i < catalog.Attributes.Count; i++)
            {
                string attrId = catalog.Attributes[i].Id;
                actualAttrs[attrId] = heroSnapshot.GetAttribute(attrId);
            }

            int actualFocus = ResolveDisplayedFocus(inspectedSkillId, heroSnapshot, displayedVanillaFocusBySkill, panel: null);
            int actualLevel = Math.Max(heroSnapshot.GetSkillValue(inspectedSkillId), barWidget.Level);
            int actualCeiling = projection.GetSkillCeiling(
                inspectedSkillId,
                actualAttrs,
                actualFocus,
                actualLevel,
                catalog,
                evaluator);

            ProjectedStats projected = projection.GetProjectedStats(activePlan, catalog, heroSnapshot);
            int plannedCeiling = projection.GetSkillCeiling(
                inspectedSkillId,
                projected.Attributes,
                Math.Max(actualFocus, projected.GetFocus(inspectedSkillId)),
                Math.Max(actualLevel, projected.GetStartingSkillLevel(inspectedSkillId)),
                catalog,
                evaluator);

            bool hasPlannedPerkInSkill = false;
            for (int i = 0; i < activePlan.PerkIds.Count; i++)
            {
                string perkId = activePlan.PerkIds[i];
                if (heroSnapshot.HasPerk(perkId))
                {
                    continue;
                }

                PerkDefinition p = catalog.GetPerk(perkId);
                if (p != null && string.Equals(p.SkillId, inspectedSkillId, StringComparison.Ordinal))
                {
                    hasPlannedPerkInSkill = true;
                    break;
                }
            }

            if (plannedCeiling <= actualCeiling && !hasPlannedPerkInSkill)
            {
                HideBarOverlay(state);
                return;
            }

            float barWidth = barWidget.Size.X > 1f && barWidget.Context != null && barWidget.Context.InverseScale > 0f
                ? barWidget.Size.X * barWidget.Context.InverseScale
                : (barWidget.SuggestedWidth > 1f ? barWidget.SuggestedWidth : 1000f);
            float maxScale = Math.Max(1f, barWidget.MaxLevel + 25f);
            float levelX = Clamp((barWidget.Level / maxScale) * barWidth, 0f, barWidth);
            float greenEndX = Clamp((barWidget.FullLearningRateLevel / maxScale) * barWidth, 0f, barWidth);
            float blueStartX = Math.Max(levelX, greenEndX);
            float ceilingX = Clamp((plannedCeiling / maxScale) * barWidth, 0f, barWidth);
            float blueWidth = Math.Max(0f, ceilingX - blueStartX);

            if (blueWidth <= 0.5f)
            {
                HideBarOverlay(state);
                return;
            }

            if (state.ClipContainer == null || state.InnerFill == null)
            {
                int insertIndex = 2;
                if (barWidget.FullLearningRateClip != null)
                {
                    int greenIdx = barWidget.GetChildIndex(barWidget.FullLearningRateClip);
                    if (greenIdx >= 0)
                    {
                        insertIndex = greenIdx + 1;
                    }
                }

                if (insertIndex > barWidget.ChildCount)
                {
                    insertIndex = barWidget.ChildCount;
                }

                var clip = new Widget(barWidget.Context)
                {
                    Id = PlannedBarClipId,
                    WidthSizePolicy = SizePolicy.Fixed,
                    HeightSizePolicy = SizePolicy.StretchToParent,
                    HorizontalAlignment = HorizontalAlignment.Left,
                    ClipContents = true,
                    IsEnabled = false,
                    DoNotAcceptEvents = true,
                    DoNotPassEventsToChildren = true
                };

                var inner = new BrushWidget(barWidget.Context)
                {
                    Id = PlannedBarInnerId,
                    WidthSizePolicy = SizePolicy.Fixed,
                    HeightSizePolicy = SizePolicy.StretchToParent,
                    HorizontalAlignment = HorizontalAlignment.Left,
                    Brush = _plannedBarFillBrush,
                    IsEnabled = false,
                    DoNotAcceptEvents = true
                };

                clip.AddChild(inner);
                barWidget.AddChildAtIndex(clip, insertIndex);

                Widget line = null;
                if (_whiteSquareSprite != null)
                {
                    line = new Widget(barWidget.Context)
                    {
                        Id = PlannedBarLineId,
                        WidthSizePolicy = SizePolicy.Fixed,
                        HeightSizePolicy = SizePolicy.StretchToParent,
                        SuggestedWidth = 2f,
                        HorizontalAlignment = HorizontalAlignment.Left,
                        Sprite = _whiteSquareSprite,
                        Color = Color.FromUint(0xFF439EFF),
                        AlphaFactor = 0.8f,
                        IsEnabled = false,
                        DoNotAcceptEvents = true
                    };
                    barWidget.AddChildAtIndex(line, insertIndex + 1);
                }

                state.ClipContainer = clip;
                state.InnerFill = inner;
                state.CeilingLine = line;
            }

            if (Math.Abs(state.ClipContainer.PositionXOffset - blueStartX) > 0.1f)
            {
                state.ClipContainer.PositionXOffset = blueStartX;
            }

            if (Math.Abs(state.ClipContainer.SuggestedWidth - blueWidth) > 0.1f)
            {
                state.ClipContainer.SuggestedWidth = blueWidth;
            }

            if (Math.Abs(state.InnerFill.SuggestedWidth - barWidth) > 0.1f)
            {
                state.InnerFill.SuggestedWidth = barWidth;
            }

            float innerOffset = -blueStartX;
            if (Math.Abs(state.InnerFill.PositionXOffset - innerOffset) > 0.1f)
            {
                state.InnerFill.PositionXOffset = innerOffset;
            }

            if (!state.ClipContainer.IsVisible)
            {
                state.ClipContainer.IsVisible = true;
            }

            if (state.CeilingLine != null)
            {
                float lineX = Clamp(ceilingX, 0f, Math.Max(0f, barWidth - 2f));
                if (Math.Abs(state.CeilingLine.PositionXOffset - lineX) > 0.1f)
                {
                    state.CeilingLine.PositionXOffset = lineX;
                }

                if (!state.CeilingLine.IsVisible)
                {
                    state.CeilingLine.IsVisible = true;
                }
            }
        }

        private static void HideBarOverlay(SavedBarState state)
        {
            if (state == null)
            {
                return;
            }

            if (state.ClipContainer != null && state.ClipContainer.IsVisible)
            {
                state.ClipContainer.IsVisible = false;
            }

            if (state.CeilingLine != null && state.CeilingLine.IsVisible)
            {
                state.CeilingLine.IsVisible = false;
            }
        }

        private static float Clamp(float value, float min, float max)
        {
            if (max < min)
            {
                return min;
            }

            if (value < min)
            {
                return min;
            }

            if (value > max)
            {
                return max;
            }

            return value;
        }

        private static void RestorePipState(BrushWidget pip)
        {
            if (pip?.ParentWidget is SkillPointsContainerListPanel panel)
            {
                int count = panel.ChildCount;
                for (int i = 0; i < count; i++)
                {
                    if (ReferenceEquals(panel.GetChild(i), pip))
                    {
                        pip.SetState(i < panel.CurrentFocusLevel ? "Full" : "Empty");
                        break;
                    }
                }
            }
        }
    }
}

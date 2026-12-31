using System;
using System.Collections.Generic;
using System.Globalization;
using HeroPlanner.Core.Calculation;
using HeroPlanner.Core.Models;
using HeroPlanner.Localization;
using HeroPlanner.UI.Anchoring;
using TaleWorlds.Core.ViewModelCollection.Information;
using TaleWorlds.Library;
using TaleWorlds.Localization;

namespace HeroPlanner.UI.ViewModels
{
    public sealed class HeroPlannerOverlayVM : ViewModel
    {
        private readonly Action _onOpenPlan;
        private readonly Action _onResetCurrentBranch;
        private readonly Action _onRefreshStaleHero;

        private bool _isOverlayVisible = true;
        private float _openPlanX;
        private float _openPlanY;
        private bool _canOpenPlan = true;
        private bool _hasActivePlan;
        private bool _hasPlanWarning;
        private string _openPlanText = string.Empty;
        private HintViewModel _openPlanHint;

        private bool _isRequestInFlight;
        private string _pendingSaveText = string.Empty;

        private float _resetBranchX;
        private float _resetBranchY;
        private bool _canShowResetBranch;
        private bool _canClickResetBranch;
        private string _resetBranchText = string.Empty;
        private HintViewModel _resetBranchHint;

        private bool _hasStaleManualEdits;
        private string _staleManualWarningText = string.Empty;
        private string _refreshHeroText = string.Empty;

        private string _lastOpenPlanHintText = string.Empty;
        private string _lastResetBranchHintText = string.Empty;

        public HeroPlannerOverlayVM(
            Action onOpenPlan,
            Action onResetCurrentBranch,
            Action onRefreshStaleHero,
            Action<string> onConfirmOverlayReset,
            Action onCancelOverlayReset)
        {
            _onOpenPlan = onOpenPlan ?? throw new ArgumentNullException(nameof(onOpenPlan));
            _onResetCurrentBranch = onResetCurrentBranch ?? throw new ArgumentNullException(nameof(onResetCurrentBranch));
            _onRefreshStaleHero = onRefreshStaleHero ?? throw new ArgumentNullException(nameof(onRefreshStaleHero));

            ResetConfirm = new ResetConfirmVM(onConfirmOverlayReset, onCancelOverlayReset);
            _openPlanHint = new HintViewModel();
            _resetBranchHint = new HintViewModel();

            RefreshStaticTexts();
        }

        [DataSourceProperty]
        public bool IsOverlayVisible
        {
            get => _isOverlayVisible;
            set
            {
                if (_isOverlayVisible != value)
                {
                    _isOverlayVisible = value;
                    OnPropertyChangedWithValue(value, nameof(IsOverlayVisible));
                }
            }
        }

        [DataSourceProperty]
        public float OpenPlanX
        {
            get => _openPlanX;
            private set
            {
                if (Math.Abs(_openPlanX - value) >= 0.25f)
                {
                    _openPlanX = value;
                    OnPropertyChangedWithValue(value, nameof(OpenPlanX));
                }
            }
        }

        [DataSourceProperty]
        public float OpenPlanY
        {
            get => _openPlanY;
            private set
            {
                if (Math.Abs(_openPlanY - value) >= 0.25f)
                {
                    _openPlanY = value;
                    OnPropertyChangedWithValue(value, nameof(OpenPlanY));
                }
            }
        }

        [DataSourceProperty]
        public bool CanOpenPlan
        {
            get => _canOpenPlan;
            private set
            {
                if (_canOpenPlan != value)
                {
                    _canOpenPlan = value;
                    OnPropertyChangedWithValue(value, nameof(CanOpenPlan));
                }
            }
        }

        [DataSourceProperty]
        public bool HasActivePlan
        {
            get => _hasActivePlan;
            private set
            {
                if (_hasActivePlan != value)
                {
                    _hasActivePlan = value;
                    OnPropertyChangedWithValue(value, nameof(HasActivePlan));
                }
            }
        }

        [DataSourceProperty]
        public bool HasPlanWarning
        {
            get => _hasPlanWarning;
            private set
            {
                if (_hasPlanWarning != value)
                {
                    _hasPlanWarning = value;
                    OnPropertyChangedWithValue(value, nameof(HasPlanWarning));
                }
            }
        }

        [DataSourceProperty]
        public string OpenPlanText
        {
            get => _openPlanText;
            private set
            {
                if (_openPlanText != value)
                {
                    _openPlanText = value;
                    OnPropertyChangedWithValue(value, nameof(OpenPlanText));
                }
            }
        }

        [DataSourceProperty]
        public HintViewModel OpenPlanHint
        {
            get => _openPlanHint;
            private set
            {
                if (_openPlanHint != value)
                {
                    _openPlanHint = value;
                    OnPropertyChangedWithValue(value, nameof(OpenPlanHint));
                }
            }
        }

        [DataSourceProperty]
        public bool IsRequestInFlight
        {
            get => _isRequestInFlight;
            private set
            {
                if (_isRequestInFlight != value)
                {
                    _isRequestInFlight = value;
                    OnPropertyChangedWithValue(value, nameof(IsRequestInFlight));
                }
            }
        }

        [DataSourceProperty]
        public string PendingSaveText
        {
            get => _pendingSaveText;
            private set
            {
                if (_pendingSaveText != value)
                {
                    _pendingSaveText = value;
                    OnPropertyChangedWithValue(value, nameof(PendingSaveText));
                }
            }
        }

        [DataSourceProperty]
        public float ResetBranchX
        {
            get => _resetBranchX;
            private set
            {
                if (Math.Abs(_resetBranchX - value) >= 0.25f)
                {
                    _resetBranchX = value;
                    OnPropertyChangedWithValue(value, nameof(ResetBranchX));
                }
            }
        }

        [DataSourceProperty]
        public float ResetBranchY
        {
            get => _resetBranchY;
            private set
            {
                if (Math.Abs(_resetBranchY - value) >= 0.25f)
                {
                    _resetBranchY = value;
                    OnPropertyChangedWithValue(value, nameof(ResetBranchY));
                }
            }
        }

        [DataSourceProperty]
        public bool CanShowResetBranch
        {
            get => _canShowResetBranch;
            private set
            {
                if (_canShowResetBranch != value)
                {
                    _canShowResetBranch = value;
                    OnPropertyChangedWithValue(value, nameof(CanShowResetBranch));
                }
            }
        }

        [DataSourceProperty]
        public bool CanClickResetBranch
        {
            get => _canClickResetBranch;
            private set
            {
                if (_canClickResetBranch != value)
                {
                    _canClickResetBranch = value;
                    OnPropertyChangedWithValue(value, nameof(CanClickResetBranch));
                }
            }
        }

        [DataSourceProperty]
        public string ResetBranchText
        {
            get => _resetBranchText;
            private set
            {
                if (_resetBranchText != value)
                {
                    _resetBranchText = value;
                    OnPropertyChangedWithValue(value, nameof(ResetBranchText));
                }
            }
        }

        [DataSourceProperty]
        public HintViewModel ResetBranchHint
        {
            get => _resetBranchHint;
            private set
            {
                if (_resetBranchHint != value)
                {
                    _resetBranchHint = value;
                    OnPropertyChangedWithValue(value, nameof(ResetBranchHint));
                }
            }
        }

        [DataSourceProperty]
        public bool HasStaleManualEdits
        {
            get => _hasStaleManualEdits;
            private set
            {
                if (_hasStaleManualEdits != value)
                {
                    _hasStaleManualEdits = value;
                    OnPropertyChangedWithValue(value, nameof(HasStaleManualEdits));
                }
            }
        }

        [DataSourceProperty]
        public string StaleManualWarningText
        {
            get => _staleManualWarningText;
            private set
            {
                if (_staleManualWarningText != value)
                {
                    _staleManualWarningText = value;
                    OnPropertyChangedWithValue(value, nameof(StaleManualWarningText));
                }
            }
        }

        [DataSourceProperty]
        public string RefreshHeroText
        {
            get => _refreshHeroText;
            private set
            {
                if (_refreshHeroText != value)
                {
                    _refreshHeroText = value;
                    OnPropertyChangedWithValue(value, nameof(RefreshHeroText));
                }
            }
        }

        [DataSourceProperty]
        public ResetConfirmVM ResetConfirm { get; }

        public void ClearAllMarkers()
        {
            HasActivePlan = false;
            HasPlanWarning = false;
            CanShowResetBranch = false;
            CanClickResetBranch = false;
        }

        internal void SyncFromState(
            CharacterDeveloperAnchorSnapshot anchors,
            HeroSnapshot heroSnapshot,
            string inspectedSkillId,
            DevelopmentPlan activePlan,
            bool hasPlanWarning,
            string warningHintText,
            GameCatalog catalog,
            bool isBlocked,
            string blockDiagnostic,
            bool isRequestInFlight,
            bool hasStaleManualEdits,
            bool isEditorOpen,
            bool isVanillaPopupOpen)
        {
            IsRequestInFlight = isRequestInFlight;
            HasStaleManualEdits = !isEditorOpen && hasStaleManualEdits;

            bool showNormalOverlay = !isEditorOpen && !isVanillaPopupOpen;
            IsOverlayVisible = showNormalOverlay;

            // Anchor "Development Plan" button cleanly outside the curved right border of TopPanelParent (tabbar_long)
            if (anchors != null)
            {
                float viewW = anchors.LogicalViewportWidth > 100f ? anchors.LogicalViewportWidth : 1920f;
                float viewH = anchors.LogicalViewportHeight > 100f ? anchors.LogicalViewportHeight : 1080f;

                float openX;
                float openY = 14f;
                if (anchors.TopPanelParentRect.HasValue)
                {
                    AnchorRect topPanel = anchors.TopPanelParentRect.Value;
                    openX = topPanel.Right + 16f;
                }
                else if (anchors.DropdownParentRect.HasValue)
                {
                    AnchorRect dd = anchors.DropdownParentRect.Value;
                    openX = dd.Right + 240f;
                }
                else
                {
                    openX = viewW * 0.5f + 460f;
                }

                OpenPlanX = Clamp(openX, 12f, viewW - 246f);
                OpenPlanY = Clamp(openY, 6f, viewH - 54f);

                float resetX;
                float resetY;
                if (anchors.AddFocusContainerRect.HasValue)
                {
                    AnchorRect addFocus = anchors.AddFocusContainerRect.Value;
                    resetX = addFocus.Right + 12f;
                    resetY = addFocus.Y + (addFocus.Height - 40f) * 0.5f;
                }
                else if (anchors.PerkSelectionBarRect.HasValue)
                {
                    AnchorRect bar = anchors.PerkSelectionBarRect.Value;
                    resetX = bar.Right - 200f;
                    resetY = bar.Bottom + 10f;
                }
                else
                {
                    resetX = viewW * 0.5f + 220f;
                    resetY = viewH - 210f;
                }

                ResetBranchX = Clamp(resetX, 12f, viewW - 210f);
                ResetBranchY = Clamp(resetY, 60f, viewH - 56f);
            }

            CanOpenPlan = !isBlocked && !isRequestInFlight;
            HasPlanWarning = isBlocked || hasPlanWarning;
            HasActivePlan = !HasPlanWarning && activePlan != null && !activePlan.IsEmpty;

            string openHint;
            if (isBlocked)
            {
                openHint = !string.IsNullOrEmpty(blockDiagnostic)
                    ? blockDiagnostic
                    : HeroPlannerTexts.Localize("str_coop_heroplanner_coop_blocked");
            }
            else if (hasPlanWarning && !string.IsNullOrEmpty(warningHintText))
            {
                openHint = warningHintText;
            }
            else if (isRequestInFlight)
            {
                openHint = HeroPlannerTexts.Localize("str_coop_heroplanner_pending_save");
            }
            else if (HasActivePlan)
            {
                openHint = HeroPlannerTexts.Localize("str_coop_heroplanner_status_active");
            }
            else
            {
                openHint = HeroPlannerTexts.Localize("str_coop_heroplanner_status_none");
            }

            UpdateHint(ref _openPlanHint, ref _lastOpenPlanHintText, openHint, nameof(OpenPlanHint));

            if (!showNormalOverlay || heroSnapshot == null || activePlan == null || activePlan.IsEmpty || catalog == null || isBlocked)
            {
                CanShowResetBranch = false;
                CanClickResetBranch = false;
                return;
            }

            // "Reset Branch" button ONLY when inspected skill has at least one perk conflict
            bool inspectedHasConflict = false;
            if (!string.IsNullOrEmpty(inspectedSkillId))
            {
                IReadOnlyList<SkillConflictGroup> conflicts = ResetQuoteCalculator.FindConflicts(heroSnapshot, activePlan, catalog);
                for (int i = 0; i < conflicts.Count; i++)
                {
                    if (string.Equals(conflicts[i].SkillId, inspectedSkillId, StringComparison.Ordinal))
                    {
                        inspectedHasConflict = true;
                        break;
                    }
                }
            }

            CanShowResetBranch = inspectedHasConflict;
            CanClickResetBranch = inspectedHasConflict && !isRequestInFlight && !hasStaleManualEdits;

            if (inspectedHasConflict)
            {
                string skillName = catalog.GetSkill(inspectedSkillId)?.DisplayName ?? inspectedSkillId;
                int estPrice = ResetQuoteCalculator.CalculateResetPrice(heroSnapshot, inspectedSkillId);
                string resetHint = HeroPlannerTexts.Localize(
                    "str_coop_heroplanner_reset_branch_line",
                    new Dictionary<string, string>(StringComparer.Ordinal)
                    {
                        ["SKILL"] = skillName,
                        ["COST"] = estPrice.ToString(CultureInfo.CurrentCulture)
                    });
                UpdateHint(ref _resetBranchHint, ref _lastResetBranchHintText, resetHint, nameof(ResetBranchHint));
            }
        }

        public void ExecuteOpenPlan()
        {
            _onOpenPlan();
        }

        public void ExecuteResetCurrentBranch()
        {
            _onResetCurrentBranch();
        }

        public void ExecuteRefreshStaleHero()
        {
            _onRefreshStaleHero();
        }

        private void UpdateHint(ref HintViewModel field, ref string cachedText, string nextText, string propertyName)
        {
            string normalized = nextText ?? string.Empty;
            if (string.Equals(cachedText, normalized, StringComparison.Ordinal))
            {
                return;
            }

            cachedText = normalized;
            field = new HintViewModel(new TextObject("{=!}" + normalized));
            OnPropertyChangedWithValue(field, propertyName);
        }

        private void RefreshStaticTexts()
        {
            OpenPlanText = HeroPlannerTexts.Localize("str_coop_heroplanner_open_plan");
            ResetBranchText = HeroPlannerTexts.Localize("str_coop_heroplanner_reset_branch");
            PendingSaveText = HeroPlannerTexts.Localize("str_coop_heroplanner_pending_save");
            StaleManualWarningText = HeroPlannerTexts.Localize("str_coop_heroplanner_stale_manual_body");
            RefreshHeroText = HeroPlannerTexts.Localize("str_coop_heroplanner_refresh_hero");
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
    }
}

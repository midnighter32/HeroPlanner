using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using HeroPlanner.Adapters;
using HeroPlanner.Core.Calculation;
using HeroPlanner.Core.Library;
using HeroPlanner.Core.Models;
using HeroPlanner.Core.Serialization;
using HeroPlanner.Localization;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.CharacterDevelopment;
using TaleWorlds.CampaignSystem.ViewModelCollection;
using TaleWorlds.Core;
using TaleWorlds.Core.ViewModelCollection.Generic;
using TaleWorlds.Core.ViewModelCollection.Information;
using TaleWorlds.Library;
using TaleWorlds.Localization;

namespace HeroPlanner.UI.ViewModels
{
    public sealed class EditorFocusPipVM : ViewModel
    {
        private bool _isActual;
        private bool _isPlannedExtra;
        private bool _isEmpty;

        [DataSourceProperty]
        public bool IsActual
        {
            get => _isActual;
            set
            {
                if (_isActual != value)
                {
                    _isActual = value;
                    OnPropertyChangedWithValue(value, nameof(IsActual));
                }
            }
        }

        [DataSourceProperty]
        public bool IsPlannedExtra
        {
            get => _isPlannedExtra;
            set
            {
                if (_isPlannedExtra != value)
                {
                    _isPlannedExtra = value;
                    OnPropertyChangedWithValue(value, nameof(IsPlannedExtra));
                }
            }
        }

        [DataSourceProperty]
        public bool IsEmpty
        {
            get => _isEmpty;
            set
            {
                if (_isEmpty != value)
                {
                    _isEmpty = value;
                    OnPropertyChangedWithValue(value, nameof(IsEmpty));
                }
            }
        }

        public void SetState(bool isActual, bool isPlannedExtra)
        {
            IsActual = isActual;
            IsPlannedExtra = !isActual && isPlannedExtra;
            IsEmpty = !isActual && !isPlannedExtra;
        }
    }

    public sealed class EditorBarMilestoneVM : ViewModel
    {
        private string _levelText = string.Empty;
        private float _lineX;
        private float _labelX;

        public EditorBarMilestoneVM(int level, float lineX)
        {
            Update(level, lineX);
        }

        [DataSourceProperty]
        public string LevelText
        {
            get => _levelText;
            private set
            {
                if (!string.Equals(_levelText, value, StringComparison.Ordinal))
                {
                    _levelText = value;
                    OnPropertyChangedWithValue(value, nameof(LevelText));
                }
            }
        }

        [DataSourceProperty]
        public float LineX
        {
            get => _lineX;
            private set
            {
                if (Math.Abs(_lineX - value) >= 0.1f)
                {
                    _lineX = value;
                    OnPropertyChangedWithValue(value, nameof(LineX));
                }
            }
        }

        [DataSourceProperty]
        public float LabelX
        {
            get => _labelX;
            private set
            {
                if (Math.Abs(_labelX - value) >= 0.1f)
                {
                    _labelX = value;
                    OnPropertyChangedWithValue(value, nameof(LabelX));
                }
            }
        }

        public void Update(int level, float lineX)
        {
            LevelText = level.ToString(CultureInfo.CurrentCulture);
            LineX = lineX;
            LabelX = lineX - 20f;
        }
    }

    public sealed class EditorAttributeItemVM : ViewModel
    {
        private readonly Action<string> _onIncrement;
        private readonly Action<string> _onDecrement;

        private int _actualValue;
        private string _plannedDeltaText = string.Empty;
        private bool _hasPlannedIncrease;
        private bool _hasPlannedNormalDelta;
        private bool _hasPlannedCompactDelta;
        private bool _canIncrement;
        private bool _canDecrement;
        private HintViewModel _tooltipHint;
        private string _cachedTooltipText = string.Empty;

        public EditorAttributeItemVM(
            AttributeDefinition definition,
            Action<string> onIncrement,
            Action<string> onDecrement)
        {
            Definition = definition ?? throw new ArgumentNullException(nameof(definition));
            _onIncrement = onIncrement;
            _onDecrement = onDecrement;
            _tooltipHint = new HintViewModel();
        }

        public AttributeDefinition Definition { get; }

        [DataSourceProperty]
        public string Abbreviation => Definition.Abbreviation;

        [DataSourceProperty]
        public string DisplayName => Definition.DisplayName;

        [DataSourceProperty]
        public int ActualValue
        {
            get => _actualValue;
            private set
            {
                if (_actualValue != value)
                {
                    _actualValue = value;
                    OnPropertyChangedWithValue(value, nameof(ActualValue));
                }
            }
        }

        [DataSourceProperty]
        public string PlannedDeltaText
        {
            get => _plannedDeltaText;
            private set
            {
                if (!string.Equals(_plannedDeltaText, value, StringComparison.Ordinal))
                {
                    _plannedDeltaText = value;
                    OnPropertyChangedWithValue(value, nameof(PlannedDeltaText));
                }
            }
        }

        [DataSourceProperty]
        public bool HasPlannedIncrease
        {
            get => _hasPlannedIncrease;
            private set
            {
                if (_hasPlannedIncrease != value)
                {
                    _hasPlannedIncrease = value;
                    OnPropertyChangedWithValue(value, nameof(HasPlannedIncrease));
                }
            }
        }

        [DataSourceProperty]
        public bool HasPlannedNormalDelta
        {
            get => _hasPlannedNormalDelta;
            private set
            {
                if (_hasPlannedNormalDelta != value)
                {
                    _hasPlannedNormalDelta = value;
                    OnPropertyChangedWithValue(value, nameof(HasPlannedNormalDelta));
                }
            }
        }

        [DataSourceProperty]
        public bool HasPlannedCompactDelta
        {
            get => _hasPlannedCompactDelta;
            private set
            {
                if (_hasPlannedCompactDelta != value)
                {
                    _hasPlannedCompactDelta = value;
                    OnPropertyChangedWithValue(value, nameof(HasPlannedCompactDelta));
                }
            }
        }

        [DataSourceProperty]
        public bool CanIncrement
        {
            get => _canIncrement;
            private set
            {
                if (_canIncrement != value)
                {
                    _canIncrement = value;
                    OnPropertyChangedWithValue(value, nameof(CanIncrement));
                }
            }
        }

        [DataSourceProperty]
        public bool CanDecrement
        {
            get => _canDecrement;
            private set
            {
                if (_canDecrement != value)
                {
                    _canDecrement = value;
                    OnPropertyChangedWithValue(value, nameof(CanDecrement));
                }
            }
        }

        [DataSourceProperty]
        public HintViewModel TooltipHint
        {
            get => _tooltipHint;
            private set
            {
                if (_tooltipHint != value)
                {
                    _tooltipHint = value;
                    OnPropertyChangedWithValue(value, nameof(TooltipHint));
                }
            }
        }

        public void Refresh(int actualValue, int plannedTarget, int heroFloor, int maxAttribute)
        {
            ActualValue = actualValue;
            int delta = plannedTarget - actualValue;

            if (delta > 0)
            {
                bool compact = actualValue >= 10 || delta >= 10;
                PlannedDeltaText = "+" + delta.ToString(CultureInfo.CurrentCulture);
                HasPlannedIncrease = true;
                HasPlannedNormalDelta = !compact;
                HasPlannedCompactDelta = compact;
            }
            else
            {
                PlannedDeltaText = string.Empty;
                HasPlannedIncrease = false;
                HasPlannedNormalDelta = false;
                HasPlannedCompactDelta = false;
            }

            string tip = delta > 0
                ? Definition.DisplayName + ": " + actualValue.ToString(CultureInfo.CurrentCulture) + " (+" + delta.ToString(CultureInfo.CurrentCulture) + ")"
                : Definition.DisplayName + ": " + actualValue.ToString(CultureInfo.CurrentCulture);

            if (!string.Equals(_cachedTooltipText, tip, StringComparison.Ordinal))
            {
                _cachedTooltipText = tip;
                TooltipHint = new HintViewModel(new TextObject("{=!}" + tip));
            }

            CanDecrement = plannedTarget > heroFloor;
            CanIncrement = (maxAttribute <= 0 || plannedTarget < maxAttribute) &&
                           (maxAttribute <= 0 || actualValue < maxAttribute);
        }

        public void ExecuteIncrement()
        {
            if (CanIncrement)
            {
                _onIncrement?.Invoke(Definition.Id);
            }
        }

        public void ExecuteDecrement()
        {
            if (CanDecrement)
            {
                _onDecrement?.Invoke(Definition.Id);
            }
        }
    }

    public sealed class EditorSkillItemVM : ViewModel
    {
        private readonly Action<string> _onSelect;
        private readonly Action<string> _onIncrementFocus;
        private readonly Action<string> _onDecrementFocus;

        private bool _isSelected;
        private bool _hasConflict;
        private int _actualLevel;
        private bool _canIncrementFocus;
        private bool _canDecrementFocus;
        private MBBindingList<EditorFocusPipVM> _focusPips = new MBBindingList<EditorFocusPipVM>();

        public EditorSkillItemVM(
            SkillDefinition definition,
            int maxFocusPerSkill,
            Action<string> onSelect,
            Action<string> onIncrementFocus,
            Action<string> onDecrementFocus)
        {
            Definition = definition ?? throw new ArgumentNullException(nameof(definition));
            _onSelect = onSelect;
            _onIncrementFocus = onIncrementFocus;
            _onDecrementFocus = onDecrementFocus;

            int pipCount = maxFocusPerSkill > 0 ? maxFocusPerSkill : 5;
            for (int i = 0; i < pipCount; i++)
            {
                _focusPips.Add(new EditorFocusPipVM());
            }
        }

        public SkillDefinition Definition { get; }

        [DataSourceProperty]
        public string SkillId => Definition.Id;

        [DataSourceProperty]
        public string DisplayName => Definition.DisplayName;

        [DataSourceProperty]
        public bool IsSelected
        {
            get => _isSelected;
            set
            {
                if (_isSelected != value)
                {
                    _isSelected = value;
                    OnPropertyChangedWithValue(value, nameof(IsSelected));
                }
            }
        }

        [DataSourceProperty]
        public bool HasConflict
        {
            get => _hasConflict;
            private set
            {
                if (_hasConflict != value)
                {
                    _hasConflict = value;
                    OnPropertyChangedWithValue(value, nameof(HasConflict));
                }
            }
        }

        [DataSourceProperty]
        public int ActualLevel
        {
            get => _actualLevel;
            private set
            {
                if (_actualLevel != value)
                {
                    _actualLevel = value;
                    OnPropertyChangedWithValue(value, nameof(ActualLevel));
                }
            }
        }

        [DataSourceProperty]
        public MBBindingList<EditorFocusPipVM> FocusPips => _focusPips;

        [DataSourceProperty]
        public bool CanIncrementFocus
        {
            get => _canIncrementFocus;
            private set
            {
                if (_canIncrementFocus != value)
                {
                    _canIncrementFocus = value;
                    OnPropertyChangedWithValue(value, nameof(CanIncrementFocus));
                }
            }
        }

        [DataSourceProperty]
        public bool CanDecrementFocus
        {
            get => _canDecrementFocus;
            private set
            {
                if (_canDecrementFocus != value)
                {
                    _canDecrementFocus = value;
                    OnPropertyChangedWithValue(value, nameof(CanDecrementFocus));
                }
            }
        }

        public void Refresh(
            int actualLevel,
            int actualFocus,
            int plannedFocusTarget,
            int heroFocusFloor,
            int maxFocus,
            bool hasConflict,
            bool isSelected)
        {
            ActualLevel = actualLevel;
            HasConflict = hasConflict;
            IsSelected = isSelected;

            for (int i = 0; i < _focusPips.Count; i++)
            {
                bool isActual = i < actualFocus;
                bool isPlanned = i < plannedFocusTarget;
                _focusPips[i].SetState(isActual, isPlanned);
            }

            CanDecrementFocus = plannedFocusTarget > heroFocusFloor;
            CanIncrementFocus = (maxFocus <= 0 || plannedFocusTarget < maxFocus) &&
                                (maxFocus <= 0 || actualFocus < maxFocus);
        }

        public void ExecuteSelect()
        {
            _onSelect?.Invoke(Definition.Id);
        }

        public void ExecuteIncrementFocus()
        {
            if (CanIncrementFocus)
            {
                _onIncrementFocus?.Invoke(Definition.Id);
            }
        }

        public void ExecuteDecrementFocus()
        {
            if (CanDecrementFocus)
            {
                _onDecrementFocus?.Invoke(Definition.Id);
            }
        }
    }

    public sealed class EditorBranchPerkVM : ViewModel
    {
        private readonly Action<string> _onToggle;

        private string _perkDefinitionId = string.Empty;
        private string _perkId = string.Empty;
        private string _name = string.Empty;
        private string _requiredLevelText = string.Empty;
        private float _barX;
        private float _barY;
        private bool _isOwned;
        private bool _isPlanned;
        private bool _isConflict;
        private bool _isPlannedNotOwned;
        private bool _isOwnedAndPlanned;
        private bool _isReachable;
        private bool _isReachableDefault;
        private bool _isUnreachable;
        private bool _isInteractable;
        private BasicTooltipViewModel _tooltip;

        public EditorBranchPerkVM(Action<string> onToggle)
        {
            _onToggle = onToggle;
            _tooltip = new BasicTooltipViewModel();
        }

        public string PerkDefinitionId => _perkDefinitionId;

        [DataSourceProperty]
        public string PerkId
        {
            get => _perkId;
            private set
            {
                if (!string.Equals(_perkId, value, StringComparison.Ordinal))
                {
                    _perkId = value;
                    OnPropertyChangedWithValue(value, nameof(PerkId));
                }
            }
        }

        [DataSourceProperty]
        public string Name
        {
            get => _name;
            private set
            {
                if (!string.Equals(_name, value, StringComparison.Ordinal))
                {
                    _name = value;
                    OnPropertyChangedWithValue(value, nameof(Name));
                }
            }
        }

        [DataSourceProperty]
        public string RequiredLevelText
        {
            get => _requiredLevelText;
            private set
            {
                if (!string.Equals(_requiredLevelText, value, StringComparison.Ordinal))
                {
                    _requiredLevelText = value;
                    OnPropertyChangedWithValue(value, nameof(RequiredLevelText));
                }
            }
        }

        [DataSourceProperty]
        public float BarX
        {
            get => _barX;
            private set
            {
                if (Math.Abs(_barX - value) >= 0.1f)
                {
                    _barX = value;
                    OnPropertyChangedWithValue(value, nameof(BarX));
                }
            }
        }

        [DataSourceProperty]
        public float BarY
        {
            get => _barY;
            private set
            {
                if (Math.Abs(_barY - value) >= 0.1f)
                {
                    _barY = value;
                    OnPropertyChangedWithValue(value, nameof(BarY));
                }
            }
        }

        [DataSourceProperty]
        public bool IsOwned
        {
            get => _isOwned;
            private set
            {
                if (_isOwned != value)
                {
                    _isOwned = value;
                    OnPropertyChangedWithValue(value, nameof(IsOwned));
                }
            }
        }

        [DataSourceProperty]
        public bool IsPlanned
        {
            get => _isPlanned;
            private set
            {
                if (_isPlanned != value)
                {
                    _isPlanned = value;
                    OnPropertyChangedWithValue(value, nameof(IsPlanned));
                }
            }
        }

        [DataSourceProperty]
        public bool IsConflict
        {
            get => _isConflict;
            private set
            {
                if (_isConflict != value)
                {
                    _isConflict = value;
                    OnPropertyChangedWithValue(value, nameof(IsConflict));
                }
            }
        }

        [DataSourceProperty]
        public bool IsPlannedNotOwned
        {
            get => _isPlannedNotOwned;
            private set
            {
                if (_isPlannedNotOwned != value)
                {
                    _isPlannedNotOwned = value;
                    OnPropertyChangedWithValue(value, nameof(IsPlannedNotOwned));
                }
            }
        }

        [DataSourceProperty]
        public bool IsOwnedAndPlanned
        {
            get => _isOwnedAndPlanned;
            private set
            {
                if (_isOwnedAndPlanned != value)
                {
                    _isOwnedAndPlanned = value;
                    OnPropertyChangedWithValue(value, nameof(IsOwnedAndPlanned));
                }
            }
        }

        [DataSourceProperty]
        public bool IsReachable
        {
            get => _isReachable;
            private set
            {
                if (_isReachable != value)
                {
                    _isReachable = value;
                    OnPropertyChangedWithValue(value, nameof(IsReachable));
                }
            }
        }

        [DataSourceProperty]
        public bool IsReachableDefault
        {
            get => _isReachableDefault;
            private set
            {
                if (_isReachableDefault != value)
                {
                    _isReachableDefault = value;
                    OnPropertyChangedWithValue(value, nameof(IsReachableDefault));
                }
            }
        }

        [DataSourceProperty]
        public bool IsUnreachable
        {
            get => _isUnreachable;
            private set
            {
                if (_isUnreachable != value)
                {
                    _isUnreachable = value;
                    OnPropertyChangedWithValue(value, nameof(IsUnreachable));
                }
            }
        }

        [DataSourceProperty]
        public bool IsInteractable
        {
            get => _isInteractable;
            private set
            {
                if (_isInteractable != value)
                {
                    _isInteractable = value;
                    OnPropertyChangedWithValue(value, nameof(IsInteractable));
                }
            }
        }

        [DataSourceProperty]
        public BasicTooltipViewModel Tooltip
        {
            get => _tooltip;
            private set
            {
                if (_tooltip != value)
                {
                    _tooltip = value;
                    OnPropertyChangedWithValue(value, nameof(Tooltip));
                }
            }
        }

        public void BindPerk(
            PerkDefinition perkDef,
            PerkObject livePerk,
            float barX,
            float barY,
            bool isOwned,
            bool isPlanned,
            bool isConflict,
            bool isReachable,
            int projectedCeiling)
        {
            if (perkDef == null)
            {
                return;
            }

            _perkDefinitionId = perkDef.Id;
            // Matches TaleWorlds PerkVM constructor: "SPPerks\\" + perk.StringId
            PerkId = "SPPerks\\" + perkDef.Id;
            Name = perkDef.DisplayName;
            RequiredLevelText = perkDef.RequiredSkillLevel.ToString(CultureInfo.CurrentCulture);
            BarX = barX;
            BarY = barY;

            bool effectiveReachable = isOwned || isReachable;
            IsOwned = isOwned;
            IsPlanned = isPlanned;
            IsConflict = isConflict;
            IsPlannedNotOwned = isPlanned && !isOwned && !isConflict;
            IsOwnedAndPlanned = isOwned && isPlanned;
            IsReachable = effectiveReachable;
            IsReachableDefault = !isOwned && !isPlanned && effectiveReachable;
            IsUnreachable = !isOwned && !effectiveReachable;
            IsInteractable = isReachable;

            string unreachableReason = string.Empty;
            if (!isReachable)
            {
                unreachableReason = HeroPlannerTexts.Localize(
                    "str_coop_heroplanner_perk_unreachable",
                    new Dictionary<string, string>(StringComparer.Ordinal)
                    {
                        ["REQUIRED"] = perkDef.RequiredSkillLevel.ToString(CultureInfo.CurrentCulture),
                        ["CEILING"] = projectedCeiling.ToString(CultureInfo.CurrentCulture)
                    });
            }

            PerkObject capturedPerk = livePerk;
            bool capturedOwned = isOwned;
            string capturedUnreachable = unreachableReason;
            string capturedFallbackName = perkDef.DisplayName;
            string capturedFallbackDesc = perkDef.Description ?? string.Empty;

            Tooltip = new BasicTooltipViewModel(() =>
            {
                List<TooltipProperty> props;
                if (capturedPerk != null)
                {
                    try
                    {
                        props = CampaignUIHelper.GetPerkEffectText(capturedPerk, capturedOwned) ?? new List<TooltipProperty>();
                    }
                    catch
                    {
                        props = new List<TooltipProperty>();
                    }
                }
                else
                {
                    props = new List<TooltipProperty>
                    {
                        new TooltipProperty(capturedFallbackName, capturedFallbackDesc, 0, onlyShowWhenExtended: false)
                    };
                }

                if (!string.IsNullOrEmpty(capturedUnreachable))
                {
                    props.Add(new TooltipProperty(string.Empty, string.Empty, 0, onlyShowWhenExtended: false));
                    props.Add(new TooltipProperty(
                        string.Empty,
                        capturedUnreachable,
                        0,
                        Color.FromUint(0xFFFF7A6A),
                        onlyShowWhenExtended: false));
                }

                return props;
            });
        }

        public void ExecuteToggle()
        {
            if (IsInteractable && !string.IsNullOrEmpty(_perkDefinitionId))
            {
                _onToggle?.Invoke(_perkDefinitionId);
            }
        }

        public void ExecuteBeginHover()
        {
            _tooltip?.ExecuteBeginHint();
        }

        public void ExecuteEndHover()
        {
            _tooltip?.ExecuteEndHint();
        }
    }

    public sealed class QueueStepItemVM : ViewModel
    {
        private readonly int _draftIndex;
        private readonly Action<int> _onMoveUp;
        private readonly Action<int> _onMoveDown;
        private readonly Action<int> _onRemove;

        public QueueStepItemVM(
            int displayIndex,
            int draftIndex,
            string displayName,
            int localTarget,
            int totalPendingCount,
            Action<int> onMoveUp,
            Action<int> onMoveDown,
            Action<int> onRemove)
        {
            _draftIndex = draftIndex;
            IndexText = (displayIndex + 1).ToString(CultureInfo.CurrentCulture) + ".";
            NameText = displayName ?? string.Empty;
            TargetValueText = localTarget.ToString(CultureInfo.CurrentCulture);
            CanMoveUp = displayIndex > 0;
            CanMoveDown = displayIndex >= 0 && displayIndex < totalPendingCount - 1;
            _onMoveUp = onMoveUp;
            _onMoveDown = onMoveDown;
            _onRemove = onRemove;
        }

        [DataSourceProperty]
        public string IndexText { get; }

        [DataSourceProperty]
        public string NameText { get; }

        [DataSourceProperty]
        public string TargetValueText { get; }

        [DataSourceProperty]
        public bool CanMoveUp { get; }

        [DataSourceProperty]
        public bool CanMoveDown { get; }

        public void ExecuteMoveUp()
        {
            if (CanMoveUp)
            {
                _onMoveUp?.Invoke(_draftIndex);
            }
        }

        public void ExecuteMoveDown()
        {
            if (CanMoveDown)
            {
                _onMoveDown?.Invoke(_draftIndex);
            }
        }

        public void ExecuteRemove()
        {
            _onRemove?.Invoke(_draftIndex);
        }
    }

    public sealed class HistoryEntryItemVM : ViewModel
    {
        public HistoryEntryItemVM(string timeText, string descriptionText)
        {
            TimeText = timeText ?? string.Empty;
            DescriptionText = descriptionText ?? string.Empty;
        }

        [DataSourceProperty]
        public string TimeText { get; }

        [DataSourceProperty]
        public string DescriptionText { get; }
    }

    public sealed class HeroPlannerEditorVM : ViewModel
    {
        private const float PerkBarWidth = 900f;
        private const float PerkShieldWidth = 68f;
        private const float PerkHalfShieldWidth = PerkShieldWidth * 0.5f;
        private static readonly int[] BarMilestoneLevels = { 50, 100, 150, 200, 250, 300 };

        private readonly TemplateLibrary _templateLibrary;
        private readonly GameCatalog _catalog;
        private readonly ILearningRateEvaluator _evaluator;
        private readonly LearningProjection _projection;
        private readonly Action<DevelopmentPlan, long> _onRequestSave;
        private readonly Action<DevelopmentPlan, string[], long> _onRequestQuote;
        private readonly Action<string, long> _onRequestConfirm;
        private readonly Action<long> _onRequestRemove;
        private readonly Action _onCloseRequested;

        private HeroSnapshot _heroSnapshot;
        private DevelopmentPlan _originalPlan;
        private DevelopmentPlan _initialDraftSnapshot;
        private DevelopmentPlan _draft;
        private int _baselineAttributeCount;
        private int _baselineFocusCount;
        private long _expectedRevision;
        private bool _hasActiveOrCorruptedServerState;
        private bool _isRequestInFlight;
        private PlanStateMessageDto _pendingExternalUpdate;
        private HeroSnapshot _pendingExternalHeroSnapshot;
        private List<PlanHistoryEntry> _history = new List<PlanHistoryEntry>();

        private string _selectedSkillId = string.Empty;
        private string _branchPerksSkillId = string.Empty;
        private bool _isAttributeQueueExpanded = true;
        private bool _isFocusQueueExpanded = true;
        private bool _isHistoryOpen;

        // Top Panel
        private string _heroNameText = string.Empty;
        private string _editorTitleText = string.Empty;
        private HintViewModel _editorTitleHint;
        private string _minLevelNumberText = "1";
        private HintViewModel _minLevelHint;
        private string _cachedMinLevelHintText = string.Empty;

        private string _templatesButtonText = string.Empty;
        private string _loadTemplateText = string.Empty;
        private string _saveTemplateText = string.Empty;
        private string _baseOnHeroText = string.Empty;

        // Left Panel Header
        private int _attributeStepCount;
        private int _focusStepCount;
        private HintViewModel _attributeCounterHint;
        private HintViewModel _focusCounterHint;
        private string _cachedAttrHintText = string.Empty;
        private string _cachedFocusHintText = string.Empty;
        private string _skillsTitleText = string.Empty;

        // Banners / Status
        private string _warningBannerText = string.Empty;
        private bool _canReloadLatestRevision;
        private string _reloadText = string.Empty;
        private string _statusMessageText = string.Empty;

        // Center Panel: Selected Skill Header & Bar
        private string _selectedSkillNameText = string.Empty;
        private string _selectedSkillAttributesText = string.Empty;
        private string _projectedCeilingText = string.Empty;
        private string _selectedSkillDescriptionText = string.Empty;
        private string _howToLearnTitleText = string.Empty;
        private string _selectedSkillHowToLearnText = string.Empty;
        private string _selectAllTopText = string.Empty;
        private string _selectAllBottomText = string.Empty;
        private string _clearBranchText = string.Empty;
        private string _saveBranchText = string.Empty;
        private string _insertBranchText = string.Empty;

        private float _skillProgressBarWidth;
        private float _currentLimitBarX;
        private float _currentLimitBarWidth;
        private float _currentLimitBarInnerX;
        private bool _hasCurrentLimitBar;
        private float _plannedZoneBarX;
        private float _plannedZoneBarWidth;
        private float _plannedZoneBarInnerX;
        private bool _hasPlannedZoneBar;
        private float _projectedCeilingBarX;
        private bool _hasProjectedCeilingMarker;

        // Center Panel: Bottom Focus Control
        private string _selectedSkillLearningRateText = string.Empty;
        private string _focusPointsTitleText = string.Empty;
        private bool _canIncrementSelectedSkillFocus;
        private bool _canDecrementSelectedSkillFocus;

        // Right Panel: Queues
        private string _attributeQueueHeader = string.Empty;
        private string _focusQueueHeader = string.Empty;
        private string _modeOrderedText = string.Empty;
        private string _modeSmartText = string.Empty;

        // Footer & Sub-dialogs
        private string _historyButtonText = string.Empty;
        private string _historyEmptyText = string.Empty;
        private string _removePlanText = string.Empty;
        private string _cancelText = string.Empty;
        private string _saveText = string.Empty;
        private string _closeText = string.Empty;

        private MBBindingList<EditorAttributeItemVM> _attributes = new MBBindingList<EditorAttributeItemVM>();
        private MBBindingList<EditorSkillItemVM> _skills = new MBBindingList<EditorSkillItemVM>();
        private MBBindingList<BindingListStringItem> _selectedSkillEffects = new MBBindingList<BindingListStringItem>();
        private MBBindingList<EditorBarMilestoneVM> _barMilestones = new MBBindingList<EditorBarMilestoneVM>();
        private MBBindingList<EditorBranchPerkVM> _branchPerks = new MBBindingList<EditorBranchPerkVM>();
        private MBBindingList<EditorFocusPipVM> _selectedSkillFocusPips = new MBBindingList<EditorFocusPipVM>();
        private MBBindingList<QueueStepItemVM> _attributeQueue = new MBBindingList<QueueStepItemVM>();
        private MBBindingList<QueueStepItemVM> _focusQueue = new MBBindingList<QueueStepItemVM>();
        private MBBindingList<HistoryEntryItemVM> _historyItems = new MBBindingList<HistoryEntryItemVM>();

        public HeroPlannerEditorVM(
            HeroSnapshot heroSnapshot,
            PlanStateMessageDto serverState,
            string initialSkillId,
            GameCatalog catalog,
            ILearningRateEvaluator evaluator,
            LearningProjection projection,
            TemplateLibrary templateLibrary,
            Action<DevelopmentPlan, long> onRequestSave,
            Action<DevelopmentPlan, string[], long> onRequestQuote,
            Action<string, long> onRequestConfirm,
            Action<long> onRequestRemove,
            Action onCloseRequested)
        {
            _heroSnapshot = heroSnapshot ?? throw new ArgumentNullException(nameof(heroSnapshot));
            _catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
            _evaluator = evaluator ?? throw new ArgumentNullException(nameof(evaluator));
            _projection = projection ?? throw new ArgumentNullException(nameof(projection));
            _templateLibrary = templateLibrary ?? throw new ArgumentNullException(nameof(templateLibrary));
            _onRequestSave = onRequestSave ?? throw new ArgumentNullException(nameof(onRequestSave));
            _onRequestQuote = onRequestQuote ?? throw new ArgumentNullException(nameof(onRequestQuote));
            _onRequestConfirm = onRequestConfirm ?? throw new ArgumentNullException(nameof(onRequestConfirm));
            _onRequestRemove = onRequestRemove ?? throw new ArgumentNullException(nameof(onRequestRemove));
            _onCloseRequested = onCloseRequested ?? throw new ArgumentNullException(nameof(onCloseRequested));

            _editorTitleHint = new HintViewModel();
            _minLevelHint = new HintViewModel();
            _attributeCounterHint = new HintViewModel();
            _focusCounterHint = new HintViewModel();

            TemplateManager = new TemplateManagerVM(
                _templateLibrary,
                () => _catalog,
                OnTemplateBuildSelected,
                OnTemplateBranchSelected,
                msg => StatusMessageText = msg ?? string.Empty);

            ConflictDialog = new ConflictResolutionVM(
                OnConflictResolutionProceed,
                () => { });

            ResetConfirm = new ResetConfirmVM(
                quoteId => _onRequestConfirm(quoteId, _expectedRevision),
                () => { });

            int maxFocus = _catalog.Rules.MaxFocusPerSkill > 0 ? _catalog.Rules.MaxFocusPerSkill : 5;
            for (int i = 0; i < maxFocus; i++)
            {
                _selectedSkillFocusPips.Add(new EditorFocusPipVM());
            }

            for (int i = 0; i < BarMilestoneLevels.Length; i++)
            {
                int lvl = BarMilestoneLevels[i];
                _barMilestones.Add(new EditorBarMilestoneVM(lvl, (lvl / 325f) * PerkBarWidth));
            }

            RefreshStaticTexts();
            BuildAttributeAndSkillLists();

            _selectedSkillId = !string.IsNullOrEmpty(initialSkillId) && _catalog.ContainsSkill(initialSkillId)
                ? initialSkillId
                : (_catalog.Skills.Count > 0 ? _catalog.Skills[0].Id : string.Empty);

            LoadFromServerState(serverState, _heroSnapshot, resetDraft: true);
        }

        public bool IsDirty => _draft != null && _initialDraftSnapshot != null && !_draft.ContentEquals(_initialDraftSnapshot);

        public long ExpectedRevision => _expectedRevision;

        public override void OnFinalize()
        {
            base.OnFinalize();
            try
            {
                MBInformationManager.HideInformations();
            }
            catch
            {
                // Best-effort tooltip cleanup
            }
        }

        [DataSourceProperty]
        public TemplateManagerVM TemplateManager { get; }

        [DataSourceProperty]
        public ConflictResolutionVM ConflictDialog { get; }

        [DataSourceProperty]
        public ResetConfirmVM ResetConfirm { get; }

        [DataSourceProperty]
        public string HeroNameText
        {
            get => _heroNameText;
            private set
            {
                if (!string.Equals(_heroNameText, value, StringComparison.Ordinal))
                {
                    _heroNameText = value;
                    OnPropertyChangedWithValue(value, nameof(HeroNameText));
                }
            }
        }

        [DataSourceProperty]
        public string EditorTitleText
        {
            get => _editorTitleText;
            private set
            {
                if (!string.Equals(_editorTitleText, value, StringComparison.Ordinal))
                {
                    _editorTitleText = value;
                    OnPropertyChangedWithValue(value, nameof(EditorTitleText));
                }
            }
        }

        [DataSourceProperty]
        public HintViewModel EditorTitleHint
        {
            get => _editorTitleHint;
            private set
            {
                if (_editorTitleHint != value)
                {
                    _editorTitleHint = value;
                    OnPropertyChangedWithValue(value, nameof(EditorTitleHint));
                }
            }
        }

        [DataSourceProperty]
        public string MinLevelNumberText
        {
            get => _minLevelNumberText;
            private set
            {
                if (!string.Equals(_minLevelNumberText, value, StringComparison.Ordinal))
                {
                    _minLevelNumberText = value;
                    OnPropertyChangedWithValue(value, nameof(MinLevelNumberText));
                }
            }
        }

        [DataSourceProperty]
        public HintViewModel MinLevelHint
        {
            get => _minLevelHint;
            private set
            {
                if (_minLevelHint != value)
                {
                    _minLevelHint = value;
                    OnPropertyChangedWithValue(value, nameof(MinLevelHint));
                }
            }
        }

        [DataSourceProperty]
        public int AttributeStepCount
        {
            get => _attributeStepCount;
            private set
            {
                if (_attributeStepCount != value)
                {
                    _attributeStepCount = value;
                    OnPropertyChangedWithValue(value, nameof(AttributeStepCount));
                }
            }
        }

        [DataSourceProperty]
        public int FocusStepCount
        {
            get => _focusStepCount;
            private set
            {
                if (_focusStepCount != value)
                {
                    _focusStepCount = value;
                    OnPropertyChangedWithValue(value, nameof(FocusStepCount));
                }
            }
        }

        [DataSourceProperty]
        public HintViewModel AttributeCounterHint
        {
            get => _attributeCounterHint;
            private set
            {
                if (_attributeCounterHint != value)
                {
                    _attributeCounterHint = value;
                    OnPropertyChangedWithValue(value, nameof(AttributeCounterHint));
                }
            }
        }

        [DataSourceProperty]
        public HintViewModel FocusCounterHint
        {
            get => _focusCounterHint;
            private set
            {
                if (_focusCounterHint != value)
                {
                    _focusCounterHint = value;
                    OnPropertyChangedWithValue(value, nameof(FocusCounterHint));
                }
            }
        }

        [DataSourceProperty]
        public string SkillsTitleText
        {
            get => _skillsTitleText;
            private set
            {
                if (!string.Equals(_skillsTitleText, value, StringComparison.Ordinal))
                {
                    _skillsTitleText = value;
                    OnPropertyChangedWithValue(value, nameof(SkillsTitleText));
                }
            }
        }

        [DataSourceProperty]
        public bool HasExtraSkills => _catalog.Skills.Count > 18;

        [DataSourceProperty]
        public string TemplatesButtonText
        {
            get => _templatesButtonText;
            private set
            {
                if (_templatesButtonText != value)
                {
                    _templatesButtonText = value;
                    OnPropertyChangedWithValue(value, nameof(TemplatesButtonText));
                }
            }
        }

        [DataSourceProperty]
        public string LoadTemplateText
        {
            get => _loadTemplateText;
            private set
            {
                if (_loadTemplateText != value)
                {
                    _loadTemplateText = value;
                    OnPropertyChangedWithValue(value, nameof(LoadTemplateText));
                }
            }
        }

        [DataSourceProperty]
        public string SaveTemplateText
        {
            get => _saveTemplateText;
            private set
            {
                if (_saveTemplateText != value)
                {
                    _saveTemplateText = value;
                    OnPropertyChangedWithValue(value, nameof(SaveTemplateText));
                }
            }
        }

        [DataSourceProperty]
        public string BaseOnHeroText
        {
            get => _baseOnHeroText;
            private set
            {
                if (_baseOnHeroText != value)
                {
                    _baseOnHeroText = value;
                    OnPropertyChangedWithValue(value, nameof(BaseOnHeroText));
                }
            }
        }

        [DataSourceProperty]
        public string WarningBannerText
        {
            get => _warningBannerText;
            private set
            {
                if (!string.Equals(_warningBannerText, value, StringComparison.Ordinal))
                {
                    _warningBannerText = value ?? string.Empty;
                    OnPropertyChangedWithValue(_warningBannerText, nameof(WarningBannerText));
                    OnPropertyChangedWithValue(HasWarningBanner, nameof(HasWarningBanner));
                }
            }
        }

        [DataSourceProperty]
        public bool HasWarningBanner => !string.IsNullOrEmpty(_warningBannerText);

        [DataSourceProperty]
        public bool CanReloadLatestRevision
        {
            get => _canReloadLatestRevision;
            private set
            {
                if (_canReloadLatestRevision != value)
                {
                    _canReloadLatestRevision = value;
                    OnPropertyChangedWithValue(value, nameof(CanReloadLatestRevision));
                }
            }
        }

        [DataSourceProperty]
        public string ReloadText
        {
            get => _reloadText;
            private set
            {
                if (_reloadText != value)
                {
                    _reloadText = value;
                    OnPropertyChangedWithValue(value, nameof(ReloadText));
                }
            }
        }

        [DataSourceProperty]
        public string StatusMessageText
        {
            get => _statusMessageText;
            set
            {
                string normalized = value ?? string.Empty;
                if (!string.Equals(_statusMessageText, normalized, StringComparison.Ordinal))
                {
                    _statusMessageText = normalized;
                    OnPropertyChangedWithValue(_statusMessageText, nameof(StatusMessageText));
                    OnPropertyChangedWithValue(HasStatusMessage, nameof(HasStatusMessage));
                }
            }
        }

        [DataSourceProperty]
        public bool HasStatusMessage => !string.IsNullOrEmpty(_statusMessageText);

        [DataSourceProperty]
        public MBBindingList<EditorAttributeItemVM> Attributes => _attributes;

        [DataSourceProperty]
        public MBBindingList<EditorSkillItemVM> Skills => _skills;

        [DataSourceProperty]
        public string SelectedSkillId
        {
            get => _selectedSkillId;
            private set
            {
                if (!string.Equals(_selectedSkillId, value, StringComparison.Ordinal))
                {
                    _selectedSkillId = value ?? string.Empty;
                    OnPropertyChangedWithValue(_selectedSkillId, nameof(SelectedSkillId));
                }
            }
        }

        [DataSourceProperty]
        public string SelectedSkillNameText
        {
            get => _selectedSkillNameText;
            private set
            {
                if (!string.Equals(_selectedSkillNameText, value, StringComparison.Ordinal))
                {
                    _selectedSkillNameText = value;
                    OnPropertyChangedWithValue(value, nameof(SelectedSkillNameText));
                }
            }
        }

        [DataSourceProperty]
        public string SelectedSkillAttributesText
        {
            get => _selectedSkillAttributesText;
            private set
            {
                if (!string.Equals(_selectedSkillAttributesText, value, StringComparison.Ordinal))
                {
                    _selectedSkillAttributesText = value;
                    OnPropertyChangedWithValue(value, nameof(SelectedSkillAttributesText));
                }
            }
        }

        [DataSourceProperty]
        public string ProjectedCeilingText
        {
            get => _projectedCeilingText;
            private set
            {
                if (!string.Equals(_projectedCeilingText, value, StringComparison.Ordinal))
                {
                    _projectedCeilingText = value;
                    OnPropertyChangedWithValue(value, nameof(ProjectedCeilingText));
                }
            }
        }

        [DataSourceProperty]
        public string SelectedSkillDescriptionText
        {
            get => _selectedSkillDescriptionText;
            private set
            {
                if (!string.Equals(_selectedSkillDescriptionText, value, StringComparison.Ordinal))
                {
                    _selectedSkillDescriptionText = value;
                    OnPropertyChangedWithValue(value, nameof(SelectedSkillDescriptionText));
                }
            }
        }

        [DataSourceProperty]
        public string HowToLearnTitleText
        {
            get => _howToLearnTitleText;
            private set
            {
                if (!string.Equals(_howToLearnTitleText, value, StringComparison.Ordinal))
                {
                    _howToLearnTitleText = value;
                    OnPropertyChangedWithValue(value, nameof(HowToLearnTitleText));
                }
            }
        }

        [DataSourceProperty]
        public string SelectedSkillHowToLearnText
        {
            get => _selectedSkillHowToLearnText;
            private set
            {
                if (!string.Equals(_selectedSkillHowToLearnText, value, StringComparison.Ordinal))
                {
                    _selectedSkillHowToLearnText = value;
                    OnPropertyChangedWithValue(value, nameof(SelectedSkillHowToLearnText));
                    OnPropertyChangedWithValue(HasSelectedSkillHowToLearn, nameof(HasSelectedSkillHowToLearn));
                }
            }
        }

        [DataSourceProperty]
        public bool HasSelectedSkillHowToLearn => !string.IsNullOrWhiteSpace(_selectedSkillHowToLearnText);

        [DataSourceProperty]
        public string SelectAllTopText
        {
            get => _selectAllTopText;
            private set
            {
                if (_selectAllTopText != value)
                {
                    _selectAllTopText = value;
                    OnPropertyChangedWithValue(value, nameof(SelectAllTopText));
                }
            }
        }

        [DataSourceProperty]
        public string SelectAllBottomText
        {
            get => _selectAllBottomText;
            private set
            {
                if (_selectAllBottomText != value)
                {
                    _selectAllBottomText = value;
                    OnPropertyChangedWithValue(value, nameof(SelectAllBottomText));
                }
            }
        }

        [DataSourceProperty]
        public string ClearBranchText
        {
            get => _clearBranchText;
            private set
            {
                if (_clearBranchText != value)
                {
                    _clearBranchText = value;
                    OnPropertyChangedWithValue(value, nameof(ClearBranchText));
                }
            }
        }

        [DataSourceProperty]
        public string SaveBranchText
        {
            get => _saveBranchText;
            private set
            {
                if (_saveBranchText != value)
                {
                    _saveBranchText = value;
                    OnPropertyChangedWithValue(value, nameof(SaveBranchText));
                }
            }
        }

        [DataSourceProperty]
        public string InsertBranchText
        {
            get => _insertBranchText;
            private set
            {
                if (_insertBranchText != value)
                {
                    _insertBranchText = value;
                    OnPropertyChangedWithValue(value, nameof(InsertBranchText));
                }
            }
        }

        [DataSourceProperty]
        public float SkillProgressBarWidth
        {
            get => _skillProgressBarWidth;
            private set
            {
                if (Math.Abs(_skillProgressBarWidth - value) >= 0.1f)
                {
                    _skillProgressBarWidth = value;
                    OnPropertyChangedWithValue(value, nameof(SkillProgressBarWidth));
                }
            }
        }

        [DataSourceProperty]
        public float CurrentLimitBarX
        {
            get => _currentLimitBarX;
            private set
            {
                if (Math.Abs(_currentLimitBarX - value) >= 0.1f)
                {
                    _currentLimitBarX = value;
                    OnPropertyChangedWithValue(value, nameof(CurrentLimitBarX));
                }
            }
        }

        [DataSourceProperty]
        public float CurrentLimitBarWidth
        {
            get => _currentLimitBarWidth;
            private set
            {
                if (Math.Abs(_currentLimitBarWidth - value) >= 0.1f)
                {
                    _currentLimitBarWidth = value;
                    OnPropertyChangedWithValue(value, nameof(CurrentLimitBarWidth));
                }
            }
        }

        [DataSourceProperty]
        public float CurrentLimitBarInnerX
        {
            get => _currentLimitBarInnerX;
            private set
            {
                if (Math.Abs(_currentLimitBarInnerX - value) >= 0.1f)
                {
                    _currentLimitBarInnerX = value;
                    OnPropertyChangedWithValue(value, nameof(CurrentLimitBarInnerX));
                }
            }
        }

        [DataSourceProperty]
        public bool HasCurrentLimitBar
        {
            get => _hasCurrentLimitBar;
            private set
            {
                if (_hasCurrentLimitBar != value)
                {
                    _hasCurrentLimitBar = value;
                    OnPropertyChangedWithValue(value, nameof(HasCurrentLimitBar));
                }
            }
        }

        [DataSourceProperty]
        public float PlannedZoneBarX
        {
            get => _plannedZoneBarX;
            private set
            {
                if (Math.Abs(_plannedZoneBarX - value) >= 0.1f)
                {
                    _plannedZoneBarX = value;
                    OnPropertyChangedWithValue(value, nameof(PlannedZoneBarX));
                }
            }
        }

        [DataSourceProperty]
        public float PlannedZoneBarWidth
        {
            get => _plannedZoneBarWidth;
            private set
            {
                if (Math.Abs(_plannedZoneBarWidth - value) >= 0.1f)
                {
                    _plannedZoneBarWidth = value;
                    OnPropertyChangedWithValue(value, nameof(PlannedZoneBarWidth));
                }
            }
        }

        [DataSourceProperty]
        public float PlannedZoneBarInnerX
        {
            get => _plannedZoneBarInnerX;
            private set
            {
                if (Math.Abs(_plannedZoneBarInnerX - value) >= 0.1f)
                {
                    _plannedZoneBarInnerX = value;
                    OnPropertyChangedWithValue(value, nameof(PlannedZoneBarInnerX));
                }
            }
        }

        [DataSourceProperty]
        public bool HasPlannedZoneBar
        {
            get => _hasPlannedZoneBar;
            private set
            {
                if (_hasPlannedZoneBar != value)
                {
                    _hasPlannedZoneBar = value;
                    OnPropertyChangedWithValue(value, nameof(HasPlannedZoneBar));
                }
            }
        }

        [DataSourceProperty]
        public float ProjectedCeilingBarX
        {
            get => _projectedCeilingBarX;
            private set
            {
                if (Math.Abs(_projectedCeilingBarX - value) >= 0.1f)
                {
                    _projectedCeilingBarX = value;
                    OnPropertyChangedWithValue(value, nameof(ProjectedCeilingBarX));
                }
            }
        }

        [DataSourceProperty]
        public bool HasProjectedCeilingMarker
        {
            get => _hasProjectedCeilingMarker;
            private set
            {
                if (_hasProjectedCeilingMarker != value)
                {
                    _hasProjectedCeilingMarker = value;
                    OnPropertyChangedWithValue(value, nameof(HasProjectedCeilingMarker));
                }
            }
        }

        [DataSourceProperty]
        public MBBindingList<BindingListStringItem> SelectedSkillEffects => _selectedSkillEffects;

        [DataSourceProperty]
        public MBBindingList<EditorBarMilestoneVM> BarMilestones => _barMilestones;

        [DataSourceProperty]
        public MBBindingList<EditorBranchPerkVM> BranchPerks => _branchPerks;

        [DataSourceProperty]
        public string SelectedSkillLearningRateText
        {
            get => _selectedSkillLearningRateText;
            private set
            {
                if (!string.Equals(_selectedSkillLearningRateText, value, StringComparison.Ordinal))
                {
                    _selectedSkillLearningRateText = value;
                    OnPropertyChangedWithValue(value, nameof(SelectedSkillLearningRateText));
                }
            }
        }

        [DataSourceProperty]
        public string FocusPointsTitleText
        {
            get => _focusPointsTitleText;
            private set
            {
                if (!string.Equals(_focusPointsTitleText, value, StringComparison.Ordinal))
                {
                    _focusPointsTitleText = value;
                    OnPropertyChangedWithValue(value, nameof(FocusPointsTitleText));
                }
            }
        }

        [DataSourceProperty]
        public MBBindingList<EditorFocusPipVM> SelectedSkillFocusPips => _selectedSkillFocusPips;

        [DataSourceProperty]
        public bool CanIncrementSelectedSkillFocus
        {
            get => _canIncrementSelectedSkillFocus;
            private set
            {
                if (_canIncrementSelectedSkillFocus != value)
                {
                    _canIncrementSelectedSkillFocus = value;
                    OnPropertyChangedWithValue(value, nameof(CanIncrementSelectedSkillFocus));
                }
            }
        }

        [DataSourceProperty]
        public bool CanDecrementSelectedSkillFocus
        {
            get => _canDecrementSelectedSkillFocus;
            private set
            {
                if (_canDecrementSelectedSkillFocus != value)
                {
                    _canDecrementSelectedSkillFocus = value;
                    OnPropertyChangedWithValue(value, nameof(CanDecrementSelectedSkillFocus));
                }
            }
        }

        [DataSourceProperty]
        public string AttributeQueueHeader
        {
            get => _attributeQueueHeader;
            private set
            {
                if (!string.Equals(_attributeQueueHeader, value, StringComparison.Ordinal))
                {
                    _attributeQueueHeader = value;
                    OnPropertyChangedWithValue(value, nameof(AttributeQueueHeader));
                }
            }
        }

        [DataSourceProperty]
        public string FocusQueueHeader
        {
            get => _focusQueueHeader;
            private set
            {
                if (!string.Equals(_focusQueueHeader, value, StringComparison.Ordinal))
                {
                    _focusQueueHeader = value;
                    OnPropertyChangedWithValue(value, nameof(FocusQueueHeader));
                }
            }
        }

        [DataSourceProperty]
        public string ModeOrderedText
        {
            get => _modeOrderedText;
            private set
            {
                if (_modeOrderedText != value)
                {
                    _modeOrderedText = value;
                    OnPropertyChangedWithValue(value, nameof(ModeOrderedText));
                }
            }
        }

        [DataSourceProperty]
        public string ModeSmartText
        {
            get => _modeSmartText;
            private set
            {
                if (_modeSmartText != value)
                {
                    _modeSmartText = value;
                    OnPropertyChangedWithValue(value, nameof(ModeSmartText));
                }
            }
        }

        [DataSourceProperty]
        public bool IsAttributeOrdered => _draft != null && _draft.AttributeMode == SpendMode.Ordered;

        [DataSourceProperty]
        public bool IsAttributeSmart => _draft != null && _draft.AttributeMode == SpendMode.Smart;

        [DataSourceProperty]
        public bool IsFocusOrdered => _draft != null && _draft.FocusMode == SpendMode.Ordered;

        [DataSourceProperty]
        public bool IsFocusSmart => _draft != null && _draft.FocusMode == SpendMode.Smart;

        [DataSourceProperty]
        public bool IsAttributeQueueExpanded
        {
            get => _isAttributeQueueExpanded;
            private set
            {
                if (_isAttributeQueueExpanded != value)
                {
                    _isAttributeQueueExpanded = value;
                    OnPropertyChangedWithValue(value, nameof(IsAttributeQueueExpanded));
                }
            }
        }

        [DataSourceProperty]
        public bool IsFocusQueueExpanded
        {
            get => _isFocusQueueExpanded;
            private set
            {
                if (_isFocusQueueExpanded != value)
                {
                    _isFocusQueueExpanded = value;
                    OnPropertyChangedWithValue(value, nameof(IsFocusQueueExpanded));
                }
            }
        }

        [DataSourceProperty]
        public MBBindingList<QueueStepItemVM> AttributeQueue => _attributeQueue;

        [DataSourceProperty]
        public MBBindingList<QueueStepItemVM> FocusQueue => _focusQueue;

        [DataSourceProperty]
        public string HistoryButtonText
        {
            get => _historyButtonText;
            private set
            {
                if (_historyButtonText != value)
                {
                    _historyButtonText = value;
                    OnPropertyChangedWithValue(value, nameof(HistoryButtonText));
                }
            }
        }

        [DataSourceProperty]
        public string HistoryEmptyText
        {
            get => _historyEmptyText;
            private set
            {
                if (_historyEmptyText != value)
                {
                    _historyEmptyText = value;
                    OnPropertyChangedWithValue(value, nameof(HistoryEmptyText));
                }
            }
        }

        [DataSourceProperty]
        public bool IsHistoryOpen
        {
            get => _isHistoryOpen;
            private set
            {
                if (_isHistoryOpen != value)
                {
                    _isHistoryOpen = value;
                    OnPropertyChangedWithValue(value, nameof(IsHistoryOpen));
                }
            }
        }

        [DataSourceProperty]
        public bool IsHistoryEmpty => _historyItems.Count == 0;

        [DataSourceProperty]
        public MBBindingList<HistoryEntryItemVM> HistoryItems => _historyItems;

        [DataSourceProperty]
        public string RemovePlanText
        {
            get => _removePlanText;
            private set
            {
                if (_removePlanText != value)
                {
                    _removePlanText = value;
                    OnPropertyChangedWithValue(value, nameof(RemovePlanText));
                }
            }
        }

        [DataSourceProperty]
        public bool CanRemovePlan => _hasActiveOrCorruptedServerState && !_isRequestInFlight;

        [DataSourceProperty]
        public string CancelText
        {
            get => _cancelText;
            private set
            {
                if (_cancelText != value)
                {
                    _cancelText = value;
                    OnPropertyChangedWithValue(value, nameof(CancelText));
                }
            }
        }

        [DataSourceProperty]
        public string SaveText
        {
            get => _saveText;
            private set
            {
                if (_saveText != value)
                {
                    _saveText = value;
                    OnPropertyChangedWithValue(value, nameof(SaveText));
                }
            }
        }

        [DataSourceProperty]
        public bool CanSave => !_isRequestInFlight;

        [DataSourceProperty]
        public string CloseText
        {
            get => _closeText;
            private set
            {
                if (_closeText != value)
                {
                    _closeText = value;
                    OnPropertyChangedWithValue(value, nameof(CloseText));
                }
            }
        }

        public void SetRequestInFlight(bool inFlight)
        {
            _isRequestInFlight = inFlight;
            if (inFlight)
            {
                StatusMessageText = HeroPlannerTexts.Localize("str_coop_heroplanner_pending_save");
            }
            else if (string.Equals(StatusMessageText, HeroPlannerTexts.Localize("str_coop_heroplanner_pending_save"), StringComparison.Ordinal))
            {
                StatusMessageText = string.Empty;
            }

            OnPropertyChangedWithValue(CanSave, nameof(CanSave));
            OnPropertyChangedWithValue(CanRemovePlan, nameof(CanRemovePlan));
        }

        public void ShowErrorBanner(string message)
        {
            WarningBannerText = message ?? string.Empty;
        }

        public void ShowResetQuote(ResetQuoteDto quote, string optionalErrorText = null)
        {
            ConflictDialog.Close();
            ResetConfirm.ShowQuote(quote, _catalog, optionalErrorText);
        }

        public void HideSubDialogs()
        {
            ResetConfirm.Hide();
            ConflictDialog.Close();
            TemplateManager.Close();
            IsHistoryOpen = false;
        }

        /// <summary>
        /// Handles server push updates or Stale responses while the editor is open.
        /// Never silently overwrites unsaved draft edits!
        /// </summary>
        public void NotifyExternalStateUpdate(PlanStateMessageDto latestState, HeroSnapshot latestHeroSnapshot, bool forceStalePrompt)
        {
            if (latestHeroSnapshot != null)
            {
                _heroSnapshot = latestHeroSnapshot;
            }

            if (latestState == null)
            {
                RecalculateAll();
                return;
            }

            bool isNewerRevision = latestState.Revision != _expectedRevision;
            if (!IsDirty && !forceStalePrompt)
            {
                LoadFromServerState(latestState, _heroSnapshot, resetDraft: true);
                return;
            }

            if (forceStalePrompt || isNewerRevision)
            {
                _pendingExternalUpdate = latestState;
                _pendingExternalHeroSnapshot = _heroSnapshot;
                CanReloadLatestRevision = true;
                WarningBannerText = HeroPlannerTexts.Localize("str_coop_heroplanner_stale_revision");
            }

            UpdateHistoryFromDto(latestState);
            RecalculateAll();
        }

        public void ExecuteReloadLatestRevision()
        {
            if (_pendingExternalUpdate == null)
            {
                CanReloadLatestRevision = false;
                return;
            }

            PlanStateMessageDto state = _pendingExternalUpdate;
            HeroSnapshot hero = _pendingExternalHeroSnapshot ?? _heroSnapshot;
            _pendingExternalUpdate = null;
            _pendingExternalHeroSnapshot = null;
            CanReloadLatestRevision = false;
            ResetConfirm.Hide();
            ConflictDialog.Close();

            LoadFromServerState(state, hero, resetDraft: true);
        }

        public bool TryHandleEscapeHotkey()
        {
            if (ResetConfirm.IsVisible)
            {
                ResetConfirm.ExecuteCancel();
                return true;
            }

            if (ConflictDialog.IsOpen)
            {
                ConflictDialog.ExecuteCancel();
                return true;
            }

            if (TemplateManager.IsOpen)
            {
                TemplateManager.ExecuteClose();
                return true;
            }

            if (IsHistoryOpen)
            {
                ExecuteCloseHistory();
                return true;
            }

            ExecuteCancel();
            return true;
        }

        public void ExecuteIncrementSelectedSkillFocus()
        {
            if (!string.IsNullOrEmpty(_selectedSkillId))
            {
                OnIncrementFocus(_selectedSkillId);
            }
        }

        public void ExecuteDecrementSelectedSkillFocus()
        {
            if (!string.IsNullOrEmpty(_selectedSkillId))
            {
                OnDecrementFocus(_selectedSkillId);
            }
        }

        public void ExecuteOpenTemplates()
        {
            TemplateManager.Open(TemplateManagerTab.Builds, _selectedSkillId);
        }

        public void ExecuteOpenLoadTemplate()
        {
            TemplateManager.Open(TemplateManagerTab.Builds, _selectedSkillId);
        }

        public void ExecuteOpenInsertBranch()
        {
            TemplateManager.Open(TemplateManagerTab.Branches, _selectedSkillId);
        }

        public void ExecuteSaveAsTemplate()
        {
            if (_draft.IsEmpty)
            {
                WarningBannerText = HeroPlannerTexts.Localize("str_coop_heroplanner_empty_plan_error");
                return;
            }

            ValidationResult validation = PlanValidator.ValidatePlan(_draft, _catalog, allowEmpty: false);
            if (!validation.IsValid)
            {
                WarningBannerText = FormatValidationError(validation);
                return;
            }

            List<string> heroDependent = _projection.FindHeroDependentPerks(_draft, _catalog, _evaluator);
            if (heroDependent.Count > 0)
            {
                string title = HeroPlannerTexts.Localize("str_coop_heroplanner_portable_check_title");
                string body = HeroPlannerTexts.Localize("str_coop_heroplanner_portable_check_body");
                string includeBtn = HeroPlannerTexts.Localize("str_coop_heroplanner_portable_include_hero");
                string backBtn = HeroPlannerTexts.Localize("str_coop_heroplanner_back");

                InformationManager.ShowInquiry(new InquiryData(
                    title,
                    body,
                    isAffirmativeOptionShown: true,
                    isNegativeOptionShown: true,
                    affirmativeText: includeBtn,
                    negativeText: backBtn,
                    affirmativeAction: () =>
                    {
                        DevelopmentPlan portableCopy = _projection.BuildPortableCopyWithHeroBase(
                            _draft,
                            _heroSnapshot,
                            _catalog,
                            _evaluator);
                        PromptSaveBuildTemplate(portableCopy);
                    },
                    negativeAction: null));
                return;
            }

            PromptSaveBuildTemplate(_draft.Clone());
        }

        public void ExecuteSaveBranchTemplate()
        {
            if (string.IsNullOrEmpty(_selectedSkillId))
            {
                return;
            }

            var branchPlan = new DevelopmentPlan();
            for (int i = 0; i < _draft.PerkIds.Count; i++)
            {
                string perkId = _draft.PerkIds[i];
                PerkDefinition perk = _catalog.GetPerk(perkId);
                if (perk != null && string.Equals(perk.SkillId, _selectedSkillId, StringComparison.Ordinal))
                {
                    branchPlan.PerkIds.Add(perkId);
                }
            }

            if (branchPlan.PerkIds.Count == 0)
            {
                WarningBannerText = HeroPlannerTexts.Localize("str_coop_heroplanner_empty_plan_error");
                return;
            }

            string skillName = _catalog.GetSkill(_selectedSkillId)?.DisplayName ?? _selectedSkillId;
            PromptForTemplateName(
                HeroPlannerTexts.Localize("str_coop_heroplanner_save_branch"),
                skillName,
                name => SaveTemplateEntryWithConflictPrompt(
                    new TemplateEntry
                    {
                        Kind = TemplateKind.Branch,
                        Name = name,
                        SkillId = _selectedSkillId,
                        Plan = branchPlan
                    }));
        }

        public void ExecuteBuildFromHero()
        {
            ConfirmDiscardIfDirty(() =>
            {
                _draft = PlanCalculator.BuildPlanFromHero(_heroSnapshot, _catalog);
                PlanCalculator.EnsureHeroFloorAndPartition(_draft, _heroSnapshot, _catalog);
                ClearNonStaleWarning();
                RecalculateAll();
            });
        }

        public void ExecuteSelectAllTop()
        {
            FillBranchSide(selectBottom: false);
        }

        public void ExecuteSelectAllBottom()
        {
            FillBranchSide(selectBottom: true);
        }

        public void ExecuteClearBranch()
        {
            if (string.IsNullOrEmpty(_selectedSkillId))
            {
                return;
            }

            for (int i = _draft.PerkIds.Count - 1; i >= 0; i--)
            {
                PerkDefinition perk = _catalog.GetPerk(_draft.PerkIds[i]);
                if (perk != null && string.Equals(perk.SkillId, _selectedSkillId, StringComparison.Ordinal))
                {
                    _draft.PerkIds.RemoveAt(i);
                }
            }

            ClearNonStaleWarning();
            RecalculateAll();
        }

        public void ExecuteToggleAttributeQueue()
        {
            IsAttributeQueueExpanded = !IsAttributeQueueExpanded;
        }

        public void ExecuteToggleFocusQueue()
        {
            IsFocusQueueExpanded = !IsFocusQueueExpanded;
        }

        public void ExecuteSetAttributeOrdered()
        {
            if (_draft.AttributeMode != SpendMode.Ordered)
            {
                _draft.AttributeMode = SpendMode.Ordered;
                NotifyModeProperties();
            }
        }

        public void ExecuteSetAttributeSmart()
        {
            if (_draft.AttributeMode != SpendMode.Smart)
            {
                _draft.AttributeMode = SpendMode.Smart;
                NotifyModeProperties();
            }
        }

        public void ExecuteSetFocusOrdered()
        {
            if (_draft.FocusMode != SpendMode.Ordered)
            {
                _draft.FocusMode = SpendMode.Ordered;
                NotifyModeProperties();
            }
        }

        public void ExecuteSetFocusSmart()
        {
            if (_draft.FocusMode != SpendMode.Smart)
            {
                _draft.FocusMode = SpendMode.Smart;
                NotifyModeProperties();
            }
        }

        public void ExecuteOpenHistory()
        {
            RebuildHistoryList();
            IsHistoryOpen = true;
        }

        public void ExecuteCloseHistory()
        {
            IsHistoryOpen = false;
        }

        public void ExecuteRemovePlan()
        {
            if (!CanRemovePlan)
            {
                return;
            }

            _onRequestRemove(_expectedRevision);
        }

        public void ExecuteCancel()
        {
            ConfirmDiscardIfDirty(_onCloseRequested);
        }

        public void ExecuteSave()
        {
            if (!CanSave)
            {
                return;
            }

            HeroPlanBudgetSummary heroBudget = PlanCalculator.GetHeroBudgetSummary(_draft, _heroSnapshot, _catalog.Rules);
            bool hasNoNewGoals =
                heroBudget.RemainingAttributePoints == 0 &&
                heroBudget.RemainingFocusPoints == 0 &&
                _draft.PerkIds.Count == 0;

            if (_draft.IsEmpty || (!_hasActiveOrCorruptedServerState && hasNoNewGoals))
            {
                WarningBannerText = HeroPlannerTexts.Localize("str_coop_heroplanner_empty_plan_error");
                return;
            }

            ValidationResult validation = PlanValidator.ValidatePlan(_draft, _catalog, allowEmpty: false);
            if (!validation.IsValid)
            {
                WarningBannerText = FormatValidationError(validation);
                return;
            }

            ClearNonStaleWarning();

            IReadOnlyList<SkillConflictGroup> conflicts = ResetQuoteCalculator.FindConflicts(_heroSnapshot, _draft, _catalog);
            if (conflicts.Count == 0)
            {
                _onRequestSave(_draft.Clone(), _expectedRevision);
                return;
            }

            ConflictDialog.Open(conflicts, _heroSnapshot, _catalog);
        }

        private void OnConflictResolutionProceed(string[] selectedResetSkillIds)
        {
            if (selectedResetSkillIds == null || selectedResetSkillIds.Length == 0)
            {
                _onRequestSave(_draft.Clone(), _expectedRevision);
                return;
            }

            _onRequestQuote(_draft.Clone(), selectedResetSkillIds, _expectedRevision);
        }

        private void OnTemplateBuildSelected(TemplateEntry entry)
        {
            if (entry?.Plan == null)
            {
                return;
            }

            ConfirmDiscardIfDirty(() =>
            {
                _draft = entry.Plan.Clone();
                PlanCalculator.EnsureHeroFloorAndPartition(_draft, _heroSnapshot, _catalog);
                _projection.PruneUnreachablePerks(_draft, _catalog, _evaluator, _heroSnapshot);
                ClearNonStaleWarning();
                RecalculateAll();
            });
        }

        private void OnTemplateBranchSelected(TemplateEntry entry)
        {
            if (entry?.Plan == null || string.IsNullOrEmpty(_selectedSkillId))
            {
                return;
            }

            // Replace ONLY this skill's perks in the draft, leaving spend queues and other skills untouched!
            for (int i = _draft.PerkIds.Count - 1; i >= 0; i--)
            {
                PerkDefinition existing = _catalog.GetPerk(_draft.PerkIds[i]);
                if (existing != null && string.Equals(existing.SkillId, _selectedSkillId, StringComparison.Ordinal))
                {
                    _draft.PerkIds.RemoveAt(i);
                }
            }

            ProjectedStats projected = _projection.GetProjectedStats(_draft, _catalog, _heroSnapshot);
            int skippedUnreachable = 0;

            for (int i = 0; i < entry.Plan.PerkIds.Count; i++)
            {
                string perkId = entry.Plan.PerkIds[i];
                PerkDefinition perk = _catalog.GetPerk(perkId);
                if (perk == null || !string.Equals(perk.SkillId, _selectedSkillId, StringComparison.Ordinal))
                {
                    continue;
                }

                if (!_projection.IsPerkReachable(perk, projected, _catalog, _evaluator))
                {
                    skippedUnreachable++;
                    continue;
                }

                if (perk.HasAlternative)
                {
                    RemovePerkId(_draft.PerkIds, perk.AlternativePerkId);
                }

                if (!_draft.HasPerk(perk.Id))
                {
                    _draft.PerkIds.Add(perk.Id);
                }
            }

            if (skippedUnreachable > 0)
            {
                int ceiling = _projection.GetSkillCeiling(
                    _selectedSkillId,
                    projected.Attributes,
                    projected.GetFocus(_selectedSkillId),
                    projected.GetStartingSkillLevel(_selectedSkillId),
                    _catalog,
                    _evaluator);
                StatusMessageText = HeroPlannerTexts.Localize(
                    "str_coop_heroplanner_perk_unreachable",
                    new Dictionary<string, string>(StringComparer.Ordinal)
                    {
                        ["REQUIRED"] = (ceiling + 1).ToString(CultureInfo.CurrentCulture),
                        ["CEILING"] = ceiling.ToString(CultureInfo.CurrentCulture)
                    });
            }
            else
            {
                StatusMessageText = string.Empty;
            }

            ClearNonStaleWarning();
            RecalculateAll();
        }

        private void LoadFromServerState(PlanStateMessageDto stateDto, HeroSnapshot heroSnapshot, bool resetDraft)
        {
            _heroSnapshot = heroSnapshot ?? _heroSnapshot;
            _expectedRevision = stateDto?.Revision ?? 0L;
            _hasActiveOrCorruptedServerState = stateDto != null && (stateDto.Plan != null || stateDto.IsCorrupted);

            UpdateHistoryFromDto(stateDto);

            DevelopmentPlan parsedPlan = null;
            if (stateDto != null && !stateDto.IsCorrupted && stateDto.Plan != null)
            {
                HeroPlanJson.TryFromDto(stateDto.Plan, out parsedPlan, out _);
            }

            _originalPlan = parsedPlan?.Clone() ?? new DevelopmentPlan();
            if (resetDraft)
            {
                _draft = _originalPlan.Clone();
                PlanCalculator.EnsureHeroFloorAndPartition(_draft, _heroSnapshot, _catalog);
                _initialDraftSnapshot = _draft.Clone();
            }

            if (stateDto != null && stateDto.IsCorrupted)
            {
                WarningBannerText = HeroPlannerTexts.Localize("str_coop_heroplanner_corrupted_state");
            }
            else if (stateDto != null && stateDto.UnknownIds != null && stateDto.UnknownIds.Count > 0)
            {
                WarningBannerText = HeroPlannerTexts.Localize(
                    "str_coop_heroplanner_unknown_ids_warning",
                    new Dictionary<string, string>(StringComparer.Ordinal)
                    {
                        ["IDS"] = string.Join(", ", stateDto.UnknownIds)
                    });
            }
            else if (_draft != null)
            {
                UnknownPlanIds unknown = PlanValidator.FindUnknownIds(_draft, _catalog);
                if (unknown.HasAny)
                {
                    WarningBannerText = HeroPlannerTexts.Localize(
                        "str_coop_heroplanner_unknown_ids_warning",
                        new Dictionary<string, string>(StringComparer.Ordinal)
                        {
                            ["IDS"] = string.Join(", ", unknown.AllIds)
                        });
                }
                else if (!CanReloadLatestRevision)
                {
                    WarningBannerText = string.Empty;
                }
            }

            HeroNameText = _heroSnapshot.HeroName ?? string.Empty;
            EditorTitleText = HeroPlannerTexts.Localize(
                "str_coop_heroplanner_editor_title",
                new Dictionary<string, string>(StringComparer.Ordinal)
                {
                    ["HERO_NAME"] = HeroNameText
                });
            EditorTitleHint = new HintViewModel(new TextObject("{=!}" + EditorTitleText));

            OnPropertyChangedWithValue(CanRemovePlan, nameof(CanRemovePlan));
            RecalculateAll();
        }

        private void UpdateHistoryFromDto(PlanStateMessageDto stateDto)
        {
            if (stateDto != null && HeroPlanJson.TryFromHistoryDtoList(stateDto.History, out List<PlanHistoryEntry> parsed))
            {
                _history = parsed;
            }
            else if (stateDto == null)
            {
                _history = new List<PlanHistoryEntry>();
            }

            if (IsHistoryOpen)
            {
                RebuildHistoryList();
            }
        }

        private void BuildAttributeAndSkillLists()
        {
            _attributes.Clear();
            for (int i = 0; i < _catalog.Attributes.Count; i++)
            {
                _attributes.Add(new EditorAttributeItemVM(
                    _catalog.Attributes[i],
                    OnIncrementAttribute,
                    OnDecrementAttribute));
            }

            _skills.Clear();
            int maxFocus = _catalog.Rules.MaxFocusPerSkill;
            for (int i = 0; i < _catalog.Skills.Count; i++)
            {
                _skills.Add(new EditorSkillItemVM(
                    _catalog.Skills[i],
                    maxFocus,
                    OnSelectSkill,
                    OnIncrementFocus,
                    OnDecrementFocus));
            }
        }

        private int GetAttributeFloor(string attrId)
        {
            int actual = _heroSnapshot.GetAttribute(attrId);
            int maxAttr = _catalog.Rules.MaxAttribute;
            return Math.Max(1, maxAttr > 0 ? Math.Min(actual, maxAttr) : actual);
        }

        private int GetFocusFloor(string skillId)
        {
            int actual = _heroSnapshot.GetFocus(skillId);
            int maxFocus = _catalog.Rules.MaxFocusPerSkill;
            return Math.Max(0, maxFocus > 0 ? Math.Min(actual, maxFocus) : actual);
        }

        private void OnIncrementAttribute(string attrId)
        {
            int maxAttr = _catalog.Rules.MaxAttribute;
            if (maxAttr > 0 && (_draft.GetAttributeTarget(attrId) >= maxAttr || _heroSnapshot.GetAttribute(attrId) >= maxAttr))
            {
                return;
            }

            _draft.AddAttributeStep(attrId);
            ClearNonStaleWarning();
            RecalculateAll();
        }

        private void OnDecrementAttribute(string attrId)
        {
            if (_draft.GetAttributeTarget(attrId) <= GetAttributeFloor(attrId))
            {
                return;
            }

            if (!_draft.RemoveLastAttributeStep(attrId))
            {
                return;
            }

            _projection.PruneUnreachablePerks(_draft, _catalog, _evaluator, _heroSnapshot);
            ClearNonStaleWarning();
            RecalculateAll();
        }

        private void OnSelectSkill(string skillId)
        {
            if (string.IsNullOrEmpty(skillId) || string.Equals(_selectedSkillId, skillId, StringComparison.Ordinal))
            {
                return;
            }

            SelectedSkillId = skillId;
            RecalculateAll();
        }

        private void OnIncrementFocus(string skillId)
        {
            int maxFocus = _catalog.Rules.MaxFocusPerSkill;
            if (maxFocus > 0 && (_draft.GetFocusTarget(skillId) >= maxFocus || _heroSnapshot.GetFocus(skillId) >= maxFocus))
            {
                return;
            }

            _draft.AddFocusStep(skillId);
            ClearNonStaleWarning();
            RecalculateAll();
        }

        private void OnDecrementFocus(string skillId)
        {
            if (_draft.GetFocusTarget(skillId) <= GetFocusFloor(skillId))
            {
                return;
            }

            if (!_draft.RemoveLastFocusStep(skillId))
            {
                return;
            }

            _projection.PruneUnreachablePerks(_draft, _catalog, _evaluator, _heroSnapshot);
            ClearNonStaleWarning();
            RecalculateAll();
        }

        private void OnTogglePerk(string perkId)
        {
            PerkDefinition perk = _catalog.GetPerk(perkId);
            if (perk == null)
            {
                return;
            }

            if (_draft.HasPerk(perkId))
            {
                RemovePerkId(_draft.PerkIds, perkId);
            }
            else
            {
                if (!_projection.IsPerkReachable(perkId, _draft, _catalog, _evaluator, _heroSnapshot))
                {
                    return;
                }

                if (perk.HasAlternative)
                {
                    RemovePerkId(_draft.PerkIds, perk.AlternativePerkId);
                }

                _draft.PerkIds.Add(perkId);
            }

            ClearNonStaleWarning();
            RecalculateAll();
        }

        private void OnMoveAttributeStepUp(int draftIndex)
        {
            if (draftIndex <= _baselineAttributeCount)
            {
                return;
            }

            if (_draft.MoveAttributeStep(draftIndex, draftIndex - 1))
            {
                RecalculateAll();
            }
        }

        private void OnMoveAttributeStepDown(int draftIndex)
        {
            if (draftIndex < _baselineAttributeCount || draftIndex >= _draft.AttributeSteps.Count - 1)
            {
                return;
            }

            if (_draft.MoveAttributeStep(draftIndex, draftIndex + 1))
            {
                RecalculateAll();
            }
        }

        private void OnRemoveAttributeStepAt(int draftIndex)
        {
            if (draftIndex < _baselineAttributeCount)
            {
                return;
            }

            if (_draft.RemoveAttributeStepAt(draftIndex))
            {
                _projection.PruneUnreachablePerks(_draft, _catalog, _evaluator, _heroSnapshot);
                ClearNonStaleWarning();
                RecalculateAll();
            }
        }

        private void OnMoveFocusStepUp(int draftIndex)
        {
            if (draftIndex <= _baselineFocusCount)
            {
                return;
            }

            if (_draft.MoveFocusStep(draftIndex, draftIndex - 1))
            {
                RecalculateAll();
            }
        }

        private void OnMoveFocusStepDown(int draftIndex)
        {
            if (draftIndex < _baselineFocusCount || draftIndex >= _draft.FocusSteps.Count - 1)
            {
                return;
            }

            if (_draft.MoveFocusStep(draftIndex, draftIndex + 1))
            {
                RecalculateAll();
            }
        }

        private void OnRemoveFocusStepAt(int draftIndex)
        {
            if (draftIndex < _baselineFocusCount)
            {
                return;
            }

            if (_draft.RemoveFocusStepAt(draftIndex))
            {
                _projection.PruneUnreachablePerks(_draft, _catalog, _evaluator, _heroSnapshot);
                ClearNonStaleWarning();
                RecalculateAll();
            }
        }

        private void FillBranchSide(bool selectBottom)
        {
            if (string.IsNullOrEmpty(_selectedSkillId))
            {
                return;
            }

            IReadOnlyList<PerkDefinition> perks = _catalog.GetPerksForSkill(_selectedSkillId);
            if (perks.Count == 0)
            {
                return;
            }

            ProjectedStats projected = _projection.GetProjectedStats(_draft, _catalog, _heroSnapshot);

            foreach (var tierGroup in perks.GroupBy(p => p.RequiredSkillLevel).OrderBy(g => g.Key))
            {
                List<PerkDefinition> tierPerks = tierGroup.OrderBy(p => p.RowSlot).ThenBy(p => p.Id, StringComparer.Ordinal).ToList();
                PerkDefinition chosen;
                if (tierPerks.Count == 1)
                {
                    chosen = tierPerks[0];
                }
                else
                {
                    int desiredSlot = selectBottom ? 1 : 0;
                    chosen = tierPerks.FirstOrDefault(p => p.RowSlot == desiredSlot)
                        ?? (selectBottom ? tierPerks[tierPerks.Count - 1] : tierPerks[0]);
                }

                if (chosen == null || !_projection.IsPerkReachable(chosen, projected, _catalog, _evaluator))
                {
                    continue;
                }

                for (int i = 0; i < tierPerks.Count; i++)
                {
                    if (!string.Equals(tierPerks[i].Id, chosen.Id, StringComparison.Ordinal))
                    {
                        RemovePerkId(_draft.PerkIds, tierPerks[i].Id);
                    }
                }

                if (!_draft.HasPerk(chosen.Id))
                {
                    _draft.PerkIds.Add(chosen.Id);
                }
            }

            ClearNonStaleWarning();
            RecalculateAll();
        }

        private void RecalculateAll()
        {
            if (_draft == null)
            {
                return;
            }

            // Guarantee hero floor & stable [baseline][pending] partition
            HeroPlanPartition partition = PlanCalculator.EnsureHeroFloorAndPartition(_draft, _heroSnapshot, _catalog);
            _baselineAttributeCount = partition.BaselineAttributeCount;
            _baselineFocusCount = partition.BaselineFocusCount;

            // 1. Hero-aware budget summary & min level
            HeroPlanBudgetSummary budget = PlanCalculator.GetHeroBudgetSummary(_draft, _heroSnapshot, _catalog.Rules);
            MinLevelNumberText = budget.RequiredLevel.ToString(CultureInfo.CurrentCulture);
            AttributeStepCount = budget.RemainingAttributePoints;
            FocusStepCount = budget.RemainingFocusPoints;

            string minLevelSummary = HeroPlannerTexts.Localize(
                "str_coop_heroplanner_min_level",
                new Dictionary<string, string>(StringComparer.Ordinal)
                {
                    ["LEVEL"] = MinLevelNumberText
                });
            string minLevelTip = minLevelSummary + "\n" + HeroPlannerTexts.Localize("str_coop_heroplanner_min_level_hint");
            if (!string.Equals(_cachedMinLevelHintText, minLevelTip, StringComparison.Ordinal))
            {
                _cachedMinLevelHintText = minLevelTip;
                MinLevelHint = new HintViewModel(new TextObject("{=!}" + minLevelTip));
            }

            string attrTip = HeroPlannerTexts.Localize(
                "str_coop_heroplanner_attr_counter",
                new Dictionary<string, string>(StringComparer.Ordinal)
                {
                    ["COUNT"] = budget.RemainingAttributePoints.ToString(CultureInfo.CurrentCulture)
                });
            if (!string.Equals(_cachedAttrHintText, attrTip, StringComparison.Ordinal))
            {
                _cachedAttrHintText = attrTip;
                AttributeCounterHint = new HintViewModel(new TextObject("{=!}" + attrTip));
            }

            string focusTip = HeroPlannerTexts.Localize(
                "str_coop_heroplanner_focus_counter",
                new Dictionary<string, string>(StringComparer.Ordinal)
                {
                    ["COUNT"] = budget.RemainingFocusPoints.ToString(CultureInfo.CurrentCulture)
                });
            if (!string.Equals(_cachedFocusHintText, focusTip, StringComparison.Ordinal))
            {
                _cachedFocusHintText = focusTip;
                FocusCounterHint = new HintViewModel(new TextObject("{=!}" + focusTip));
            }

            // 2. Attributes
            int maxAttr = _catalog.Rules.MaxAttribute;
            for (int i = 0; i < _attributes.Count; i++)
            {
                EditorAttributeItemVM attrVm = _attributes[i];
                string attrId = attrVm.Definition.Id;
                attrVm.Refresh(
                    _heroSnapshot.GetAttribute(attrId),
                    _draft.GetAttributeTarget(attrId),
                    GetAttributeFloor(attrId),
                    maxAttr);
            }

            // 3. Conflicts & Skills grid
            IReadOnlyList<SkillConflictGroup> conflicts = ResetQuoteCalculator.FindConflicts(_heroSnapshot, _draft, _catalog);
            var conflictSkills = new HashSet<string>(conflicts.Select(c => c.SkillId), StringComparer.Ordinal);

            int maxFocus = _catalog.Rules.MaxFocusPerSkill;
            for (int i = 0; i < _skills.Count; i++)
            {
                EditorSkillItemVM skillVm = _skills[i];
                string skillId = skillVm.Definition.Id;
                skillVm.Refresh(
                    _heroSnapshot.GetSkillValue(skillId),
                    _heroSnapshot.GetFocus(skillId),
                    _draft.GetFocusTarget(skillId),
                    GetFocusFloor(skillId),
                    maxFocus,
                    conflictSkills.Contains(skillId),
                    string.Equals(skillId, _selectedSkillId, StringComparison.Ordinal));
            }

            // 4. Center selected skill header, max-level bonuses, horizontal perk tree bar & big focus control
            ProjectedStats projected = _projection.GetProjectedStats(_draft, _catalog, _heroSnapshot);
            RebuildSelectedSkillBranch(projected);

            // 5. Right column numbered queues (pending steps above hero's current stats)
            RebuildQueues();
            NotifyModeProperties();
        }

        private void RebuildSelectedSkillBranch(ProjectedStats projected)
        {
            SkillDefinition skillDef = _catalog.GetSkill(_selectedSkillId);
            if (skillDef == null)
            {
                SelectedSkillNameText = string.Empty;
                SelectedSkillAttributesText = string.Empty;
                ProjectedCeilingText = string.Empty;
                SelectedSkillDescriptionText = string.Empty;
                SelectedSkillHowToLearnText = string.Empty;
                SelectedSkillLearningRateText = string.Empty;
                SkillProgressBarWidth = 0f;
                CurrentLimitBarX = 0f;
                CurrentLimitBarWidth = 0f;
                CurrentLimitBarInnerX = 0f;
                HasCurrentLimitBar = false;
                PlannedZoneBarX = 0f;
                PlannedZoneBarWidth = 0f;
                PlannedZoneBarInnerX = 0f;
                HasPlannedZoneBar = false;
                ProjectedCeilingBarX = 0f;
                HasProjectedCeilingMarker = false;
                _selectedSkillEffects.Clear();
                _branchPerks.Clear();
                _branchPerksSkillId = string.Empty;
                return;
            }

            int actualLevel = _heroSnapshot.GetSkillValue(skillDef.Id);
            int actualFocus = _heroSnapshot.GetFocus(skillDef.Id);
            int plannedFocus = _draft.GetFocusTarget(skillDef.Id);
            int focusFloor = GetFocusFloor(skillDef.Id);
            int projectedFocus = projected.GetFocus(skillDef.Id);
            int ceiling = _projection.GetSkillCeiling(
                skillDef.Id,
                projected.Attributes,
                projectedFocus,
                projected.GetStartingSkillLevel(skillDef.Id),
                _catalog,
                _evaluator);

            float projectedRate = _evaluator.CalculateLearningRate(
                projected.Attributes,
                projectedFocus,
                actualLevel,
                skillDef.Id);

            // Vanilla Skill Header texts
            SelectedSkillNameText = skillDef.DisplayName;
            var attrNames = new List<string>(skillDef.AttributeIds.Count);
            for (int i = 0; i < skillDef.AttributeIds.Count; i++)
            {
                string aId = skillDef.AttributeIds[i];
                AttributeDefinition aDef = _catalog.GetAttribute(aId);
                attrNames.Add(aDef?.DisplayName ?? aId);
            }

            SelectedSkillAttributesText = string.Join(", ", attrNames);
            ProjectedCeilingText = "Max ~ " + ceiling.ToString(CultureInfo.CurrentCulture);

            SkillObject liveSkill = BannerlordCatalogAdapter.FindSkill(skillDef.Id);
            SelectedSkillDescriptionText = liveSkill?.Description?.ToString() ?? string.Empty;
            SelectedSkillHowToLearnText = liveSkill?.HowToLearnSkillText?.ToString() ?? string.Empty;

            // Vanilla Skill Effects evaluated at the planned maximum reachable level (ceiling)
            _selectedSkillEffects.Clear();
            if (liveSkill != null && SkillEffect.All != null)
            {
                int bonusLevel = Math.Max(0, ceiling);
                for (int i = 0; i < SkillEffect.All.Count; i++)
                {
                    SkillEffect effect = SkillEffect.All[i];
                    if (effect == null || effect.EffectedSkill != liveSkill)
                    {
                        continue;
                    }

                    try
                    {
                        string effectText = CampaignUIHelper.GetSkillEffectText(effect, bonusLevel);
                        if (!string.IsNullOrEmpty(effectText))
                        {
                            _selectedSkillEffects.Add(new BindingListStringItem(effectText));
                        }
                    }
                    catch
                    {
                        // Guard against malformed third-party SkillEffect localization
                    }
                }
            }

            // Learning rate + ceiling summary above Focus Points control
            string learningRateStr = FormatVanillaLearningRate(projectedRate);
            SelectedSkillLearningRateText = learningRateStr + "  •  " + ProjectedCeilingText;

            // Big 5-bar Focus control
            int maxFocus = _catalog.Rules.MaxFocusPerSkill;
            for (int i = 0; i < _selectedSkillFocusPips.Count; i++)
            {
                bool isActual = i < actualFocus;
                bool isPlanned = i < plannedFocus;
                _selectedSkillFocusPips[i].SetState(isActual, isPlanned);
            }

            CanDecrementSelectedSkillFocus = plannedFocus > focusFloor;
            CanIncrementSelectedSkillFocus = (maxFocus <= 0 || plannedFocus < maxFocus) &&
                                             (maxFocus <= 0 || actualFocus < maxFocus);

            // Horizontal Perk Tree Bar coordinates
            IReadOnlyList<PerkDefinition> rawPerks = _catalog.GetPerksForSkill(skillDef.Id);
            var tierGroups = rawPerks
                .GroupBy(p => p.RequiredSkillLevel)
                .OrderBy(g => g.Key)
                .ToList();

            int maxPerkLevel = tierGroups.Count > 0 ? tierGroups[tierGroups.Count - 1].Key : 300;
            float maxScale = Math.Max(325f, Math.Max(300, maxPerkLevel) + 25f);

            // Zone 1: Yellow/Amber actual attained skill level
            float actualX = Clamp((actualLevel / maxScale) * PerkBarWidth, 0f, PerkBarWidth);
            SkillProgressBarWidth = actualX;

            // Zone 2: Green vanilla current learning limit (full learning speed zone before penalty)
            var actualAttrs = new Dictionary<string, int>(_catalog.Attributes.Count, StringComparer.Ordinal);
            for (int i = 0; i < _catalog.Attributes.Count; i++)
            {
                string aId = _catalog.Attributes[i].Id;
                actualAttrs[aId] = _heroSnapshot.GetAttribute(aId);
            }

            float currentLearningLimit = (float)Math.Round(_evaluator.CalculateLearningLimit(actualAttrs, actualFocus, skillDef.Id));
            float greenEndX = Clamp((currentLearningLimit / maxScale) * PerkBarWidth, 0f, PerkBarWidth);
            float greenWidth = Math.Max(0f, greenEndX - actualX);
            CurrentLimitBarX = actualX;
            CurrentLimitBarWidth = greenWidth;
            CurrentLimitBarInnerX = -actualX;
            HasCurrentLimitBar = greenWidth > 0.5f;

            // Zone 3: Atmospheric painted blue planned potential from max(actual, currentLimit) up to projected ceiling
            float ceilingX = Clamp((ceiling / maxScale) * PerkBarWidth, 0f, PerkBarWidth);
            float blueStartX = Math.Max(actualX, greenEndX);
            float blueWidth = Math.Max(0f, ceilingX - blueStartX);
            PlannedZoneBarX = blueStartX;
            PlannedZoneBarWidth = blueWidth;
            PlannedZoneBarInnerX = -blueStartX;
            HasPlannedZoneBar = blueWidth > 0.5f;

            ProjectedCeilingBarX = Clamp(ceilingX, 0f, PerkBarWidth - 3f);
            HasProjectedCeilingMarker = ceiling > 0;

            for (int i = 0; i < _barMilestones.Count && i < BarMilestoneLevels.Length; i++)
            {
                int lvl = BarMilestoneLevels[i];
                _barMilestones[i].Update(lvl, (lvl / maxScale) * PerkBarWidth);
            }

            // Compute non-overlapping horizontal X centers for each tier
            int tierCount = tierGroups.Count;
            float leftLimit = 40f;
            float rightLimit = PerkBarWidth - 40f;
            float maxAllowedGap = tierCount > 1 ? (rightLimit - leftLimit) / (tierCount - 1) : 0f;
            float minGap = Math.Min(69f, maxAllowedGap);

            float[] tierCenters = new float[tierCount];
            for (int i = 0; i < tierCount; i++)
            {
                float rawX = (tierGroups[i].Key / maxScale) * PerkBarWidth;
                tierCenters[i] = Clamp(rawX, leftLimit, rightLimit);
            }

            for (int i = 1; i < tierCount; i++)
            {
                if (tierCenters[i] < tierCenters[i - 1] + minGap)
                {
                    tierCenters[i] = tierCenters[i - 1] + minGap;
                }
            }

            if (tierCount > 0 && tierCenters[tierCount - 1] > rightLimit)
            {
                tierCenters[tierCount - 1] = rightLimit;
                for (int i = tierCount - 2; i >= 0; i--)
                {
                    if (tierCenters[i] > tierCenters[i + 1] - minGap)
                    {
                        tierCenters[i] = tierCenters[i + 1] - minGap;
                    }
                }
            }

            // Flatten ordered perks with exact (BarX, BarY)
            var layoutItems = new List<(PerkDefinition Perk, float X, float Y)>(rawPerks.Count);
            for (int t = 0; t < tierCount; t++)
            {
                List<PerkDefinition> tierPerks = tierGroups[t]
                    .OrderBy(p => p.RowSlot)
                    .ThenBy(p => p.Id, StringComparer.Ordinal)
                    .ToList();

                float barX = Clamp(tierCenters[t] - PerkHalfShieldWidth, 4f, PerkBarWidth - PerkShieldWidth - 4f);
                if (tierPerks.Count == 1)
                {
                    layoutItems.Add((tierPerks[0], barX, 61f));
                }
                else if (tierPerks.Count == 2)
                {
                    layoutItems.Add((tierPerks[0], barX, 14f));
                    layoutItems.Add((tierPerks[1], barX, 108f));
                }
                else
                {
                    for (int k = 0; k < tierPerks.Count; k++)
                    {
                        float frac = tierPerks.Count > 1 ? (float)k / (tierPerks.Count - 1) : 0.5f;
                        layoutItems.Add((tierPerks[k], barX, 8f + frac * 108f));
                    }
                }
            }

            bool reuseInPlace = string.Equals(_branchPerksSkillId, skillDef.Id, StringComparison.Ordinal) &&
                                _branchPerks.Count == layoutItems.Count;

            if (!reuseInPlace)
            {
                _branchPerks.Clear();
                _branchPerksSkillId = skillDef.Id;
            }

            for (int i = 0; i < layoutItems.Count; i++)
            {
                var item = layoutItems[i];
                PerkDefinition perkDef = item.Perk;
                bool isOwned = _heroSnapshot.HasPerk(perkDef.Id);
                bool isPlanned = _draft.HasPerk(perkDef.Id);
                bool isConflict = isPlanned && perkDef.HasAlternative && _heroSnapshot.HasPerk(perkDef.AlternativePerkId);
                bool isReachable = perkDef.RequiredSkillLevel <= ceiling;
                PerkObject livePerk = BannerlordCatalogAdapter.FindPerk(perkDef.Id);

                EditorBranchPerkVM vm;
                if (reuseInPlace)
                {
                    vm = _branchPerks[i];
                }
                else
                {
                    vm = new EditorBranchPerkVM(OnTogglePerk);
                    _branchPerks.Add(vm);
                }

                vm.BindPerk(perkDef, livePerk, item.X, item.Y, isOwned, isPlanned, isConflict, isReachable, ceiling);
            }
        }

        private void RebuildQueues()
        {
            int pendingAttrCount = Math.Max(0, _draft.AttributeSteps.Count - _baselineAttributeCount);
            int pendingFocusCount = Math.Max(0, _draft.FocusSteps.Count - _baselineFocusCount);

            AttributeQueueHeader = HeroPlannerTexts.Localize(
                "str_coop_heroplanner_attr_queue",
                new Dictionary<string, string>(StringComparer.Ordinal)
                {
                    ["COUNT"] = pendingAttrCount.ToString(CultureInfo.CurrentCulture)
                });

            FocusQueueHeader = HeroPlannerTexts.Localize(
                "str_coop_heroplanner_focus_queue",
                new Dictionary<string, string>(StringComparer.Ordinal)
                {
                    ["COUNT"] = pendingFocusCount.ToString(CultureInfo.CurrentCulture)
                });

            _attributeQueue.Clear();
            var attrSeen = new Dictionary<string, int>(StringComparer.Ordinal);
            for (int i = 0; i < _draft.AttributeSteps.Count; i++)
            {
                string attrId = _draft.AttributeSteps[i];
                attrSeen.TryGetValue(attrId, out int count);
                count++;
                attrSeen[attrId] = count;

                if (i < _baselineAttributeCount)
                {
                    continue;
                }

                int displayIndex = i - _baselineAttributeCount;
                string name = _catalog.GetAttribute(attrId)?.DisplayName ?? attrId;
                _attributeQueue.Add(new QueueStepItemVM(
                    displayIndex,
                    i,
                    name,
                    1 + count,
                    pendingAttrCount,
                    OnMoveAttributeStepUp,
                    OnMoveAttributeStepDown,
                    OnRemoveAttributeStepAt));
            }

            _focusQueue.Clear();
            var focusSeen = new Dictionary<string, int>(StringComparer.Ordinal);
            for (int i = 0; i < _draft.FocusSteps.Count; i++)
            {
                string skillId = _draft.FocusSteps[i];
                focusSeen.TryGetValue(skillId, out int count);
                count++;
                focusSeen[skillId] = count;

                if (i < _baselineFocusCount)
                {
                    continue;
                }

                int displayIndex = i - _baselineFocusCount;
                string name = _catalog.GetSkill(skillId)?.DisplayName ?? skillId;
                _focusQueue.Add(new QueueStepItemVM(
                    displayIndex,
                    i,
                    name,
                    count,
                    pendingFocusCount,
                    OnMoveFocusStepUp,
                    OnMoveFocusStepDown,
                    OnRemoveFocusStepAt));
            }
        }

        private void RebuildHistoryList()
        {
            _historyItems.Clear();
            for (int i = _history.Count - 1; i >= 0; i--)
            {
                PlanHistoryEntry entry = _history[i];
                if (entry == null)
                {
                    continue;
                }

                int totalHours = Math.Max(0, (int)Math.Floor(entry.TimestampHours));
                int day = (totalHours / 24) + 1;
                int hour = totalHours % 24;
                string timeText = "D" + day.ToString(CultureInfo.CurrentCulture) + " " + hour.ToString("00", CultureInfo.CurrentCulture) + "h";
                string desc = HeroPlannerTexts.FormatHistoryEntry(entry, _catalog);
                _historyItems.Add(new HistoryEntryItemVM(timeText, desc));
            }

            OnPropertyChangedWithValue(IsHistoryEmpty, nameof(IsHistoryEmpty));
        }

        private void NotifyModeProperties()
        {
            OnPropertyChangedWithValue(IsAttributeOrdered, nameof(IsAttributeOrdered));
            OnPropertyChangedWithValue(IsAttributeSmart, nameof(IsAttributeSmart));
            OnPropertyChangedWithValue(IsFocusOrdered, nameof(IsFocusOrdered));
            OnPropertyChangedWithValue(IsFocusSmart, nameof(IsFocusSmart));
        }

        private void PromptSaveBuildTemplate(DevelopmentPlan planToSave)
        {
            PromptForTemplateName(
                HeroPlannerTexts.Localize("str_coop_heroplanner_save_template"),
                _heroSnapshot.HeroName,
                name => SaveTemplateEntryWithConflictPrompt(
                    new TemplateEntry
                    {
                        Kind = TemplateKind.Build,
                        Name = name,
                        SkillId = string.Empty,
                        Plan = planToSave.Clone()
                    }));
        }

        private void SaveTemplateEntryWithConflictPrompt(TemplateEntry entry)
        {
            var result = _templateLibrary.SaveTemplate(entry, _catalog, allowOverwrite: false);
            if (result.Status == TemplateOperationStatus.NameConflict)
            {
                string title = HeroPlannerTexts.Localize("str_coop_heroplanner_name_conflict_title");
                string body = HeroPlannerTexts.Localize(
                    "str_coop_heroplanner_name_conflict_body",
                    new Dictionary<string, string>(StringComparer.Ordinal) { ["NAME"] = entry.Name ?? string.Empty });
                string replaceText = HeroPlannerTexts.Localize("str_coop_heroplanner_replace");
                string cancelText = HeroPlannerTexts.Localize("str_coop_heroplanner_cancel");

                InformationManager.ShowInquiry(new InquiryData(
                    title,
                    body,
                    isAffirmativeOptionShown: true,
                    isNegativeOptionShown: true,
                    affirmativeText: replaceText,
                    negativeText: cancelText,
                    affirmativeAction: () =>
                    {
                        var forced = _templateLibrary.SaveTemplate(entry, _catalog, allowOverwrite: true);
                        ReportTemplateSaveOutcome(forced);
                    },
                    negativeAction: null));
                return;
            }

            ReportTemplateSaveOutcome(result);
        }

        private void ReportTemplateSaveOutcome(TemplateOperationResult result)
        {
            if (result == null)
            {
                return;
            }

            if (!result.IsSuccess)
            {
                if (result.ValidationErrors != null && result.ValidationErrors.Count > 0)
                {
                    ValidationError first = result.ValidationErrors[0];
                    WarningBannerText = HeroPlannerTexts.FormatError(first.MessageCode, first.Arguments, _catalog);
                }
                else
                {
                    WarningBannerText = HeroPlannerTexts.FormatError(result.MessageCode, result.MessageArgs, _catalog);
                }

                return;
            }

            ClearNonStaleWarning();
            StatusMessageText = HeroPlannerTexts.Localize(
                "str_coop_heroplanner_template_saved",
                new Dictionary<string, string>(StringComparer.Ordinal)
                {
                    ["NAME"] = result.Entry?.Name ?? string.Empty
                });
        }

        private void ConfirmDiscardIfDirty(Action onProceed)
        {
            if (!IsDirty)
            {
                onProceed?.Invoke();
                return;
            }

            string title = HeroPlannerTexts.Localize("str_coop_heroplanner_discard_title");
            string body = HeroPlannerTexts.Localize("str_coop_heroplanner_discard_body");
            string okBtn = HeroPlannerTexts.Localize("str_coop_heroplanner_confirm");
            string cancelBtn = HeroPlannerTexts.Localize("str_coop_heroplanner_cancel");

            InformationManager.ShowInquiry(new InquiryData(
                title,
                body,
                isAffirmativeOptionShown: true,
                isNegativeOptionShown: true,
                affirmativeText: okBtn,
                negativeText: cancelBtn,
                affirmativeAction: onProceed,
                negativeAction: null));
        }

        private void ClearNonStaleWarning()
        {
            if (!CanReloadLatestRevision)
            {
                WarningBannerText = string.Empty;
            }
        }

        private string FormatValidationError(ValidationResult validation)
        {
            ValidationError first = validation?.FirstError;
            if (first == null)
            {
                return string.Empty;
            }

            string detail = HeroPlannerTexts.FormatError(first.MessageCode, first.Arguments, _catalog);
            return HeroPlannerTexts.Localize(
                "str_coop_heroplanner_invalid_plan_error",
                new Dictionary<string, string>(StringComparer.Ordinal)
                {
                    ["REASON"] = detail
                });
        }

        private static string FormatVanillaLearningRate(float rate)
        {
            string formatted = rate.ToString("0.00", CultureInfo.CurrentCulture);
            try
            {
                TextObject text = GameTexts.FindText("str_learning_rate_COUNT")?.CopyTextObject();
                if (text != null)
                {
                    text.SetTextVariable("COUNT", formatted);
                    return text.ToString();
                }
            }
            catch
            {
                // Fallback below
            }

            return "x " + formatted;
        }

        private static string SafeFindVanillaText(string id, string fallback)
        {
            try
            {
                string found = GameTexts.FindText(id)?.ToString();
                if (!string.IsNullOrEmpty(found) &&
                    !found.StartsWith("ERROR:", StringComparison.OrdinalIgnoreCase))
                {
                    return found;
                }
            }
            catch
            {
                // Fallback below
            }

            return fallback;
        }

        private static void PromptForTemplateName(string title, string defaultName, Action<string> onSubmit)
        {
            string okText = HeroPlannerTexts.Localize("str_coop_heroplanner_confirm");
            string cancelText = HeroPlannerTexts.Localize("str_coop_heroplanner_cancel");
            string emptyErr = HeroPlannerTexts.Localize("str_coop_heroplanner_err_name_empty");

            InformationManager.ShowTextInquiry(new TextInquiryData(
                title,
                string.Empty,
                isAffirmativeOptionShown: true,
                isNegativeOptionShown: true,
                affirmativeText: okText,
                negativeText: cancelText,
                affirmativeAction: input => onSubmit?.Invoke((input ?? string.Empty).Trim()),
                negativeAction: null,
                shouldInputBeObfuscated: false,
                textCondition: input => string.IsNullOrWhiteSpace(input)
                    ? new Tuple<bool, string>(false, emptyErr)
                    : new Tuple<bool, string>(true, string.Empty),
                soundEventPath: string.Empty,
                defaultInputText: defaultName ?? string.Empty));
        }

        private static void RemovePerkId(List<string> perkIds, string perkId)
        {
            if (perkIds == null || string.IsNullOrEmpty(perkId))
            {
                return;
            }

            for (int i = perkIds.Count - 1; i >= 0; i--)
            {
                if (string.Equals(perkIds[i], perkId, StringComparison.Ordinal))
                {
                    perkIds.RemoveAt(i);
                }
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

        private void RefreshStaticTexts()
        {
            SkillsTitleText = SafeFindVanillaText("str_skills", "Skills");
            HowToLearnTitleText = SafeFindVanillaText("str_how_to_learn", "How to learn");
            FocusPointsTitleText = SafeFindVanillaText("str_focus_points", "Focus Points");

            TemplatesButtonText = HeroPlannerTexts.Localize("str_coop_heroplanner_templates");
            LoadTemplateText = HeroPlannerTexts.Localize("str_coop_heroplanner_load_template");
            SaveTemplateText = HeroPlannerTexts.Localize("str_coop_heroplanner_save_template");
            BaseOnHeroText = HeroPlannerTexts.Localize("str_coop_heroplanner_copy_hero");
            ReloadText = HeroPlannerTexts.Localize("str_coop_heroplanner_reload");
            SelectAllTopText = HeroPlannerTexts.Localize("str_coop_heroplanner_select_all_top");
            SelectAllBottomText = HeroPlannerTexts.Localize("str_coop_heroplanner_select_all_bottom");
            ClearBranchText = HeroPlannerTexts.Localize("str_coop_heroplanner_clear_branch");
            SaveBranchText = HeroPlannerTexts.Localize("str_coop_heroplanner_save_branch");
            InsertBranchText = HeroPlannerTexts.Localize("str_coop_heroplanner_insert_branch");
            ModeOrderedText = HeroPlannerTexts.Localize("str_coop_heroplanner_mode_ordered");
            ModeSmartText = HeroPlannerTexts.Localize("str_coop_heroplanner_mode_smart");
            HistoryButtonText = HeroPlannerTexts.Localize("str_coop_heroplanner_history");
            HistoryEmptyText = HeroPlannerTexts.Localize("str_coop_heroplanner_hist_empty");
            RemovePlanText = HeroPlannerTexts.Localize("str_coop_heroplanner_remove_plan");
            CancelText = HeroPlannerTexts.Localize("str_coop_heroplanner_cancel");
            SaveText = HeroPlannerTexts.Localize("str_coop_heroplanner_save");
            CloseText = HeroPlannerTexts.Localize("str_coop_heroplanner_close");
        }
    }
}

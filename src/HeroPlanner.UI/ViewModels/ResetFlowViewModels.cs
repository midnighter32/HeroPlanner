using System;
using System.Collections.Generic;
using System.Globalization;
using HeroPlanner.Core.Calculation;
using HeroPlanner.Core.Models;
using HeroPlanner.Core.Serialization;
using HeroPlanner.Localization;
using TaleWorlds.Library;

namespace HeroPlanner.UI.ViewModels
{
    public sealed class ConflictBranchItemVM : ViewModel
    {
        private bool _isReset;

        public ConflictBranchItemVM(
            string skillId,
            string headerText,
            string conflictDetailText,
            string keepText,
            string resetText)
        {
            SkillId = skillId ?? string.Empty;
            HeaderText = headerText ?? string.Empty;
            ConflictDetailText = conflictDetailText ?? string.Empty;
            KeepText = keepText ?? string.Empty;
            ResetText = resetText ?? string.Empty;
            _isReset = false;
        }

        public string SkillId { get; }

        [DataSourceProperty]
        public string HeaderText { get; }

        [DataSourceProperty]
        public string ConflictDetailText { get; }

        [DataSourceProperty]
        public string KeepText { get; }

        [DataSourceProperty]
        public string ResetText { get; }

        [DataSourceProperty]
        public bool IsKeep => !_isReset;

        [DataSourceProperty]
        public bool IsReset
        {
            get => _isReset;
            set
            {
                if (_isReset != value)
                {
                    _isReset = value;
                    OnPropertyChangedWithValue(value, nameof(IsReset));
                    OnPropertyChangedWithValue(!value, nameof(IsKeep));
                }
            }
        }

        public void ExecuteSelectKeep()
        {
            IsReset = false;
        }

        public void ExecuteSelectReset()
        {
            IsReset = true;
        }
    }

    public sealed class ConflictResolutionVM : ViewModel
    {
        private readonly Action<string[]> _onProceed;
        private readonly Action _onCancel;

        private bool _isOpen;
        private string _titleText = string.Empty;
        private string _proceedText = string.Empty;
        private string _backText = string.Empty;
        private MBBindingList<ConflictBranchItemVM> _branches = new MBBindingList<ConflictBranchItemVM>();

        public ConflictResolutionVM(Action<string[]> onProceed, Action onCancel)
        {
            _onProceed = onProceed ?? throw new ArgumentNullException(nameof(onProceed));
            _onCancel = onCancel ?? throw new ArgumentNullException(nameof(onCancel));
            RefreshStaticTexts();
        }

        [DataSourceProperty]
        public bool IsOpen
        {
            get => _isOpen;
            private set
            {
                if (_isOpen != value)
                {
                    _isOpen = value;
                    OnPropertyChangedWithValue(value, nameof(IsOpen));
                }
            }
        }

        [DataSourceProperty]
        public string TitleText
        {
            get => _titleText;
            private set
            {
                if (_titleText != value)
                {
                    _titleText = value;
                    OnPropertyChangedWithValue(value, nameof(TitleText));
                }
            }
        }

        [DataSourceProperty]
        public string ProceedText
        {
            get => _proceedText;
            private set
            {
                if (_proceedText != value)
                {
                    _proceedText = value;
                    OnPropertyChangedWithValue(value, nameof(ProceedText));
                }
            }
        }

        [DataSourceProperty]
        public string BackText
        {
            get => _backText;
            private set
            {
                if (_backText != value)
                {
                    _backText = value;
                    OnPropertyChangedWithValue(value, nameof(BackText));
                }
            }
        }

        [DataSourceProperty]
        public MBBindingList<ConflictBranchItemVM> Branches
        {
            get => _branches;
            private set
            {
                if (_branches != value)
                {
                    _branches = value;
                    OnPropertyChangedWithValue(value, nameof(Branches));
                }
            }
        }

        public void Open(
            IReadOnlyList<SkillConflictGroup> conflicts,
            HeroSnapshot hero,
            GameCatalog catalog)
        {
            RefreshStaticTexts();
            _branches.Clear();

            string keepText = HeroPlannerTexts.Localize("str_coop_heroplanner_conflict_keep");
            string resetText = HeroPlannerTexts.Localize("str_coop_heroplanner_conflict_reset");

            if (conflicts != null)
            {
                for (int i = 0; i < conflicts.Count; i++)
                {
                    SkillConflictGroup group = conflicts[i];
                    if (group == null)
                    {
                        continue;
                    }

                    string skillName = catalog?.GetSkill(group.SkillId)?.DisplayName ?? group.SkillId;
                    int cost = ResetQuoteCalculator.CalculateResetPrice(hero, group.SkillId);
                    string header = HeroPlannerTexts.Localize(
                        "str_coop_heroplanner_reset_branch_line",
                        new Dictionary<string, string>(StringComparer.Ordinal)
                        {
                            ["SKILL"] = skillName,
                            ["COST"] = cost.ToString(CultureInfo.CurrentCulture)
                        });

                    var detailParts = new List<string>(group.Conflicts.Count);
                    for (int c = 0; c < group.Conflicts.Count; c++)
                    {
                        PerkConflict conflict = group.Conflicts[c];
                        string desiredName = catalog?.GetPerk(conflict.DesiredPerkId)?.DisplayName ?? conflict.DesiredPerkId;
                        string ownedName = catalog?.GetPerk(conflict.OwnedAlternativePerkId)?.DisplayName ?? conflict.OwnedAlternativePerkId;
                        detailParts.Add(desiredName + " / " + ownedName);
                    }

                    _branches.Add(new ConflictBranchItemVM(
                        group.SkillId,
                        header,
                        string.Join("; ", detailParts),
                        keepText,
                        resetText));
                }
            }

            IsOpen = true;
        }

        public void Close()
        {
            IsOpen = false;
        }

        public void ExecuteProceed()
        {
            var selected = new List<string>();
            for (int i = 0; i < _branches.Count; i++)
            {
                if (_branches[i].IsReset)
                {
                    selected.Add(_branches[i].SkillId);
                }
            }

            IsOpen = false;
            _onProceed(selected.ToArray());
        }

        public void ExecuteCancel()
        {
            IsOpen = false;
            _onCancel();
        }

        private void RefreshStaticTexts()
        {
            TitleText = HeroPlannerTexts.Localize("str_coop_heroplanner_conflict_title");
            ProceedText = HeroPlannerTexts.Localize("str_coop_heroplanner_save");
            BackText = HeroPlannerTexts.Localize("str_coop_heroplanner_back");
        }
    }

    public sealed class ResetBranchLineVM : ViewModel
    {
        public ResetBranchLineVM(string lineText)
        {
            LineText = lineText ?? string.Empty;
        }

        [DataSourceProperty]
        public string LineText { get; }
    }

    public sealed class ResetConfirmVM : ViewModel
    {
        private readonly Action<string> _onConfirm;
        private readonly Action _onCancel;

        private bool _isVisible;
        private bool _isSubmitting;
        private bool _hasEnoughGold;
        private string _quoteId = string.Empty;
        private string _titleText = string.Empty;
        private string _warningText = string.Empty;
        private string _totalSummaryText = string.Empty;
        private string _bonusLossText = string.Empty;
        private string _droppedPerksText = string.Empty;
        private string _insufficientGoldText = string.Empty;
        private string _errorText = string.Empty;
        private string _confirmText = string.Empty;
        private string _cancelText = string.Empty;
        private MBBindingList<ResetBranchLineVM> _branches = new MBBindingList<ResetBranchLineVM>();

        public ResetConfirmVM(Action<string> onConfirm, Action onCancel)
        {
            _onConfirm = onConfirm ?? throw new ArgumentNullException(nameof(onConfirm));
            _onCancel = onCancel ?? throw new ArgumentNullException(nameof(onCancel));
            RefreshStaticTexts();
        }

        public string QuoteId => _quoteId;

        [DataSourceProperty]
        public bool IsVisible
        {
            get => _isVisible;
            private set
            {
                if (_isVisible != value)
                {
                    _isVisible = value;
                    OnPropertyChangedWithValue(value, nameof(IsVisible));
                }
            }
        }

        [DataSourceProperty]
        public string TitleText
        {
            get => _titleText;
            private set
            {
                if (_titleText != value)
                {
                    _titleText = value;
                    OnPropertyChangedWithValue(value, nameof(TitleText));
                }
            }
        }

        [DataSourceProperty]
        public string WarningText
        {
            get => _warningText;
            private set
            {
                if (_warningText != value)
                {
                    _warningText = value;
                    OnPropertyChangedWithValue(value, nameof(WarningText));
                }
            }
        }

        [DataSourceProperty]
        public MBBindingList<ResetBranchLineVM> Branches
        {
            get => _branches;
            private set
            {
                if (_branches != value)
                {
                    _branches = value;
                    OnPropertyChangedWithValue(value, nameof(Branches));
                }
            }
        }

        [DataSourceProperty]
        public string TotalSummaryText
        {
            get => _totalSummaryText;
            private set
            {
                if (_totalSummaryText != value)
                {
                    _totalSummaryText = value;
                    OnPropertyChangedWithValue(value, nameof(TotalSummaryText));
                }
            }
        }

        [DataSourceProperty]
        public string BonusLossText
        {
            get => _bonusLossText;
            private set
            {
                if (_bonusLossText != value)
                {
                    _bonusLossText = value;
                    OnPropertyChangedWithValue(value, nameof(BonusLossText));
                    OnPropertyChangedWithValue(HasBonusLoss, nameof(HasBonusLoss));
                }
            }
        }

        [DataSourceProperty]
        public bool HasBonusLoss => !string.IsNullOrEmpty(_bonusLossText);

        [DataSourceProperty]
        public string DroppedPerksText
        {
            get => _droppedPerksText;
            private set
            {
                if (_droppedPerksText != value)
                {
                    _droppedPerksText = value;
                    OnPropertyChangedWithValue(value, nameof(DroppedPerksText));
                    OnPropertyChangedWithValue(HasDroppedPerks, nameof(HasDroppedPerks));
                }
            }
        }

        [DataSourceProperty]
        public bool HasDroppedPerks => !string.IsNullOrEmpty(_droppedPerksText);

        [DataSourceProperty]
        public string InsufficientGoldText
        {
            get => _insufficientGoldText;
            private set
            {
                if (_insufficientGoldText != value)
                {
                    _insufficientGoldText = value;
                    OnPropertyChangedWithValue(value, nameof(InsufficientGoldText));
                }
            }
        }

        [DataSourceProperty]
        public bool IsInsufficientGold => !_hasEnoughGold;

        [DataSourceProperty]
        public string ErrorText
        {
            get => _errorText;
            private set
            {
                if (_errorText != value)
                {
                    _errorText = value;
                    OnPropertyChangedWithValue(value, nameof(ErrorText));
                    OnPropertyChangedWithValue(HasError, nameof(HasError));
                }
            }
        }

        [DataSourceProperty]
        public bool HasError => !string.IsNullOrEmpty(_errorText);

        [DataSourceProperty]
        public bool CanConfirm => _isVisible && _hasEnoughGold && !_isSubmitting && !string.IsNullOrEmpty(_quoteId);

        [DataSourceProperty]
        public string ConfirmText
        {
            get => _confirmText;
            private set
            {
                if (_confirmText != value)
                {
                    _confirmText = value;
                    OnPropertyChangedWithValue(value, nameof(ConfirmText));
                }
            }
        }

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

        public void ShowQuote(ResetQuoteDto quote, GameCatalog catalog, string optionalErrorText = null)
        {
            RefreshStaticTexts();
            _branches.Clear();

            if (quote == null)
            {
                Hide();
                return;
            }

            _quoteId = quote.QuoteId ?? string.Empty;
            _hasEnoughGold = quote.HasEnoughGold;
            _isSubmitting = false;

            var allRemovedBonuses = new List<PerkBonusDto>();
            if (quote.Branches != null)
            {
                for (int i = 0; i < quote.Branches.Count; i++)
                {
                    ResetBranchQuoteDto branch = quote.Branches[i];
                    if (branch == null)
                    {
                        continue;
                    }

                    string skillName = catalog?.GetSkill(branch.SkillId)?.DisplayName ?? branch.SkillId;
                    string line = HeroPlannerTexts.Localize(
                        "str_coop_heroplanner_reset_branch_line",
                        new Dictionary<string, string>(StringComparer.Ordinal)
                        {
                            ["SKILL"] = skillName,
                            ["COST"] = branch.Price.ToString(CultureInfo.CurrentCulture)
                        });
                    _branches.Add(new ResetBranchLineVM(line));

                    if (branch.RemovedBonuses != null && branch.RemovedBonuses.Count > 0)
                    {
                        allRemovedBonuses.AddRange(branch.RemovedBonuses);
                    }
                }
            }

            TotalSummaryText = HeroPlannerTexts.Localize(
                "str_coop_heroplanner_reset_total",
                new Dictionary<string, string>(StringComparer.Ordinal)
                {
                    ["TOTAL"] = quote.TotalCost.ToString(CultureInfo.CurrentCulture),
                    ["BALANCE_AFTER"] = quote.PayerGoldAfter.ToString(CultureInfo.CurrentCulture)
                });

            if (allRemovedBonuses.Count > 0)
            {
                string bonusSummary = HeroPlannerTexts.FormatBonusList(allRemovedBonuses, catalog, isLoss: true);
                BonusLossText = HeroPlannerTexts.Localize(
                    "str_coop_heroplanner_reset_bonus_loss",
                    new Dictionary<string, string>(StringComparer.Ordinal)
                    {
                        ["BONUSES"] = bonusSummary
                    });
            }
            else
            {
                BonusLossText = string.Empty;
            }

            if (quote.DroppedPerkIds != null && quote.DroppedPerkIds.Count > 0)
            {
                var droppedNames = new List<string>(quote.DroppedPerkIds.Count);
                for (int i = 0; i < quote.DroppedPerkIds.Count; i++)
                {
                    string id = quote.DroppedPerkIds[i];
                    droppedNames.Add(catalog?.GetPerk(id)?.DisplayName ?? id);
                }

                DroppedPerksText = HeroPlannerTexts.Localize(
                    "str_coop_heroplanner_reset_dropped_perks",
                    new Dictionary<string, string>(StringComparer.Ordinal)
                    {
                        ["PERKS"] = string.Join(", ", droppedNames)
                    });
            }
            else
            {
                DroppedPerksText = string.Empty;
            }

            if (!_hasEnoughGold)
            {
                InsufficientGoldText = HeroPlannerTexts.Localize(
                    "str_coop_heroplanner_reset_insufficient_gold",
                    new Dictionary<string, string>(StringComparer.Ordinal)
                    {
                        ["TOTAL"] = quote.TotalCost.ToString(CultureInfo.CurrentCulture),
                        ["GOLD"] = quote.PayerGoldBefore.ToString(CultureInfo.CurrentCulture)
                    });
            }
            else
            {
                InsufficientGoldText = string.Empty;
            }

            ErrorText = optionalErrorText ?? string.Empty;
            IsVisible = true;
            OnPropertyChangedWithValue(IsInsufficientGold, nameof(IsInsufficientGold));
            OnPropertyChangedWithValue(CanConfirm, nameof(CanConfirm));
        }

        public void SetSubmitting(bool submitting)
        {
            if (_isSubmitting != submitting)
            {
                _isSubmitting = submitting;
                OnPropertyChangedWithValue(CanConfirm, nameof(CanConfirm));
            }
        }

        public void SetError(string message)
        {
            _isSubmitting = false;
            ErrorText = message ?? string.Empty;
            OnPropertyChangedWithValue(CanConfirm, nameof(CanConfirm));
        }

        public void Hide()
        {
            _isSubmitting = false;
            _quoteId = string.Empty;
            ErrorText = string.Empty;
            IsVisible = false;
            OnPropertyChangedWithValue(CanConfirm, nameof(CanConfirm));
        }

        public void ExecuteConfirm()
        {
            if (!CanConfirm)
            {
                return;
            }

            _isSubmitting = true;
            OnPropertyChangedWithValue(CanConfirm, nameof(CanConfirm));
            _onConfirm(_quoteId);
        }

        public void ExecuteCancel()
        {
            Hide();
            _onCancel();
        }

        private void RefreshStaticTexts()
        {
            TitleText = HeroPlannerTexts.Localize("str_coop_heroplanner_reset_confirm_title");
            WarningText = HeroPlannerTexts.Localize("str_coop_heroplanner_reset_warning");
            ConfirmText = HeroPlannerTexts.Localize("str_coop_heroplanner_confirm");
            CancelText = HeroPlannerTexts.Localize("str_coop_heroplanner_back");
        }
    }
}

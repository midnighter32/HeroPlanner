using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using HeroPlanner.Core.Calculation;
using HeroPlanner.Core.Library;
using HeroPlanner.Core.Models;
using HeroPlanner.Localization;
using TaleWorlds.Core;
using TaleWorlds.Library;

namespace HeroPlanner.UI.ViewModels
{
    public enum TemplateManagerTab
    {
        Builds = 0,
        Branches = 1,
        Import = 2
    }

    public sealed class TemplateListItemVM : ViewModel
    {
        private readonly Action<TemplateListItemVM> _onSelect;
        private bool _isSelected;

        public TemplateListItemVM(
            TemplateEntry entry,
            bool isBranchCard,
            string skillId,
            string minLevelText,
            string detailLine1,
            string detailLine2,
            string detailLine3,
            string detailLine4,
            Action<TemplateListItemVM> onSelect)
        {
            Entry = entry ?? throw new ArgumentNullException(nameof(entry));
            Name = entry.Name ?? string.Empty;
            IsBranchCard = isBranchCard;
            IsBuildCard = !isBranchCard;
            SkillId = skillId ?? string.Empty;
            MinLevelText = minLevelText ?? string.Empty;
            DetailLine1 = detailLine1 ?? string.Empty;
            DetailLine2 = detailLine2 ?? string.Empty;
            DetailLine3 = detailLine3 ?? string.Empty;
            DetailLine4 = detailLine4 ?? string.Empty;
            _onSelect = onSelect;
        }

        public TemplateEntry Entry { get; }

        [DataSourceProperty]
        public string Name { get; }

        [DataSourceProperty]
        public bool IsBranchCard { get; }

        [DataSourceProperty]
        public bool IsBuildCard { get; }

        [DataSourceProperty]
        public string SkillId { get; }

        [DataSourceProperty]
        public string MinLevelText { get; }

        [DataSourceProperty]
        public string DetailLine1 { get; }

        [DataSourceProperty]
        public string DetailLine2 { get; }

        [DataSourceProperty]
        public string DetailLine3 { get; }

        [DataSourceProperty]
        public string DetailLine4 { get; }

        [DataSourceProperty]
        public bool HasDetailLine2 => !string.IsNullOrEmpty(DetailLine2);

        [DataSourceProperty]
        public bool HasDetailLine3 => !string.IsNullOrEmpty(DetailLine3);

        [DataSourceProperty]
        public bool HasDetailLine4 => !string.IsNullOrEmpty(DetailLine4);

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

        public void ExecuteSelect()
        {
            _onSelect?.Invoke(this);
        }
    }

    public sealed class ImportFileItemVM : ViewModel
    {
        private readonly Action<string> _onImport;

        public ImportFileItemVM(string fullPath, string importButtonText, Action<string> onImport)
        {
            FullPath = fullPath ?? string.Empty;
            FileName = Path.GetFileName(FullPath) ?? FullPath;
            ImportButtonText = importButtonText ?? string.Empty;
            _onImport = onImport;
        }

        public string FullPath { get; }

        [DataSourceProperty]
        public string FileName { get; }

        [DataSourceProperty]
        public string ImportButtonText { get; }

        public void ExecuteImport()
        {
            _onImport?.Invoke(FullPath);
        }
    }

    public sealed class TemplateManagerVM : ViewModel
    {
        private readonly TemplateLibrary _library;
        private readonly Func<GameCatalog> _getCatalog;
        private readonly Action<TemplateEntry> _onLoadBuild;
        private readonly Action<TemplateEntry> _onInsertBranch;
        private readonly Action<string> _onStatusFeedback;

        private bool _isOpen;
        private TemplateManagerTab _activeTab = TemplateManagerTab.Builds;
        private string _currentSkillId = string.Empty;
        private string _titleText = string.Empty;
        private string _buildsTabText = string.Empty;
        private string _branchesTabText = string.Empty;
        private string _importTabText = string.Empty;
        private string _importDirectoryText = string.Empty;
        private string _noImportFilesText = string.Empty;
        private string _emptyTemplatesText = string.Empty;
        private string _applySelectedText = string.Empty;
        private string _duplicateSelectedText = string.Empty;
        private string _renameSelectedText = string.Empty;
        private string _exportSelectedText = string.Empty;
        private string _deleteSelectedText = string.Empty;
        private string _feedbackText = string.Empty;
        private string _refreshText = string.Empty;
        private string _closeText = string.Empty;
        private TemplateListItemVM _selectedTemplate;
        private MBBindingList<TemplateListItemVM> _visibleTemplates = new MBBindingList<TemplateListItemVM>();
        private MBBindingList<ImportFileItemVM> _importFiles = new MBBindingList<ImportFileItemVM>();

        public TemplateManagerVM(
            TemplateLibrary library,
            Func<GameCatalog> getCatalog,
            Action<TemplateEntry> onLoadBuild,
            Action<TemplateEntry> onInsertBranch,
            Action<string> onStatusFeedback)
        {
            _library = library ?? throw new ArgumentNullException(nameof(library));
            _getCatalog = getCatalog ?? throw new ArgumentNullException(nameof(getCatalog));
            _onLoadBuild = onLoadBuild ?? throw new ArgumentNullException(nameof(onLoadBuild));
            _onInsertBranch = onInsertBranch ?? throw new ArgumentNullException(nameof(onInsertBranch));
            _onStatusFeedback = onStatusFeedback;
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
        public bool IsBuildsTab => _activeTab == TemplateManagerTab.Builds;

        [DataSourceProperty]
        public bool IsBranchesTab => _activeTab == TemplateManagerTab.Branches;

        [DataSourceProperty]
        public bool IsImportTab => _activeTab == TemplateManagerTab.Import;

        [DataSourceProperty]
        public bool IsTemplatesListVisible => _activeTab != TemplateManagerTab.Import;

        [DataSourceProperty]
        public string BuildsTabText
        {
            get => _buildsTabText;
            private set
            {
                if (_buildsTabText != value)
                {
                    _buildsTabText = value;
                    OnPropertyChangedWithValue(value, nameof(BuildsTabText));
                }
            }
        }

        [DataSourceProperty]
        public string BranchesTabText
        {
            get => _branchesTabText;
            private set
            {
                if (_branchesTabText != value)
                {
                    _branchesTabText = value;
                    OnPropertyChangedWithValue(value, nameof(BranchesTabText));
                }
            }
        }

        [DataSourceProperty]
        public string ImportTabText
        {
            get => _importTabText;
            private set
            {
                if (_importTabText != value)
                {
                    _importTabText = value;
                    OnPropertyChangedWithValue(value, nameof(ImportTabText));
                }
            }
        }

        [DataSourceProperty]
        public MBBindingList<TemplateListItemVM> VisibleTemplates
        {
            get => _visibleTemplates;
            private set
            {
                if (_visibleTemplates != value)
                {
                    _visibleTemplates = value;
                    OnPropertyChangedWithValue(value, nameof(VisibleTemplates));
                }
            }
        }

        [DataSourceProperty]
        public bool HasSelectedTemplate => _selectedTemplate != null;

        [DataSourceProperty]
        public bool HasNoTemplates => _visibleTemplates.Count == 0;

        [DataSourceProperty]
        public string EmptyTemplatesText
        {
            get => _emptyTemplatesText;
            private set
            {
                if (!string.Equals(_emptyTemplatesText, value, StringComparison.Ordinal))
                {
                    _emptyTemplatesText = value;
                    OnPropertyChangedWithValue(value, nameof(EmptyTemplatesText));
                }
            }
        }

        [DataSourceProperty]
        public string ApplySelectedText
        {
            get => _applySelectedText;
            private set
            {
                if (!string.Equals(_applySelectedText, value, StringComparison.Ordinal))
                {
                    _applySelectedText = value;
                    OnPropertyChangedWithValue(value, nameof(ApplySelectedText));
                }
            }
        }

        [DataSourceProperty]
        public string DuplicateSelectedText
        {
            get => _duplicateSelectedText;
            private set
            {
                if (!string.Equals(_duplicateSelectedText, value, StringComparison.Ordinal))
                {
                    _duplicateSelectedText = value;
                    OnPropertyChangedWithValue(value, nameof(DuplicateSelectedText));
                }
            }
        }

        [DataSourceProperty]
        public string RenameSelectedText
        {
            get => _renameSelectedText;
            private set
            {
                if (!string.Equals(_renameSelectedText, value, StringComparison.Ordinal))
                {
                    _renameSelectedText = value;
                    OnPropertyChangedWithValue(value, nameof(RenameSelectedText));
                }
            }
        }

        [DataSourceProperty]
        public string ExportSelectedText
        {
            get => _exportSelectedText;
            private set
            {
                if (!string.Equals(_exportSelectedText, value, StringComparison.Ordinal))
                {
                    _exportSelectedText = value;
                    OnPropertyChangedWithValue(value, nameof(ExportSelectedText));
                }
            }
        }

        [DataSourceProperty]
        public string DeleteSelectedText
        {
            get => _deleteSelectedText;
            private set
            {
                if (!string.Equals(_deleteSelectedText, value, StringComparison.Ordinal))
                {
                    _deleteSelectedText = value;
                    OnPropertyChangedWithValue(value, nameof(DeleteSelectedText));
                }
            }
        }

        [DataSourceProperty]
        public string ImportDirectoryText
        {
            get => _importDirectoryText;
            private set
            {
                if (_importDirectoryText != value)
                {
                    _importDirectoryText = value;
                    OnPropertyChangedWithValue(value, nameof(ImportDirectoryText));
                }
            }
        }

        [DataSourceProperty]
        public string NoImportFilesText
        {
            get => _noImportFilesText;
            private set
            {
                if (_noImportFilesText != value)
                {
                    _noImportFilesText = value;
                    OnPropertyChangedWithValue(value, nameof(NoImportFilesText));
                }
            }
        }

        [DataSourceProperty]
        public bool HasNoImportFiles => _importFiles.Count == 0;

        [DataSourceProperty]
        public MBBindingList<ImportFileItemVM> ImportFiles
        {
            get => _importFiles;
            private set
            {
                if (_importFiles != value)
                {
                    _importFiles = value;
                    OnPropertyChangedWithValue(value, nameof(ImportFiles));
                    OnPropertyChangedWithValue(HasNoImportFiles, nameof(HasNoImportFiles));
                }
            }
        }

        [DataSourceProperty]
        public string FeedbackText
        {
            get => _feedbackText;
            private set
            {
                string normalized = value ?? string.Empty;
                if (!string.Equals(_feedbackText, normalized, StringComparison.Ordinal))
                {
                    _feedbackText = normalized;
                    OnPropertyChangedWithValue(_feedbackText, nameof(FeedbackText));
                    OnPropertyChangedWithValue(HasFeedback, nameof(HasFeedback));
                }
            }
        }

        [DataSourceProperty]
        public bool HasFeedback => !string.IsNullOrEmpty(_feedbackText);

        [DataSourceProperty]
        public string RefreshText
        {
            get => _refreshText;
            private set
            {
                if (_refreshText != value)
                {
                    _refreshText = value;
                    OnPropertyChangedWithValue(value, nameof(RefreshText));
                }
            }
        }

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

        public void Open(TemplateManagerTab initialTab, string currentSkillId)
        {
            _currentSkillId = currentSkillId ?? string.Empty;
            FeedbackText = string.Empty;
            RefreshStaticTexts();
            SetTab(initialTab);
            ReloadLibraryAndLists();
            IsOpen = true;
        }

        public void Close()
        {
            IsOpen = false;
        }

        public void ExecuteSelectBuildsTab()
        {
            SetTab(TemplateManagerTab.Builds);
            RebuildVisibleLists();
        }

        public void ExecuteSelectBranchesTab()
        {
            SetTab(TemplateManagerTab.Branches);
            RebuildVisibleLists();
        }

        public void ExecuteSelectImportTab()
        {
            SetTab(TemplateManagerTab.Import);
            RebuildVisibleLists();
        }

        public void ExecuteRefresh()
        {
            FeedbackText = string.Empty;
            ReloadLibraryAndLists();
        }

        public void ExecuteClose()
        {
            Close();
        }

        public void ExecuteApplySelected()
        {
            if (_selectedTemplate?.Entry != null)
            {
                HandleApplyTemplate(_selectedTemplate.Entry);
            }
        }

        public void ExecuteDuplicateSelected()
        {
            if (_selectedTemplate?.Entry != null)
            {
                HandleDuplicateTemplate(_selectedTemplate.Entry);
            }
        }

        public void ExecuteRenameSelected()
        {
            if (_selectedTemplate?.Entry != null)
            {
                HandleRenameTemplate(_selectedTemplate.Entry);
            }
        }

        public void ExecuteExportSelected()
        {
            if (_selectedTemplate?.Entry != null)
            {
                HandleExportTemplate(_selectedTemplate.Entry);
            }
        }

        public void ExecuteDeleteSelected()
        {
            if (_selectedTemplate?.Entry != null)
            {
                HandleDeleteTemplate(_selectedTemplate.Entry);
            }
        }

        private void SelectCard(TemplateListItemVM item)
        {
            if (ReferenceEquals(_selectedTemplate, item))
            {
                return;
            }

            if (_selectedTemplate != null)
            {
                _selectedTemplate.IsSelected = false;
            }

            _selectedTemplate = item;
            if (_selectedTemplate != null)
            {
                _selectedTemplate.IsSelected = true;
            }

            OnPropertyChangedWithValue(HasSelectedTemplate, nameof(HasSelectedTemplate));
        }

        private void SetTab(TemplateManagerTab tab)
        {
            _activeTab = tab;
            OnPropertyChangedWithValue(IsBuildsTab, nameof(IsBuildsTab));
            OnPropertyChangedWithValue(IsBranchesTab, nameof(IsBranchesTab));
            OnPropertyChangedWithValue(IsImportTab, nameof(IsImportTab));
            OnPropertyChangedWithValue(IsTemplatesListVisible, nameof(IsTemplatesListVisible));
        }

        private void ReloadLibraryAndLists()
        {
            try
            {
                _library.EnsureDirectories();
            }
            catch
            {
                // EnsureDirectories failures will be surfaced on save/export if permissions deny.
            }

            var loadResult = _library.Load();
            if (!loadResult.IsSuccess)
            {
                FeedbackText = FormatTemplateError(loadResult);
            }

            RebuildVisibleLists();
        }

        private void RebuildVisibleLists()
        {
            GameCatalog catalog = _getCatalog();
            string skillDisplayName = !string.IsNullOrEmpty(_currentSkillId)
                ? catalog?.GetSkill(_currentSkillId)?.DisplayName ?? _currentSkillId
                : string.Empty;

            BuildsTabText = HeroPlannerTexts.Localize("str_coop_heroplanner_templates");
            BranchesTabText = string.IsNullOrEmpty(skillDisplayName)
                ? HeroPlannerTexts.Localize("str_coop_heroplanner_insert_branch")
                : HeroPlannerTexts.Localize("str_coop_heroplanner_insert_branch") + " (" + skillDisplayName + ")";
            ImportTabText = HeroPlannerTexts.Localize("str_coop_heroplanner_import");
            ImportDirectoryText = _library.ImportDirectory;

            DuplicateSelectedText = HeroPlannerTexts.Localize("str_coop_heroplanner_duplicate");
            RenameSelectedText = HeroPlannerTexts.Localize("str_coop_heroplanner_rename");
            ExportSelectedText = HeroPlannerTexts.Localize("str_coop_heroplanner_export");
            DeleteSelectedText = HeroPlannerTexts.Localize("str_coop_heroplanner_delete");

            string previouslySelectedId = _selectedTemplate?.Entry?.Id;
            _selectedTemplate = null;
            _visibleTemplates.Clear();

            if (_activeTab == TemplateManagerTab.Builds)
            {
                ApplySelectedText = HeroPlannerTexts.Localize("str_coop_heroplanner_load_template");
                IReadOnlyList<TemplateEntry> builds = _library.GetBuilds();
                for (int i = 0; i < builds.Count; i++)
                {
                    TemplateEntry entry = builds[i];
                    int minLevel = catalog != null && entry.Plan != null
                        ? PlanCalculator.GetRequiredLevel(entry.Plan, catalog.Rules)
                        : 1;
                    string minLevelNum = minLevel.ToString(CultureInfo.CurrentCulture);
                    string line1 = HeroPlannerTexts.Localize(
                        "str_coop_heroplanner_min_level",
                        new Dictionary<string, string>(StringComparer.Ordinal) { ["LEVEL"] = minLevelNum });
                    string line2 = HeroPlannerTexts.Localize(
                        "str_coop_heroplanner_attr_counter",
                        new Dictionary<string, string>(StringComparer.Ordinal)
                        {
                            ["COUNT"] = (entry.Plan?.AttributeSteps.Count ?? 0).ToString(CultureInfo.CurrentCulture)
                        });
                    string line3 = HeroPlannerTexts.Localize(
                        "str_coop_heroplanner_focus_counter",
                        new Dictionary<string, string>(StringComparer.Ordinal)
                        {
                            ["COUNT"] = (entry.Plan?.FocusSteps.Count ?? 0).ToString(CultureInfo.CurrentCulture)
                        });
                    string line4 = HeroPlannerTexts.Localize(
                        "str_coop_heroplanner_perk_counter",
                        new Dictionary<string, string>(StringComparer.Ordinal)
                        {
                            ["COUNT"] = (entry.Plan?.PerkIds.Count ?? 0).ToString(CultureInfo.CurrentCulture)
                        });

                    _visibleTemplates.Add(new TemplateListItemVM(
                        entry,
                        isBranchCard: false,
                        skillId: string.Empty,
                        minLevelText: minLevelNum,
                        detailLine1: line1,
                        detailLine2: line2,
                        detailLine3: line3,
                        detailLine4: line4,
                        onSelect: SelectCard));
                }
            }
            else if (_activeTab == TemplateManagerTab.Branches)
            {
                ApplySelectedText = HeroPlannerTexts.Localize("str_coop_heroplanner_insert_branch");
                IReadOnlyList<TemplateEntry> branches = _library.GetBranches(_currentSkillId);
                for (int i = 0; i < branches.Count; i++)
                {
                    TemplateEntry entry = branches[i];
                    string brSkill = catalog?.GetSkill(entry.SkillId)?.DisplayName ?? entry.SkillId;
                    int perkCount = entry.Plan?.PerkIds.Count ?? 0;
                    string line1 = brSkill;
                    string line2 = HeroPlannerTexts.Localize(
                        "str_coop_heroplanner_perk_counter",
                        new Dictionary<string, string>(StringComparer.Ordinal)
                        {
                            ["COUNT"] = perkCount.ToString(CultureInfo.CurrentCulture)
                        });
                    string previewNames = BuildPerkPreviewLine(entry.Plan, catalog);

                    _visibleTemplates.Add(new TemplateListItemVM(
                        entry,
                        isBranchCard: true,
                        skillId: entry.SkillId ?? string.Empty,
                        minLevelText: string.Empty,
                        detailLine1: line1,
                        detailLine2: line2,
                        detailLine3: previewNames,
                        detailLine4: string.Empty,
                        onSelect: SelectCard));
                }
            }

            if (_visibleTemplates.Count > 0)
            {
                TemplateListItemVM match = null;
                if (!string.IsNullOrEmpty(previouslySelectedId))
                {
                    for (int i = 0; i < _visibleTemplates.Count; i++)
                    {
                        if (string.Equals(_visibleTemplates[i].Entry.Id, previouslySelectedId, StringComparison.Ordinal))
                        {
                            match = _visibleTemplates[i];
                            break;
                        }
                    }
                }

                SelectCard(match ?? _visibleTemplates[0]);
            }
            else
            {
                OnPropertyChangedWithValue(HasSelectedTemplate, nameof(HasSelectedTemplate));
            }

            OnPropertyChangedWithValue(HasNoTemplates, nameof(HasNoTemplates));

            _importFiles.Clear();
            string importBtnText = HeroPlannerTexts.Localize("str_coop_heroplanner_import");
            IReadOnlyList<string> files = _library.ListImportFiles();
            for (int i = 0; i < files.Count; i++)
            {
                _importFiles.Add(new ImportFileItemVM(files[i], importBtnText, HandleImportFile));
            }

            OnPropertyChangedWithValue(HasNoImportFiles, nameof(HasNoImportFiles));
        }

        private static string BuildPerkPreviewLine(DevelopmentPlan plan, GameCatalog catalog)
        {
            if (plan == null || plan.PerkIds.Count == 0 || catalog == null)
            {
                return string.Empty;
            }

            var names = new List<string>(4);
            int limit = Math.Min(4, plan.PerkIds.Count);
            for (int i = 0; i < limit; i++)
            {
                string id = plan.PerkIds[i];
                names.Add(catalog.GetPerk(id)?.DisplayName ?? id);
            }

            string text = string.Join(", ", names);
            if (plan.PerkIds.Count > limit)
            {
                text += ", ...";
            }

            return text;
        }

        private void HandleApplyTemplate(TemplateEntry entry)
        {
            if (entry == null)
            {
                return;
            }

            Close();
            if (entry.Kind == TemplateKind.Build)
            {
                _onLoadBuild(entry);
            }
            else
            {
                _onInsertBranch(entry);
            }
        }

        private void HandleDuplicateTemplate(TemplateEntry entry)
        {
            if (entry == null)
            {
                return;
            }

            PromptForName(
                HeroPlannerTexts.Localize("str_coop_heroplanner_duplicate"),
                entry.Name + " (Copy)",
                newName => SaveDuplicateWithConflictPrompt(entry.Id, newName));
        }

        private void SaveDuplicateWithConflictPrompt(string id, string newName)
        {
            var result = _library.DuplicateTemplate(id, newName, allowOverwrite: false);
            if (result.Status == TemplateOperationStatus.NameConflict)
            {
                PromptOverwriteConflict(newName, () =>
                {
                    var forced = _library.DuplicateTemplate(id, newName, allowOverwrite: true);
                    FinishMutationFeedback(forced, "str_coop_heroplanner_template_saved", forced.Entry?.Name ?? newName);
                });
                return;
            }

            FinishMutationFeedback(result, "str_coop_heroplanner_template_saved", result.Entry?.Name ?? newName);
        }

        private void HandleRenameTemplate(TemplateEntry entry)
        {
            if (entry == null)
            {
                return;
            }

            PromptForName(
                HeroPlannerTexts.Localize("str_coop_heroplanner_rename"),
                entry.Name,
                newName => SaveRenameWithConflictPrompt(entry.Id, newName));
        }

        private void SaveRenameWithConflictPrompt(string id, string newName)
        {
            var result = _library.RenameTemplate(id, newName, allowOverwrite: false);
            if (result.Status == TemplateOperationStatus.NameConflict)
            {
                PromptOverwriteConflict(newName, () =>
                {
                    var forced = _library.RenameTemplate(id, newName, allowOverwrite: true);
                    FinishMutationFeedback(forced, "str_coop_heroplanner_template_saved", forced.Entry?.Name ?? newName);
                });
                return;
            }

            FinishMutationFeedback(result, "str_coop_heroplanner_template_saved", result.Entry?.Name ?? newName);
        }

        private void HandleExportTemplate(TemplateEntry entry)
        {
            if (entry == null)
            {
                return;
            }

            var result = _library.ExportEntryById(entry.Id);
            if (!result.IsSuccess)
            {
                FeedbackText = FormatTemplateError(result);
                return;
            }

            string fileName = Path.GetFileName(result.FilePath) ?? result.FilePath ?? string.Empty;
            string msg = HeroPlannerTexts.Localize(
                "str_coop_heroplanner_template_exported",
                new Dictionary<string, string>(StringComparer.Ordinal) { ["FILE"] = fileName });
            FeedbackText = msg;
            _onStatusFeedback?.Invoke(msg);
        }

        private void HandleDeleteTemplate(TemplateEntry entry)
        {
            if (entry == null)
            {
                return;
            }

            string title = HeroPlannerTexts.Localize("str_coop_heroplanner_delete_template_title");
            string body = HeroPlannerTexts.Localize(
                "str_coop_heroplanner_delete_template_body",
                new Dictionary<string, string>(StringComparer.Ordinal) { ["NAME"] = entry.Name ?? string.Empty });
            string deleteBtn = HeroPlannerTexts.Localize("str_coop_heroplanner_delete");
            string cancelBtn = HeroPlannerTexts.Localize("str_coop_heroplanner_cancel");

            InformationManager.ShowInquiry(new InquiryData(
                title,
                body,
                isAffirmativeOptionShown: true,
                isNegativeOptionShown: true,
                affirmativeText: deleteBtn,
                negativeText: cancelBtn,
                affirmativeAction: () =>
                {
                    var result = _library.DeleteTemplate(entry.Id);
                    if (!result.IsSuccess)
                    {
                        FeedbackText = FormatTemplateError(result);
                    }
                    else
                    {
                        FeedbackText = string.Empty;
                    }

                    RebuildVisibleLists();
                },
                negativeAction: null));
        }

        private void HandleImportFile(string fullPath)
        {
            GameCatalog catalog = _getCatalog();
            if (catalog == null)
            {
                return;
            }

            var result = _library.ImportFile(fullPath, catalog, allowOverwrite: false);
            if (result.Status == TemplateOperationStatus.NameConflict)
            {
                string conflictName = result.MessageArgs != null && result.MessageArgs.TryGetValue("NAME", out string n)
                    ? n
                    : Path.GetFileNameWithoutExtension(fullPath);

                PromptOverwriteConflict(conflictName, () =>
                {
                    var forced = _library.ImportFile(fullPath, catalog, allowOverwrite: true);
                    FinishImportFeedback(forced);
                });
                return;
            }

            FinishImportFeedback(result);
        }

        private void FinishImportFeedback(TemplateOperationResult result)
        {
            if (!result.IsSuccess)
            {
                FeedbackText = FormatTemplateError(result);
                return;
            }

            string msg = HeroPlannerTexts.Localize(
                "str_coop_heroplanner_template_imported",
                new Dictionary<string, string>(StringComparer.Ordinal)
                {
                    ["NAME"] = result.Entry?.Name ?? string.Empty
                });
            FeedbackText = msg;
            _onStatusFeedback?.Invoke(msg);
            RebuildVisibleLists();
        }

        private void FinishMutationFeedback(TemplateOperationResult result, string successCode, string name)
        {
            if (!result.IsSuccess)
            {
                FeedbackText = FormatTemplateError(result);
                return;
            }

            string msg = HeroPlannerTexts.Localize(
                successCode,
                new Dictionary<string, string>(StringComparer.Ordinal) { ["NAME"] = name ?? string.Empty });
            FeedbackText = msg;
            _onStatusFeedback?.Invoke(msg);
            RebuildVisibleLists();
        }

        private void PromptOverwriteConflict(string name, Action onReplace)
        {
            string title = HeroPlannerTexts.Localize("str_coop_heroplanner_name_conflict_title");
            string body = HeroPlannerTexts.Localize(
                "str_coop_heroplanner_name_conflict_body",
                new Dictionary<string, string>(StringComparer.Ordinal) { ["NAME"] = name ?? string.Empty });
            string replaceText = HeroPlannerTexts.Localize("str_coop_heroplanner_replace");
            string cancelText = HeroPlannerTexts.Localize("str_coop_heroplanner_cancel");

            InformationManager.ShowInquiry(new InquiryData(
                title,
                body,
                isAffirmativeOptionShown: true,
                isNegativeOptionShown: true,
                affirmativeText: replaceText,
                negativeText: cancelText,
                affirmativeAction: onReplace,
                negativeAction: null));
        }

        private static void PromptForName(string title, string defaultText, Action<string> onSubmit)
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
                defaultInputText: defaultText ?? string.Empty));
        }

        private string FormatTemplateError(TemplateOperationResult result)
        {
            if (result == null)
            {
                return string.Empty;
            }

            GameCatalog catalog = _getCatalog();
            if (result.ValidationErrors != null && result.ValidationErrors.Count > 0)
            {
                ValidationError first = result.ValidationErrors[0];
                return HeroPlannerTexts.FormatError(first.MessageCode, first.Arguments, catalog);
            }

            return HeroPlannerTexts.FormatError(result.MessageCode, result.MessageArgs, catalog);
        }

        private void RefreshStaticTexts()
        {
            TitleText = HeroPlannerTexts.Localize("str_coop_heroplanner_templates");
            NoImportFilesText = HeroPlannerTexts.Localize("str_coop_heroplanner_no_files_found");
            EmptyTemplatesText = HeroPlannerTexts.Localize("str_coop_heroplanner_no_files_found");
            RefreshText = HeroPlannerTexts.Localize("str_coop_heroplanner_refresh_hero");
            CloseText = HeroPlannerTexts.Localize("str_coop_heroplanner_close");
        }
    }
}

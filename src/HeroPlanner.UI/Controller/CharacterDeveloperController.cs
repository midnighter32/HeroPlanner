using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using HeroPlanner.Contracts;
using HeroPlanner.Core.Calculation;
using HeroPlanner.Core.Library;
using HeroPlanner.Core.Models;
using HeroPlanner.Core.Serialization;
using HeroPlanner.Localization;
using HeroPlanner.UI.Anchoring;
using HeroPlanner.UI.Refresh;
using HeroPlanner.UI.ViewModels;
using SandBox.GauntletUI;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.ViewModelCollection.CharacterDeveloper;
using TaleWorlds.Engine;
using TaleWorlds.Engine.GauntletUI;
using TaleWorlds.InputSystem;
using TaleWorlds.Library;
using TaleWorlds.MountAndBlade.GauntletUI.Widgets.CharacterDeveloper;
using TaleWorlds.ScreenSystem;

namespace HeroPlanner.UI.Controller
{
    internal sealed class CharacterDeveloperController : IDisposable
    {
        private readonly GauntletCharacterDeveloperScreen _screen;
        private readonly IHeroPlannerRuntime _runtime;
        private readonly CharacterDeveloperWidgetInspector _inspector = new CharacterDeveloperWidgetInspector();
        private readonly NativeCharacterDeveloperPainter _painter = new NativeCharacterDeveloperPainter();
        private readonly ScreenRefreshCoordinator _refreshCoordinator = new ScreenRefreshCoordinator();
        private readonly LearningProjection _projection = new LearningProjection();
        private readonly TemplateLibrary _templateLibrary = new TemplateLibrary();
        private readonly ConcurrentQueue<PlanResponseEnvelope> _incomingResponses = new ConcurrentQueue<PlanResponseEnvelope>();
        private readonly Dictionary<string, int> _displayedFocusScratch = new Dictionary<string, int>(StringComparer.Ordinal);

        private readonly int _mainThreadId;
        private GameCatalog _catalog;
        private ILearningRateEvaluator _evaluator;

        private GauntletLayer _overlayLayer;
        private GauntletMovieIdentifier _overlayMovie;
        private HeroPlannerOverlayVM _overlayVm;

        private GauntletLayer _resetModalLayer;
        private GauntletMovieIdentifier _resetModalMovie;

        private GauntletLayer _editorLayer;
        private GauntletMovieIdentifier _editorMovie;
        private HeroPlannerEditorVM _editorVm;

        private Hero _currentHero;
        private string _currentHeroNetworkId = string.Empty;
        private PlanStateMessageDto _cachedState;
        private DevelopmentPlan _cachedPlan;

        private long _requestCounter;
        private long _pendingMutatingRequestId;
        private PlanOperation _pendingMutatingOperation;
        private string _pendingMutatingHeroId = string.Empty;
        private bool _pendingQuoteFromOverlay;

        private int _sessionInvalidatedFlag;
        private bool _isDraining;
        private bool _disposed;

        public CharacterDeveloperController(
            GauntletCharacterDeveloperScreen screen,
            IHeroPlannerRuntime runtime)
        {
            _screen = screen ?? throw new ArgumentNullException(nameof(screen));
            _runtime = runtime ?? throw new ArgumentNullException(nameof(runtime));
            _mainThreadId = Thread.CurrentThread.ManagedThreadId;
        }

        public GauntletCharacterDeveloperScreen Screen => _screen;

        public bool IsModalInputCaptured =>
            !_disposed && (_editorVm != null || _resetModalLayer != null || (_overlayVm?.ResetConfirm?.IsVisible == true));

        public void OnVanillaPerkVisualUpdated(PerkItemButtonWidget perkWidget)
        {
            if (!_disposed)
            {
                _painter.OnVanillaPerkVisualUpdated(perkWidget);
            }
        }

        public bool IsMutatingRequestInFlight =>
            !_disposed && _pendingMutatingRequestId != 0;

        public bool IsMutatingRequestInFlightForHero(Hero hero)
        {
            if (_disposed || _pendingMutatingRequestId == 0 || hero == null)
            {
                return false;
            }

            string id = _runtime.Session?.ResolveNetworkHeroId(hero) ?? string.Empty;
            return string.Equals(id, _pendingMutatingHeroId, StringComparison.Ordinal);
        }

        public bool IsHeroStaleManual(Hero hero)
        {
            return !_disposed && _refreshCoordinator.IsHeroStaleManual(hero);
        }

        public bool HasAnyStaleManualHero(CharacterDeveloperVM vm)
        {
            return !_disposed && _refreshCoordinator.HasAnyStaleManualHero(vm);
        }

        public void OnVanillaHeroApplied(Hero hero)
        {
            if (!_disposed && hero != null)
            {
                _refreshCoordinator.CaptureBaseline(hero);
            }
        }

        public void PromptRefreshStaleHero(CharacterDeveloperVM vm, Hero hero)
        {
            if (_disposed || vm == null)
            {
                return;
            }

            Hero target = hero ?? vm.CurrentCharacter?.Hero;
            if (target == null)
            {
                return;
            }

            string title = HeroPlannerTexts.Localize("str_coop_heroplanner_stale_manual_title");
            string body = HeroPlannerTexts.Localize("str_coop_heroplanner_stale_manual_body");
            string refreshBtn = HeroPlannerTexts.Localize("str_coop_heroplanner_refresh_hero");
            string cancelBtn = HeroPlannerTexts.Localize("str_coop_heroplanner_cancel");

            InformationManager.ShowInquiry(new InquiryData(
                title,
                body,
                isAffirmativeOptionShown: true,
                isNegativeOptionShown: true,
                affirmativeText: refreshBtn,
                negativeText: cancelBtn,
                affirmativeAction: () => ExecuteRefreshStaleHero(target),
                negativeAction: null));
        }

        public void Attach()
        {
            if (_disposed)
            {
                return;
            }

            _catalog = _runtime.BuildCatalog();
            _evaluator = _runtime.CreateLearningEvaluator();

            CharacterDeveloperVM vm = _screen._dataSource;
            if (vm != null)
            {
                _refreshCoordinator.InitializeFrom(vm);
            }

            _overlayVm = new HeroPlannerOverlayVM(
                OnOpenPlanClicked,
                OnResetCurrentBranchClicked,
                OnRefreshStaleHeroClicked,
                OnOverlayResetConfirmClicked,
                OnOverlayResetCancelClicked);

            _overlayLayer = new GauntletLayer("HeroPlannerOverlay", 2, shouldClear: false);
            _overlayLayer.InputRestrictions.SetInputRestrictions(true, InputUsageMask.Mouse);
            _overlayLayer.Input.RegisterHotKeyCategory(HotKeyManager.GetCategory("GenericPanelGameKeyCategory"));
            _overlayMovie = _overlayLayer.LoadMovie("HeroPlannerOverlay", _overlayVm);
            _screen.AddLayer(_overlayLayer);

            if (_runtime.Session != null)
            {
                _runtime.Session.ResponseReceived += OnSessionResponseReceived;
                _runtime.Session.SessionInvalidated += OnSessionInvalidated;
            }

            SyncSelectedHeroAndRequestIfNeeded();
            DrainPendingSessionEvents();
        }

        /// <summary>
        /// Called from the Harmony Prefix on GauntletCharacterDeveloperScreen.OnFrameTick when a HeroPlanner modal
        /// (Editor or Overlay Paid Reset Confirmation) is open. Blocks all vanilla screen hotkeys.
        /// </summary>
        public void OnModalFrameTick(float dt)
        {
            if (_disposed)
            {
                return;
            }

            LoadingWindow.DisableGlobalLoadingWindow();
            DrainPendingSessionEvents();

            if (!InformationManager.IsAnyInquiryActive())
            {
                if (_editorLayer != null && _editorVm != null)
                {
                    if (_editorLayer.Input.IsHotKeyReleased("Exit"))
                    {
                        _editorVm.TryHandleEscapeHotkey();
                    }
                }
                else if (_resetModalLayer != null && _overlayVm?.ResetConfirm?.IsVisible == true)
                {
                    if (_resetModalLayer.Input.IsHotKeyReleased("Exit"))
                    {
                        _overlayVm.ResetConfirm.ExecuteCancel();
                    }
                }
            }

            // Keep underlying refresh coordinator tracking background changes while editor is open
            CharacterDeveloperVM vm = _screen._dataSource;
            if (vm != null)
            {
                _refreshCoordinator.CheckAndRefresh(vm);
            }
        }

        /// <summary>
        /// Called from the Harmony Postfix on GauntletCharacterDeveloperScreen.OnFrameTick during normal mode.
        /// </summary>
        public void OnNormalFrameTick(float dt)
        {
            if (_disposed)
            {
                return;
            }

            DrainPendingSessionEvents();

            CharacterDeveloperVM vm = _screen._dataSource;
            if (vm == null || _overlayVm == null)
            {
                return;
            }

            _refreshCoordinator.CheckAndRefresh(vm);
            SyncSelectedHeroAndRequestIfNeeded();
            SyncOverlayVisuals(vm);
        }

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;

            if (_runtime.Session != null)
            {
                _runtime.Session.ResponseReceived -= OnSessionResponseReceived;
                _runtime.Session.SessionInvalidated -= OnSessionInvalidated;

                if (_currentHero != null)
                {
                    try
                    {
                        _runtime.Session.RequestClose(_currentHero);
                    }
                    catch (Exception ex)
                    {
                        _runtime.LogWarning("Failed to send Close on CharacterDeveloper detach: " + ex.Message);
                    }
                }
            }

            _painter.ClearAll();
            CloseOverlayResetConfirm(restoreVanillaFocus: false);
            CloseEditorInternal(restoreVanillaFocus: false);

            if (_overlayLayer != null)
            {
                try
                {
                    if (_overlayMovie != null)
                    {
                        _overlayLayer.ReleaseMovie(_overlayMovie);
                        _overlayMovie = null;
                    }

                    _screen.RemoveLayer(_overlayLayer);
                }
                catch (Exception ex)
                {
                    _runtime.LogWarning("Error releasing HeroPlanner overlay layer: " + ex.Message);
                }

                _overlayLayer = null;
            }

            if (_overlayVm != null)
            {
                try
                {
                    _overlayVm.OnFinalize();
                }
                catch
                {
                    // Best-effort cleanup
                }

                _overlayVm = null;
            }

            _refreshCoordinator.Clear();
            _projection.ClearCache();
            _currentHero = null;
            _currentHeroNetworkId = string.Empty;
            _cachedState = null;
            _cachedPlan = null;
            ClearPendingMutation();
        }

        private void OnSessionResponseReceived(PlanResponseEnvelope envelope)
        {
            if (_disposed || envelope == null)
            {
                return;
            }

            _incomingResponses.Enqueue(envelope);

            if (Thread.CurrentThread.ManagedThreadId == _mainThreadId && !_isDraining)
            {
                DrainPendingSessionEvents();
            }
        }

        private void OnSessionInvalidated()
        {
            if (_disposed)
            {
                return;
            }

            Interlocked.Exchange(ref _sessionInvalidatedFlag, 1);

            if (Thread.CurrentThread.ManagedThreadId == _mainThreadId && !_isDraining)
            {
                DrainPendingSessionEvents();
            }
        }

        private void DrainPendingSessionEvents()
        {
            if (_disposed || _isDraining)
            {
                return;
            }

            _isDraining = true;
            try
            {
                if (Interlocked.Exchange(ref _sessionInvalidatedFlag, 0) == 1)
                {
                    HandleSessionInvalidatedOnMainThread();
                }

                while (_incomingResponses.TryDequeue(out PlanResponseEnvelope envelope))
                {
                    HandleResponseOnMainThread(envelope);
                }
            }
            catch (Exception ex)
            {
                _runtime.LogError("Error processing HeroPlanner session event in UI controller.", ex);
            }
            finally
            {
                _isDraining = false;
            }
        }

        private void HandleSessionInvalidatedOnMainThread()
        {
            _cachedState = null;
            _cachedPlan = null;
            ClearPendingMutation();
            _painter.ClearAll();
            _overlayVm?.ClearAllMarkers();
            CloseOverlayResetConfirm();

            if (_editorVm != null)
            {
                _editorVm.SetRequestInFlight(false);
                _editorVm.HideSubDialogs();
                if (_editorVm.IsDirty)
                {
                    _editorVm.ShowErrorBanner(HeroPlannerTexts.Localize("str_coop_heroplanner_reconnecting"));
                }
                else
                {
                    CloseEditorInternal(restoreVanillaFocus: true);
                }
            }

            // If session is still alive and unblocked (e.g., reconnect), re-read current hero state
            if (_currentHero != null && _runtime.Session != null && !_runtime.IsBlocked)
            {
                _currentHeroNetworkId = _runtime.Session.ResolveNetworkHeroId(_currentHero);
                _runtime.Session.RequestRead(_currentHero, NextRequestId());
            }
        }

        private void HandleResponseOnMainThread(PlanResponseEnvelope envelope)
        {
            if (envelope == null || _currentHero == null)
            {
                return;
            }

            // Ignore late responses belonging to a previously selected hero
            if (!string.Equals(envelope.HeroId, _currentHeroNetworkId, StringComparison.Ordinal))
            {
                return;
            }

            bool isMatchingMutationResponse =
                !envelope.IsPushUpdate &&
                envelope.RequestId != 0 &&
                envelope.RequestId == _pendingMutatingRequestId;

            PlanOperation completedOp = PlanOperation.Read;
            bool wasOverlayQuote = _pendingQuoteFromOverlay;
            if (isMatchingMutationResponse)
            {
                completedOp = _pendingMutatingOperation;
                ClearPendingMutation();
                _editorVm?.SetRequestInFlight(false);
            }

            switch (envelope.Status)
            {
                case PlanStatus.Ok:
                    HandleOkResponse(envelope, isMatchingMutationResponse, completedOp);
                    break;

                case PlanStatus.Quoted:
                    HandleQuotedResponse(envelope, wasOverlayQuote);
                    break;

                case PlanStatus.InsufficientGold:
                    HandleInsufficientGoldResponse(envelope, wasOverlayQuote);
                    break;

                case PlanStatus.Stale:
                    HandleStaleResponse(envelope);
                    break;

                case PlanStatus.Denied:
                    HandleDeniedResponse(envelope);
                    break;

                case PlanStatus.Invalid:
                    HandleInvalidResponse(envelope);
                    break;

                case PlanStatus.Failed:
                    HandleFailedResponse(envelope, wasOverlayQuote);
                    break;
            }
        }

        private void HandleOkResponse(
            PlanResponseEnvelope envelope,
            bool isMatchingMutationResponse,
            PlanOperation completedOp)
        {
            ApplyCachedState(envelope.State);

            CharacterDeveloperVM vm = _screen._dataSource;
            if (vm != null)
            {
                _refreshCoordinator.CheckAndRefresh(vm);
            }

            if (isMatchingMutationResponse &&
                (completedOp == PlanOperation.Save ||
                 completedOp == PlanOperation.Remove ||
                 completedOp == PlanOperation.Confirm))
            {
                CloseOverlayResetConfirm();
                if (_editorVm != null)
                {
                    CloseEditorInternal(restoreVanillaFocus: true);
                }

                return;
            }

            if (_editorVm != null && _currentHero != null)
            {
                HeroSnapshot snapshot = _runtime.BuildHeroSnapshot(_currentHero);
                _editorVm.NotifyExternalStateUpdate(_cachedState, snapshot, forceStalePrompt: false);
            }
        }

        private void HandleQuotedResponse(PlanResponseEnvelope envelope, bool wasOverlayQuote)
        {
            if (envelope.Quote == null)
            {
                return;
            }

            string optionalNotice = !string.IsNullOrEmpty(envelope.MessageCode)
                ? HeroPlannerTexts.FormatError(envelope.MessageCode, envelope.MessageArgs, _catalog)
                : null;

            if (_editorVm != null && !wasOverlayQuote)
            {
                _editorVm.ShowResetQuote(envelope.Quote, optionalNotice);
            }
            else if (_overlayVm != null)
            {
                _overlayVm.ResetConfirm.ShowQuote(envelope.Quote, _catalog, optionalNotice);
                OpenOverlayResetModalLayer();
            }
        }

        private void HandleInsufficientGoldResponse(PlanResponseEnvelope envelope, bool wasOverlayQuote)
        {
            string message = HeroPlannerTexts.FormatError(
                envelope.MessageCode ?? PlanMessageCodes.ErrInsufficientGold,
                envelope.MessageArgs,
                _catalog);

            if (envelope.Quote != null)
            {
                if (_editorVm != null && !wasOverlayQuote)
                {
                    _editorVm.ShowResetQuote(envelope.Quote);
                }
                else if (_overlayVm != null)
                {
                    _overlayVm.ResetConfirm.ShowQuote(envelope.Quote, _catalog);
                    OpenOverlayResetModalLayer();
                }

                return;
            }

            if (_editorVm != null)
            {
                _editorVm.ResetConfirm.SetError(message);
                _editorVm.ShowErrorBanner(message);
            }
            else
            {
                ShowToast(message, isError: true);
            }
        }

        private void HandleStaleResponse(PlanResponseEnvelope envelope)
        {
            if (envelope.State != null)
            {
                ApplyCachedState(envelope.State);
            }

            CloseOverlayResetConfirm();

            if (_editorVm != null && _currentHero != null)
            {
                _editorVm.ResetConfirm.Hide();
                _editorVm.ConflictDialog.Close();
                HeroSnapshot snapshot = _runtime.BuildHeroSnapshot(_currentHero);
                _editorVm.NotifyExternalStateUpdate(_cachedState, snapshot, forceStalePrompt: true);
            }
            else
            {
                ShowToast(HeroPlannerTexts.Localize("str_coop_heroplanner_stale_revision"), isError: true);
            }
        }

        private void HandleDeniedResponse(PlanResponseEnvelope envelope)
        {
            _cachedState = null;
            _cachedPlan = null;
            ClearPendingMutation();
            _painter.ClearAll();
            _overlayVm?.ClearAllMarkers();
            CloseOverlayResetConfirm();

            if (_editorVm != null)
            {
                CloseEditorInternal(restoreVanillaFocus: true);
            }

            string msg = HeroPlannerTexts.FormatError(
                envelope.MessageCode ?? PlanMessageCodes.ErrAccessDenied,
                envelope.MessageArgs,
                _catalog);
            ShowToast(msg, isError: true);
        }

        private void HandleInvalidResponse(PlanResponseEnvelope envelope)
        {
            string msg = HeroPlannerTexts.FormatError(
                envelope.MessageCode ?? PlanMessageCodes.ErrPlanNull,
                envelope.MessageArgs,
                _catalog);

            if (_editorVm != null)
            {
                _editorVm.ResetConfirm.Hide();
                _editorVm.ShowErrorBanner(msg);
            }
            else
            {
                CloseOverlayResetConfirm();
                ShowToast(msg, isError: true);
            }
        }

        private void HandleFailedResponse(PlanResponseEnvelope envelope, bool wasOverlayQuote)
        {
            if (envelope.State != null)
            {
                ApplyCachedState(envelope.State);
            }

            CharacterDeveloperVM vm = _screen._dataSource;
            if (vm != null)
            {
                _refreshCoordinator.CheckAndRefresh(vm);
            }

            // Case 1: Partial paid reset execution failure -> surface exact completed branches & paid denars!
            ResetExecutionResultDto execResult = envelope.Quote?.ExecutionResult;
            if (execResult != null)
            {
                CloseOverlayResetConfirm();
                if (_editorVm != null)
                {
                    _editorVm.ResetConfirm.Hide();
                }

                string completedNames = FormatSkillList(execResult.CompletedSkillIds);
                string body = HeroPlannerTexts.Localize(
                    "str_coop_heroplanner_reset_partial_failure",
                    new Dictionary<string, string>(StringComparer.Ordinal)
                    {
                        ["COMPLETED"] = completedNames,
                        ["PAID"] = execResult.PaidGold.ToString(CultureInfo.CurrentCulture)
                    });

                InformationManager.ShowInquiry(new InquiryData(
                    HeroPlannerTexts.Localize("str_coop_heroplanner_reset_confirm_title"),
                    body,
                    isAffirmativeOptionShown: true,
                    isNegativeOptionShown: false,
                    affirmativeText: HeroPlannerTexts.Localize("str_coop_heroplanner_close"),
                    negativeText: string.Empty,
                    affirmativeAction: null,
                    negativeAction: null));
                return;
            }

            string errorText = HeroPlannerTexts.FormatError(
                envelope.MessageCode ?? PlanMessageCodes.ErrResetExecutionFailed,
                envelope.MessageArgs,
                _catalog);

            // Case 2: Quote conditions changed (price/perk/balance/revision) and server returned refreshed quote
            if (envelope.Quote != null && !string.IsNullOrEmpty(envelope.Quote.QuoteId))
            {
                if (_editorVm != null && !wasOverlayQuote)
                {
                    _editorVm.ShowResetQuote(envelope.Quote, errorText);
                }
                else if (_overlayVm != null)
                {
                    _overlayVm.ResetConfirm.ShowQuote(envelope.Quote, _catalog, errorText);
                    OpenOverlayResetModalLayer();
                }

                return;
            }

            // Case 3: Generic failure -> preserve draft and display reason
            if (_editorVm != null)
            {
                if (_editorVm.ResetConfirm.IsVisible)
                {
                    _editorVm.ResetConfirm.SetError(errorText);
                }
                else
                {
                    _editorVm.ShowErrorBanner(errorText);
                }
            }
            else if (_overlayVm?.ResetConfirm?.IsVisible == true)
            {
                _overlayVm.ResetConfirm.SetError(errorText);
            }
            else
            {
                ShowToast(errorText, isError: true);
            }
        }

        private void ApplyCachedState(PlanStateMessageDto stateDto)
        {
            _cachedState = stateDto;
            if (stateDto != null && !stateDto.IsCorrupted && stateDto.Plan != null &&
                HeroPlanJson.TryFromDto(stateDto.Plan, out DevelopmentPlan parsed, out _))
            {
                _cachedPlan = parsed;
            }
            else
            {
                _cachedPlan = null;
            }
        }

        private void SyncSelectedHeroAndRequestIfNeeded()
        {
            Hero selectedHero = _screen._dataSource?.CurrentCharacter?.Hero;
            if (ReferenceEquals(selectedHero, _currentHero))
            {
                return;
            }

            Hero previousHero = _currentHero;
            _currentHero = selectedHero;
            _currentHeroNetworkId = selectedHero != null && _runtime.Session != null
                ? _runtime.Session.ResolveNetworkHeroId(selectedHero)
                : string.Empty;

            // Immediately clear previous hero's overlay markings & cache before requesting new hero's plan!
            _cachedState = null;
            _cachedPlan = null;
            ClearPendingMutation();
            _painter.ClearAll();
            _overlayVm?.ClearAllMarkers();
            CloseOverlayResetConfirm();

            if (previousHero != null && _runtime.Session != null)
            {
                try
                {
                    _runtime.Session.RequestClose(previousHero);
                }
                catch (Exception ex)
                {
                    _runtime.LogWarning("Failed to close previous hero observer: " + ex.Message);
                }
            }

            if (selectedHero != null && _runtime.Session != null && !_runtime.IsBlocked)
            {
                _runtime.Session.RequestRead(selectedHero, NextRequestId());
            }
        }

        private void SyncOverlayVisuals(CharacterDeveloperVM vm)
        {
            if (_overlayVm == null || vm == null)
            {
                return;
            }

            CharacterDeveloperHeroItemVM currentChar = vm.CurrentCharacter;
            Hero hero = currentChar?.Hero;
            bool isVanillaPopupOpen = currentChar != null &&
                                      (currentChar.IsInspectingAnAttribute ||
                                       currentChar.PerkSelection?.IsActive == true);

            CharacterDeveloperAnchorSnapshot anchors = _inspector.Capture(_screen._gauntletLayer, _overlayLayer);
            HeroSnapshot heroSnapshot = hero != null ? _runtime.BuildHeroSnapshot(hero) : null;

            _displayedFocusScratch.Clear();
            if (currentChar?.Skills != null)
            {
                for (int i = 0; i < currentChar.Skills.Count; i++)
                {
                    SkillVM skillVm = currentChar.Skills[i];
                    if (skillVm?.Skill != null && !string.IsNullOrEmpty(skillVm.Skill.StringId))
                    {
                        _displayedFocusScratch[skillVm.Skill.StringId] = skillVm.CurrentFocusLevel;
                    }
                }
            }

            string inspectedSkillId = currentChar?.CurrentSkill?.Skill?.StringId ?? string.Empty;

            bool hasPlanWarning = false;
            string warningHint = string.Empty;
            if (_cachedState != null)
            {
                if (_cachedState.IsCorrupted)
                {
                    hasPlanWarning = true;
                    warningHint = HeroPlannerTexts.Localize("str_coop_heroplanner_corrupted_state");
                }
                else if (_cachedState.UnknownIds != null && _cachedState.UnknownIds.Count > 0)
                {
                    hasPlanWarning = true;
                    warningHint = HeroPlannerTexts.Localize(
                        "str_coop_heroplanner_unknown_ids_warning",
                        new Dictionary<string, string>(StringComparer.Ordinal)
                        {
                            ["IDS"] = string.Join(", ", _cachedState.UnknownIds)
                        });
                }
            }

            bool hasStaleManual = hero != null && _refreshCoordinator.IsHeroStaleManual(hero);
            bool isEditorOpen = _editorVm != null;
            bool shouldPaintNative = !isEditorOpen && !isVanillaPopupOpen && !_runtime.IsBlocked;

            _painter.Sync(
                _screen._gauntletLayer,
                heroSnapshot,
                _displayedFocusScratch,
                inspectedSkillId,
                _cachedPlan,
                _catalog,
                _projection,
                _evaluator,
                shouldPaintNative);

            _overlayVm.SyncFromState(
                anchors,
                heroSnapshot,
                inspectedSkillId,
                _cachedPlan,
                hasPlanWarning,
                warningHint,
                _catalog,
                _runtime.IsBlocked,
                _runtime.BlockDiagnostic,
                IsMutatingRequestInFlight,
                hasStaleManual,
                isEditorOpen: isEditorOpen,
                isVanillaPopupOpen: isVanillaPopupOpen);
        }

        private void OnOpenPlanClicked()
        {
            if (_disposed || _editorVm != null)
            {
                return;
            }

            if (_runtime.IsBlocked)
            {
                string diag = !string.IsNullOrEmpty(_runtime.BlockDiagnostic)
                    ? _runtime.BlockDiagnostic
                    : HeroPlannerTexts.Localize("str_coop_heroplanner_coop_blocked");
                ShowToast(diag, isError: true);
                return;
            }

            if (IsMutatingRequestInFlight)
            {
                ShowToast(HeroPlannerTexts.Localize("str_coop_heroplanner_pending_save"), isError: false);
                return;
            }

            CharacterDeveloperVM vm = _screen._dataSource;
            CharacterDeveloperHeroItemVM currentChar = vm?.CurrentCharacter;
            Hero hero = currentChar?.Hero;
            if (hero == null)
            {
                return;
            }

            if (_refreshCoordinator.IsHeroStaleManual(hero))
            {
                PromptRefreshStaleHero(vm, hero);
                return;
            }

            // Guard: never open Editor on top of unsaved vanilla edits!
            if (currentChar.IsThereAnyChanges() || vm.IsThereAnyChanges())
            {
                InformationManager.ShowInquiry(new InquiryData(
                    HeroPlannerTexts.Localize("str_coop_heroplanner_unsaved_vanilla_title"),
                    HeroPlannerTexts.Localize("str_coop_heroplanner_unsaved_vanilla_body"),
                    isAffirmativeOptionShown: true,
                    isNegativeOptionShown: false,
                    affirmativeText: HeroPlannerTexts.Localize("str_coop_heroplanner_close"),
                    negativeText: string.Empty,
                    affirmativeAction: null,
                    negativeAction: null));
                return;
            }

            OpenEditor(hero, currentChar.CurrentSkill?.Skill?.StringId);
        }

        private void OnResetCurrentBranchClicked()
        {
            if (_disposed || _editorVm != null || _runtime.IsBlocked || IsMutatingRequestInFlight)
            {
                return;
            }

            CharacterDeveloperVM vm = _screen._dataSource;
            CharacterDeveloperHeroItemVM currentChar = vm?.CurrentCharacter;
            Hero hero = currentChar?.Hero;
            string skillId = currentChar?.CurrentSkill?.Skill?.StringId;
            if (hero == null || string.IsNullOrEmpty(skillId) || _cachedPlan == null || _cachedPlan.IsEmpty)
            {
                return;
            }

            if (_refreshCoordinator.IsHeroStaleManual(hero))
            {
                PromptRefreshStaleHero(vm, hero);
                return;
            }

            if (currentChar.IsThereAnyChanges() || vm.IsThereAnyChanges())
            {
                InformationManager.ShowInquiry(new InquiryData(
                    HeroPlannerTexts.Localize("str_coop_heroplanner_unsaved_vanilla_title"),
                    HeroPlannerTexts.Localize("str_coop_heroplanner_unsaved_vanilla_body"),
                    isAffirmativeOptionShown: true,
                    isNegativeOptionShown: false,
                    affirmativeText: HeroPlannerTexts.Localize("str_coop_heroplanner_close"),
                    negativeText: string.Empty,
                    affirmativeAction: null,
                    negativeAction: null));
                return;
            }

            long expectedRevision = _cachedState?.Revision ?? 0L;
            long reqId = BeginMutatingRequest(PlanOperation.Quote, fromOverlay: true);
            _runtime.Session.RequestQuote(hero, reqId, expectedRevision, _cachedPlan.Clone(), new[] { skillId });
        }

        private void OnOverlayResetConfirmClicked(string quoteId)
        {
            if (_disposed || _currentHero == null || string.IsNullOrEmpty(quoteId) || IsMutatingRequestInFlight)
            {
                return;
            }

            long expectedRevision = _cachedState?.Revision ?? 0L;
            long reqId = BeginMutatingRequest(PlanOperation.Confirm, fromOverlay: true);
            _runtime.Session.RequestConfirm(_currentHero, reqId, expectedRevision, quoteId);
        }

        private void OnOverlayResetCancelClicked()
        {
            CloseOverlayResetConfirm();
        }

        private void OnRefreshStaleHeroClicked()
        {
            ExecuteRefreshStaleHero(_screen._dataSource?.CurrentCharacter?.Hero);
        }

        private void ExecuteRefreshStaleHero(Hero hero)
        {
            CharacterDeveloperVM vm = _screen._dataSource;
            if (vm == null || hero == null)
            {
                return;
            }

            _refreshCoordinator.ForceRefreshHero(vm, hero);
            SyncOverlayVisuals(vm);
        }

        private void OpenEditor(Hero hero, string initialSkillId)
        {
            CloseOverlayResetConfirm();

            HeroSnapshot snapshot = _runtime.BuildHeroSnapshot(hero);
            _editorVm = new HeroPlannerEditorVM(
                snapshot,
                _cachedState,
                initialSkillId,
                _catalog,
                _evaluator,
                _projection,
                _templateLibrary,
                OnEditorRequestSave,
                OnEditorRequestQuote,
                OnEditorRequestConfirm,
                OnEditorRequestRemove,
                () => CloseEditorInternal(restoreVanillaFocus: true));

            _editorLayer = new GauntletLayer("HeroPlannerEditor", 250, shouldClear: false);
            _editorLayer.InputRestrictions.SetInputRestrictions(true, InputUsageMask.All);
            _editorLayer.Input.RegisterHotKeyCategory(HotKeyManager.GetCategory("GenericPanelGameKeyCategory"));
            _editorMovie = _editorLayer.LoadMovie("HeroPlannerEditor", _editorVm);
            _screen.AddLayer(_editorLayer);
            _editorLayer.IsFocusLayer = true;
            ScreenManager.TrySetFocus(_editorLayer);

            if (_overlayVm != null)
            {
                _overlayVm.IsOverlayVisible = false;
            }
        }

        private void CloseEditorInternal(bool restoreVanillaFocus)
        {
            if (_editorLayer != null)
            {
                try
                {
                    if (_editorMovie != null)
                    {
                        _editorLayer.ReleaseMovie(_editorMovie);
                        _editorMovie = null;
                    }

                    _editorLayer.IsFocusLayer = false;
                    ScreenManager.TryLoseFocus(_editorLayer);
                    _screen.RemoveLayer(_editorLayer);
                }
                catch (Exception ex)
                {
                    _runtime.LogWarning("Error closing HeroPlanner editor layer: " + ex.Message);
                }

                _editorLayer = null;
            }

            if (_editorVm != null)
            {
                try
                {
                    _editorVm.OnFinalize();
                }
                catch
                {
                    // Best-effort cleanup
                }

                _editorVm = null;
            }

            if (restoreVanillaFocus && _screen._gauntletLayer != null)
            {
                _screen._gauntletLayer.IsFocusLayer = true;
                ScreenManager.TrySetFocus(_screen._gauntletLayer);
            }
        }

        private void OnEditorRequestSave(DevelopmentPlan plan, long expectedRevision)
        {
            if (_disposed || _currentHero == null || plan == null || IsMutatingRequestInFlight)
            {
                return;
            }

            long reqId = BeginMutatingRequest(PlanOperation.Save, fromOverlay: false);
            _editorVm?.SetRequestInFlight(true);
            _runtime.Session.RequestSave(_currentHero, reqId, expectedRevision, plan);
        }

        private void OnEditorRequestQuote(DevelopmentPlan plan, string[] resetSkillIds, long expectedRevision)
        {
            if (_disposed || _currentHero == null || plan == null || IsMutatingRequestInFlight)
            {
                return;
            }

            long reqId = BeginMutatingRequest(PlanOperation.Quote, fromOverlay: false);
            _editorVm?.SetRequestInFlight(true);
            _runtime.Session.RequestQuote(_currentHero, reqId, expectedRevision, plan, resetSkillIds);
        }

        private void OnEditorRequestConfirm(string quoteId, long expectedRevision)
        {
            if (_disposed || _currentHero == null || string.IsNullOrEmpty(quoteId) || IsMutatingRequestInFlight)
            {
                return;
            }

            long reqId = BeginMutatingRequest(PlanOperation.Confirm, fromOverlay: false);
            _editorVm?.SetRequestInFlight(true);
            _runtime.Session.RequestConfirm(_currentHero, reqId, expectedRevision, quoteId);
        }

        private void OnEditorRequestRemove(long expectedRevision)
        {
            if (_disposed || _currentHero == null || IsMutatingRequestInFlight)
            {
                return;
            }

            long reqId = BeginMutatingRequest(PlanOperation.Remove, fromOverlay: false);
            _editorVm?.SetRequestInFlight(true);
            _runtime.Session.RequestRemove(_currentHero, reqId, expectedRevision);
        }

        private void OpenOverlayResetModalLayer()
        {
            if (_disposed || _overlayVm?.ResetConfirm == null)
            {
                return;
            }

            if (_resetModalLayer == null)
            {
                _resetModalLayer = new GauntletLayer("HeroPlannerResetModal", 250, shouldClear: false);
                _resetModalLayer.InputRestrictions.SetInputRestrictions(true, InputUsageMask.All);
                _resetModalLayer.Input.RegisterHotKeyCategory(HotKeyManager.GetCategory("GenericPanelGameKeyCategory"));
                _resetModalMovie = _resetModalLayer.LoadMovie("HeroPlannerResetModal", _overlayVm.ResetConfirm);
                _screen.AddLayer(_resetModalLayer);
            }

            _resetModalLayer.IsFocusLayer = true;
            ScreenManager.TrySetFocus(_resetModalLayer);
        }

        private void CloseOverlayResetConfirm(bool restoreVanillaFocus = true)
        {
            if (_overlayVm?.ResetConfirm != null && _overlayVm.ResetConfirm.IsVisible)
            {
                _overlayVm.ResetConfirm.Hide();
            }

            if (_resetModalLayer != null)
            {
                try
                {
                    if (_resetModalMovie != null)
                    {
                        _resetModalLayer.ReleaseMovie(_resetModalMovie);
                        _resetModalMovie = null;
                    }

                    _resetModalLayer.IsFocusLayer = false;
                    ScreenManager.TryLoseFocus(_resetModalLayer);
                    _screen.RemoveLayer(_resetModalLayer);
                }
                catch (Exception ex)
                {
                    _runtime.LogWarning("Error closing HeroPlanner reset modal layer: " + ex.Message);
                }

                _resetModalLayer = null;

                if (restoreVanillaFocus && !_disposed && _editorLayer == null && _screen._gauntletLayer != null)
                {
                    _screen._gauntletLayer.IsFocusLayer = true;
                    ScreenManager.TrySetFocus(_screen._gauntletLayer);
                }
            }
        }

        private long NextRequestId()
        {
            return Interlocked.Increment(ref _requestCounter);
        }

        private long BeginMutatingRequest(PlanOperation op, bool fromOverlay)
        {
            long reqId = NextRequestId();
            _pendingMutatingRequestId = reqId;
            _pendingMutatingOperation = op;
            _pendingMutatingHeroId = _currentHeroNetworkId ?? string.Empty;
            _pendingQuoteFromOverlay = fromOverlay;
            return reqId;
        }

        private void ClearPendingMutation()
        {
            _pendingMutatingRequestId = 0;
            _pendingMutatingOperation = PlanOperation.Read;
            _pendingMutatingHeroId = string.Empty;
            _pendingQuoteFromOverlay = false;
        }

        private string FormatSkillList(List<string> skillIds)
        {
            if (skillIds == null || skillIds.Count == 0)
            {
                return "-";
            }

            var names = new List<string>(skillIds.Count);
            for (int i = 0; i < skillIds.Count; i++)
            {
                string id = skillIds[i];
                names.Add(_catalog?.GetSkill(id)?.DisplayName ?? id);
            }

            return string.Join(", ", names);
        }

        private static void ShowToast(string text, bool isError)
        {
            if (string.IsNullOrEmpty(text))
            {
                return;
            }

            Color color = isError ? Color.FromUint(0xFFFF7A6A) : Color.FromUint(0xFF439EFF);
            InformationManager.DisplayMessage(new InformationMessage(text, color));
        }
    }
}

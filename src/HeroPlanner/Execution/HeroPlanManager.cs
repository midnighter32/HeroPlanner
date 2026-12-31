using System;
using System.Collections.Generic;
using System.Globalization;
using HeroPlanner.Adapters;
using HeroPlanner.Contracts;
using HeroPlanner.Core.Calculation;
using HeroPlanner.Core.Models;
using HeroPlanner.Core.Serialization;
using HeroPlanner.Core.Services;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.CharacterDevelopment;
using TaleWorlds.CampaignSystem.MapEvents;
using TaleWorlds.MountAndBlade;

namespace HeroPlanner.Execution
{
    /// <summary>
    /// Authoritative per-campaign manager owned by HeroPlanCampaignBehavior (never stored in static state).
    /// Coordinates hero plan storage, command execution, automatic plan passes, and SyncData serialization.
    /// </summary>
    public sealed class HeroPlanManager
    {
        private readonly object _stateLock = new object();
        private readonly Dictionary<Hero, HeroPlanState> _states = new Dictionary<Hero, HeroPlanState>();
        private readonly HashSet<Hero> _executingHeroes = new HashSet<Hero>();
        private readonly PlanCommandProcessor _commandProcessor = new PlanCommandProcessor();
        private readonly BannerlordPlanClock _clock = new BannerlordPlanClock();

        private IHeroPlannerSession _session;
        private IHeroEligibilityProvider _eligibilityProvider;
        private IResetSafetyGuard _resetSafetyGuard;
        private GameCatalog _cachedCatalog;
        private int _cachedPerkCount = -1;
        private BannerlordLearningEvaluator _evaluator;
        private bool _syncDataCorrupted;
        private string _syncDataDiagnostic;

        public IHeroPlannerSession Session => _session;

        public IHeroEligibilityProvider EligibilityProvider => _eligibilityProvider;

        public IResetSafetyGuard ResetSafetyGuard => _resetSafetyGuard;

        public bool IsSyncDataCorrupted => _syncDataCorrupted;

        public string SyncDataDiagnostic => _syncDataDiagnostic;

        public bool IsServerAuthoritative =>
            _session != null &&
            !_session.IsBlocked &&
            _session.IsServerAuthoritative;

        public void AttachSession(
            IHeroPlannerSession session,
            IHeroEligibilityProvider eligibilityProvider,
            IResetSafetyGuard resetSafetyGuard)
        {
            _session = session ?? throw new ArgumentNullException(nameof(session));
            _eligibilityProvider = eligibilityProvider ?? BlockedEligibilityProvider.Instance;
            _resetSafetyGuard = resetSafetyGuard ?? new BlockedResetSafetyGuard("No reset safety guard configured.");
            _cachedCatalog = null;
            _cachedPerkCount = -1;
            _evaluator = null;
            _commandProcessor.ClearAllQuotes();
        }

        public void DetachSession()
        {
            _commandProcessor.ClearAllQuotes();
            lock (_stateLock)
            {
                _executingHeroes.Clear();
            }

            _session = null;
            _eligibilityProvider = null;
            _resetSafetyGuard = null;
            _cachedCatalog = null;
            _cachedPerkCount = -1;
            _evaluator = null;
        }

        public bool TryGetState(Hero hero, out HeroPlanState state)
        {
            if (hero == null)
            {
                state = null;
                return false;
            }

            lock (_stateLock)
            {
                return _states.TryGetValue(hero, out state);
            }
        }

        public HeroPlanState GetOrCreateState(Hero hero)
        {
            if (hero == null)
            {
                throw new ArgumentNullException(nameof(hero));
            }

            lock (_stateLock)
            {
                if (!_states.TryGetValue(hero, out var state) || state == null)
                {
                    state = new HeroPlanState();
                    _states[hero] = state;
                }

                return state;
            }
        }

        public IReadOnlyList<Hero> GetAllPlannedHeroes()
        {
            lock (_stateLock)
            {
                if (_states.Count == 0)
                {
                    return Array.Empty<Hero>();
                }

                var result = new List<Hero>(_states.Count);
                foreach (var kvp in _states)
                {
                    if (kvp.Key != null &&
                        kvp.Value != null &&
                        !kvp.Value.IsCorrupted &&
                        kvp.Value.Plan != null &&
                        !kvp.Value.Plan.IsEmpty)
                    {
                        result.Add(kvp.Key);
                    }
                }

                return result;
            }
        }

        public bool IsExecutingHero(Hero hero)
        {
            if (hero == null)
            {
                return false;
            }

            lock (_stateLock)
            {
                return _executingHeroes.Contains(hero);
            }
        }

        public bool HasActivePlan(Hero hero, object eligibilitySnapshot = null)
        {
            if (hero == null || _syncDataCorrupted || !IsServerAuthoritative)
            {
                return false;
            }

            HeroPlanState state;
            lock (_stateLock)
            {
                if (!_states.TryGetValue(hero, out state) ||
                    state == null ||
                    state.IsCorrupted ||
                    state.Plan == null ||
                    state.Plan.IsEmpty)
                {
                    return false;
                }
            }

            if (_eligibilityProvider == null)
            {
                return false;
            }

            object snapshot = eligibilitySnapshot ?? _eligibilityProvider.CaptureEligibilitySnapshot();
            if (!_eligibilityProvider.IsHeroEligibleForExecution(hero, snapshot))
            {
                return false;
            }

            GameCatalog catalog = TryGetOrBuildCatalog();
            if (catalog == null)
            {
                return false;
            }

            return !PlanValidator.FindUnknownIds(state.Plan, catalog).HasAny;
        }

        public bool IsBattleOrMissionBlocked(Hero hero)
        {
            if (hero?.PartyBelongedTo?.MapEvent != null)
            {
                return true;
            }

            if (_session != null && _session.Mode == HeroPlannerMode.Singleplayer)
            {
                if (MapEvent.PlayerMapEvent != null || Mission.Current != null)
                {
                    return true;
                }
            }

            return false;
        }

        public PlanExecutionResult ExecutePlanForHero(Hero hero, object eligibilitySnapshot = null)
        {
            if (hero == null || _syncDataCorrupted || !IsServerAuthoritative)
            {
                return PlanExecutionResult.NoOp;
            }

            if (IsBattleOrMissionBlocked(hero))
            {
                return PlanExecutionResult.NoOp;
            }

            if (_eligibilityProvider == null)
            {
                return PlanExecutionResult.NoOp;
            }

            object snapshot = eligibilitySnapshot ?? _eligibilityProvider.CaptureEligibilitySnapshot();
            if (!_eligibilityProvider.IsHeroEligibleForExecution(hero, snapshot))
            {
                return PlanExecutionResult.NoOp;
            }

            HeroPlanState state;
            lock (_stateLock)
            {
                if (!_states.TryGetValue(hero, out state) ||
                    state == null ||
                    state.IsCorrupted ||
                    state.Plan == null ||
                    state.Plan.IsEmpty)
                {
                    return PlanExecutionResult.NoOp;
                }

                if (!_executingHeroes.Add(hero))
                {
                    return PlanExecutionResult.NoOp;
                }
            }

            PlanExecutionResult result;
            try
            {
                GameCatalog catalog = TryGetOrBuildCatalog();
                if (catalog == null)
                {
                    return PlanExecutionResult.NoOp;
                }

                string networkHeroId = _session?.ResolveNetworkHeroId(hero) ?? hero.StringId ?? string.Empty;
                var target = new BannerlordHeroTarget(hero, networkHeroId, _resetSafetyGuard);
                var evaluator = GetOrCreateEvaluator();

                result = AuthoritativePlanEngine.ExecutePlan(target, state, catalog, evaluator, _clock);
            }
            finally
            {
                lock (_stateLock)
                {
                    _executingHeroes.Remove(hero);
                }
            }

            if (!string.IsNullOrEmpty(result.ErrorCode) &&
                !string.Equals(result.ErrorCode, PlanMessageCodes.ErrPlanHasUnknownIds, StringComparison.Ordinal))
            {
                HeroPlannerLog.Warning(
                    "Plan execution stopped with code '" + result.ErrorCode + "' for hero '" +
                    (hero.StringId ?? hero.Name?.ToString() ?? "unknown") + "'.");
            }

            if (result.AnyChange)
            {
                _session?.NotifyHeroStateChanged(hero);
            }

            return result;
        }

        public PlanCommandOutcome ExecuteCommand(
            string peerKey,
            Hero actor,
            Hero target,
            PlanOperation op,
            long expectedRevision,
            DevelopmentPlan submittedPlan,
            string rawPlanJson,
            string[] resetSkillIds,
            string quoteId,
            string networkHeroId)
        {
            string effectiveHeroId = !string.IsNullOrEmpty(networkHeroId)
                ? networkHeroId
                : (_session?.ResolveNetworkHeroId(target) ?? target?.StringId ?? string.Empty);

            if (op == PlanOperation.Close)
            {
                return _commandProcessor.Process(new PlanCommandContext
                {
                    PeerKey = peerKey ?? string.Empty,
                    TargetHeroId = effectiveHeroId,
                    Operation = PlanOperation.Close
                });
            }

            if (!IsServerAuthoritative)
            {
                return new PlanCommandOutcome(
                    PlanStatus.Denied,
                    effectiveHeroId,
                    stateMessage: null,
                    messageCode: PlanMessageCodes.ErrAccessDenied);
            }

            object eligibilitySnapshot = _eligibilityProvider?.CaptureEligibilitySnapshot();
            bool hasPermission =
                actor != null &&
                target != null &&
                _eligibilityProvider != null &&
                _eligibilityProvider.CanActorManageHero(actor, target) &&
                _eligibilityProvider.IsHeroEligibleForExecution(target, eligibilitySnapshot);

            if (!hasPermission)
            {
                _commandProcessor.InvalidatePeerHero(peerKey ?? string.Empty, effectiveHeroId);
                return new PlanCommandOutcome(
                    PlanStatus.Denied,
                    effectiveHeroId,
                    stateMessage: null,
                    messageCode: PlanMessageCodes.ErrAccessDenied);
            }

            if (_syncDataCorrupted)
            {
                var args = new Dictionary<string, string>(StringComparer.Ordinal)
                {
                    ["REASON"] = _syncDataDiagnostic ?? "SyncData mismatch"
                };

                var corruptedDto = new PlanStateMessageDto
                {
                    Version = HeroPlanJson.CurrentSchemaVersion,
                    Revision = 0,
                    Plan = null,
                    History = new List<PlanHistoryEntryDto>(),
                    IsCorrupted = true,
                    UnknownIds = new List<string>(),
                    MessageCode = PlanMessageCodes.ErrPlanCorrupted,
                    MessageArgs = args
                };

                return new PlanCommandOutcome(
                    op == PlanOperation.Read ? PlanStatus.Ok : PlanStatus.Failed,
                    effectiveHeroId,
                    stateMessage: corruptedDto,
                    messageCode: PlanMessageCodes.ErrPlanCorrupted,
                    messageArgs: args);
            }

            if ((op == PlanOperation.Quote || op == PlanOperation.Confirm) &&
                _resetSafetyGuard != null &&
                !_resetSafetyGuard.IsPaidResetSafe(out string safetyReason))
            {
                var args = new Dictionary<string, string>(StringComparer.Ordinal)
                {
                    ["REASON"] = safetyReason ?? "Paid perk reset patch is not active."
                };

                return new PlanCommandOutcome(
                    PlanStatus.Failed,
                    effectiveHeroId,
                    stateMessage: BuildStateMessageForHero(target),
                    messageCode: PlanMessageCodes.ErrResetExecutionFailed,
                    messageArgs: args);
            }

            GameCatalog catalog = TryGetOrBuildCatalog();
            if (catalog == null)
            {
                return new PlanCommandOutcome(
                    PlanStatus.Failed,
                    effectiveHeroId,
                    stateMessage: null,
                    messageCode: PlanMessageCodes.ErrPlanNull);
            }

            bool existedInStore;
            HeroPlanState state;
            lock (_stateLock)
            {
                existedInStore = _states.TryGetValue(target, out state) && state != null;
                if (!existedInStore)
                {
                    state = new HeroPlanState();
                }
            }

            string actorHeroId = _session?.ResolveNetworkHeroId(actor) ?? actor.StringId ?? string.Empty;
            var executionTarget = new BannerlordHeroTarget(target, effectiveHeroId, _resetSafetyGuard);
            var goldService = new BannerlordGoldTransferService(id =>
            {
                if (string.Equals(id, actorHeroId, StringComparison.Ordinal))
                {
                    return actor;
                }

                return _session?.ResolveHeroByNetworkId(id);
            });

            bool deferExecution = op == PlanOperation.Save && IsBattleOrMissionBlocked(target);
            var context = new PlanCommandContext
            {
                PeerKey = peerKey ?? string.Empty,
                ActorHeroId = actorHeroId,
                TargetHeroId = effectiveHeroId,
                Operation = op,
                ExpectedRevision = expectedRevision,
                SubmittedPlan = submittedPlan,
                RawPlanJson = rawPlanJson,
                ResetSkillIds = resetSkillIds ?? Array.Empty<string>(),
                QuoteId = quoteId,
                HasPermission = true,
                Target = executionTarget,
                State = state,
                GoldService = goldService,
                Catalog = catalog,
                Evaluator = GetOrCreateEvaluator(),
                Clock = _clock,
                DeferExecution = deferExecution
            };

            bool markExecuting = op == PlanOperation.Save || op == PlanOperation.Confirm;
            if (markExecuting)
            {
                lock (_stateLock)
                {
                    _executingHeroes.Add(target);
                }
            }

            PlanCommandOutcome outcome;
            try
            {
                outcome = _commandProcessor.Process(context);
            }
            finally
            {
                if (markExecuting)
                {
                    lock (_stateLock)
                    {
                        _executingHeroes.Remove(target);
                    }
                }
            }

            if (outcome.StateChanged)
            {
                if (!existedInStore)
                {
                    lock (_stateLock)
                    {
                        _states[target] = state;
                    }
                }

                if (deferExecution)
                {
                    TaleWorlds.CampaignSystem.Campaign.Current
                        ?.GetCampaignBehavior<HeroPlanCampaignBehavior>()
                        ?.EnqueueHero(target);
                }

                _session?.NotifyHeroStateChanged(target);
            }

            return outcome;
        }

        public PlanStateMessageDto BuildStateMessageForHero(Hero hero)
        {
            if (_syncDataCorrupted)
            {
                var args = new Dictionary<string, string>(StringComparer.Ordinal)
                {
                    ["REASON"] = _syncDataDiagnostic ?? "SyncData mismatch"
                };

                return new PlanStateMessageDto
                {
                    Version = HeroPlanJson.CurrentSchemaVersion,
                    Revision = 0,
                    Plan = null,
                    History = new List<PlanHistoryEntryDto>(),
                    IsCorrupted = true,
                    UnknownIds = new List<string>(),
                    MessageCode = PlanMessageCodes.ErrPlanCorrupted,
                    MessageArgs = args
                };
            }

            HeroPlanState state;
            lock (_stateLock)
            {
                if (hero == null || !_states.TryGetValue(hero, out state) || state == null)
                {
                    state = new HeroPlanState();
                }
            }

            GameCatalog catalog = TryGetOrBuildCatalog();
            string messageCode = state.IsCorrupted ? PlanMessageCodes.ErrPlanCorrupted : null;
            var dto = HeroPlanJson.ToStateMessageDto(state, catalog, messageCode);
            if (dto != null && messageCode == null && dto.UnknownIds != null && dto.UnknownIds.Count > 0)
            {
                dto.MessageCode = PlanMessageCodes.ErrPlanHasUnknownIds;
            }

            return dto;
        }

        public void ExportForSyncData(out List<Hero> heroes, out List<string> statesJson)
        {
            lock (_stateLock)
            {
                heroes = new List<Hero>(_states.Count);
                statesJson = new List<string>(_states.Count);

                foreach (var kvp in _states)
                {
                    Hero hero = kvp.Key;
                    HeroPlanState state = kvp.Value;
                    if (hero == null || state == null)
                    {
                        continue;
                    }

                    bool isDefaultEmpty =
                        !state.IsCorrupted &&
                        state.Revision == 0 &&
                        state.Plan == null &&
                        state.History.Count == 0;
                    if (isDefaultEmpty)
                    {
                        continue;
                    }

                    heroes.Add(hero);
                    statesJson.Add(HeroPlanJson.SerializeHeroState(state));
                }
            }
        }

        public bool ImportFromSyncData(List<Hero> heroes, List<string> statesJson, out string diagnosticError)
        {
            diagnosticError = null;
            _commandProcessor.ClearAllQuotes();

            lock (_stateLock)
            {
                _states.Clear();
                _syncDataCorrupted = false;
                _syncDataDiagnostic = null;

                if (heroes == null && statesJson == null)
                {
                    return true;
                }

                if (heroes == null || statesJson == null || heroes.Count != statesJson.Count)
                {
                    int heroCount = heroes?.Count ?? -1;
                    int stateCount = statesJson?.Count ?? -1;
                    diagnosticError = string.Format(
                        CultureInfo.InvariantCulture,
                        "HeroPlanner SyncData mismatch: Heroes count ({0}) != States count ({1}). Automatic plan execution disabled to prevent hero misassignment.",
                        heroCount,
                        stateCount);
                    _syncDataCorrupted = true;
                    _syncDataDiagnostic = diagnosticError;
                    return false;
                }

                for (int i = 0; i < heroes.Count; i++)
                {
                    Hero hero = heroes[i];
                    if (hero == null)
                    {
                        continue;
                    }

                    HeroPlanState state = HeroPlanJson.DeserializeHeroState(statesJson[i]);
                    _states[hero] = state;
                }
            }

            return true;
        }

        public void InvalidatePeer(string peerKey)
        {
            _commandProcessor.InvalidatePeer(peerKey);
        }

        public void InvalidateHero(string heroId)
        {
            _commandProcessor.InvalidateHero(heroId);
        }

        public void InvalidatePeerHero(string peerKey, string heroId)
        {
            _commandProcessor.InvalidatePeerHero(peerKey, heroId);
        }

        public GameCatalog TryGetOrBuildCatalog()
        {
            if (TaleWorlds.CampaignSystem.Campaign.Current?.Models?.CharacterDevelopmentModel == null)
            {
                return null;
            }

            int currentPerkCount = PerkObject.All?.Count ?? 0;
            if (_cachedCatalog == null || _cachedPerkCount != currentPerkCount)
            {
                _cachedCatalog = BannerlordCatalogAdapter.BuildCatalog();
                _cachedPerkCount = currentPerkCount;
            }

            return _cachedCatalog;
        }

        public ILearningRateEvaluator GetOrCreateEvaluator()
        {
            if (_evaluator == null)
            {
                _evaluator = new BannerlordLearningEvaluator();
            }

            return _evaluator;
        }
    }
}

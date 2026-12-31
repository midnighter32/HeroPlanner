using System;
using System.Collections.Generic;
using HeroPlanner.Core.Calculation;
using HeroPlanner.Core.Models;
using HeroPlanner.Core.Serialization;

namespace HeroPlanner.Core.Services
{
    public interface IHeroExecutionTarget
    {
        HeroSnapshot GetSnapshot();

        float GetFocusFactor(string skillId);

        bool AddPerk(string perkId);

        bool AddAttribute(string attributeId);

        bool AddFocus(string skillId);

        void ClearPerksForSkill(string skillId);
    }

    public interface IGoldTransferService
    {
        int GetGold(string actorHeroId);

        void PayToVoid(string actorHeroId, int amount);
    }

    public interface IPlanClock
    {
        double GetCurrentCampaignHours();
    }

    public sealed class PlanExecutionResult
    {
        public static readonly PlanExecutionResult NoOp =
            new PlanExecutionResult(false, 0, null, Array.Empty<string>());

        public PlanExecutionResult(
            bool anyChange,
            int actionsApplied,
            string errorCode,
            IReadOnlyList<string> unknownIds)
        {
            AnyChange = anyChange;
            ActionsApplied = actionsApplied;
            ErrorCode = errorCode;
            UnknownIds = unknownIds ?? Array.Empty<string>();
        }

        public bool AnyChange { get; }

        public int ActionsApplied { get; }

        public string ErrorCode { get; }

        public IReadOnlyList<string> UnknownIds { get; }
    }

    /// <summary>
    /// Deterministic authoritative execution engine shared between the Bannerlord campaign host
    /// and pure in-memory unit tests.
    /// Order: eligible planned perks -> attributes -> focus, re-snapshotting after every success.
    /// </summary>
    public static class AuthoritativePlanEngine
    {
        public static PlanExecutionResult ExecutePlan(
            IHeroExecutionTarget target,
            HeroPlanState state,
            GameCatalog catalog,
            ILearningRateEvaluator evaluator,
            IPlanClock clock)
        {
            if (state == null || state.Plan == null || state.IsCorrupted || state.Plan.IsEmpty)
            {
                return PlanExecutionResult.NoOp;
            }

            if (target == null)
            {
                throw new ArgumentNullException(nameof(target));
            }

            if (catalog == null)
            {
                throw new ArgumentNullException(nameof(catalog));
            }

            if (evaluator == null)
            {
                throw new ArgumentNullException(nameof(evaluator));
            }

            if (clock == null)
            {
                throw new ArgumentNullException(nameof(clock));
            }

            var unknownIds = PlanValidator.FindUnknownIds(state.Plan, catalog);
            if (unknownIds.HasAny)
            {
                return new PlanExecutionResult(
                    anyChange: false,
                    actionsApplied: 0,
                    errorCode: PlanMessageCodes.ErrPlanHasUnknownIds,
                    unknownIds: unknownIds.AllIds);
            }

            int actionsApplied = 0;
            string errorCode = null;

            // Step 1: Apply explicitly planned available perks in ascending RequiredSkillValue order.
            int maxPerkLoops = state.Plan.PerkIds.Count + 16;
            for (int iter = 0; iter < maxPerkLoops; iter++)
            {
                var snap = target.GetSnapshot();
                var decision = ProgressionPlanner.NextPerk(snap, state.Plan, catalog);
                if (decision == null)
                {
                    break;
                }

                bool invoked = target.AddPerk(decision.TargetId);
                var afterSnap = target.GetSnapshot();
                if (!invoked || !afterSnap.HasPerk(decision.TargetId))
                {
                    errorCode = errorCode ?? PlanMessageCodes.ErrExecutionPerkFailed;
                    break;
                }

                actionsApplied++;
                state.AddHistoryEntry(new PlanHistoryEntry
                {
                    TimestampHours = clock.GetCurrentCampaignHours(),
                    ActionKind = HistoryActionKind.Perk,
                    TargetId = decision.TargetId,
                    BeforeValue = 0,
                    AfterValue = 1,
                    ReasonCode = HistoryReasonCode.PlannedPerk,
                    MetricOrPrice = 0.0
                });
            }

            // Step 2: Spend attribute points according to AttributeMode (re-snapshotting after each success).
            int maxAttrLoops = state.Plan.AttributeSteps.Count + 64;
            for (int iter = 0; iter < maxAttrLoops; iter++)
            {
                var snap = target.GetSnapshot();
                var decision = ProgressionPlanner.NextAttribute(snap, state.Plan, catalog, evaluator);
                if (decision == null)
                {
                    break;
                }

                int before = snap.GetAttribute(decision.TargetId);
                bool invoked = target.AddAttribute(decision.TargetId);
                var afterSnap = target.GetSnapshot();
                int after = afterSnap.GetAttribute(decision.TargetId);
                if (!invoked || after <= before)
                {
                    errorCode = errorCode ?? PlanMessageCodes.ErrExecutionAttributeFailed;
                    break;
                }

                actionsApplied++;
                state.AddHistoryEntry(new PlanHistoryEntry
                {
                    TimestampHours = clock.GetCurrentCampaignHours(),
                    ActionKind = HistoryActionKind.Attribute,
                    TargetId = decision.TargetId,
                    BeforeValue = before,
                    AfterValue = after,
                    ReasonCode = decision.ReasonCode,
                    MetricOrPrice = decision.Metric
                });
            }

            // Step 3: Spend focus points according to FocusMode (re-snapshotting after each success).
            int maxFocusLoops = state.Plan.FocusSteps.Count + 64;
            for (int iter = 0; iter < maxFocusLoops; iter++)
            {
                var snap = target.GetSnapshot();
                var decision = ProgressionPlanner.NextFocus(snap, state.Plan, catalog, target.GetFocusFactor);
                if (decision == null)
                {
                    break;
                }

                int before = snap.GetFocus(decision.TargetId);
                bool invoked = target.AddFocus(decision.TargetId);
                var afterSnap = target.GetSnapshot();
                int after = afterSnap.GetFocus(decision.TargetId);
                if (!invoked || after <= before)
                {
                    errorCode = errorCode ?? PlanMessageCodes.ErrExecutionFocusFailed;
                    break;
                }

                actionsApplied++;
                state.AddHistoryEntry(new PlanHistoryEntry
                {
                    TimestampHours = clock.GetCurrentCampaignHours(),
                    ActionKind = HistoryActionKind.Focus,
                    TargetId = decision.TargetId,
                    BeforeValue = before,
                    AfterValue = after,
                    ReasonCode = decision.ReasonCode,
                    MetricOrPrice = decision.Metric
                });
            }

            return new PlanExecutionResult(
                anyChange: actionsApplied > 0,
                actionsApplied: actionsApplied,
                errorCode: errorCode,
                unknownIds: Array.Empty<string>());
        }
    }

    public sealed class PlanCommandContext
    {
        public string PeerKey { get; set; } = string.Empty;

        public string ActorHeroId { get; set; } = string.Empty;

        public string TargetHeroId { get; set; } = string.Empty;

        public PlanOperation Operation { get; set; }

        public long ExpectedRevision { get; set; }

        /// <summary>
        /// Pre-parsed plan (optional). When null and RawPlanJson is set, PlanCommandProcessor parses RawPlanJson.
        /// </summary>
        public DevelopmentPlan SubmittedPlan { get; set; }

        public string RawPlanJson { get; set; }

        public IReadOnlyList<string> ResetSkillIds { get; set; } = Array.Empty<string>();

        public string QuoteId { get; set; }

        public bool HasPermission { get; set; }

        public IHeroExecutionTarget Target { get; set; }

        public HeroPlanState State { get; set; }

        public IGoldTransferService GoldService { get; set; }

        public GameCatalog Catalog { get; set; }

        public ILearningRateEvaluator Evaluator { get; set; }

        public IPlanClock Clock { get; set; }

        public bool DeferExecution { get; set; }
    }

    public sealed class PlanCommandOutcome
    {
        public PlanCommandOutcome(
            PlanStatus status,
            string heroId,
            PlanStateMessageDto stateMessage = null,
            string quoteId = null,
            ResetQuoteDto quote = null,
            bool stateChanged = false,
            string messageCode = null,
            IReadOnlyDictionary<string, string> messageArgs = null)
        {
            Status = status;
            HeroId = heroId ?? string.Empty;
            StateMessage = stateMessage;
            QuoteId = quoteId ?? string.Empty;
            Quote = quote;
            StateChanged = stateChanged;
            MessageCode = messageCode;
            MessageArgs = messageArgs ?? new Dictionary<string, string>(StringComparer.Ordinal);
        }

        public PlanStatus Status { get; }

        public string HeroId { get; }

        public PlanStateMessageDto StateMessage { get; }

        public string QuoteId { get; }

        public ResetQuoteDto Quote { get; }

        public bool StateChanged { get; }

        public string MessageCode { get; }

        public IReadOnlyDictionary<string, string> MessageArgs { get; }
    }

    /// <summary>
    /// Authoritative processor for Read, Save, Remove, Quote, Confirm, and Close plan operations.
    /// Maintains single-use per-(peer, hero) pending reset quotes with full re-validation before any mutation.
    /// Used locally in singleplayer and on the server in Coop.
    /// </summary>
    public sealed class PlanCommandProcessor
    {
        private readonly object _quotesLock = new object();
        private readonly Dictionary<QuoteKey, PendingQuote> _pendingQuotes = new Dictionary<QuoteKey, PendingQuote>();

        public void InvalidatePeer(string peerKey)
        {
            if (string.IsNullOrEmpty(peerKey))
            {
                return;
            }

            lock (_quotesLock)
            {
                var toRemove = new List<QuoteKey>();
                foreach (var key in _pendingQuotes.Keys)
                {
                    if (string.Equals(key.PeerKey, peerKey, StringComparison.Ordinal))
                    {
                        toRemove.Add(key);
                    }
                }

                for (int i = 0; i < toRemove.Count; i++)
                {
                    _pendingQuotes.Remove(toRemove[i]);
                }
            }
        }

        public void InvalidatePeerHero(string peerKey, string heroId)
        {
            if (string.IsNullOrEmpty(peerKey) || string.IsNullOrEmpty(heroId))
            {
                return;
            }

            lock (_quotesLock)
            {
                _pendingQuotes.Remove(new QuoteKey(peerKey, heroId));
            }
        }

        public void InvalidateHero(string heroId)
        {
            if (string.IsNullOrEmpty(heroId))
            {
                return;
            }

            lock (_quotesLock)
            {
                var toRemove = new List<QuoteKey>();
                foreach (var key in _pendingQuotes.Keys)
                {
                    if (string.Equals(key.HeroId, heroId, StringComparison.Ordinal))
                    {
                        toRemove.Add(key);
                    }
                }

                for (int i = 0; i < toRemove.Count; i++)
                {
                    _pendingQuotes.Remove(toRemove[i]);
                }
            }
        }

        public void ClearAllQuotes()
        {
            lock (_quotesLock)
            {
                _pendingQuotes.Clear();
            }
        }

        public bool HasPendingQuote(string peerKey, string heroId)
        {
            if (string.IsNullOrEmpty(peerKey) || string.IsNullOrEmpty(heroId))
            {
                return false;
            }

            lock (_quotesLock)
            {
                return _pendingQuotes.ContainsKey(new QuoteKey(peerKey, heroId));
            }
        }

        public PlanCommandOutcome Process(PlanCommandContext context)
        {
            if (context == null)
            {
                throw new ArgumentNullException(nameof(context));
            }

            string peerKey = context.PeerKey ?? string.Empty;
            string heroId = context.TargetHeroId ?? string.Empty;

            if (context.Operation == PlanOperation.Close)
            {
                InvalidatePeerHero(peerKey, heroId);
                return new PlanCommandOutcome(PlanStatus.Ok, heroId);
            }

            if (!context.HasPermission || context.Target == null || context.State == null)
            {
                InvalidatePeerHero(peerKey, heroId);
                return new PlanCommandOutcome(
                    PlanStatus.Denied,
                    heroId,
                    stateMessage: null,
                    messageCode: PlanMessageCodes.ErrAccessDenied);
            }

            if (context.Catalog == null)
            {
                throw new ArgumentNullException(nameof(context.Catalog));
            }

            if (context.Evaluator == null)
            {
                throw new ArgumentNullException(nameof(context.Evaluator));
            }

            if (context.Clock == null)
            {
                throw new ArgumentNullException(nameof(context.Clock));
            }

            switch (context.Operation)
            {
                case PlanOperation.Read:
                    return HandleRead(context);

                case PlanOperation.Save:
                    return HandleSave(context);

                case PlanOperation.Remove:
                    return HandleRemove(context);

                case PlanOperation.Quote:
                    return HandleQuote(context);

                case PlanOperation.Confirm:
                    return HandleConfirm(context);

                default:
                    return new PlanCommandOutcome(
                        PlanStatus.Invalid,
                        heroId,
                        stateMessage: BuildStateMessage(context.State, context.Catalog, PlanMessageCodes.ErrPlanNull),
                        messageCode: PlanMessageCodes.ErrPlanNull);
            }
        }

        private PlanCommandOutcome HandleRead(PlanCommandContext context)
        {
            string messageCode = context.State.IsCorrupted ? PlanMessageCodes.ErrPlanCorrupted : null;
            var stateMsg = BuildStateMessage(context.State, context.Catalog, messageCode);
            if (messageCode == null && stateMsg.UnknownIds != null && stateMsg.UnknownIds.Count > 0)
            {
                stateMsg.MessageCode = PlanMessageCodes.ErrPlanHasUnknownIds;
            }

            return new PlanCommandOutcome(
                PlanStatus.Ok,
                context.TargetHeroId,
                stateMessage: stateMsg,
                messageCode: stateMsg.MessageCode);
        }

        private PlanCommandOutcome HandleSave(PlanCommandContext context)
        {
            InvalidatePeerHero(context.PeerKey, context.TargetHeroId);

            if (!TryResolveSubmittedPlan(context, allowFallbackToActivePlan: false, out var plan, out string parseError))
            {
                return new PlanCommandOutcome(
                    PlanStatus.Invalid,
                    context.TargetHeroId,
                    stateMessage: BuildStateMessage(context.State, context.Catalog, parseError),
                    messageCode: parseError);
            }

            var validation = PlanValidator.ValidatePlan(plan, context.Catalog, allowEmpty: false);
            if (!validation.IsValid)
            {
                var err = validation.FirstError;
                return new PlanCommandOutcome(
                    PlanStatus.Invalid,
                    context.TargetHeroId,
                    stateMessage: BuildStateMessage(context.State, context.Catalog, err.MessageCode, err.Arguments),
                    messageCode: err.MessageCode,
                    messageArgs: err.Arguments);
            }

            if (context.ExpectedRevision != context.State.Revision)
            {
                return new PlanCommandOutcome(
                    PlanStatus.Stale,
                    context.TargetHeroId,
                    stateMessage: BuildStateMessage(context.State, context.Catalog, PlanMessageCodes.ErrStaleRevision),
                    messageCode: PlanMessageCodes.ErrStaleRevision);
            }

            // Accepted free save: never charges gold, never resets conflicting perks, keeps desired perks in plan.
            InvalidateHero(context.TargetHeroId);

            context.State.Plan = plan.Clone();
            context.State.IsCorrupted = false;
            context.State.RawCorruptedJson = null;
            context.State.Revision++;

            PlanExecutionResult execResult = PlanExecutionResult.NoOp;
            if (!context.DeferExecution)
            {
                execResult = AuthoritativePlanEngine.ExecutePlan(
                    context.Target,
                    context.State,
                    context.Catalog,
                    context.Evaluator,
                    context.Clock);
            }

            return new PlanCommandOutcome(
                PlanStatus.Ok,
                context.TargetHeroId,
                stateMessage: BuildStateMessage(context.State, context.Catalog, execResult.ErrorCode),
                stateChanged: true,
                messageCode: execResult.ErrorCode);
        }

        private PlanCommandOutcome HandleRemove(PlanCommandContext context)
        {
            InvalidatePeerHero(context.PeerKey, context.TargetHeroId);

            if (context.ExpectedRevision != context.State.Revision)
            {
                return new PlanCommandOutcome(
                    PlanStatus.Stale,
                    context.TargetHeroId,
                    stateMessage: BuildStateMessage(context.State, context.Catalog, PlanMessageCodes.ErrStaleRevision),
                    messageCode: PlanMessageCodes.ErrStaleRevision);
            }

            InvalidateHero(context.TargetHeroId);

            context.State.Plan = null;
            context.State.IsCorrupted = false;
            context.State.RawCorruptedJson = null;
            context.State.Revision++;

            return new PlanCommandOutcome(
                PlanStatus.Ok,
                context.TargetHeroId,
                stateMessage: BuildStateMessage(context.State, context.Catalog),
                stateChanged: true);
        }

        private PlanCommandOutcome HandleQuote(PlanCommandContext context)
        {
            if (context.GoldService == null)
            {
                throw new ArgumentNullException(nameof(context.GoldService));
            }

            InvalidatePeerHero(context.PeerKey, context.TargetHeroId);

            if (!TryResolveSubmittedPlan(context, allowFallbackToActivePlan: true, out var draftPlan, out string parseError))
            {
                return new PlanCommandOutcome(
                    PlanStatus.Invalid,
                    context.TargetHeroId,
                    stateMessage: BuildStateMessage(context.State, context.Catalog, parseError),
                    messageCode: parseError);
            }

            var validation = PlanValidator.ValidatePlan(draftPlan, context.Catalog, allowEmpty: false);
            if (!validation.IsValid)
            {
                var err = validation.FirstError;
                return new PlanCommandOutcome(
                    PlanStatus.Invalid,
                    context.TargetHeroId,
                    stateMessage: BuildStateMessage(context.State, context.Catalog, err.MessageCode, err.Arguments),
                    messageCode: err.MessageCode,
                    messageArgs: err.Arguments);
            }

            var rawResetSkills = context.ResetSkillIds ?? Array.Empty<string>();
            if (rawResetSkills.Count == 0)
            {
                return new PlanCommandOutcome(
                    PlanStatus.Invalid,
                    context.TargetHeroId,
                    stateMessage: BuildStateMessage(context.State, context.Catalog, PlanMessageCodes.ErrResetSkillsEmpty),
                    messageCode: PlanMessageCodes.ErrResetSkillsEmpty);
            }

            if (context.ExpectedRevision != context.State.Revision)
            {
                return new PlanCommandOutcome(
                    PlanStatus.Stale,
                    context.TargetHeroId,
                    stateMessage: BuildStateMessage(context.State, context.Catalog, PlanMessageCodes.ErrStaleRevision),
                    messageCode: PlanMessageCodes.ErrStaleRevision);
            }

            var heroSnap = context.Target.GetSnapshot();
            var normalizedResetSkills = new List<string>(rawResetSkills.Count);
            var seenSkills = new HashSet<string>(StringComparer.Ordinal);

            for (int i = 0; i < rawResetSkills.Count; i++)
            {
                string skillId = rawResetSkills[i];
                if (string.IsNullOrEmpty(skillId) || !context.Catalog.ContainsSkill(skillId))
                {
                    var args = new Dictionary<string, string>(StringComparer.Ordinal) { ["ID"] = skillId ?? string.Empty };
                    return new PlanCommandOutcome(
                        PlanStatus.Invalid,
                        context.TargetHeroId,
                        stateMessage: BuildStateMessage(context.State, context.Catalog, PlanMessageCodes.ErrUnknownSkill, args),
                        messageCode: PlanMessageCodes.ErrUnknownSkill,
                        messageArgs: args);
                }

                if (!seenSkills.Add(skillId))
                {
                    continue;
                }

                if (!HasOwnedPerkInSkill(heroSnap, skillId, context.Catalog))
                {
                    var args = new Dictionary<string, string>(StringComparer.Ordinal) { ["ID"] = skillId };
                    return new PlanCommandOutcome(
                        PlanStatus.Invalid,
                        context.TargetHeroId,
                        stateMessage: BuildStateMessage(context.State, context.Catalog, PlanMessageCodes.ErrResetNoOwnedPerks, args),
                        messageCode: PlanMessageCodes.ErrResetNoOwnedPerks,
                        messageArgs: args);
                }

                normalizedResetSkills.Add(skillId);
            }

            normalizedResetSkills.Sort((a, b) =>
            {
                int orderA = context.Catalog.GetSkill(a)?.DisplayOrder ?? int.MaxValue;
                int orderB = context.Catalog.GetSkill(b)?.DisplayOrder ?? int.MaxValue;
                int cmp = orderA.CompareTo(orderB);
                return cmp != 0 ? cmp : StringComparer.Ordinal.Compare(a, b);
            });

            int payerGold = context.GoldService.GetGold(context.ActorHeroId);
            var quote = ResetQuoteCalculator.BuildQuote(
                heroSnap,
                payerGold,
                draftPlan,
                normalizedResetSkills,
                context.Catalog,
                context.Evaluator);

            string quoteId = Guid.NewGuid().ToString("N");
            StorePendingQuote(new PendingQuote(
                quoteId,
                context.PeerKey ?? string.Empty,
                context.ActorHeroId ?? string.Empty,
                context.TargetHeroId ?? string.Empty,
                context.State.Revision,
                draftPlan.Clone(),
                normalizedResetSkills.ToArray(),
                quote));

            PlanStatus status = quote.HasEnoughGold ? PlanStatus.Quoted : PlanStatus.InsufficientGold;
            string messageCode = quote.HasEnoughGold ? null : PlanMessageCodes.ErrInsufficientGold;
            var quoteDto = HeroPlanJson.ToResetQuoteDto(
                quoteId,
                context.TargetHeroId,
                context.State.Revision,
                quote,
                messageCode);

            return new PlanCommandOutcome(
                status,
                context.TargetHeroId,
                stateMessage: BuildStateMessage(context.State, context.Catalog, messageCode),
                quoteId: quoteId,
                quote: quoteDto,
                messageCode: messageCode);
        }

        private PlanCommandOutcome HandleConfirm(PlanCommandContext context)
        {
            if (context.GoldService == null)
            {
                throw new ArgumentNullException(nameof(context.GoldService));
            }

            var key = new QuoteKey(context.PeerKey ?? string.Empty, context.TargetHeroId ?? string.Empty);
            PendingQuote pending;
            lock (_quotesLock)
            {
                _pendingQuotes.TryGetValue(key, out pending);
            }

            if (pending == null ||
                string.IsNullOrEmpty(context.QuoteId) ||
                !string.Equals(pending.QuoteId, context.QuoteId, StringComparison.Ordinal))
            {
                return new PlanCommandOutcome(
                    PlanStatus.Stale,
                    context.TargetHeroId,
                    stateMessage: BuildStateMessage(context.State, context.Catalog, PlanMessageCodes.ErrQuoteNotFoundOrExpired),
                    messageCode: PlanMessageCodes.ErrQuoteNotFoundOrExpired);
            }

            if (!string.Equals(pending.ActorHeroId, context.ActorHeroId ?? string.Empty, StringComparison.Ordinal))
            {
                InvalidatePeerHero(context.PeerKey, context.TargetHeroId);
                return new PlanCommandOutcome(
                    PlanStatus.Stale,
                    context.TargetHeroId,
                    stateMessage: BuildStateMessage(context.State, context.Catalog, PlanMessageCodes.ErrQuoteActorChanged),
                    messageCode: PlanMessageCodes.ErrQuoteActorChanged);
            }

            if (context.State.Revision != pending.ExpectedRevision ||
                context.ExpectedRevision != pending.ExpectedRevision)
            {
                InvalidatePeerHero(context.PeerKey, context.TargetHeroId);
                return new PlanCommandOutcome(
                    PlanStatus.Stale,
                    context.TargetHeroId,
                    stateMessage: BuildStateMessage(context.State, context.Catalog, PlanMessageCodes.ErrStaleRevision),
                    messageCode: PlanMessageCodes.ErrStaleRevision);
            }

            // Re-validate all material conditions using the STORED draft plan (never client-submitted plan data).
            var freshSnap = context.Target.GetSnapshot();
            int freshPayerGold = context.GoldService.GetGold(context.ActorHeroId);

            var remainingSkills = new List<string>(pending.SelectedResetSkillIds.Count);
            for (int i = 0; i < pending.SelectedResetSkillIds.Count; i++)
            {
                string skillId = pending.SelectedResetSkillIds[i];
                if (HasOwnedPerkInSkill(freshSnap, skillId, context.Catalog))
                {
                    remainingSkills.Add(skillId);
                }
            }

            if (remainingSkills.Count == 0)
            {
                InvalidatePeerHero(context.PeerKey, context.TargetHeroId);
                return new PlanCommandOutcome(
                    PlanStatus.Stale,
                    context.TargetHeroId,
                    stateMessage: BuildStateMessage(context.State, context.Catalog, PlanMessageCodes.QuoteConditionsChanged),
                    messageCode: PlanMessageCodes.QuoteConditionsChanged);
            }

            var freshQuote = ResetQuoteCalculator.BuildQuote(
                freshSnap,
                freshPayerGold,
                pending.DraftPlan,
                remainingSkills,
                context.Catalog,
                context.Evaluator);

            bool materialChanged =
                remainingSkills.Count != pending.SelectedResetSkillIds.Count ||
                !string.Equals(freshQuote.Fingerprint, pending.QuoteSnapshot.Fingerprint, StringComparison.Ordinal);

            if (materialChanged)
            {
                string newQuoteId = Guid.NewGuid().ToString("N");
                StorePendingQuote(new PendingQuote(
                    newQuoteId,
                    pending.PeerKey,
                    pending.ActorHeroId,
                    pending.TargetHeroId,
                    context.State.Revision,
                    pending.DraftPlan.Clone(),
                    remainingSkills.ToArray(),
                    freshQuote));

                PlanStatus requoteStatus = freshQuote.HasEnoughGold ? PlanStatus.Quoted : PlanStatus.InsufficientGold;
                string requoteMessage = freshQuote.HasEnoughGold
                    ? PlanMessageCodes.QuoteConditionsChanged
                    : PlanMessageCodes.ErrInsufficientGold;

                var requoteDto = HeroPlanJson.ToResetQuoteDto(
                    newQuoteId,
                    context.TargetHeroId,
                    context.State.Revision,
                    freshQuote,
                    requoteMessage);

                return new PlanCommandOutcome(
                    requoteStatus,
                    context.TargetHeroId,
                    stateMessage: BuildStateMessage(context.State, context.Catalog, requoteMessage),
                    quoteId: newQuoteId,
                    quote: requoteDto,
                    messageCode: requoteMessage);
            }

            if (!freshQuote.HasEnoughGold)
            {
                string refreshedQuoteId = Guid.NewGuid().ToString("N");
                StorePendingQuote(new PendingQuote(
                    refreshedQuoteId,
                    pending.PeerKey,
                    pending.ActorHeroId,
                    pending.TargetHeroId,
                    context.State.Revision,
                    pending.DraftPlan.Clone(),
                    remainingSkills.ToArray(),
                    freshQuote));

                var insufficientDto = HeroPlanJson.ToResetQuoteDto(
                    refreshedQuoteId,
                    context.TargetHeroId,
                    context.State.Revision,
                    freshQuote,
                    PlanMessageCodes.ErrInsufficientGold);

                return new PlanCommandOutcome(
                    PlanStatus.InsufficientGold,
                    context.TargetHeroId,
                    stateMessage: BuildStateMessage(context.State, context.Catalog, PlanMessageCodes.ErrInsufficientGold),
                    quoteId: refreshedQuoteId,
                    quote: insufficientDto,
                    messageCode: PlanMessageCodes.ErrInsufficientGold);
            }

            // Atomically consume the quote BEFORE any mutation to prevent double-confirm / re-entrancy.
            if (!TryConsumePendingQuote(key, pending.QuoteId))
            {
                return new PlanCommandOutcome(
                    PlanStatus.Stale,
                    context.TargetHeroId,
                    stateMessage: BuildStateMessage(context.State, context.Catalog, PlanMessageCodes.ErrQuoteNotFoundOrExpired),
                    messageCode: PlanMessageCodes.ErrQuoteNotFoundOrExpired);
            }

            var completedSkills = new List<string>(freshQuote.Branches.Count);
            int paidGold = 0;
            bool anyMutation = false;

            for (int i = 0; i < freshQuote.Branches.Count; i++)
            {
                var branch = freshQuote.Branches[i];
                try
                {
                    if (branch.Price > 0)
                    {
                        context.GoldService.PayToVoid(context.ActorHeroId, branch.Price);
                        paidGold += branch.Price;
                        anyMutation = true;
                    }

                    context.Target.ClearPerksForSkill(branch.SkillId);
                    completedSkills.Add(branch.SkillId);
                    anyMutation = true;

                    context.State.AddHistoryEntry(new PlanHistoryEntry
                    {
                        TimestampHours = context.Clock.GetCurrentCampaignHours(),
                        ActionKind = HistoryActionKind.ResetBranch,
                        TargetId = branch.SkillId,
                        BeforeValue = branch.OwnedPerkIds.Count,
                        AfterValue = 0,
                        ReasonCode = HistoryReasonCode.ConfirmedReset,
                        MetricOrPrice = branch.Price
                    });
                }
                catch (Exception)
                {
                    // Stop immediately on error: no retry, no fake rollback, report exact factual result.
                    if (anyMutation)
                    {
                        context.State.Revision++;
                    }

                    InvalidateHero(context.TargetHeroId);

                    var failureExec = new ResetExecutionResultDto
                    {
                        CompletedSkillIds = completedSkills,
                        PaidGold = paidGold,
                        FailedSkillId = branch.SkillId,
                        ErrorCode = PlanMessageCodes.ErrResetExecutionFailed
                    };

                    var failedQuoteDto = HeroPlanJson.ToResetQuoteDto(
                        pending.QuoteId,
                        context.TargetHeroId,
                        context.State.Revision,
                        freshQuote,
                        PlanMessageCodes.ErrResetExecutionFailed,
                        executionResult: failureExec);

                    return new PlanCommandOutcome(
                        PlanStatus.Failed,
                        context.TargetHeroId,
                        stateMessage: BuildStateMessage(context.State, context.Catalog, PlanMessageCodes.ErrResetExecutionFailed),
                        quoteId: pending.QuoteId,
                        quote: failedQuoteDto,
                        stateChanged: anyMutation,
                        messageCode: PlanMessageCodes.ErrResetExecutionFailed);
                }
            }

            // All branch clears succeeded: invalidate all quotes for this hero, persist AdjustedPlan,
            // advance Revision, and execute ONE pass of the updated plan (re-picking planned perks with zero second charge).
            InvalidateHero(context.TargetHeroId);

            context.State.Plan = freshQuote.AdjustedPlan == null || freshQuote.AdjustedPlan.IsEmpty
                ? null
                : freshQuote.AdjustedPlan.Clone();
            context.State.IsCorrupted = false;
            context.State.RawCorruptedJson = null;
            context.State.Revision++;

            PlanExecutionResult execResult = PlanExecutionResult.NoOp;
            if (!context.DeferExecution)
            {
                execResult = AuthoritativePlanEngine.ExecutePlan(
                    context.Target,
                    context.State,
                    context.Catalog,
                    context.Evaluator,
                    context.Clock);
            }

            var successExec = new ResetExecutionResultDto
            {
                CompletedSkillIds = completedSkills,
                PaidGold = paidGold,
                FailedSkillId = string.Empty,
                ErrorCode = execResult.ErrorCode
            };

            var completedQuoteDto = HeroPlanJson.ToResetQuoteDto(
                pending.QuoteId,
                context.TargetHeroId,
                context.State.Revision,
                freshQuote,
                execResult.ErrorCode,
                executionResult: successExec);

            return new PlanCommandOutcome(
                PlanStatus.Ok,
                context.TargetHeroId,
                stateMessage: BuildStateMessage(context.State, context.Catalog, execResult.ErrorCode),
                quoteId: pending.QuoteId,
                quote: completedQuoteDto,
                stateChanged: true,
                messageCode: execResult.ErrorCode);
        }

        private void StorePendingQuote(PendingQuote quote)
        {
            var key = new QuoteKey(quote.PeerKey, quote.TargetHeroId);
            lock (_quotesLock)
            {
                _pendingQuotes[key] = quote;
            }
        }

        private bool TryConsumePendingQuote(QuoteKey key, string expectedQuoteId)
        {
            lock (_quotesLock)
            {
                if (!_pendingQuotes.TryGetValue(key, out var existing))
                {
                    return false;
                }

                if (!string.Equals(existing.QuoteId, expectedQuoteId, StringComparison.Ordinal))
                {
                    return false;
                }

                _pendingQuotes.Remove(key);
                return true;
            }
        }

        private static bool TryResolveSubmittedPlan(
            PlanCommandContext context,
            bool allowFallbackToActivePlan,
            out DevelopmentPlan plan,
            out string errorCode)
        {
            plan = null;
            errorCode = null;

            if (context.SubmittedPlan != null)
            {
                plan = context.SubmittedPlan;
                return true;
            }

            if (!string.IsNullOrEmpty(context.RawPlanJson))
            {
                return HeroPlanJson.TryDeserializePlan(context.RawPlanJson, out plan, out errorCode);
            }

            if (allowFallbackToActivePlan && context.State != null && !context.State.IsCorrupted && context.State.Plan != null)
            {
                plan = context.State.Plan.Clone();
                return true;
            }

            errorCode = PlanMessageCodes.ErrPlanNull;
            return false;
        }

        private static bool HasOwnedPerkInSkill(HeroSnapshot hero, string skillId, GameCatalog catalog)
        {
            var skillPerks = catalog.GetPerksForSkill(skillId);
            for (int i = 0; i < skillPerks.Count; i++)
            {
                if (hero.HasPerk(skillPerks[i].Id))
                {
                    return true;
                }
            }

            return false;
        }

        private static PlanStateMessageDto BuildStateMessage(
            HeroPlanState state,
            GameCatalog catalog,
            string messageCode = null,
            IReadOnlyDictionary<string, string> messageArgs = null)
        {
            return HeroPlanJson.ToStateMessageDto(state, catalog, messageCode, messageArgs);
        }

        private readonly struct QuoteKey : IEquatable<QuoteKey>
        {
            public QuoteKey(string peerKey, string heroId)
            {
                PeerKey = peerKey ?? string.Empty;
                HeroId = heroId ?? string.Empty;
            }

            public string PeerKey { get; }

            public string HeroId { get; }

            public bool Equals(QuoteKey other)
            {
                return string.Equals(PeerKey, other.PeerKey, StringComparison.Ordinal) &&
                       string.Equals(HeroId, other.HeroId, StringComparison.Ordinal);
            }

            public override bool Equals(object obj)
            {
                return obj is QuoteKey other && Equals(other);
            }

            public override int GetHashCode()
            {
                unchecked
                {
                    int hash = StringComparer.Ordinal.GetHashCode(PeerKey);
                    return (hash * 397) ^ StringComparer.Ordinal.GetHashCode(HeroId);
                }
            }
        }

        private sealed class PendingQuote
        {
            public PendingQuote(
                string quoteId,
                string peerKey,
                string actorHeroId,
                string targetHeroId,
                long expectedRevision,
                DevelopmentPlan draftPlan,
                IReadOnlyList<string> selectedResetSkillIds,
                ResetQuote quoteSnapshot)
            {
                QuoteId = quoteId;
                PeerKey = peerKey;
                ActorHeroId = actorHeroId;
                TargetHeroId = targetHeroId;
                ExpectedRevision = expectedRevision;
                DraftPlan = draftPlan;
                SelectedResetSkillIds = selectedResetSkillIds;
                QuoteSnapshot = quoteSnapshot;
            }

            public string QuoteId { get; }

            public string PeerKey { get; }

            public string ActorHeroId { get; }

            public string TargetHeroId { get; }

            public long ExpectedRevision { get; }

            public DevelopmentPlan DraftPlan { get; }

            public IReadOnlyList<string> SelectedResetSkillIds { get; }

            public ResetQuote QuoteSnapshot { get; }
        }
    }
}

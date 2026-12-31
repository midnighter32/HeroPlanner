using System;
using System.Collections.Generic;
using HeroPlanner.Core.Calculation;
using HeroPlanner.Core.Models;
using HeroPlanner.Core.Serialization;
using HeroPlanner.Execution;
using TaleWorlds.CampaignSystem;

namespace HeroPlanner.Contracts
{
    public enum HeroPlannerMode
    {
        Singleplayer = 0,
        CoopServer = 1,
        CoopClient = 2,
        Blocked = 3
    }

    public sealed class PlanResponseEnvelope
    {
        public long RequestId { get; set; }

        public string HeroId { get; set; } = string.Empty;

        public PlanStatus Status { get; set; }

        public PlanStateMessageDto State { get; set; }

        public string QuoteId { get; set; } = string.Empty;

        public ResetQuoteDto Quote { get; set; }

        public bool IsPushUpdate { get; set; }

        public string MessageCode { get; set; }

        public IReadOnlyDictionary<string, string> MessageArgs { get; set; }
    }

    public interface IHeroPlannerSession : IDisposable
    {
        HeroPlannerMode Mode { get; }

        bool IsBlocked { get; }

        string BlockReasonCode { get; }

        string BlockReasonDetail { get; }

        bool IsServerAuthoritative { get; }

        bool CanUseUi { get; }

        string ResolveNetworkHeroId(Hero hero);

        Hero ResolveHeroByNetworkId(string heroId);

        void RequestRead(Hero hero, long requestId);

        void RequestSave(Hero hero, long requestId, long expectedRevision, DevelopmentPlan plan);

        void RequestRemove(Hero hero, long requestId, long expectedRevision);

        void RequestQuote(Hero hero, long requestId, long expectedRevision, DevelopmentPlan draftPlanOrNull, string[] resetSkillIds);

        void RequestConfirm(Hero hero, long requestId, long expectedRevision, string quoteId);

        void RequestClose(Hero hero);

        void NotifyHeroStateChanged(Hero hero);

        void NotifyHeroEligibilityChanged(Hero hero);

        void PeriodicObserverAudit();

        event Action<PlanResponseEnvelope> ResponseReceived;

        event Action SessionInvalidated;
    }

    public interface IHeroEligibilityProvider
    {
        object CaptureEligibilitySnapshot();

        bool IsHeroEligibleForExecution(Hero hero, object snapshot);

        bool CanActorManageHero(Hero actor, Hero target);
    }

    public interface IResetSafetyGuard
    {
        bool IsPaidResetSafe(out string reason);
    }

    public sealed class SingleplayerResetSafetyGuard : IResetSafetyGuard
    {
        public static readonly SingleplayerResetSafetyGuard Instance = new SingleplayerResetSafetyGuard();

        public bool IsPaidResetSafe(out string reason)
        {
            reason = null;
            return true;
        }
    }

    public sealed class BlockedResetSafetyGuard : IResetSafetyGuard
    {
        private readonly string _reason;

        public BlockedResetSafetyGuard(string reason)
        {
            _reason = string.IsNullOrEmpty(reason)
                ? "Paid perk reset is disabled while HeroPlanner is blocked."
                : reason;
        }

        public bool IsPaidResetSafe(out string reason)
        {
            reason = _reason;
            return false;
        }
    }

    /// <summary>
    /// Dynamic entry point implemented by HeroPlanner.Coop.CoopSessionActivator
    /// and loaded via reflection by HeroPlanner.SubModule only when the Coop module is active.
    /// </summary>
    public interface ICoopBridgeEntryPoint
    {
        bool TryAttachSession(
            HeroPlanManager manager,
            out IHeroPlannerSession session,
            out IHeroEligibilityProvider eligibilityProvider,
            out IResetSafetyGuard resetSafetyGuard,
            out bool isCoopSessionActive,
            out string diagnosticError);
    }

    /// <summary>
    /// Dynamic UI host implemented by HeroPlanner.UI.UiHost and loaded ONLY on singleplayer
    /// and Coop client (never on headless/dedicated Coop server).
    /// </summary>
    public interface IHeroPlannerUiHost : IDisposable
    {
        void Initialize(IHeroPlannerRuntime runtime);
    }

    /// <summary>
    /// Runtime surface exposed to HeroPlanner.UI and HeroPlanner.Coop.
    /// </summary>
    public interface IHeroPlannerRuntime
    {
        IHeroPlannerSession Session { get; }

        HeroPlanManager Manager { get; }

        GameCatalog BuildCatalog();

        HeroSnapshot BuildHeroSnapshot(Hero hero);

        ILearningRateEvaluator CreateLearningEvaluator();

        bool IsBlocked { get; }

        string BlockDiagnostic { get; }

        string Localize(string code, IReadOnlyDictionary<string, string> args = null);

        void LogInfo(string message);

        void LogWarning(string message);

        void LogError(string message, Exception ex = null);
    }
}

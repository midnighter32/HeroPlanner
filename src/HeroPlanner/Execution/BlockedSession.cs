using System;
using System.Collections.Generic;
using HeroPlanner.Contracts;
using HeroPlanner.Core.Models;
using HeroPlanner.Core.Serialization;
using TaleWorlds.CampaignSystem;

namespace HeroPlanner.Execution
{
    /// <summary>
    /// Fail-closed session entered when Coop is active but HeroPlanner.Coop could not attach
    /// (e.g. version mismatch, missing bridge DLL, or DI container resolve failure).
    /// Never performs local authoritative execution or mutations.
    /// </summary>
    public sealed class BlockedSession : IHeroPlannerSession
    {
        private bool _disposed;

        public BlockedSession(string blockReasonCode, string blockReasonDetail, bool canUseUi)
        {
            BlockReasonCode = string.IsNullOrEmpty(blockReasonCode)
                ? "str_coop_heroplanner_coop_blocked"
                : blockReasonCode;
            BlockReasonDetail = blockReasonDetail ?? string.Empty;
            CanUseUi = canUseUi;
        }

        public HeroPlannerMode Mode => HeroPlannerMode.Blocked;

        public bool IsBlocked => true;

        public string BlockReasonCode { get; }

        public string BlockReasonDetail { get; }

        public bool IsServerAuthoritative => false;

        public bool CanUseUi { get; }

        public event Action<PlanResponseEnvelope> ResponseReceived;

        public event Action SessionInvalidated;

        public string ResolveNetworkHeroId(Hero hero)
        {
            return hero?.StringId ?? string.Empty;
        }

        public Hero ResolveHeroByNetworkId(string heroId)
        {
            return null;
        }

        public void RequestRead(Hero hero, long requestId)
        {
            PublishBlocked(hero, requestId);
        }

        public void RequestSave(Hero hero, long requestId, long expectedRevision, DevelopmentPlan plan)
        {
            PublishBlocked(hero, requestId);
        }

        public void RequestRemove(Hero hero, long requestId, long expectedRevision)
        {
            PublishBlocked(hero, requestId);
        }

        public void RequestQuote(Hero hero, long requestId, long expectedRevision, DevelopmentPlan draftPlanOrNull, string[] resetSkillIds)
        {
            PublishBlocked(hero, requestId);
        }

        public void RequestConfirm(Hero hero, long requestId, long expectedRevision, string quoteId)
        {
            PublishBlocked(hero, requestId);
        }

        public void RequestClose(Hero hero)
        {
        }

        public void NotifyHeroStateChanged(Hero hero)
        {
        }

        public void NotifyHeroEligibilityChanged(Hero hero)
        {
        }

        public void PeriodicObserverAudit()
        {
        }

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            var invalidated = SessionInvalidated;
            SessionInvalidated = null;
            ResponseReceived = null;
            invalidated?.Invoke();
        }

        private void PublishBlocked(Hero hero, long requestId)
        {
            if (_disposed)
            {
                return;
            }

            var handler = ResponseReceived;
            if (handler == null)
            {
                return;
            }

            var args = new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["REASON"] = BlockReasonDetail
            };

            handler(new PlanResponseEnvelope
            {
                RequestId = requestId,
                HeroId = ResolveNetworkHeroId(hero),
                Status = PlanStatus.Denied,
                State = null,
                IsPushUpdate = false,
                MessageCode = BlockReasonCode,
                MessageArgs = args
            });
        }
    }
}

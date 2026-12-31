using System;
using HeroPlanner.Contracts;
using HeroPlanner.Core.Calculation;
using HeroPlanner.Core.Models;
using HeroPlanner.Core.Serialization;
using HeroPlanner.Core.Services;
using TaleWorlds.CampaignSystem;

namespace HeroPlanner.Execution
{
    public sealed class SingleplayerSession : IHeroPlannerSession
    {
        private const string LocalPeerKey = "singleplayer";

        private readonly HeroPlanManager _manager;
        private readonly object _observerLock = new object();

        private Hero _observedHero;
        private bool _suppressDirectPush;
        private bool _disposed;

        public SingleplayerSession(HeroPlanManager manager)
        {
            _manager = manager ?? throw new ArgumentNullException(nameof(manager));
        }

        public HeroPlannerMode Mode => HeroPlannerMode.Singleplayer;

        public bool IsBlocked => false;

        public string BlockReasonCode => null;

        public string BlockReasonDetail => null;

        public bool IsServerAuthoritative => true;

        public bool CanUseUi => true;

        public event Action<PlanResponseEnvelope> ResponseReceived;

        public event Action SessionInvalidated;

        public string ResolveNetworkHeroId(Hero hero)
        {
            return hero?.StringId ?? string.Empty;
        }

        public Hero ResolveHeroByNetworkId(string heroId)
        {
            if (string.IsNullOrEmpty(heroId))
            {
                return null;
            }

            var campaign = TaleWorlds.CampaignSystem.Campaign.Current;
            Hero found = campaign?.CampaignObjectManager?.Find<Hero>(heroId);
            if (found != null)
            {
                return found;
            }

            return Hero.FindFirst(h => h != null && string.Equals(h.StringId, heroId, StringComparison.Ordinal));
        }

        public void RequestRead(Hero hero, long requestId)
        {
            if (_disposed)
            {
                return;
            }

            string heroId = ResolveNetworkHeroId(hero);
            Hero previousObserved;
            lock (_observerLock)
            {
                previousObserved = _observedHero;
                _observedHero = hero;
            }

            if (previousObserved != null && !ReferenceEquals(previousObserved, hero))
            {
                _manager.InvalidatePeerHero(LocalPeerKey, ResolveNetworkHeroId(previousObserved));
            }

            var outcome = DispatchLocal(hero, PlanOperation.Read, 0L, null, null, null, heroId);
            if (outcome.Status == PlanStatus.Denied)
            {
                lock (_observerLock)
                {
                    if (ReferenceEquals(_observedHero, hero))
                    {
                        _observedHero = null;
                    }
                }
            }

            PublishOutcome(requestId, outcome, isPushUpdate: false);
        }

        public void RequestSave(Hero hero, long requestId, long expectedRevision, DevelopmentPlan plan)
        {
            if (_disposed)
            {
                return;
            }

            string heroId = ResolveNetworkHeroId(hero);
            var outcome = DispatchLocal(hero, PlanOperation.Save, expectedRevision, plan, null, null, heroId);
            PublishOutcome(requestId, outcome, isPushUpdate: false);
        }

        public void RequestRemove(Hero hero, long requestId, long expectedRevision)
        {
            if (_disposed)
            {
                return;
            }

            string heroId = ResolveNetworkHeroId(hero);
            var outcome = DispatchLocal(hero, PlanOperation.Remove, expectedRevision, null, null, null, heroId);
            PublishOutcome(requestId, outcome, isPushUpdate: false);
        }

        public void RequestQuote(
            Hero hero,
            long requestId,
            long expectedRevision,
            DevelopmentPlan draftPlanOrNull,
            string[] resetSkillIds)
        {
            if (_disposed)
            {
                return;
            }

            string heroId = ResolveNetworkHeroId(hero);
            var outcome = DispatchLocal(hero, PlanOperation.Quote, expectedRevision, draftPlanOrNull, resetSkillIds, null, heroId);
            PublishOutcome(requestId, outcome, isPushUpdate: false);
        }

        public void RequestConfirm(Hero hero, long requestId, long expectedRevision, string quoteId)
        {
            if (_disposed)
            {
                return;
            }

            string heroId = ResolveNetworkHeroId(hero);
            var outcome = DispatchLocal(hero, PlanOperation.Confirm, expectedRevision, null, null, quoteId, heroId);
            PublishOutcome(requestId, outcome, isPushUpdate: false);
        }

        public void RequestClose(Hero hero)
        {
            if (_disposed)
            {
                return;
            }

            Hero targetToClose = hero;
            lock (_observerLock)
            {
                if (targetToClose == null || ReferenceEquals(_observedHero, targetToClose))
                {
                    targetToClose = targetToClose ?? _observedHero;
                    _observedHero = null;
                }
            }

            if (targetToClose != null)
            {
                string heroId = ResolveNetworkHeroId(targetToClose);
                _manager.ExecuteCommand(
                    LocalPeerKey,
                    Hero.MainHero,
                    targetToClose,
                    PlanOperation.Close,
                    0L,
                    null,
                    null,
                    null,
                    null,
                    heroId);
            }
        }

        public void NotifyHeroStateChanged(Hero hero)
        {
            if (_disposed || hero == null)
            {
                return;
            }

            lock (_observerLock)
            {
                if (_suppressDirectPush || !ReferenceEquals(_observedHero, hero))
                {
                    return;
                }
            }

            if (!CanLocalPlayerManage(hero))
            {
                RevokeObserver(hero);
                return;
            }

            var stateDto = _manager.BuildStateMessageForHero(hero);
            PublishEnvelope(new PlanResponseEnvelope
            {
                RequestId = 0L,
                HeroId = ResolveNetworkHeroId(hero),
                Status = PlanStatus.Ok,
                State = stateDto,
                IsPushUpdate = true,
                MessageCode = stateDto?.MessageCode,
                MessageArgs = stateDto?.MessageArgs
            });
        }

        public void NotifyHeroEligibilityChanged(Hero hero)
        {
            if (_disposed || hero == null)
            {
                return;
            }

            bool isObserved;
            lock (_observerLock)
            {
                isObserved = ReferenceEquals(_observedHero, hero);
            }

            if (isObserved && !CanLocalPlayerManage(hero))
            {
                RevokeObserver(hero);
            }
        }

        public void PeriodicObserverAudit()
        {
            if (_disposed)
            {
                return;
            }

            Hero observed;
            lock (_observerLock)
            {
                observed = _observedHero;
            }

            if (observed != null && !CanLocalPlayerManage(observed))
            {
                RevokeObserver(observed);
            }
        }

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            lock (_observerLock)
            {
                _observedHero = null;
            }

            _manager.InvalidatePeer(LocalPeerKey);

            var invalidated = SessionInvalidated;
            SessionInvalidated = null;
            ResponseReceived = null;

            invalidated?.Invoke();
        }

        private PlanCommandOutcome DispatchLocal(
            Hero hero,
            PlanOperation op,
            long expectedRevision,
            DevelopmentPlan plan,
            string[] resetSkillIds,
            string quoteId,
            string heroId)
        {
            lock (_observerLock)
            {
                _suppressDirectPush = true;
            }

            try
            {
                return _manager.ExecuteCommand(
                    LocalPeerKey,
                    Hero.MainHero,
                    hero,
                    op,
                    expectedRevision,
                    plan,
                    rawPlanJson: null,
                    resetSkillIds: resetSkillIds,
                    quoteId: quoteId,
                    networkHeroId: heroId);
            }
            finally
            {
                lock (_observerLock)
                {
                    _suppressDirectPush = false;
                }
            }
        }

        private bool CanLocalPlayerManage(Hero hero)
        {
            var provider = _manager.EligibilityProvider;
            if (provider == null || hero == null)
            {
                return false;
            }

            object snapshot = provider.CaptureEligibilitySnapshot();
            return provider.CanActorManageHero(Hero.MainHero, hero) &&
                   provider.IsHeroEligibleForExecution(hero, snapshot);
        }

        private void RevokeObserver(Hero hero)
        {
            string heroId = ResolveNetworkHeroId(hero);
            lock (_observerLock)
            {
                if (ReferenceEquals(_observedHero, hero))
                {
                    _observedHero = null;
                }
            }

            _manager.InvalidatePeerHero(LocalPeerKey, heroId);

            PublishEnvelope(new PlanResponseEnvelope
            {
                RequestId = 0L,
                HeroId = heroId,
                Status = PlanStatus.Denied,
                State = null,
                IsPushUpdate = true,
                MessageCode = PlanMessageCodes.ErrAccessDenied
            });
        }

        private void PublishOutcome(long requestId, PlanCommandOutcome outcome, bool isPushUpdate)
        {
            if (outcome == null)
            {
                return;
            }

            PublishEnvelope(new PlanResponseEnvelope
            {
                RequestId = requestId,
                HeroId = outcome.HeroId ?? string.Empty,
                Status = outcome.Status,
                State = outcome.StateMessage,
                QuoteId = outcome.QuoteId ?? string.Empty,
                Quote = outcome.Quote,
                IsPushUpdate = isPushUpdate,
                MessageCode = outcome.MessageCode,
                MessageArgs = outcome.MessageArgs
            });
        }

        private void PublishEnvelope(PlanResponseEnvelope envelope)
        {
            var handler = ResponseReceived;
            handler?.Invoke(envelope);
        }
    }
}

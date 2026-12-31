using System;
using System.Collections.Generic;
using System.Threading;
using Common;
using Common.Messaging;
using Common.Network;
using GameInterface.Services.ObjectManager;
using GameInterface.Services.Players;
using GameInterface.Services.Players.Data;
using HeroPlanner.Contracts;
using HeroPlanner.Coop.Messages;
using HeroPlanner.Core.Calculation;
using HeroPlanner.Core.Models;
using HeroPlanner.Core.Serialization;
using HeroPlanner.Core.Services;
using HeroPlanner.Execution;
using LiteNetLib;
using TaleWorlds.CampaignSystem;

namespace HeroPlanner.Coop
{
    /// <summary>
    /// Authoritative Coop network session for HeroPlanner.
    /// On the server, executes commands on the game thread with Harmony patches live (never under AllowedThread
    /// and never touching Hero.MainHero) and broadcasts authorized observer updates.
    /// On clients, sends requests to the server and delivers deserialized server responses on the game thread.
    /// </summary>
    public sealed class CoopSession : IHeroPlannerSession
    {
        private readonly HeroPlanManager _manager;
        private readonly IMessageBroker _messageBroker;
        private readonly INetwork _network;
        private readonly IObjectManager _objectManager;
        private readonly IPlayerManager _playerManager;
        private readonly IHeroEligibilityProvider _eligibilityProvider;
        private readonly bool _isServer;

        // Strong delegate references retained for the full lifetime of the session.
        private readonly Action<MessagePayload<PlanRequest>> _planRequestHandler;
        private readonly Action<MessagePayload<PlanResponse>> _planResponseHandler;

        private readonly object _observerLock = new object();
        private readonly Dictionary<string, ObservedHeroEntry> _observersByPeer =
            new Dictionary<string, ObservedHeroEntry>(StringComparer.Ordinal);
        private readonly Dictionary<string, NetPeer> _lastPeerByController =
            new Dictionary<string, NetPeer>(StringComparer.Ordinal);

        private string _suppressedPushPeerKey;
        private int _disposed;

        public CoopSession(
            HeroPlanManager manager,
            IMessageBroker messageBroker,
            INetwork network,
            IObjectManager objectManager,
            IPlayerManager playerManager,
            IHeroEligibilityProvider eligibilityProvider,
            bool isServer)
        {
            _manager = manager ?? throw new ArgumentNullException(nameof(manager));
            _messageBroker = messageBroker ?? throw new ArgumentNullException(nameof(messageBroker));
            _network = network ?? throw new ArgumentNullException(nameof(network));
            _objectManager = objectManager ?? throw new ArgumentNullException(nameof(objectManager));
            _playerManager = playerManager ?? throw new ArgumentNullException(nameof(playerManager));
            _eligibilityProvider = eligibilityProvider ?? throw new ArgumentNullException(nameof(eligibilityProvider));
            _isServer = isServer;

            if (_isServer)
            {
                _planRequestHandler = OnPlanRequest;
                _messageBroker.Subscribe(_planRequestHandler);
            }
            else
            {
                _planResponseHandler = OnPlanResponse;
                _messageBroker.Subscribe(_planResponseHandler);
            }
        }

        public HeroPlannerMode Mode => _isServer ? HeroPlannerMode.CoopServer : HeroPlannerMode.CoopClient;

        public bool IsBlocked => false;

        public string BlockReasonCode => null;

        public string BlockReasonDetail => null;

        public bool IsServerAuthoritative => _isServer;

        public bool CanUseUi => !_isServer;

        public event Action<PlanResponseEnvelope> ResponseReceived;

        public event Action SessionInvalidated;

        public string ResolveNetworkHeroId(Hero hero)
        {
            if (hero == null)
            {
                return string.Empty;
            }

            return _objectManager.TryGetId(hero, out string id) && !string.IsNullOrEmpty(id)
                ? id
                : string.Empty;
        }

        public Hero ResolveHeroByNetworkId(string heroId)
        {
            if (string.IsNullOrEmpty(heroId))
            {
                return null;
            }

            return _objectManager.TryGetObject<Hero>(heroId, out Hero hero) ? hero : null;
        }

        public void RequestRead(Hero hero, long requestId)
        {
            if (IsDisposed || _isServer)
            {
                return;
            }

            if (!TryResolveClientHeroId(hero, requestId, out string heroId))
            {
                return;
            }

            SendClientRequest(new PlanRequest
            {
                RequestId = requestId,
                HeroId = heroId,
                Operation = (int)PlanOperation.Read,
                ExpectedRevision = 0L,
                PlanJson = string.Empty,
                ResetSkillIds = Array.Empty<string>(),
                QuoteId = string.Empty
            }, expectResponse: true);
        }

        public void RequestSave(Hero hero, long requestId, long expectedRevision, DevelopmentPlan plan)
        {
            if (IsDisposed || _isServer)
            {
                return;
            }

            if (!TryResolveClientHeroId(hero, requestId, out string heroId))
            {
                return;
            }

            string planJson = plan != null ? HeroPlanJson.SerializePlan(plan) : string.Empty;
            SendClientRequest(new PlanRequest
            {
                RequestId = requestId,
                HeroId = heroId,
                Operation = (int)PlanOperation.Save,
                ExpectedRevision = expectedRevision,
                PlanJson = planJson,
                ResetSkillIds = Array.Empty<string>(),
                QuoteId = string.Empty
            }, expectResponse: true);
        }

        public void RequestRemove(Hero hero, long requestId, long expectedRevision)
        {
            if (IsDisposed || _isServer)
            {
                return;
            }

            if (!TryResolveClientHeroId(hero, requestId, out string heroId))
            {
                return;
            }

            SendClientRequest(new PlanRequest
            {
                RequestId = requestId,
                HeroId = heroId,
                Operation = (int)PlanOperation.Remove,
                ExpectedRevision = expectedRevision,
                PlanJson = string.Empty,
                ResetSkillIds = Array.Empty<string>(),
                QuoteId = string.Empty
            }, expectResponse: true);
        }

        public void RequestQuote(
            Hero hero,
            long requestId,
            long expectedRevision,
            DevelopmentPlan draftPlanOrNull,
            string[] resetSkillIds)
        {
            if (IsDisposed || _isServer)
            {
                return;
            }

            if (!TryResolveClientHeroId(hero, requestId, out string heroId))
            {
                return;
            }

            string planJson = draftPlanOrNull != null ? HeroPlanJson.SerializePlan(draftPlanOrNull) : string.Empty;
            SendClientRequest(new PlanRequest
            {
                RequestId = requestId,
                HeroId = heroId,
                Operation = (int)PlanOperation.Quote,
                ExpectedRevision = expectedRevision,
                PlanJson = planJson,
                ResetSkillIds = resetSkillIds ?? Array.Empty<string>(),
                QuoteId = string.Empty
            }, expectResponse: true);
        }

        public void RequestConfirm(Hero hero, long requestId, long expectedRevision, string quoteId)
        {
            if (IsDisposed || _isServer)
            {
                return;
            }

            if (!TryResolveClientHeroId(hero, requestId, out string heroId))
            {
                return;
            }

            SendClientRequest(new PlanRequest
            {
                RequestId = requestId,
                HeroId = heroId,
                Operation = (int)PlanOperation.Confirm,
                ExpectedRevision = expectedRevision,
                PlanJson = string.Empty,
                ResetSkillIds = Array.Empty<string>(),
                QuoteId = quoteId ?? string.Empty
            }, expectResponse: true);
        }

        public void RequestClose(Hero hero)
        {
            if (IsDisposed || _isServer)
            {
                return;
            }

            string heroId = string.Empty;
            if (hero != null)
            {
                heroId = ResolveNetworkHeroId(hero);
                if (string.IsNullOrEmpty(heroId))
                {
                    return;
                }
            }

            SendClientRequest(new PlanRequest
            {
                RequestId = 0L,
                HeroId = heroId,
                Operation = (int)PlanOperation.Close,
                ExpectedRevision = 0L,
                PlanJson = string.Empty,
                ResetSkillIds = Array.Empty<string>(),
                QuoteId = string.Empty
            }, expectResponse: false);
        }

        public void NotifyHeroStateChanged(Hero hero)
        {
            if (IsDisposed || !_isServer || hero == null)
            {
                return;
            }

            List<ObservedHeroEntry> watchers = SnapshotWatchersForHero(hero, skipSuppressedPeer: true);
            if (watchers == null || watchers.Count == 0)
            {
                return;
            }

            object eligibilitySnapshot = _eligibilityProvider.CaptureEligibilitySnapshot();
            string resolvedHeroId = ResolveNetworkHeroId(hero);
            string cachedStateJson = null;

            for (int i = 0; i < watchers.Count; i++)
            {
                ObservedHeroEntry entry = watchers[i];
                string effectiveHeroId = !string.IsNullOrEmpty(resolvedHeroId) ? resolvedHeroId : entry.HeroId;

                if (!TryVerifyConnectedObserver(entry, out NetPeer peer, out Hero actor))
                {
                    RemoveObserverIfMatch(entry);
                    _manager.InvalidatePeer(entry.ControllerId);
                    continue;
                }

                bool authorized =
                    _eligibilityProvider.CanActorManageHero(actor, hero) &&
                    _eligibilityProvider.IsHeroEligibleForExecution(hero, eligibilitySnapshot);

                if (!authorized)
                {
                    RemoveObserverIfMatch(entry);
                    _manager.InvalidatePeerHero(entry.ControllerId, effectiveHeroId);
                    SendDeniedPush(peer, effectiveHeroId);
                    continue;
                }

                if (cachedStateJson == null)
                {
                    PlanStateMessageDto stateDto = _manager.BuildStateMessageForHero(hero);
                    cachedStateJson = stateDto != null
                        ? HeroPlanJson.SerializeStateMessage(stateDto)
                        : string.Empty;
                }

                SendToPeer(peer, new PlanResponse
                {
                    RequestId = 0L,
                    HeroId = effectiveHeroId,
                    Status = (int)PlanStatus.Ok,
                    StateJson = cachedStateJson,
                    QuoteId = string.Empty,
                    QuoteJson = string.Empty
                });
            }
        }

        public void NotifyHeroEligibilityChanged(Hero hero)
        {
            if (IsDisposed || !_isServer || hero == null)
            {
                return;
            }

            List<ObservedHeroEntry> watchers = SnapshotWatchersForHero(hero, skipSuppressedPeer: false);
            if (watchers == null || watchers.Count == 0)
            {
                return;
            }

            object eligibilitySnapshot = _eligibilityProvider.CaptureEligibilitySnapshot();
            string resolvedHeroId = ResolveNetworkHeroId(hero);

            for (int i = 0; i < watchers.Count; i++)
            {
                ObservedHeroEntry entry = watchers[i];
                string effectiveHeroId = !string.IsNullOrEmpty(resolvedHeroId) ? resolvedHeroId : entry.HeroId;

                if (!TryVerifyConnectedObserver(entry, out NetPeer peer, out Hero actor))
                {
                    RemoveObserverIfMatch(entry);
                    _manager.InvalidatePeer(entry.ControllerId);
                    continue;
                }

                bool authorized =
                    _eligibilityProvider.CanActorManageHero(actor, hero) &&
                    _eligibilityProvider.IsHeroEligibleForExecution(hero, eligibilitySnapshot);

                if (!authorized)
                {
                    RemoveObserverIfMatch(entry);
                    _manager.InvalidatePeerHero(entry.ControllerId, effectiveHeroId);
                    SendDeniedPush(peer, effectiveHeroId);
                }
            }
        }

        public void PeriodicObserverAudit()
        {
            if (IsDisposed || !_isServer)
            {
                return;
            }

            List<ObservedHeroEntry> allWatchers = SnapshotAllWatchers();
            if (allWatchers != null && allWatchers.Count > 0)
            {
                object eligibilitySnapshot = _eligibilityProvider.CaptureEligibilitySnapshot();

                for (int i = 0; i < allWatchers.Count; i++)
                {
                    ObservedHeroEntry entry = allWatchers[i];
                    if (!TryVerifyConnectedObserver(entry, out NetPeer peer, out Hero actor))
                    {
                        RemoveObserverIfMatch(entry);
                        _manager.InvalidatePeer(entry.ControllerId);
                        continue;
                    }

                    bool authorized =
                        entry.Hero != null &&
                        _eligibilityProvider.CanActorManageHero(actor, entry.Hero) &&
                        _eligibilityProvider.IsHeroEligibleForExecution(entry.Hero, eligibilitySnapshot);

                    if (!authorized)
                    {
                        RemoveObserverIfMatch(entry);
                        _manager.InvalidatePeerHero(entry.ControllerId, entry.HeroId);
                        SendDeniedPush(peer, entry.HeroId);
                    }
                }
            }

            // Also invalidate pending quotes for any registered player that is currently offline.
            IReadOnlyCollection<Player> players = _playerManager.Players;
            if (players != null && players.Count > 0)
            {
                foreach (Player player in players)
                {
                    if (player == null || string.IsNullOrEmpty(player.ControllerId))
                    {
                        continue;
                    }

                    if (!_playerManager.IsConnected(player))
                    {
                        RemovePeerTracking(player.ControllerId);
                        _manager.InvalidatePeer(player.ControllerId);
                    }
                }
            }
        }

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) != 0)
            {
                return;
            }

            if (_planRequestHandler != null)
            {
                try
                {
                    _messageBroker.Unsubscribe(_planRequestHandler);
                }
                catch (Exception ex)
                {
                    CoopBridgeLog.Warning("Failed to unsubscribe PlanRequest handler: " + ex.Message);
                }
            }

            if (_planResponseHandler != null)
            {
                try
                {
                    _messageBroker.Unsubscribe(_planResponseHandler);
                }
                catch (Exception ex)
                {
                    CoopBridgeLog.Warning("Failed to unsubscribe PlanResponse handler: " + ex.Message);
                }
            }

            List<string> trackedControllers = null;
            lock (_observerLock)
            {
                if (_isServer && _observersByPeer.Count > 0)
                {
                    trackedControllers = new List<string>(_observersByPeer.Keys);
                }

                _observersByPeer.Clear();
                _lastPeerByController.Clear();
                _suppressedPushPeerKey = null;
            }

            if (trackedControllers != null)
            {
                for (int i = 0; i < trackedControllers.Count; i++)
                {
                    _manager.InvalidatePeer(trackedControllers[i]);
                }
            }

            var invalidated = SessionInvalidated;
            SessionInvalidated = null;
            ResponseReceived = null;

            invalidated?.Invoke();
        }

        private bool IsDisposed => Volatile.Read(ref _disposed) != 0;

        // Poll-thread callback on server: immediately marshal onto game thread before resolving objects or reading Campaign state.
        private void OnPlanRequest(MessagePayload<PlanRequest> payload)
        {
            if (IsDisposed)
            {
                return;
            }

            GameThread.RunSafe(
                () => HandlePlanRequestOnGameThread(payload),
                blocking: false,
                context: "HeroPlanner.OnPlanRequest");
        }

        private void HandlePlanRequestOnGameThread(MessagePayload<PlanRequest> payload)
        {
            if (IsDisposed)
            {
                return;
            }

            PlanRequest req = payload.What;
            if (req == null)
            {
                return;
            }

            if (!(payload.Who is NetPeer peer))
            {
                return;
            }

            bool peerConnected = peer.ConnectionState == ConnectionState.Connected;
            bool hasPlayer = _playerManager.TryGetCurrentPlayer(peer, out Player currentPlayer) &&
                             currentPlayer != null &&
                             !string.IsNullOrEmpty(currentPlayer.ControllerId);
            bool isConnected = hasPlayer && _playerManager.IsConnected(currentPlayer);
            bool hasActor = _playerManager.TryGetSenderHero(peer, out Hero actor) && actor != null;

            if (!peerConnected || !hasPlayer || !isConnected || !hasActor)
            {
                if (hasPlayer && !isConnected)
                {
                    RemovePeerTracking(currentPlayer.ControllerId);
                    _manager.InvalidatePeer(currentPlayer.ControllerId);
                }

                if (peerConnected)
                {
                    SendToPeer(peer, new PlanResponse
                    {
                        RequestId = req.RequestId,
                        HeroId = req.HeroId ?? string.Empty,
                        Status = (int)PlanStatus.Denied,
                        StateJson = string.Empty,
                        QuoteId = string.Empty,
                        QuoteJson = string.Empty
                    });
                }

                return;
            }

            string peerKey = currentPlayer.ControllerId;

            // Detect reconnect on a new NetPeer instance: invalidate previous connection's observations and pending quotes.
            bool peerChanged = UpdatePeerConnectionTracking(peerKey, peer);
            if (peerChanged)
            {
                _manager.InvalidatePeer(peerKey);
            }

            if (!Enum.IsDefined(typeof(PlanOperation), req.Operation))
            {
                SendToPeer(peer, new PlanResponse
                {
                    RequestId = req.RequestId,
                    HeroId = req.HeroId ?? string.Empty,
                    Status = (int)PlanStatus.Invalid,
                    StateJson = string.Empty,
                    QuoteId = string.Empty,
                    QuoteJson = string.Empty
                });
                return;
            }

            PlanOperation op = (PlanOperation)req.Operation;

            if (op == PlanOperation.Close)
            {
                HandleCloseOnGameThread(peerKey, actor, req.HeroId);
                return;
            }

            if (op == PlanOperation.Read)
            {
                ClosePreviousObservationIfDifferent(peerKey, actor, req.HeroId);
            }

            if (string.IsNullOrEmpty(req.HeroId) ||
                !_objectManager.TryGetObjectWithLogging<Hero>(req.HeroId, out Hero targetHero) ||
                targetHero == null)
            {
                RemoveObserverIfHeroIdMatches(peerKey, req.HeroId);
                if (!string.IsNullOrEmpty(req.HeroId))
                {
                    _manager.InvalidatePeerHero(peerKey, req.HeroId);
                }

                SendToPeer(peer, new PlanResponse
                {
                    RequestId = req.RequestId,
                    HeroId = req.HeroId ?? string.Empty,
                    Status = (int)PlanStatus.Denied,
                    StateJson = string.Empty,
                    QuoteId = string.Empty,
                    QuoteJson = string.Empty
                });
                return;
            }

            string[] resetSkillIds = req.ResetSkillIds ?? Array.Empty<string>();
            PlanCommandOutcome outcome;

            SetSuppressedPushPeer(peerKey);
            try
            {
                outcome = _manager.ExecuteCommand(
                    peerKey: peerKey,
                    actor: actor,
                    target: targetHero,
                    op: op,
                    expectedRevision: req.ExpectedRevision,
                    submittedPlan: null,
                    rawPlanJson: req.PlanJson,
                    resetSkillIds: resetSkillIds,
                    quoteId: req.QuoteId,
                    networkHeroId: req.HeroId);
            }
            catch (Exception ex)
            {
                CoopBridgeLog.Error(
                    "Unhandled exception executing Coop plan command " + op + " for hero '" + req.HeroId + "'.",
                    ex);

                SendToPeer(peer, new PlanResponse
                {
                    RequestId = req.RequestId,
                    HeroId = req.HeroId,
                    Status = (int)PlanStatus.Failed,
                    StateJson = string.Empty,
                    QuoteId = string.Empty,
                    QuoteJson = string.Empty
                });
                return;
            }
            finally
            {
                SetSuppressedPushPeer(null);
            }

            if (op == PlanOperation.Read)
            {
                if (outcome.Status != PlanStatus.Denied)
                {
                    SetObserver(new ObservedHeroEntry(peerKey, peer, targetHero, req.HeroId));
                }
                else
                {
                    RemoveObserver(peerKey);
                }
            }
            else if (outcome.Status == PlanStatus.Denied)
            {
                RemoveObserverIfHeroIdMatches(peerKey, req.HeroId);
            }

            SendToPeer(peer, BuildWireResponse(req.RequestId, req.HeroId, outcome));
        }

        private void ClosePreviousObservationIfDifferent(string peerKey, Hero actor, string nextHeroId)
        {
            ObservedHeroEntry previous = GetObserver(peerKey);
            if (previous == null)
            {
                return;
            }

            if (!string.IsNullOrEmpty(nextHeroId) &&
                string.Equals(previous.HeroId, nextHeroId, StringComparison.Ordinal))
            {
                return;
            }

            RemoveObserverIfMatch(previous);
            _manager.ExecuteCommand(
                peerKey,
                actor,
                previous.Hero,
                PlanOperation.Close,
                expectedRevision: 0L,
                submittedPlan: null,
                rawPlanJson: null,
                resetSkillIds: Array.Empty<string>(),
                quoteId: null,
                networkHeroId: previous.HeroId);
        }

        private void HandleCloseOnGameThread(string peerKey, Hero actor, string requestedHeroId)
        {
            ObservedHeroEntry existing = RemoveObserver(peerKey);

            if (existing != null &&
                (string.IsNullOrEmpty(requestedHeroId) ||
                 !string.Equals(existing.HeroId, requestedHeroId, StringComparison.Ordinal)))
            {
                _manager.ExecuteCommand(
                    peerKey,
                    actor,
                    existing.Hero,
                    PlanOperation.Close,
                    expectedRevision: 0L,
                    submittedPlan: null,
                    rawPlanJson: null,
                    resetSkillIds: Array.Empty<string>(),
                    quoteId: null,
                    networkHeroId: existing.HeroId);
            }

            if (!string.IsNullOrEmpty(requestedHeroId))
            {
                Hero targetOrNull = null;
                _objectManager.TryGetObject<Hero>(requestedHeroId, out targetOrNull);

                _manager.ExecuteCommand(
                    peerKey,
                    actor,
                    targetOrNull,
                    PlanOperation.Close,
                    expectedRevision: 0L,
                    submittedPlan: null,
                    rawPlanJson: null,
                    resetSkillIds: Array.Empty<string>(),
                    quoteId: null,
                    networkHeroId: requestedHeroId);
            }
        }

        private static PlanResponse BuildWireResponse(long requestId, string fallbackHeroId, PlanCommandOutcome outcome)
        {
            if (outcome == null)
            {
                return new PlanResponse
                {
                    RequestId = requestId,
                    HeroId = fallbackHeroId ?? string.Empty,
                    Status = (int)PlanStatus.Failed,
                    StateJson = string.Empty,
                    QuoteId = string.Empty,
                    QuoteJson = string.Empty
                };
            }

            string heroId = !string.IsNullOrEmpty(outcome.HeroId) ? outcome.HeroId : (fallbackHeroId ?? string.Empty);

            if (outcome.Status == PlanStatus.Denied)
            {
                return new PlanResponse
                {
                    RequestId = requestId,
                    HeroId = heroId,
                    Status = (int)PlanStatus.Denied,
                    StateJson = string.Empty,
                    QuoteId = string.Empty,
                    QuoteJson = string.Empty
                };
            }

            string stateJson = string.Empty;
            if (outcome.StateMessage != null)
            {
                PlanStateMessageDto stateMsg = outcome.StateMessage;
                if (!string.IsNullOrEmpty(outcome.MessageCode))
                {
                    stateMsg.MessageCode = outcome.MessageCode;
                    if (outcome.MessageArgs != null && outcome.MessageArgs.Count > 0)
                    {
                        stateMsg.MessageArgs = CopyDictionary(outcome.MessageArgs);
                    }
                }
                else if ((stateMsg.MessageArgs == null || stateMsg.MessageArgs.Count == 0) &&
                         outcome.MessageArgs != null &&
                         outcome.MessageArgs.Count > 0)
                {
                    stateMsg.MessageArgs = CopyDictionary(outcome.MessageArgs);
                }

                stateJson = HeroPlanJson.SerializeStateMessage(stateMsg);
            }

            string quoteJson = outcome.Quote != null
                ? HeroPlanJson.SerializeResetQuote(outcome.Quote)
                : string.Empty;

            return new PlanResponse
            {
                RequestId = requestId,
                HeroId = heroId,
                Status = (int)outcome.Status,
                StateJson = stateJson,
                QuoteId = outcome.QuoteId ?? string.Empty,
                QuoteJson = quoteJson
            };
        }

        // Poll-thread callback on client: immediately marshal onto game thread before deserializing or notifying UI.
        private void OnPlanResponse(MessagePayload<PlanResponse> payload)
        {
            if (IsDisposed)
            {
                return;
            }

            GameThread.RunSafe(
                () => HandlePlanResponseOnGameThread(payload),
                blocking: false,
                context: "HeroPlanner.OnPlanResponse");
        }

        private void HandlePlanResponseOnGameThread(MessagePayload<PlanResponse> payload)
        {
            if (IsDisposed)
            {
                return;
            }

            PlanResponse resp = payload.What;
            if (resp == null)
            {
                return;
            }

            PlanStatus status = Enum.IsDefined(typeof(PlanStatus), resp.Status)
                ? (PlanStatus)resp.Status
                : PlanStatus.Failed;

            PlanStateMessageDto stateDto = null;
            ResetQuoteDto quoteDto = null;
            string parseErrorCode = null;

            if (status != PlanStatus.Denied)
            {
                if (!string.IsNullOrEmpty(resp.StateJson) &&
                    !HeroPlanJson.TryDeserializeStateMessage(resp.StateJson, out stateDto))
                {
                    CoopBridgeLog.Warning("Failed to deserialize PlanResponse.StateJson for hero '" + (resp.HeroId ?? string.Empty) + "'.");
                    status = PlanStatus.Failed;
                    parseErrorCode = PlanMessageCodes.ErrPlanJsonInvalid;
                }

                if (!string.IsNullOrEmpty(resp.QuoteJson) &&
                    !HeroPlanJson.TryDeserializeResetQuote(resp.QuoteJson, out quoteDto))
                {
                    CoopBridgeLog.Warning("Failed to deserialize PlanResponse.QuoteJson for hero '" + (resp.HeroId ?? string.Empty) + "'.");
                    status = PlanStatus.Failed;
                    parseErrorCode = PlanMessageCodes.ErrPlanJsonInvalid;
                }
            }

            string messageCode = parseErrorCode
                ?? (!string.IsNullOrEmpty(quoteDto?.MessageCode) ? quoteDto.MessageCode : stateDto?.MessageCode);

            IReadOnlyDictionary<string, string> messageArgs =
                quoteDto?.MessageArgs != null && quoteDto.MessageArgs.Count > 0
                    ? quoteDto.MessageArgs
                    : stateDto?.MessageArgs;

            if (string.IsNullOrEmpty(messageCode))
            {
                switch (status)
                {
                    case PlanStatus.Denied:
                        messageCode = PlanMessageCodes.ErrAccessDenied;
                        break;
                    case PlanStatus.Stale:
                        messageCode = PlanMessageCodes.ErrStaleRevision;
                        break;
                    case PlanStatus.InsufficientGold:
                        messageCode = PlanMessageCodes.ErrInsufficientGold;
                        break;
                }
            }

            var envelope = new PlanResponseEnvelope
            {
                RequestId = resp.RequestId,
                HeroId = resp.HeroId ?? string.Empty,
                Status = status,
                State = stateDto,
                QuoteId = resp.QuoteId ?? string.Empty,
                Quote = quoteDto,
                IsPushUpdate = resp.RequestId == 0L,
                MessageCode = messageCode,
                MessageArgs = messageArgs
            };

            var handler = ResponseReceived;
            handler?.Invoke(envelope);
        }

        private bool TryResolveClientHeroId(Hero hero, long requestId, out string heroId)
        {
            heroId = ResolveNetworkHeroId(hero);
            if (!string.IsNullOrEmpty(heroId))
            {
                return true;
            }

            PublishLocalClientError(requestId, string.Empty, PlanStatus.Denied, PlanMessageCodes.ErrAccessDenied);
            return false;
        }

        private void SendClientRequest(PlanRequest request, bool expectResponse)
        {
            try
            {
                _network.SendAll(request);
            }
            catch (Exception ex)
            {
                CoopBridgeLog.Error("Failed to send PlanRequest to Coop server.", ex);
                if (expectResponse)
                {
                    PublishLocalClientError(
                        request.RequestId,
                        request.HeroId ?? string.Empty,
                        PlanStatus.Failed,
                        PlanMessageCodes.ErrResetExecutionFailed);
                }
            }
        }

        private void PublishLocalClientError(long requestId, string heroId, PlanStatus status, string messageCode)
        {
            if (IsDisposed)
            {
                return;
            }

            var handler = ResponseReceived;
            if (handler == null)
            {
                return;
            }

            handler(new PlanResponseEnvelope
            {
                RequestId = requestId,
                HeroId = heroId ?? string.Empty,
                Status = status,
                State = null,
                QuoteId = string.Empty,
                Quote = null,
                IsPushUpdate = false,
                MessageCode = messageCode
            });
        }

        private bool TryVerifyConnectedObserver(ObservedHeroEntry entry, out NetPeer peer, out Hero actor)
        {
            peer = null;
            actor = null;

            if (entry == null || string.IsNullOrEmpty(entry.ControllerId))
            {
                return false;
            }

            if (!_playerManager.TryGetCurrentConnectedPeer(entry.ControllerId, out peer) ||
                peer == null ||
                peer.ConnectionState != ConnectionState.Connected)
            {
                return false;
            }

            if (entry.Peer != null && !ReferenceEquals(entry.Peer, peer))
            {
                return false;
            }

            if (!_playerManager.TryGetCurrentPlayer(peer, out Player player) ||
                player == null ||
                !string.Equals(player.ControllerId, entry.ControllerId, StringComparison.Ordinal) ||
                !_playerManager.IsConnected(player))
            {
                return false;
            }

            return _playerManager.TryGetSenderHero(peer, out actor) && actor != null;
        }

        private void SendDeniedPush(NetPeer peer, string heroId)
        {
            SendToPeer(peer, new PlanResponse
            {
                RequestId = 0L,
                HeroId = heroId ?? string.Empty,
                Status = (int)PlanStatus.Denied,
                StateJson = string.Empty,
                QuoteId = string.Empty,
                QuoteJson = string.Empty
            });
        }

        private void SendToPeer(NetPeer peer, PlanResponse response)
        {
            if (peer == null || response == null || peer.ConnectionState != ConnectionState.Connected)
            {
                return;
            }

            try
            {
                _network.Send(peer, response);
            }
            catch (Exception ex)
            {
                CoopBridgeLog.Warning("Failed to send PlanResponse to peer: " + ex.Message);
            }
        }

        private bool UpdatePeerConnectionTracking(string controllerId, NetPeer peer)
        {
            lock (_observerLock)
            {
                bool changed = false;
                if (_lastPeerByController.TryGetValue(controllerId, out NetPeer previous) &&
                    !ReferenceEquals(previous, peer))
                {
                    changed = true;
                    _observersByPeer.Remove(controllerId);
                }

                _lastPeerByController[controllerId] = peer;
                return changed;
            }
        }

        private void RemovePeerTracking(string controllerId)
        {
            lock (_observerLock)
            {
                _observersByPeer.Remove(controllerId);
                _lastPeerByController.Remove(controllerId);
            }
        }

        private ObservedHeroEntry GetObserver(string controllerId)
        {
            lock (_observerLock)
            {
                _observersByPeer.TryGetValue(controllerId, out ObservedHeroEntry entry);
                return entry;
            }
        }

        private void SetObserver(ObservedHeroEntry entry)
        {
            lock (_observerLock)
            {
                _observersByPeer[entry.ControllerId] = entry;
            }
        }

        private ObservedHeroEntry RemoveObserver(string controllerId)
        {
            lock (_observerLock)
            {
                if (_observersByPeer.TryGetValue(controllerId, out ObservedHeroEntry existing))
                {
                    _observersByPeer.Remove(controllerId);
                    return existing;
                }

                return null;
            }
        }

        private void RemoveObserverIfMatch(ObservedHeroEntry expected)
        {
            lock (_observerLock)
            {
                if (_observersByPeer.TryGetValue(expected.ControllerId, out ObservedHeroEntry current) &&
                    ReferenceEquals(current, expected))
                {
                    _observersByPeer.Remove(expected.ControllerId);
                }
            }
        }

        private void RemoveObserverIfHeroIdMatches(string controllerId, string heroId)
        {
            if (string.IsNullOrEmpty(controllerId))
            {
                return;
            }

            lock (_observerLock)
            {
                if (_observersByPeer.TryGetValue(controllerId, out ObservedHeroEntry current) &&
                    (string.IsNullOrEmpty(heroId) ||
                     string.Equals(current.HeroId, heroId, StringComparison.Ordinal)))
                {
                    _observersByPeer.Remove(controllerId);
                }
            }
        }

        private void SetSuppressedPushPeer(string controllerId)
        {
            lock (_observerLock)
            {
                _suppressedPushPeerKey = controllerId;
            }
        }

        private List<ObservedHeroEntry> SnapshotWatchersForHero(Hero hero, bool skipSuppressedPeer)
        {
            lock (_observerLock)
            {
                if (_observersByPeer.Count == 0)
                {
                    return null;
                }

                List<ObservedHeroEntry> result = null;
                foreach (ObservedHeroEntry entry in _observersByPeer.Values)
                {
                    if (!ReferenceEquals(entry.Hero, hero))
                    {
                        continue;
                    }

                    if (skipSuppressedPeer &&
                        !string.IsNullOrEmpty(_suppressedPushPeerKey) &&
                        string.Equals(entry.ControllerId, _suppressedPushPeerKey, StringComparison.Ordinal))
                    {
                        continue;
                    }

                    if (result == null)
                    {
                        result = new List<ObservedHeroEntry>();
                    }

                    result.Add(entry);
                }

                return result;
            }
        }

        private List<ObservedHeroEntry> SnapshotAllWatchers()
        {
            lock (_observerLock)
            {
                if (_observersByPeer.Count == 0)
                {
                    return null;
                }

                return new List<ObservedHeroEntry>(_observersByPeer.Values);
            }
        }

        private static Dictionary<string, string> CopyDictionary(IReadOnlyDictionary<string, string> source)
        {
            var copy = new Dictionary<string, string>(source.Count, StringComparer.Ordinal);
            foreach (KeyValuePair<string, string> kvp in source)
            {
                copy[kvp.Key] = kvp.Value;
            }

            return copy;
        }

        private sealed class ObservedHeroEntry
        {
            public ObservedHeroEntry(string controllerId, NetPeer peer, Hero hero, string heroId)
            {
                ControllerId = controllerId;
                Peer = peer;
                Hero = hero;
                HeroId = heroId ?? string.Empty;
            }

            public string ControllerId { get; }

            public NetPeer Peer { get; }

            public Hero Hero { get; }

            public string HeroId { get; }
        }
    }
}

using System;
using System.Collections.Generic;
using HeroPlanner.Execution;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.CharacterDevelopment;
using TaleWorlds.CampaignSystem.Party;
using TaleWorlds.Core;

namespace HeroPlanner
{
    /// <summary>
    /// Campaign behavior owning the per-campaign HeroPlanManager, event subscriptions,
    /// deferred safe-tick queue, and SyncData persistence.
    /// Never stored in a static field; always resolved via Campaign.Current?.GetCampaignBehavior&lt;HeroPlanCampaignBehavior&gt;().
    /// </summary>
    public sealed class HeroPlanCampaignBehavior : CampaignBehaviorBase
    {
        public const string HeroesSyncKey = "HeroPlanner.Heroes.v1";
        public const string StatesSyncKey = "HeroPlanner.States.v1";

        private readonly HashSet<Hero> _pendingHeroes = new HashSet<Hero>();
        private readonly List<Hero> _processingBatch = new List<Hero>();
        private bool _isProcessingTick;
        private List<Hero> _corruptedHeroesSnapshot;
        private List<string> _corruptedStatesSnapshot;

        public HeroPlanCampaignBehavior()
        {
            Manager = new HeroPlanManager();
        }

        public HeroPlanManager Manager { get; }

        public override void RegisterEvents()
        {
            CampaignEvents.OnSessionLaunchedEvent.AddNonSerializedListener(this, OnSessionLaunched);
            CampaignEvents.HeroLevelledUp.AddNonSerializedListener(this, OnHeroLevelledUp);
            CampaignEvents.HeroGainedSkill.AddNonSerializedListener(this, OnHeroGainedSkill);
            CampaignEvents.PerkOpenedEvent.AddNonSerializedListener(this, OnPerkOpened);
            CampaignEvents.PerkResetEvent.AddNonSerializedListener(this, OnPerkReset);
            CampaignEvents.OnHeroChangedClanEvent.AddNonSerializedListener(this, OnHeroChangedClan);
            CampaignEvents.OnHeroJoinedPartyEvent.AddNonSerializedListener(this, OnHeroJoinedParty);
            CampaignEvents.OnHeroActivatedEvent.AddNonSerializedListener(this, OnHeroActivated);
            CampaignEvents.HourlyTickEvent.AddNonSerializedListener(this, OnHourlyTick);
            CampaignEvents.TickEvent.AddNonSerializedListener(this, OnTick);
        }

        public override void SyncData(IDataStore dataStore)
        {
            if (dataStore == null || !Manager.IsServerAuthoritative)
            {
                return;
            }

            if (dataStore.IsSaving)
            {
                if (Manager.IsSyncDataCorrupted)
                {
                    if (_corruptedHeroesSnapshot != null)
                    {
                        var rawHeroes = _corruptedHeroesSnapshot;
                        dataStore.SyncData(HeroesSyncKey, ref rawHeroes);
                    }

                    if (_corruptedStatesSnapshot != null)
                    {
                        var rawStates = _corruptedStatesSnapshot;
                        dataStore.SyncData(StatesSyncKey, ref rawStates);
                    }

                    return;
                }

                Manager.ExportForSyncData(out var heroesToSave, out var statesToSave);
                dataStore.SyncData(HeroesSyncKey, ref heroesToSave);
                dataStore.SyncData(StatesSyncKey, ref statesToSave);
            }
            else if (dataStore.IsLoading)
            {
                _pendingHeroes.Clear();
                _corruptedHeroesSnapshot = null;
                _corruptedStatesSnapshot = null;

                List<Hero> loadedHeroes = null;
                List<string> loadedStates = null;

                bool hasHeroes = dataStore.SyncData(HeroesSyncKey, ref loadedHeroes);
                bool hasStates = dataStore.SyncData(StatesSyncKey, ref loadedStates);

                if (!hasHeroes && !hasStates)
                {
                    Manager.ImportFromSyncData(null, null, out _);
                    return;
                }

                if (!Manager.ImportFromSyncData(loadedHeroes, loadedStates, out string diagnosticError))
                {
                    _corruptedHeroesSnapshot = loadedHeroes;
                    _corruptedStatesSnapshot = loadedStates;
                    HeroPlannerLog.Error(diagnosticError ?? "HeroPlanner SyncData could not be loaded.");
                }
            }
        }

        public bool ShouldSuppressVanillaAutoDevelop(Hero hero)
        {
            return Manager.HasActivePlan(hero);
        }

        public void EnqueueHero(Hero hero)
        {
            if (hero == null || !Manager.IsServerAuthoritative || Manager.IsSyncDataCorrupted)
            {
                return;
            }

            _pendingHeroes.Add(hero);
        }

        public void EnqueueAllPlannedHeroes()
        {
            if (!Manager.IsServerAuthoritative || Manager.IsSyncDataCorrupted)
            {
                return;
            }

            var planned = Manager.GetAllPlannedHeroes();
            for (int i = 0; i < planned.Count; i++)
            {
                var hero = planned[i];
                if (hero != null)
                {
                    _pendingHeroes.Add(hero);
                }
            }
        }

        public void ClearPendingQueue()
        {
            _pendingHeroes.Clear();
            _processingBatch.Clear();
        }

        private void OnSessionLaunched(CampaignGameStarter starter)
        {
            EnqueueAllPlannedHeroes();
        }

        private void OnHeroLevelledUp(Hero hero, bool shouldNotify)
        {
            EnqueueIfPlanned(hero);
        }

        private void OnHeroGainedSkill(Hero hero, SkillObject skill, int change, bool shouldNotify)
        {
            EnqueueIfPlanned(hero);
        }

        private void OnPerkOpened(Hero hero, PerkObject perk)
        {
            if (hero == null || Manager.IsExecutingHero(hero))
            {
                return;
            }

            EnqueueIfPlanned(hero);
        }

        private void OnPerkReset(Hero hero, PerkObject perk)
        {
            if (hero == null || Manager.IsExecutingHero(hero))
            {
                return;
            }

            EnqueueIfPlanned(hero);
        }

        private void OnHeroChangedClan(Hero hero, Clan oldClan)
        {
            if (hero == null)
            {
                return;
            }

            if (Manager.IsServerAuthoritative)
            {
                string networkHeroId = Manager.Session?.ResolveNetworkHeroId(hero);
                if (!string.IsNullOrEmpty(networkHeroId))
                {
                    Manager.InvalidateHero(networkHeroId);
                }
            }

            Manager.Session?.NotifyHeroEligibilityChanged(hero);
            EnqueueIfPlanned(hero);
        }

        private void OnHeroJoinedParty(Hero hero, MobileParty party)
        {
            if (hero == null)
            {
                return;
            }

            Manager.Session?.NotifyHeroEligibilityChanged(hero);
            EnqueueIfPlanned(hero);
        }

        private void OnHeroActivated(Hero hero, Hero.CharacterStates oldState)
        {
            EnqueueIfPlanned(hero);
        }

        private void OnHourlyTick()
        {
            if (Manager.IsServerAuthoritative)
            {
                EnqueueAllPlannedHeroes();
            }

            Manager.Session?.PeriodicObserverAudit();
        }

        private void OnTick(float dt)
        {
            if (_isProcessingTick ||
                _pendingHeroes.Count == 0 ||
                !Manager.IsServerAuthoritative ||
                Manager.IsSyncDataCorrupted)
            {
                return;
            }

            _isProcessingTick = true;
            try
            {
                object eligibilitySnapshot = Manager.EligibilityProvider?.CaptureEligibilitySnapshot();

                _processingBatch.Clear();
                foreach (var hero in _pendingHeroes)
                {
                    if (hero != null)
                    {
                        _processingBatch.Add(hero);
                    }
                }

                _pendingHeroes.Clear();

                for (int i = 0; i < _processingBatch.Count; i++)
                {
                    Hero hero = _processingBatch[i];
                    if (hero == null)
                    {
                        continue;
                    }

                    if (Manager.IsBattleOrMissionBlocked(hero))
                    {
                        _pendingHeroes.Add(hero);
                        continue;
                    }

                    try
                    {
                        Manager.ExecutePlanForHero(hero, eligibilitySnapshot);
                    }
                    catch (Exception ex)
                    {
                        HeroPlannerLog.Error(
                            "Automatic plan execution failed for hero '" + (hero.StringId ?? hero.Name?.ToString() ?? "unknown") + "'.",
                            ex);
                    }
                }

                _processingBatch.Clear();
            }
            finally
            {
                _isProcessingTick = false;
            }
        }

        private void EnqueueIfPlanned(Hero hero)
        {
            if (hero == null || !Manager.IsServerAuthoritative || Manager.IsSyncDataCorrupted)
            {
                return;
            }

            if (Manager.TryGetState(hero, out var state) &&
                state != null &&
                !state.IsCorrupted &&
                state.Plan != null &&
                !state.Plan.IsEmpty)
            {
                _pendingHeroes.Add(hero);
            }
        }
    }
}

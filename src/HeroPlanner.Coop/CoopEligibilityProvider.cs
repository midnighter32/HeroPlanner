using System;
using System.Collections.Generic;
using GameInterface.Services.Clans;
using GameInterface.Services.Clans.Extensions;
using GameInterface.Services.ObjectManager;
using GameInterface.Services.Players;
using GameInterface.Services.Players.Data;
using HeroPlanner.Contracts;
using HeroPlanner.Execution;
using TaleWorlds.CampaignSystem;

namespace HeroPlanner.Coop
{
    /// <summary>
    /// Coop hero eligibility and permission provider.
    /// Captures a single snapshot of registered players per pass and evaluates permissions
    /// without requiring the managing player to be currently online.
    /// </summary>
    public sealed class CoopEligibilityProvider : IHeroEligibilityProvider
    {
        private readonly IObjectManager _objectManager;
        private readonly IPlayerManager _playerManager;
        private readonly ICoopClanPermissions _clanPermissions;

        public CoopEligibilityProvider(
            IObjectManager objectManager,
            IPlayerManager playerManager,
            ICoopClanPermissions clanPermissions)
        {
            _objectManager = objectManager ?? throw new ArgumentNullException(nameof(objectManager));
            _playerManager = playerManager ?? throw new ArgumentNullException(nameof(playerManager));
            _clanPermissions = clanPermissions ?? throw new ArgumentNullException(nameof(clanPermissions));
        }

        public object CaptureEligibilitySnapshot()
        {
            IReadOnlyCollection<Player> players = _playerManager.Players;
            if (players == null || players.Count == 0)
            {
                return Array.Empty<string>();
            }

            var heroIds = new List<string>(players.Count);
            var seen = new HashSet<string>(StringComparer.Ordinal);

            foreach (Player player in players)
            {
                if (player != null &&
                    !string.IsNullOrEmpty(player.HeroId) &&
                    seen.Add(player.HeroId))
                {
                    heroIds.Add(player.HeroId);
                }
            }

            return heroIds.Count == 0 ? Array.Empty<string>() : heroIds.ToArray();
        }

        public bool IsHeroEligibleForExecution(Hero hero, object snapshot)
        {
            if (!HeroEligibilityRules.IsHeroStructurallyEligible(hero))
            {
                return false;
            }

            Clan clan = hero.Clan;
            if (clan == null ||
                !ClanExtensions.IsPlayerClan(clan) ||
                !HeroEligibilityRules.IsHeroInClanRoster(hero, clan))
            {
                return false;
            }

            string[] playerHeroIds = snapshot as string[] ?? (string[])CaptureEligibilitySnapshot();
            if (playerHeroIds == null || playerHeroIds.Length == 0)
            {
                return false;
            }

            for (int i = 0; i < playerHeroIds.Length; i++)
            {
                string playerHeroId = playerHeroIds[i];
                if (string.IsNullOrEmpty(playerHeroId))
                {
                    continue;
                }

                if (_objectManager.TryGetObject<Hero>(playerHeroId, out Hero actor) &&
                    actor != null &&
                    _clanPermissions.CanManageHero(actor, hero))
                {
                    return true;
                }
            }

            return false;
        }

        public bool CanActorManageHero(Hero actor, Hero target)
        {
            return actor != null &&
                   target != null &&
                   HeroEligibilityRules.IsHeroStructurallyEligible(target) &&
                   target.Clan != null &&
                   ClanExtensions.IsPlayerClan(target.Clan) &&
                   HeroEligibilityRules.IsHeroInClanRoster(target, target.Clan) &&
                   _clanPermissions.CanManageHero(actor, target);
        }
    }
}

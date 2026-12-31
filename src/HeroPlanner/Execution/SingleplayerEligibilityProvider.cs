using HeroPlanner.Contracts;
using TaleWorlds.CampaignSystem;

namespace HeroPlanner.Execution
{
    /// <summary>
    /// Shared structural hero eligibility checks matching Bannerlord's CharacterDeveloperVM.GetApplicableHeroes.
    /// Reused by both singleplayer and HeroPlanner.Coop.
    /// </summary>
    public static class HeroEligibilityRules
    {
        public static bool IsHeroStructurallyEligible(Hero hero)
        {
            return hero != null &&
                   hero.IsAlive &&
                   !hero.IsChild &&
                   hero.HeroState != Hero.CharacterStates.Disabled &&
                   hero.HeroDeveloper != null;
        }

        public static bool IsHeroInClanRoster(Hero hero, Clan clan)
        {
            if (hero == null || clan == null)
            {
                return false;
            }

            var heroes = clan.Heroes;
            if (heroes != null)
            {
                for (int i = 0; i < heroes.Count; i++)
                {
                    if (ReferenceEquals(heroes[i], hero))
                    {
                        return true;
                    }
                }
            }

            var companions = clan.Companions;
            if (companions != null)
            {
                for (int i = 0; i < companions.Count; i++)
                {
                    if (ReferenceEquals(companions[i], hero))
                    {
                        return true;
                    }
                }
            }

            return false;
        }
    }

    public sealed class SingleplayerEligibilityProvider : IHeroEligibilityProvider
    {
        public static readonly SingleplayerEligibilityProvider Instance = new SingleplayerEligibilityProvider();

        public object CaptureEligibilitySnapshot()
        {
            return Clan.PlayerClan;
        }

        public bool IsHeroEligibleForExecution(Hero hero, object snapshot)
        {
            if (!HeroEligibilityRules.IsHeroStructurallyEligible(hero))
            {
                return false;
            }

            Clan playerClan = snapshot as Clan ?? Clan.PlayerClan;
            return HeroEligibilityRules.IsHeroInClanRoster(hero, playerClan);
        }

        public bool CanActorManageHero(Hero actor, Hero target)
        {
            if (actor == null || !ReferenceEquals(actor, Hero.MainHero))
            {
                return false;
            }

            return IsHeroEligibleForExecution(target, Clan.PlayerClan);
        }
    }

    public sealed class BlockedEligibilityProvider : IHeroEligibilityProvider
    {
        public static readonly BlockedEligibilityProvider Instance = new BlockedEligibilityProvider();

        public object CaptureEligibilitySnapshot()
        {
            return null;
        }

        public bool IsHeroEligibleForExecution(Hero hero, object snapshot)
        {
            return false;
        }

        public bool CanActorManageHero(Hero actor, Hero target)
        {
            return false;
        }
    }
}

using System;
using Helpers;
using HeroPlanner.Contracts;
using HeroPlanner.Core.Models;
using HeroPlanner.Core.Services;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.Actions;
using TaleWorlds.CampaignSystem.CharacterDevelopment;
using TaleWorlds.CampaignSystem.ComponentInterfaces;
using TaleWorlds.Core;

namespace HeroPlanner.Adapters
{
    public sealed class BannerlordHeroTarget : IHeroExecutionTarget
    {
        private readonly Hero _hero;
        private readonly string _heroId;
        private readonly IResetSafetyGuard _resetSafetyGuard;

        public BannerlordHeroTarget(Hero hero, string heroId, IResetSafetyGuard resetSafetyGuard)
        {
            _hero = hero ?? throw new ArgumentNullException(nameof(hero));
            _heroId = !string.IsNullOrEmpty(heroId) ? heroId : (hero.StringId ?? string.Empty);
            _resetSafetyGuard = resetSafetyGuard ?? SingleplayerResetSafetyGuard.Instance;
        }

        public HeroSnapshot GetSnapshot()
        {
            return BannerlordCatalogAdapter.BuildHeroSnapshot(_hero, _heroId);
        }

        public float GetFocusFactor(string skillId)
        {
            var developer = _hero.HeroDeveloper;
            if (developer == null)
            {
                return 0f;
            }

            SkillObject skill = BannerlordCatalogAdapter.FindSkill(skillId);
            if (skill == null)
            {
                return 0f;
            }

            return developer.GetFocusFactor(skill);
        }

        public bool AddPerk(string perkId)
        {
            var developer = _hero.HeroDeveloper;
            if (developer == null)
            {
                return false;
            }

            PerkObject perk = BannerlordCatalogAdapter.FindPerk(perkId);
            if (perk == null || perk.Skill == null)
            {
                return false;
            }

            if (_hero.GetPerkValue(perk))
            {
                return false;
            }

            if (perk.AlternativePerk != null && _hero.GetPerkValue(perk.AlternativePerk))
            {
                return false;
            }

            if (_hero.GetSkillValue(perk.Skill) < perk.RequiredSkillValue)
            {
                return false;
            }

            developer.AddPerk(perk);
            return _hero.GetPerkValue(perk);
        }

        public bool AddAttribute(string attributeId)
        {
            var developer = _hero.HeroDeveloper;
            CharacterDevelopmentModel model = TaleWorlds.CampaignSystem.Campaign.Current?.Models?.CharacterDevelopmentModel;
            if (developer == null || model == null)
            {
                return false;
            }

            CharacterAttribute attribute = BannerlordCatalogAdapter.FindAttribute(attributeId);
            if (attribute == null)
            {
                return false;
            }

            int before = _hero.GetAttributeValue(attribute);
            if (before >= model.MaxAttribute)
            {
                return false;
            }

            if (developer.UnspentAttributePoints <= 0)
            {
                return false;
            }

            developer.AddAttribute(attribute, 1, checkUnspentPoints: true);
            return _hero.GetAttributeValue(attribute) > before;
        }

        public bool AddFocus(string skillId)
        {
            var developer = _hero.HeroDeveloper;
            CharacterDevelopmentModel model = TaleWorlds.CampaignSystem.Campaign.Current?.Models?.CharacterDevelopmentModel;
            if (developer == null || model == null)
            {
                return false;
            }

            SkillObject skill = BannerlordCatalogAdapter.FindSkill(skillId);
            if (skill == null)
            {
                return false;
            }

            int before = developer.GetFocus(skill);
            // CRITICAL: Bannerlord's HeroDeveloper.AddFocus does NOT check MaxFocusPerSkill or UnspentFocusPoints!
            if (before >= model.MaxFocusPerSkill)
            {
                return false;
            }

            int required = developer.GetRequiredFocusPointsToAddFocus(skill);
            if (required <= 0 || developer.UnspentFocusPoints < required)
            {
                return false;
            }

            developer.AddFocus(skill, 1, checkUnspentFocusPoints: true);
            return developer.GetFocus(skill) > before;
        }

        public void ClearPerksForSkill(string skillId)
        {
            if (!_resetSafetyGuard.IsPaidResetSafe(out string reason))
            {
                throw new InvalidOperationException(
                    string.IsNullOrEmpty(reason)
                        ? "Paid perk reset is blocked because the required Coop reset safety patch is not active."
                        : reason);
            }

            if (_hero.HeroDeveloper == null)
            {
                throw new InvalidOperationException("Target hero has no HeroDeveloper.");
            }

            SkillObject skill = BannerlordCatalogAdapter.FindSkill(skillId);
            if (skill == null)
            {
                throw new InvalidOperationException("Unknown skill ID for perk reset: " + (skillId ?? string.Empty));
            }

            PerkHelper.ClearPerksForSkill(_hero, skill);
        }
    }

    public sealed class BannerlordGoldTransferService : IGoldTransferService
    {
        private readonly Func<string, Hero> _heroResolver;

        public BannerlordGoldTransferService(Func<string, Hero> heroResolver)
        {
            _heroResolver = heroResolver ?? throw new ArgumentNullException(nameof(heroResolver));
        }

        public int GetGold(string actorHeroId)
        {
            Hero actor = _heroResolver(actorHeroId);
            if (actor == null)
            {
                throw new InvalidOperationException("Paying hero could not be resolved: " + (actorHeroId ?? string.Empty));
            }

            return actor.Gold;
        }

        public void PayToVoid(string actorHeroId, int amount)
        {
            if (amount < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(amount), "Payment amount cannot be negative.");
            }

            if (amount == 0)
            {
                return;
            }

            Hero actor = _heroResolver(actorHeroId);
            if (actor == null)
            {
                throw new InvalidOperationException("Paying hero could not be resolved: " + (actorHeroId ?? string.Empty));
            }

            if (actor.Gold < amount)
            {
                throw new InvalidOperationException("Paying hero does not have enough gold.");
            }

            GiveGoldAction.ApplyBetweenCharacters(actor, null, amount, disableNotification: false);
        }
    }

    public sealed class BannerlordPlanClock : IPlanClock
    {
        public double GetCurrentCampaignHours()
        {
            return CampaignTime.Now.ToHours;
        }
    }
}

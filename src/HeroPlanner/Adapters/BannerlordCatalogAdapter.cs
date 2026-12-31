using System;
using System.Collections.Generic;
using HeroPlanner.Core.Models;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.CharacterDevelopment;
using TaleWorlds.CampaignSystem.ComponentInterfaces;
using TaleWorlds.CampaignSystem.Extensions;
using TaleWorlds.Core;

namespace HeroPlanner.Adapters
{
    public static class BannerlordCatalogAdapter
    {
        // Matches TaleWorlds.CampaignSystem.ViewModelCollection.CampaignUIHelper._attributeSortIndices
        private static readonly string[] AttributeSortOrder =
        {
            "Vigor",
            "Control",
            "Endurance",
            "Cunning",
            "Social",
            "Intelligence"
        };

        // Matches TaleWorlds.CampaignSystem.ViewModelCollection.CampaignUIHelper._skillSortIndices
        private static readonly string[] SkillSortOrder =
        {
            "OneHanded",
            "TwoHanded",
            "Polearm",
            "Bow",
            "Crossbow",
            "Throwing",
            "Riding",
            "Athletics",
            "Crafting",
            "Scouting",
            "Tactics",
            "Roguery",
            "Charm",
            "Leadership",
            "Trade",
            "Steward",
            "Medicine",
            "Engineering",
            "Mariner",
            "Boatswain",
            "Shipmaster"
        };

        public static GameCatalog BuildCatalog()
        {
            var rawAttributes = Attributes.All;
            var rawSkills = Skills.All;
            var rawPerks = PerkObject.All;

            var sortedAttributes = new List<CharacterAttribute>(rawAttributes?.Count ?? 0);
            if (rawAttributes != null)
            {
                for (int i = 0; i < rawAttributes.Count; i++)
                {
                    var attr = rawAttributes[i];
                    if (attr != null && !string.IsNullOrEmpty(attr.StringId))
                    {
                        sortedAttributes.Add(attr);
                    }
                }
            }

            sortedAttributes.Sort(CompareAttributes);

            var attributeDefinitions = new List<AttributeDefinition>(sortedAttributes.Count);
            for (int i = 0; i < sortedAttributes.Count; i++)
            {
                var attr = sortedAttributes[i];
                attributeDefinitions.Add(new AttributeDefinition(
                    attr.StringId,
                    attr.Name?.ToString() ?? attr.StringId,
                    attr.Abbreviation?.ToString() ?? attr.StringId,
                    displayOrder: i));
            }

            var sortedSkills = new List<SkillObject>(rawSkills?.Count ?? 0);
            if (rawSkills != null)
            {
                for (int i = 0; i < rawSkills.Count; i++)
                {
                    var skill = rawSkills[i];
                    if (skill != null && !string.IsNullOrEmpty(skill.StringId))
                    {
                        sortedSkills.Add(skill);
                    }
                }
            }

            sortedSkills.Sort(CompareSkills);

            var skillDefinitions = new List<SkillDefinition>(sortedSkills.Count);
            for (int i = 0; i < sortedSkills.Count; i++)
            {
                var skill = sortedSkills[i];
                var governingAttrs = skill.Attributes;
                string[] attrIds;
                if (governingAttrs != null && governingAttrs.Length > 0)
                {
                    var ids = new List<string>(governingAttrs.Length);
                    for (int a = 0; a < governingAttrs.Length; a++)
                    {
                        var attr = governingAttrs[a];
                        if (attr != null && !string.IsNullOrEmpty(attr.StringId))
                        {
                            ids.Add(attr.StringId);
                        }
                    }

                    attrIds = ids.ToArray();
                }
                else
                {
                    attrIds = Array.Empty<string>();
                }

                skillDefinitions.Add(new SkillDefinition(
                    skill.StringId,
                    skill.Name?.ToString() ?? skill.StringId,
                    attrIds,
                    displayOrder: i));
            }

            var bonusMap = BuildPermanentBonusMap();

            var perkDefinitions = new List<PerkDefinition>(rawPerks?.Count ?? 0);
            if (rawPerks != null)
            {
                for (int i = 0; i < rawPerks.Count; i++)
                {
                    var perk = rawPerks[i];
                    if (perk == null || perk.IsTrash || perk.Skill == null ||
                        string.IsNullOrEmpty(perk.StringId) ||
                        string.IsNullOrEmpty(perk.Skill.StringId))
                    {
                        continue;
                    }

                    string altId = null;
                    int rowSlot = 0;
                    if (perk.AlternativePerk != null && !string.IsNullOrEmpty(perk.AlternativePerk.StringId))
                    {
                        altId = perk.AlternativePerk.StringId;
                        // Matches SkillVM.CreateLists: StringId.CompareTo(AlternativePerk.StringId) < 0 ? FirstAlternative(0) : SecondAlternative(1)
                        rowSlot = perk.StringId.CompareTo(altId) < 0 ? 0 : 1;
                    }

                    bonusMap.TryGetValue(perk.StringId, out var permanentBonuses);

                    perkDefinitions.Add(new PerkDefinition(
                        perk.StringId,
                        perk.Skill.StringId,
                        perk.Name?.ToString() ?? perk.StringId,
                        perk.RequiredSkillValue,
                        altId,
                        rowSlot,
                        permanentBonuses,
                        perk.Description?.ToString() ?? string.Empty));
                }
            }

            var rules = BuildRules(attributeDefinitions.Count);
            return new GameCatalog(attributeDefinitions, skillDefinitions, perkDefinitions, rules);
        }

        public static DevelopmentRules BuildRules(int attributeCount = 0)
        {
            CharacterDevelopmentModel model = TaleWorlds.CampaignSystem.Campaign.Current?.Models?.CharacterDevelopmentModel;
            if (model == null)
            {
                throw new InvalidOperationException("Campaign CharacterDevelopmentModel is unavailable.");
            }

            int resolvedAttributeCount = attributeCount > 0
                ? attributeCount
                : (Attributes.All?.Count ?? 0);

            return new DevelopmentRules
            {
                MaxAttribute = model.MaxAttribute,
                MaxFocusPerSkill = model.MaxFocusPerSkill,
                AttributePointsAtStart = model.AttributePointsAtStart,
                FocusPointsAtStart = model.FocusPointsAtStart,
                FocusPointsPerLevel = model.FocusPointsPerLevel,
                LevelsPerAttributePoint = model.LevelsPerAttributePoint,
                AttributeCount = resolvedAttributeCount
            };
        }

        public static HeroSnapshot BuildHeroSnapshot(Hero hero, string heroIdOverride = null)
        {
            if (hero == null)
            {
                throw new ArgumentNullException(nameof(hero));
            }

            var developer = hero.HeroDeveloper;
            var allAttributes = Attributes.All;
            var allSkills = Skills.All;
            var allPerks = PerkObject.All;

            var attributes = new Dictionary<string, int>(allAttributes?.Count ?? 6, StringComparer.Ordinal);
            if (allAttributes != null)
            {
                for (int i = 0; i < allAttributes.Count; i++)
                {
                    var attr = allAttributes[i];
                    if (attr != null && !string.IsNullOrEmpty(attr.StringId))
                    {
                        attributes[attr.StringId] = hero.GetAttributeValue(attr);
                    }
                }
            }

            var focuses = new Dictionary<string, int>(allSkills?.Count ?? 18, StringComparer.Ordinal);
            var skillValues = new Dictionary<string, int>(allSkills?.Count ?? 18, StringComparer.Ordinal);
            var requiredFocusBySkill = new Dictionary<string, int>(allSkills?.Count ?? 18, StringComparer.Ordinal);
            if (allSkills != null)
            {
                for (int i = 0; i < allSkills.Count; i++)
                {
                    var skill = allSkills[i];
                    if (skill == null || string.IsNullOrEmpty(skill.StringId))
                    {
                        continue;
                    }

                    skillValues[skill.StringId] = hero.GetSkillValue(skill);
                    if (developer != null)
                    {
                        focuses[skill.StringId] = developer.GetFocus(skill);
                        int req = developer.GetRequiredFocusPointsToAddFocus(skill);
                        requiredFocusBySkill[skill.StringId] = req > 0 ? req : 1;
                    }
                    else
                    {
                        focuses[skill.StringId] = 0;
                        requiredFocusBySkill[skill.StringId] = 1;
                    }
                }
            }

            var ownedPerks = new List<string>();
            if (allPerks != null)
            {
                for (int i = 0; i < allPerks.Count; i++)
                {
                    var perk = allPerks[i];
                    if (perk != null && !string.IsNullOrEmpty(perk.StringId) && hero.GetPerkValue(perk))
                    {
                        ownedPerks.Add(perk.StringId);
                    }
                }
            }

            string heroId = !string.IsNullOrEmpty(heroIdOverride)
                ? heroIdOverride
                : (hero.StringId ?? string.Empty);

            return new HeroSnapshot(
                heroId,
                hero.Name?.ToString() ?? heroId,
                hero.Level,
                developer?.UnspentAttributePoints ?? 0,
                developer?.UnspentFocusPoints ?? 0,
                hero.Gold,
                attributes,
                focuses,
                skillValues,
                ownedPerks,
                skillId => requiredFocusBySkill.TryGetValue(skillId ?? string.Empty, out int req) ? req : 1);
        }

        public static CharacterAttribute FindAttribute(string attributeId)
        {
            if (string.IsNullOrEmpty(attributeId))
            {
                return null;
            }

            var all = Attributes.All;
            if (all == null)
            {
                return null;
            }

            for (int i = 0; i < all.Count; i++)
            {
                var attr = all[i];
                if (attr != null && string.Equals(attr.StringId, attributeId, StringComparison.Ordinal))
                {
                    return attr;
                }
            }

            return null;
        }

        public static SkillObject FindSkill(string skillId)
        {
            if (string.IsNullOrEmpty(skillId))
            {
                return null;
            }

            var all = Skills.All;
            if (all == null)
            {
                return null;
            }

            for (int i = 0; i < all.Count; i++)
            {
                var skill = all[i];
                if (skill != null && string.Equals(skill.StringId, skillId, StringComparison.Ordinal))
                {
                    return skill;
                }
            }

            return null;
        }

        public static PerkObject FindPerk(string perkId)
        {
            if (string.IsNullOrEmpty(perkId))
            {
                return null;
            }

            var all = PerkObject.All;
            if (all == null)
            {
                return null;
            }

            for (int i = 0; i < all.Count; i++)
            {
                var perk = all[i];
                if (perk != null && string.Equals(perk.StringId, perkId, StringComparison.Ordinal))
                {
                    return perk;
                }
            }

            return null;
        }

        private static Dictionary<string, IReadOnlyList<PerkBonusEffect>> BuildPermanentBonusMap()
        {
            // Exact 7 permanent bonus perks verified from Helpers.PerkHelper.ClearPermanentBonusesIfExists
            // and PerkActivationHandlerCampaignBehavior.OnPerkOpened.
            string vigorId = SafeGetId(() => DefaultCharacterAttributes.Vigor);
            string controlId = SafeGetId(() => DefaultCharacterAttributes.Control);
            string enduranceId = SafeGetId(() => DefaultCharacterAttributes.Endurance);
            string oneHandedId = SafeGetId(() => DefaultSkills.OneHanded);
            string twoHandedId = SafeGetId(() => DefaultSkills.TwoHanded);

            string vigorousSmithId = SafeGetId(() => DefaultPerks.Crafting.VigorousSmith);
            string athleticsStrongId = SafeGetId(() => DefaultPerks.Athletics.Strong);
            string strongSmithId = SafeGetId(() => DefaultPerks.Crafting.StrongSmith);
            string athleticsSteadyId = SafeGetId(() => DefaultPerks.Athletics.Steady);
            string enduringSmithId = SafeGetId(() => DefaultPerks.Crafting.EnduringSmith);
            string athleticsDurableId = SafeGetId(() => DefaultPerks.Athletics.Durable);
            string weaponMasterSmithId = SafeGetId(() => DefaultPerks.Crafting.WeaponMasterSmith);

            return GameCatalog.CreateStandardPermanentBonusMap(
                vigorAttributeId: vigorId,
                controlAttributeId: controlId,
                enduranceAttributeId: enduranceId,
                oneHandedSkillId: oneHandedId,
                twoHandedSkillId: twoHandedId,
                vigorousSmithPerkId: vigorousSmithId,
                athleticsStrongPerkId: athleticsStrongId,
                strongSmithPerkId: strongSmithId,
                athleticsSteadyPerkId: athleticsSteadyId,
                enduringSmithPerkId: enduringSmithId,
                athleticsDurablePerkId: athleticsDurableId,
                weaponMasterSmithPerkId: weaponMasterSmithId);
        }

        private static string SafeGetId(Func<TaleWorlds.ObjectSystem.MBObjectBase> getter)
        {
            try
            {
                return getter()?.StringId;
            }
            catch
            {
                return null;
            }
        }

        private static int CompareAttributes(CharacterAttribute x, CharacterAttribute y)
        {
            int xSort = GetSortWeight(x.StringId, AttributeSortOrder);
            int ySort = GetSortWeight(y.StringId, AttributeSortOrder);
            int cmp = ySort.CompareTo(xSort);
            return cmp != 0 ? cmp : string.Compare(x.StringId, y.StringId, StringComparison.CurrentCulture);
        }

        private static int CompareSkills(SkillObject x, SkillObject y)
        {
            int xSort = GetSortWeight(x.StringId, SkillSortOrder);
            int ySort = GetSortWeight(y.StringId, SkillSortOrder);
            int cmp = ySort.CompareTo(xSort);
            return cmp != 0 ? cmp : string.Compare(x.StringId, y.StringId, StringComparison.CurrentCulture);
        }

        private static int GetSortWeight(string stringId, string[] sortOrder)
        {
            if (string.IsNullOrEmpty(stringId))
            {
                return 0;
            }

            for (int i = 0; i < sortOrder.Length; i++)
            {
                if (string.Equals(stringId, sortOrder[i], StringComparison.InvariantCultureIgnoreCase))
                {
                    return sortOrder.Length - i;
                }
            }

            return 0;
        }
    }
}

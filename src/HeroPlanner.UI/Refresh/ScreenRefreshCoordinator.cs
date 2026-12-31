using System;
using System.Collections.Generic;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.CharacterDevelopment;
using TaleWorlds.CampaignSystem.Extensions;
using TaleWorlds.CampaignSystem.ViewModelCollection.CharacterDeveloper;
using TaleWorlds.Core;

namespace HeroPlanner.UI.Refresh
{
    internal readonly struct HeroDevSignature : IEquatable<HeroDevSignature>
    {
        public HeroDevSignature(
            int level,
            int unspentAttr,
            int unspentFocus,
            int attributesHash,
            int focusesHash,
            int skillsHash,
            int perksCount,
            int perksHash)
        {
            Level = level;
            UnspentAttr = unspentAttr;
            UnspentFocus = unspentFocus;
            AttributesHash = attributesHash;
            FocusesHash = focusesHash;
            SkillsHash = skillsHash;
            PerksCount = perksCount;
            PerksHash = perksHash;
        }

        public int Level { get; }

        public int UnspentAttr { get; }

        public int UnspentFocus { get; }

        public int AttributesHash { get; }

        public int FocusesHash { get; }

        public int SkillsHash { get; }

        public int PerksCount { get; }

        public int PerksHash { get; }

        public bool Equals(HeroDevSignature other)
        {
            return Level == other.Level &&
                   UnspentAttr == other.UnspentAttr &&
                   UnspentFocus == other.UnspentFocus &&
                   AttributesHash == other.AttributesHash &&
                   FocusesHash == other.FocusesHash &&
                   SkillsHash == other.SkillsHash &&
                   PerksCount == other.PerksCount &&
                   PerksHash == other.PerksHash;
        }

        public override bool Equals(object obj)
        {
            return obj is HeroDevSignature other && Equals(other);
        }

        public override int GetHashCode()
        {
            unchecked
            {
                int hash = Level;
                hash = (hash * 397) ^ UnspentAttr;
                hash = (hash * 397) ^ UnspentFocus;
                hash = (hash * 397) ^ AttributesHash;
                hash = (hash * 397) ^ FocusesHash;
                hash = (hash * 397) ^ SkillsHash;
                hash = (hash * 397) ^ PerksCount;
                hash = (hash * 397) ^ PerksHash;
                return hash;
            }
        }

        public static HeroDevSignature Capture(Hero hero)
        {
            if (hero == null)
            {
                return default;
            }

            HeroDeveloper dev = hero.HeroDeveloper;
            int level = hero.Level;
            int unspentAttr = dev?.UnspentAttributePoints ?? 0;
            int unspentFocus = dev?.UnspentFocusPoints ?? 0;

            int attrHash = 17;
            var allAttrs = Attributes.All;
            if (allAttrs != null)
            {
                for (int i = 0; i < allAttrs.Count; i++)
                {
                    CharacterAttribute attr = allAttrs[i];
                    if (attr != null)
                    {
                        unchecked
                        {
                            attrHash = (attrHash * 31) ^ hero.GetAttributeValue(attr);
                        }
                    }
                }
            }

            int focusHash = 17;
            int skillHash = 17;
            var allSkills = Skills.All;
            if (allSkills != null)
            {
                for (int i = 0; i < allSkills.Count; i++)
                {
                    SkillObject skill = allSkills[i];
                    if (skill != null)
                    {
                        unchecked
                        {
                            focusHash = (focusHash * 31) ^ (dev?.GetFocus(skill) ?? 0);
                            skillHash = (skillHash * 31) ^ hero.GetSkillValue(skill);
                        }
                    }
                }
            }

            int perkCount = 0;
            int perkHash = 17;
            var allPerks = PerkObject.All;
            if (allPerks != null)
            {
                for (int i = 0; i < allPerks.Count; i++)
                {
                    PerkObject perk = allPerks[i];
                    if (perk != null && !perk.IsTrash && hero.GetPerkValue(perk))
                    {
                        perkCount++;
                        unchecked
                        {
                            perkHash = (perkHash * 31) ^ StringComparer.Ordinal.GetHashCode(perk.StringId ?? string.Empty);
                        }
                    }
                }
            }

            return new HeroDevSignature(
                level,
                unspentAttr,
                unspentFocus,
                attrHash,
                focusHash,
                skillHash,
                perkCount,
                perkHash);
        }
    }

    /// <summary>
    /// Watches live Hero / HeroDeveloper state for every hero in CharacterDeveloperVM._heroList.
    /// Rebuilds only heroes whose underlying replicated state changed without disturbing unsaved manual edits
    /// or active perk selection popups.
    /// </summary>
    internal sealed class ScreenRefreshCoordinator
    {
        private readonly Dictionary<Hero, HeroDevSignature> _baselines = new Dictionary<Hero, HeroDevSignature>();
        private readonly HashSet<Hero> _staleManualHeroes = new HashSet<Hero>();

        public void InitializeFrom(CharacterDeveloperVM vm)
        {
            _baselines.Clear();
            _staleManualHeroes.Clear();

            var heroList = vm?._heroList;
            if (heroList == null)
            {
                return;
            }

            for (int i = 0; i < heroList.Count; i++)
            {
                Hero hero = heroList[i]?.Hero;
                if (hero != null)
                {
                    _baselines[hero] = HeroDevSignature.Capture(hero);
                }
            }
        }

        public void Clear()
        {
            _baselines.Clear();
            _staleManualHeroes.Clear();
        }

        public bool IsHeroStaleManual(Hero hero)
        {
            return hero != null && _staleManualHeroes.Contains(hero);
        }

        public bool HasAnyStaleManualHero(CharacterDeveloperVM vm)
        {
            var heroList = vm?._heroList;
            if (heroList == null || _staleManualHeroes.Count == 0)
            {
                return false;
            }

            for (int i = 0; i < heroList.Count; i++)
            {
                CharacterDeveloperHeroItemVM item = heroList[i];
                if (item?.Hero != null && _staleManualHeroes.Contains(item.Hero))
                {
                    if (item.IsThereAnyChanges())
                    {
                        return true;
                    }

                    _staleManualHeroes.Remove(item.Hero);
                }
            }

            return false;
        }

        /// <summary>
        /// Checks all heroes in CharacterDeveloperVM._heroList for replicated stat/perk/point changes.
        /// Returns true if any hero item VM was replaced.
        /// </summary>
        public bool CheckAndRefresh(CharacterDeveloperVM vm)
        {
            var heroList = vm?._heroList;
            if (heroList == null || heroList.Count == 0)
            {
                return false;
            }

            bool isPerkSelectionPopupOpen = vm.CurrentCharacter?.PerkSelection?.IsActive == true;
            bool anyReplaced = false;

            for (int i = 0; i < heroList.Count; i++)
            {
                CharacterDeveloperHeroItemVM item = heroList[i];
                Hero hero = item?.Hero;
                if (hero == null)
                {
                    continue;
                }

                HeroDevSignature liveSig = HeroDevSignature.Capture(hero);
                if (!_baselines.TryGetValue(hero, out HeroDevSignature baseline))
                {
                    _baselines[hero] = liveSig;
                    continue;
                }

                if (liveSig.Equals(baseline))
                {
                    // If user cleared their manual edits via Reset while stale, stale state is no longer active
                    if (_staleManualHeroes.Contains(hero) && !item.IsThereAnyChanges())
                    {
                        _staleManualHeroes.Remove(hero);
                    }

                    continue;
                }

                bool isCurrentHero = ReferenceEquals(vm.CurrentCharacter, item);

                // Never disrupt an open vanilla perk selection popup for the currently active hero
                if (isCurrentHero && isPerkSelectionPopupOpen)
                {
                    continue;
                }

                if (item.IsThereAnyChanges())
                {
                    // Never silently discard unsaved manual edits; mark stale and warn user!
                    _staleManualHeroes.Add(hero);
                    continue;
                }

                ReplaceHeroItem(vm, i, hero, isCurrentHero);
                _baselines[hero] = liveSig;
                _staleManualHeroes.Remove(hero);
                anyReplaced = true;
            }

            if (anyReplaced)
            {
                vm.RefreshCharacterSelector();
            }

            return anyReplaced;
        }

        /// <summary>
        /// Explicitly discards stale manual edits for the given hero and rebuilds their CharacterDeveloperHeroItemVM
        /// from current live game state (called when the user clicks "Refresh").
        /// </summary>
        public bool ForceRefreshHero(CharacterDeveloperVM vm, Hero hero)
        {
            var heroList = vm?._heroList;
            if (heroList == null || hero == null)
            {
                return false;
            }

            for (int i = 0; i < heroList.Count; i++)
            {
                CharacterDeveloperHeroItemVM item = heroList[i];
                if (item != null && ReferenceEquals(item.Hero, hero))
                {
                    bool isCurrentHero = ReferenceEquals(vm.CurrentCharacter, item);
                    ReplaceHeroItem(vm, i, hero, isCurrentHero);
                    _baselines[hero] = HeroDevSignature.Capture(hero);
                    _staleManualHeroes.Remove(hero);
                    vm.RefreshCharacterSelector();
                    return true;
                }
            }

            _staleManualHeroes.Remove(hero);
            return false;
        }

        /// <summary>
        /// Marks the baseline snapshot up to date right after vanilla ApplyChanges completes cleanly.
        /// </summary>
        public void CaptureBaseline(Hero hero)
        {
            if (hero != null)
            {
                _baselines[hero] = HeroDevSignature.Capture(hero);
                _staleManualHeroes.Remove(hero);
            }
        }

        private static void ReplaceHeroItem(
            CharacterDeveloperVM vm,
            int index,
            Hero hero,
            bool isCurrentHero)
        {
            CharacterDeveloperHeroItemVM oldItem = vm._heroList[index];
            SkillObject savedSkill = isCurrentHero ? oldItem?.CurrentSkill?.Skill : null;

            var replacement = new CharacterDeveloperHeroItemVM(hero, vm.OnPerkSelection);
            vm._heroList[index] = replacement;

            if (isCurrentHero)
            {
                vm.SetCurrentHero(replacement);

                if (savedSkill != null)
                {
                    SkillVM matchingSkill = null;
                    for (int s = 0; s < replacement.Skills.Count; s++)
                    {
                        SkillVM candidate = replacement.Skills[s];
                        if (candidate != null && candidate.Skill == savedSkill)
                        {
                            matchingSkill = candidate;
                            break;
                        }
                    }

                    if (matchingSkill != null)
                    {
                        replacement.SetCurrentSkill(matchingSkill);
                    }
                }

                int unopenedCount = replacement.GetNumberOfUnselectedPerks();
                vm.UnopenedPerksNumForCurrentCharacter = unopenedCount;
                vm.HasUnopenedPerksForCurrentCharacter = unopenedCount > 0;
            }

            try
            {
                oldItem?.OnFinalize();
            }
            catch
            {
                // Ignore finalize errors on replaced vanilla VM.
            }
        }
    }
}

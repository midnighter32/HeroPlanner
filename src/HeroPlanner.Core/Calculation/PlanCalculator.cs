using System;
using System.Collections.Generic;
using HeroPlanner.Core.Models;

namespace HeroPlanner.Core.Calculation
{
    public sealed class PlanBudgetSummary
    {
        public PlanBudgetSummary(int attributeStepCount, int focusStepCount, int requiredLevel)
        {
            AttributeStepCount = attributeStepCount;
            FocusStepCount = focusStepCount;
            RequiredLevel = requiredLevel;
        }

        public int AttributeStepCount { get; }

        public int FocusStepCount { get; }

        public int RequiredLevel { get; }
    }

    public sealed class HeroPlanBudgetSummary
    {
        public HeroPlanBudgetSummary(
            int remainingAttributePoints,
            int remainingFocusPoints,
            int totalAttributeStepCount,
            int totalFocusStepCount,
            int requiredLevel)
        {
            RemainingAttributePoints = remainingAttributePoints;
            RemainingFocusPoints = remainingFocusPoints;
            TotalAttributeStepCount = totalAttributeStepCount;
            TotalFocusStepCount = totalFocusStepCount;
            RequiredLevel = requiredLevel;
        }

        public int RemainingAttributePoints { get; }

        public int RemainingFocusPoints { get; }

        public int TotalAttributeStepCount { get; }

        public int TotalFocusStepCount { get; }

        public int RequiredLevel { get; }
    }

    public readonly struct HeroPlanPartition
    {
        public HeroPlanPartition(
            int baselineAttributeCount,
            int pendingAttributeCount,
            int baselineFocusCount,
            int pendingFocusCount)
        {
            BaselineAttributeCount = baselineAttributeCount;
            PendingAttributeCount = pendingAttributeCount;
            BaselineFocusCount = baselineFocusCount;
            PendingFocusCount = pendingFocusCount;
        }

        public int BaselineAttributeCount { get; }

        public int PendingAttributeCount { get; }

        public int BaselineFocusCount { get; }

        public int PendingFocusCount { get; }
    }

    public static class PlanCalculator
    {
        /// <summary>
        /// Computes the minimum integer level L >= 1 required for a hypothetical level-1 hero
        /// to accumulate enough attribute and focus points to satisfy all steps in the plan.
        /// Counters represent only steps above base 1 (attributes) and 0 (focus).
        /// </summary>
        public static int GetRequiredLevel(DevelopmentPlan plan, DevelopmentRules rules)
        {
            if (plan == null)
            {
                throw new ArgumentNullException(nameof(plan));
            }

            if (rules == null)
            {
                throw new ArgumentNullException(nameof(rules));
            }

            int focusSteps = plan.FocusSteps.Count;
            int attributeSteps = plan.AttributeSteps.Count;

            int focusLevel = CalculateFocusLevel(focusSteps, rules);
            int attributeLevel = CalculateAttributeLevel(attributeSteps, rules);

            return Math.Max(1, Math.Max(focusLevel, attributeLevel));
        }

        public static PlanBudgetSummary GetBudgetSummary(DevelopmentPlan plan, DevelopmentRules rules)
        {
            if (plan == null)
            {
                throw new ArgumentNullException(nameof(plan));
            }

            if (rules == null)
            {
                throw new ArgumentNullException(nameof(rules));
            }

            return new PlanBudgetSummary(
                plan.AttributeSteps.Count,
                plan.FocusSteps.Count,
                GetRequiredLevel(plan, rules));
        }

        /// <summary>
        /// Computes the minimum integer level >= hero.Level required for THIS specific hero
        /// to earn enough attribute and focus points (accounting for current level, current stats,
        /// and currently unspent points) to fulfill all remaining steps in the plan.
        /// Matches Bannerlord's HeroDeveloper.OnGainLevel rule: +FocusPointsPerLevel every level
        /// and +1 attribute point on every level divisible by LevelsPerAttributePoint.
        /// </summary>
        public static int GetRequiredLevelForHero(
            DevelopmentPlan plan,
            HeroSnapshot hero,
            DevelopmentRules rules)
        {
            return GetHeroBudgetSummary(plan, hero, rules).RequiredLevel;
        }

        public static HeroPlanBudgetSummary GetHeroBudgetSummary(
            DevelopmentPlan plan,
            HeroSnapshot hero,
            DevelopmentRules rules)
        {
            if (plan == null)
            {
                throw new ArgumentNullException(nameof(plan));
            }

            if (hero == null)
            {
                throw new ArgumentNullException(nameof(hero));
            }

            if (rules == null)
            {
                throw new ArgumentNullException(nameof(rules));
            }

            int maxAttr = rules.MaxAttribute;
            int remainingAttrs = 0;
            foreach (var kvp in plan.GetAllAttributeTargets())
            {
                int target = maxAttr > 0 ? Math.Min(kvp.Value, maxAttr) : kvp.Value;
                int actual = hero.GetAttribute(kvp.Key);
                if (target > actual)
                {
                    remainingAttrs += target - actual;
                }
            }

            int maxFocus = rules.MaxFocusPerSkill;
            int remainingFocus = 0;
            foreach (var kvp in plan.GetAllFocusTargets())
            {
                int target = maxFocus > 0 ? Math.Min(kvp.Value, maxFocus) : kvp.Value;
                int actual = hero.GetFocus(kvp.Key);
                if (target > actual)
                {
                    remainingFocus += target - actual;
                }
            }

            int currentLevel = Math.Max(1, hero.Level);
            int attrDeficit = Math.Max(0, remainingAttrs - Math.Max(0, hero.UnspentAttributePoints));
            int focusDeficit = Math.Max(0, remainingFocus - Math.Max(0, hero.UnspentFocusPoints));

            int attrLevel = CalculateHeroAttributeLevel(currentLevel, attrDeficit, rules);
            int focusLevel = CalculateHeroFocusLevel(currentLevel, focusDeficit, rules);
            int requiredLevel = Math.Max(currentLevel, Math.Max(attrLevel, focusLevel));

            return new HeroPlanBudgetSummary(
                remainingAttrs,
                remainingFocus,
                plan.AttributeSteps.Count,
                plan.FocusSteps.Count,
                requiredLevel);
        }

        /// <summary>
        /// Ensures plan attribute/focus targets are at least the hero's current values (clamped to game caps)
        /// and stably partitions both queues into [already-satisfied baseline steps][future pending steps]
        /// without altering execution order or removing unknown IDs.
        /// </summary>
        public static HeroPlanPartition EnsureHeroFloorAndPartition(
            DevelopmentPlan plan,
            HeroSnapshot hero,
            GameCatalog catalog)
        {
            if (plan == null)
            {
                throw new ArgumentNullException(nameof(plan));
            }

            if (hero == null)
            {
                throw new ArgumentNullException(nameof(hero));
            }

            if (catalog == null)
            {
                throw new ArgumentNullException(nameof(catalog));
            }

            int maxAttr = catalog.Rules.MaxAttribute;
            var baselineAttrs = new List<string>(plan.AttributeSteps.Count + catalog.Attributes.Count);
            var pendingAttrs = new List<string>();
            var attrSeen = new Dictionary<string, int>(StringComparer.Ordinal);

            for (int i = 0; i < plan.AttributeSteps.Count; i++)
            {
                string attrId = plan.AttributeSteps[i];
                if (string.IsNullOrEmpty(attrId) || !catalog.ContainsAttribute(attrId))
                {
                    pendingAttrs.Add(attrId);
                    continue;
                }

                attrSeen.TryGetValue(attrId, out int count);
                count++;
                attrSeen[attrId] = count;

                int actual = hero.GetAttribute(attrId);
                int floorTarget = Math.Max(1, maxAttr > 0 ? Math.Min(actual, maxAttr) : actual);
                int floorSteps = floorTarget - 1;

                if (count <= floorSteps)
                {
                    baselineAttrs.Add(attrId);
                }
                else if (maxAttr <= 0 || (1 + count) <= maxAttr)
                {
                    pendingAttrs.Add(attrId);
                }
            }

            for (int i = 0; i < catalog.Attributes.Count; i++)
            {
                string attrId = catalog.Attributes[i].Id;
                int actual = hero.GetAttribute(attrId);
                int floorTarget = Math.Max(1, maxAttr > 0 ? Math.Min(actual, maxAttr) : actual);
                int floorSteps = floorTarget - 1;
                attrSeen.TryGetValue(attrId, out int existing);
                for (int s = existing; s < floorSteps; s++)
                {
                    baselineAttrs.Add(attrId);
                }
            }

            plan.AttributeSteps.Clear();
            plan.AttributeSteps.AddRange(baselineAttrs);
            plan.AttributeSteps.AddRange(pendingAttrs);

            int maxFocus = catalog.Rules.MaxFocusPerSkill;
            var baselineFocuses = new List<string>(plan.FocusSteps.Count + catalog.Skills.Count);
            var pendingFocuses = new List<string>();
            var focusSeen = new Dictionary<string, int>(StringComparer.Ordinal);

            for (int i = 0; i < plan.FocusSteps.Count; i++)
            {
                string skillId = plan.FocusSteps[i];
                if (string.IsNullOrEmpty(skillId) || !catalog.ContainsSkill(skillId))
                {
                    pendingFocuses.Add(skillId);
                    continue;
                }

                focusSeen.TryGetValue(skillId, out int count);
                count++;
                focusSeen[skillId] = count;

                int actual = hero.GetFocus(skillId);
                int floorTarget = Math.Max(0, maxFocus > 0 ? Math.Min(actual, maxFocus) : actual);

                if (count <= floorTarget)
                {
                    baselineFocuses.Add(skillId);
                }
                else if (maxFocus <= 0 || count <= maxFocus)
                {
                    pendingFocuses.Add(skillId);
                }
            }

            for (int i = 0; i < catalog.Skills.Count; i++)
            {
                string skillId = catalog.Skills[i].Id;
                int actual = hero.GetFocus(skillId);
                int floorTarget = Math.Max(0, maxFocus > 0 ? Math.Min(actual, maxFocus) : actual);
                focusSeen.TryGetValue(skillId, out int existing);
                for (int s = existing; s < floorTarget; s++)
                {
                    baselineFocuses.Add(skillId);
                }
            }

            plan.FocusSteps.Clear();
            plan.FocusSteps.AddRange(baselineFocuses);
            plan.FocusSteps.AddRange(pendingFocuses);

            return new HeroPlanPartition(
                baselineAttrs.Count,
                pendingAttrs.Count,
                baselineFocuses.Count,
                pendingFocuses.Count);
        }

        /// <summary>
        /// Implements "Build from hero" ("Взять за основу героя"):
        /// snapshots actual attributes (max(0, attr - 1) steps), actual focuses (focus steps),
        /// and owned perks in catalog display order without fabricating historical spend chronology.
        /// </summary>
        public static DevelopmentPlan BuildPlanFromHero(HeroSnapshot hero, GameCatalog catalog)
        {
            if (hero == null)
            {
                throw new ArgumentNullException(nameof(hero));
            }

            if (catalog == null)
            {
                throw new ArgumentNullException(nameof(catalog));
            }

            var plan = new DevelopmentPlan
            {
                FocusMode = SpendMode.Ordered,
                AttributeMode = SpendMode.Ordered
            };

            int maxAttr = catalog.Rules.MaxAttribute;
            for (int i = 0; i < catalog.Attributes.Count; i++)
            {
                var attr = catalog.Attributes[i];
                int actual = hero.GetAttribute(attr.Id);
                int clamped = maxAttr > 0 ? Math.Min(actual, maxAttr) : actual;
                int steps = Math.Max(0, clamped - 1);
                for (int s = 0; s < steps; s++)
                {
                    plan.AttributeSteps.Add(attr.Id);
                }
            }

            int maxFocus = catalog.Rules.MaxFocusPerSkill;
            for (int i = 0; i < catalog.Skills.Count; i++)
            {
                var skill = catalog.Skills[i];
                int actual = hero.GetFocus(skill.Id);
                int steps = maxFocus > 0 ? Math.Min(actual, maxFocus) : actual;
                steps = Math.Max(0, steps);
                for (int s = 0; s < steps; s++)
                {
                    plan.FocusSteps.Add(skill.Id);
                }
            }

            var addedPerks = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < catalog.Perks.Count; i++)
            {
                var perk = catalog.Perks[i];
                if (!hero.HasPerk(perk.Id))
                {
                    continue;
                }

                if (perk.HasAlternative && addedPerks.Contains(perk.AlternativePerkId))
                {
                    continue;
                }

                if (addedPerks.Add(perk.Id))
                {
                    plan.PerkIds.Add(perk.Id);
                }
            }

            return plan;
        }

        private static int CalculateFocusLevel(int focusSteps, DevelopmentRules rules)
        {
            if (focusSteps <= rules.FocusPointsAtStart)
            {
                return 1;
            }

            if (rules.FocusPointsPerLevel <= 0)
            {
                return int.MaxValue;
            }

            long extraFocus = (long)focusSteps - rules.FocusPointsAtStart;
            long levelsNeeded = (extraFocus + rules.FocusPointsPerLevel - 1) / rules.FocusPointsPerLevel;
            long totalLevel = 1 + levelsNeeded;
            return totalLevel >= int.MaxValue ? int.MaxValue : (int)totalLevel;
        }

        private static int CalculateAttributeLevel(int attributeSteps, DevelopmentRules rules)
        {
            int attributeCount = Math.Max(0, rules.AttributeCount);
            long neededFromLevels = (long)attributeCount + attributeSteps - rules.AttributePointsAtStart;
            if (neededFromLevels <= 0)
            {
                return 1;
            }

            if (rules.LevelsPerAttributePoint <= 0)
            {
                return int.MaxValue;
            }

            long totalLevel = neededFromLevels * rules.LevelsPerAttributePoint;
            return totalLevel >= int.MaxValue ? int.MaxValue : (int)totalLevel;
        }

        private static int CalculateHeroFocusLevel(int currentLevel, int focusDeficit, DevelopmentRules rules)
        {
            if (focusDeficit <= 0)
            {
                return currentLevel;
            }

            if (rules.FocusPointsPerLevel <= 0)
            {
                return int.MaxValue;
            }

            long levelsNeeded = ((long)focusDeficit + rules.FocusPointsPerLevel - 1) / rules.FocusPointsPerLevel;
            long totalLevel = (long)currentLevel + levelsNeeded;
            return totalLevel >= int.MaxValue ? int.MaxValue : (int)totalLevel;
        }

        private static int CalculateHeroAttributeLevel(int currentLevel, int attrDeficit, DevelopmentRules rules)
        {
            if (attrDeficit <= 0)
            {
                return currentLevel;
            }

            if (rules.LevelsPerAttributePoint <= 0)
            {
                return int.MaxValue;
            }

            long alreadyPassedGrants = currentLevel / rules.LevelsPerAttributePoint;
            long totalLevel = (alreadyPassedGrants + attrDeficit) * rules.LevelsPerAttributePoint;
            return totalLevel >= int.MaxValue ? int.MaxValue : (int)totalLevel;
        }
    }
}

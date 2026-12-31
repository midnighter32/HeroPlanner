using System;
using System.Collections.Generic;
using HeroPlanner.Core.Models;

namespace HeroPlanner.Core.Calculation
{
    public sealed class SpendDecision
    {
        public SpendDecision(
            string targetId,
            int targetLevel,
            int beforeValue,
            HistoryReasonCode reasonCode,
            double metric)
        {
            TargetId = targetId ?? string.Empty;
            TargetLevel = targetLevel;
            BeforeValue = beforeValue;
            ReasonCode = reasonCode;
            Metric = metric;
        }

        public string TargetId { get; }

        public int TargetLevel { get; }

        public int BeforeValue { get; }

        public HistoryReasonCode ReasonCode { get; }

        /// <summary>
        /// 0 for Ordered/PlannedPerk, learning factor for SmartLowestFactor, total gain for SmartHighestGain.
        /// </summary>
        public double Metric { get; }
    }

    public static class ProgressionPlanner
    {
        private const double GainEpsilon = 1e-6;
        private const float FactorEpsilon = 1e-6f;

        /// <summary>
        /// Selects the next explicitly planned perk ready to be unlocked, ordered by ascending RequiredSkillValue
        /// (then skill display order, row slot, and ID). Never selects unplanned perks, even single-slot ones.
        /// </summary>
        public static SpendDecision NextPerk(HeroSnapshot hero, DevelopmentPlan plan, GameCatalog catalog)
        {
            if (hero == null || plan == null || catalog == null || plan.PerkIds.Count == 0)
            {
                return null;
            }

            var candidates = new List<PerkDefinition>(plan.PerkIds.Count);
            var seen = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < plan.PerkIds.Count; i++)
            {
                string perkId = plan.PerkIds[i];
                if (string.IsNullOrEmpty(perkId) || !seen.Add(perkId))
                {
                    continue;
                }

                var perk = catalog.GetPerk(perkId);
                if (perk != null)
                {
                    candidates.Add(perk);
                }
            }

            if (candidates.Count == 0)
            {
                return null;
            }

            candidates.Sort((a, b) =>
            {
                int cmp = a.RequiredSkillValue.CompareTo(b.RequiredSkillValue);
                if (cmp != 0)
                {
                    return cmp;
                }

                int skillOrderA = catalog.GetSkill(a.SkillId)?.DisplayOrder ?? int.MaxValue;
                int skillOrderB = catalog.GetSkill(b.SkillId)?.DisplayOrder ?? int.MaxValue;
                cmp = skillOrderA.CompareTo(skillOrderB);
                if (cmp != 0)
                {
                    return cmp;
                }

                cmp = a.RowSlot.CompareTo(b.RowSlot);
                if (cmp != 0)
                {
                    return cmp;
                }

                return StringComparer.Ordinal.Compare(a.Id, b.Id);
            });

            for (int i = 0; i < candidates.Count; i++)
            {
                var perk = candidates[i];
                if (hero.HasPerk(perk.Id))
                {
                    continue;
                }

                if (perk.HasAlternative && hero.HasPerk(perk.AlternativePerkId))
                {
                    continue;
                }

                if (hero.GetSkillValue(perk.SkillId) >= perk.RequiredSkillValue)
                {
                    return new SpendDecision(
                        perk.Id,
                        perk.RequiredSkillLevel,
                        beforeValue: 0,
                        HistoryReasonCode.PlannedPerk,
                        metric: 0.0);
                }
            }

            return null;
        }

        /// <summary>
        /// Selects one attribute to raise by +1, or null if no attribute points are available
        /// or all planned attribute targets are already met.
        /// </summary>
        public static SpendDecision NextAttribute(
            HeroSnapshot hero,
            DevelopmentPlan plan,
            GameCatalog catalog,
            ILearningRateEvaluator evaluator)
        {
            if (hero == null || plan == null || catalog == null || evaluator == null)
            {
                return null;
            }

            if (hero.UnspentAttributePoints <= 0 || plan.AttributeSteps.Count == 0)
            {
                return null;
            }

            int maxAttr = catalog.Rules.MaxAttribute;
            var occurrenceCounts = new Dictionary<string, int>(StringComparer.Ordinal);
            var unmetCandidatesInOrder = new List<UnmetStepCandidate>();
            var seenUnmet = new HashSet<string>(StringComparer.Ordinal);

            for (int i = 0; i < plan.AttributeSteps.Count; i++)
            {
                string attrId = plan.AttributeSteps[i];
                if (string.IsNullOrEmpty(attrId) || !catalog.ContainsAttribute(attrId))
                {
                    continue;
                }

                occurrenceCounts.TryGetValue(attrId, out int count);
                count++;
                occurrenceCounts[attrId] = count;

                int localTarget = 1 + count;
                if (maxAttr > 0 && localTarget > maxAttr)
                {
                    localTarget = maxAttr;
                }

                int actual = hero.GetAttribute(attrId);
                bool canRaise = maxAttr <= 0 || actual < maxAttr;
                if (!canRaise || localTarget <= actual)
                {
                    continue;
                }

                if (plan.AttributeMode == SpendMode.Ordered)
                {
                    return new SpendDecision(
                        attrId,
                        localTarget,
                        actual,
                        HistoryReasonCode.Ordered,
                        metric: 0.0);
                }

                if (seenUnmet.Add(attrId))
                {
                    unmetCandidatesInOrder.Add(new UnmetStepCandidate(attrId, i, actual));
                }
            }

            if (unmetCandidatesInOrder.Count == 0)
            {
                return null;
            }

            // Smart mode: maximize total learning-rate gain across all relevant planned skills (counted once each).
            var relevantSkills = CollectRelevantSkills(plan, catalog);
            var baseAttrs = new Dictionary<string, int>(catalog.Attributes.Count, StringComparer.Ordinal);
            for (int i = 0; i < catalog.Attributes.Count; i++)
            {
                string attrId = catalog.Attributes[i].Id;
                baseAttrs[attrId] = hero.GetAttribute(attrId);
            }

            var baseRates = new Dictionary<string, float>(relevantSkills.Count, StringComparer.Ordinal);
            for (int i = 0; i < relevantSkills.Count; i++)
            {
                string skillId = relevantSkills[i];
                baseRates[skillId] = evaluator.CalculateLearningRate(
                    baseAttrs,
                    hero.GetFocus(skillId),
                    hero.GetSkillValue(skillId),
                    skillId);
            }

            var hypotheticalAttrs = new Dictionary<string, int>(baseAttrs, StringComparer.Ordinal);

            string bestAttrId = unmetCandidatesInOrder[0].Id;
            int bestBefore = unmetCandidatesInOrder[0].Actual;
            double bestGain = double.NegativeInfinity;

            for (int c = 0; c < unmetCandidatesInOrder.Count; c++)
            {
                var candidate = unmetCandidatesInOrder[c];
                int originalValue = baseAttrs[candidate.Id];
                hypotheticalAttrs[candidate.Id] = originalValue + 1;

                double totalGain = 0.0;
                for (int s = 0; s < relevantSkills.Count; s++)
                {
                    string skillId = relevantSkills[s];
                    float hypRate = evaluator.CalculateLearningRate(
                        hypotheticalAttrs,
                        hero.GetFocus(skillId),
                        hero.GetSkillValue(skillId),
                        skillId);
                    totalGain += (double)hypRate - (double)baseRates[skillId];
                }

                hypotheticalAttrs[candidate.Id] = originalValue;

                if (c == 0 || totalGain > bestGain + GainEpsilon)
                {
                    bestAttrId = candidate.Id;
                    bestBefore = candidate.Actual;
                    bestGain = totalGain;
                }
            }

            int overallTarget = plan.GetAttributeTarget(bestAttrId);
            if (maxAttr > 0 && overallTarget > maxAttr)
            {
                overallTarget = maxAttr;
            }

            return new SpendDecision(
                bestAttrId,
                overallTarget,
                bestBefore,
                HistoryReasonCode.SmartHighestGain,
                bestGain);
        }

        /// <summary>
        /// Selects one skill to raise focus by +1, or null if no focus points are available,
        /// the next strict-ordered step cannot be afforded, or all planned focus targets are already met.
        /// Never spends above target, even if learning factor is 0.
        /// </summary>
        public static SpendDecision NextFocus(
            HeroSnapshot hero,
            DevelopmentPlan plan,
            GameCatalog catalog,
            Func<string, float> focusFactorProvider)
        {
            if (hero == null || plan == null || catalog == null || focusFactorProvider == null)
            {
                return null;
            }

            if (hero.UnspentFocusPoints <= 0 || plan.FocusSteps.Count == 0)
            {
                return null;
            }

            int maxFocus = catalog.Rules.MaxFocusPerSkill;
            var occurrenceCounts = new Dictionary<string, int>(StringComparer.Ordinal);
            var unmetCandidatesInOrder = new List<UnmetStepCandidate>();
            var seenUnmet = new HashSet<string>(StringComparer.Ordinal);

            for (int i = 0; i < plan.FocusSteps.Count; i++)
            {
                string skillId = plan.FocusSteps[i];
                if (string.IsNullOrEmpty(skillId) || !catalog.ContainsSkill(skillId))
                {
                    continue;
                }

                occurrenceCounts.TryGetValue(skillId, out int count);
                count++;
                occurrenceCounts[skillId] = count;

                int localTarget = maxFocus > 0 ? Math.Min(count, maxFocus) : count;
                int actual = hero.GetFocus(skillId);
                bool canRaise = maxFocus <= 0 || actual < maxFocus;
                if (!canRaise || localTarget <= actual)
                {
                    continue;
                }

                int requiredPoints = hero.GetRequiredFocusPoints(skillId);
                if (plan.FocusMode == SpendMode.Ordered)
                {
                    // Strict order: never bypass the first unmet step if points are insufficient.
                    if (hero.UnspentFocusPoints < requiredPoints)
                    {
                        return null;
                    }

                    return new SpendDecision(
                        skillId,
                        localTarget,
                        actual,
                        HistoryReasonCode.Ordered,
                        metric: 0.0);
                }

                if (hero.UnspentFocusPoints < requiredPoints)
                {
                    continue;
                }

                if (seenUnmet.Add(skillId))
                {
                    unmetCandidatesInOrder.Add(new UnmetStepCandidate(skillId, i, actual));
                }
            }

            if (unmetCandidatesInOrder.Count == 0)
            {
                return null;
            }

            // Smart mode: pick the candidate with the lowest active learning factor.
            // Ties break by earliest first unmet step in FocusSteps.
            string bestSkillId = unmetCandidatesInOrder[0].Id;
            int bestBefore = unmetCandidatesInOrder[0].Actual;
            float bestFactor = float.PositiveInfinity;

            for (int c = 0; c < unmetCandidatesInOrder.Count; c++)
            {
                var candidate = unmetCandidatesInOrder[c];
                float factor = focusFactorProvider(candidate.Id);
                if (c == 0 || factor < bestFactor - FactorEpsilon)
                {
                    bestSkillId = candidate.Id;
                    bestBefore = candidate.Actual;
                    bestFactor = factor;
                }
            }

            int overallTarget = plan.GetFocusTarget(bestSkillId);
            if (maxFocus > 0 && overallTarget > maxFocus)
            {
                overallTarget = maxFocus;
            }

            return new SpendDecision(
                bestSkillId,
                overallTarget,
                bestBefore,
                HistoryReasonCode.SmartLowestFactor,
                bestFactor);
        }

        private static List<string> CollectRelevantSkills(DevelopmentPlan plan, GameCatalog catalog)
        {
            var seen = new HashSet<string>(StringComparer.Ordinal);
            var skills = new List<string>();

            for (int i = 0; i < plan.FocusSteps.Count; i++)
            {
                string skillId = plan.FocusSteps[i];
                if (!string.IsNullOrEmpty(skillId) && catalog.ContainsSkill(skillId) && seen.Add(skillId))
                {
                    skills.Add(skillId);
                }
            }

            for (int i = 0; i < plan.PerkIds.Count; i++)
            {
                var perk = catalog.GetPerk(plan.PerkIds[i]);
                if (perk != null && catalog.ContainsSkill(perk.SkillId) && seen.Add(perk.SkillId))
                {
                    skills.Add(perk.SkillId);
                }
            }

            return skills;
        }

        private readonly struct UnmetStepCandidate
        {
            public UnmetStepCandidate(string id, int firstStepIndex, int actual)
            {
                Id = id;
                FirstStepIndex = firstStepIndex;
                Actual = actual;
            }

            public string Id { get; }

            public int FirstStepIndex { get; }

            public int Actual { get; }
        }
    }
}

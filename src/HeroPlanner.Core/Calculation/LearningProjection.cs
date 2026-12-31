using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Text;
using HeroPlanner.Core.Models;

namespace HeroPlanner.Core.Calculation
{
    public interface ILearningRateEvaluator
    {
        float CalculateLearningRate(
            IReadOnlyDictionary<string, int> attributeValues,
            int focusValue,
            int skillLevel,
            string skillId);

        float CalculateLearningLimit(
            IReadOnlyDictionary<string, int> attributeValues,
            int focusValue,
            string skillId);
    }

    /// <summary>
    /// Pure C# implementation matching Bannerlord's DefaultCharacterDevelopmentModel
    /// (verified against installed TaleWorlds.CampaignSystem.dll IL).
    /// </summary>
    public sealed class DefaultLearningRateEvaluator : ILearningRateEvaluator
    {
        private readonly GameCatalog _catalog;

        public DefaultLearningRateEvaluator(GameCatalog catalog)
        {
            _catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
        }

        public float CalculateLearningLimit(
            IReadOnlyDictionary<string, int> attributeValues,
            int focusValue,
            string skillId)
        {
            var skill = _catalog.GetSkill(skillId);
            if (skill == null || skill.AttributeIds.Count == 0)
            {
                return 0f;
            }

            float avgAttr = ComputeAverageAttribute(attributeValues, skill);
            float limit = Math.Max(0f, (avgAttr - 1f) * 10f) + focusValue * 30f;
            return Math.Max(0f, limit);
        }

        public float CalculateLearningRate(
            IReadOnlyDictionary<string, int> attributeValues,
            int focusValue,
            int skillLevel,
            string skillId)
        {
            var skill = _catalog.GetSkill(skillId);
            if (skill == null || skill.AttributeIds.Count == 0)
            {
                return 0f;
            }

            float avgAttr = ComputeAverageAttribute(attributeValues, skill);
            float factorSum = 0.4f * avgAttr + focusValue * 1f;

            float rawLimit = CalculateLearningLimit(attributeValues, focusValue, skillId);
            int limit = (int)Math.Round(rawLimit);

            if (skillLevel > limit)
            {
                int over = skillLevel - limit;
                factorSum += -1f - 0.1f * over;
            }

            const float baseValue = 1.25f;
            float result = baseValue + baseValue * factorSum;
            return Math.Max(0f, result);
        }

        private static float ComputeAverageAttribute(
            IReadOnlyDictionary<string, int> attributeValues,
            SkillDefinition skill)
        {
            float sum = 0f;
            int count = skill.AttributeIds.Count;
            for (int i = 0; i < count; i++)
            {
                string attrId = skill.AttributeIds[i];
                if (attributeValues != null && attributeValues.TryGetValue(attrId, out int val))
                {
                    sum += val;
                }
            }

            return sum / count;
        }
    }

    public sealed class ProjectedStats
    {
        public ProjectedStats(
            IReadOnlyDictionary<string, int> attributes,
            IReadOnlyDictionary<string, int> focuses,
            IReadOnlyDictionary<string, int> startingSkillLevels)
        {
            Attributes = attributes ?? new Dictionary<string, int>(StringComparer.Ordinal);
            Focuses = focuses ?? new Dictionary<string, int>(StringComparer.Ordinal);
            StartingSkillLevels = startingSkillLevels ?? new Dictionary<string, int>(StringComparer.Ordinal);
        }

        public IReadOnlyDictionary<string, int> Attributes { get; }

        public IReadOnlyDictionary<string, int> Focuses { get; }

        public IReadOnlyDictionary<string, int> StartingSkillLevels { get; }

        public int GetAttribute(string attributeId)
        {
            return !string.IsNullOrEmpty(attributeId) && Attributes.TryGetValue(attributeId, out int value) ? value : 1;
        }

        public int GetFocus(string skillId)
        {
            return !string.IsNullOrEmpty(skillId) && Focuses.TryGetValue(skillId, out int value) ? value : 0;
        }

        public int GetStartingSkillLevel(string skillId)
        {
            return !string.IsNullOrEmpty(skillId) && StartingSkillLevels.TryGetValue(skillId, out int value) ? value : 0;
        }
    }

    /// <summary>
    /// Projects skill learning ceilings and perk reachability without mutating any hero,
    /// caching computed ceilings by input tuple.
    /// </summary>
    public sealed class LearningProjection
    {
        public const float ZeroRateThreshold = 0.00001f;
        public const int DefaultMaxSkillSearchCap = 330;

        private readonly ConcurrentDictionary<CeilingCacheKey, int> _ceilingCache =
            new ConcurrentDictionary<CeilingCacheKey, int>();

        public int CacheCount => _ceilingCache.Count;

        public void ClearCache()
        {
            _ceilingCache.Clear();
        }

        /// <summary>
        /// Computes projected attributes, focuses, and starting skill levels for a plan.
        /// For a standalone template (heroOrNull == null), uses only plan targets (base 1 / 0) and skill 0.
        /// For a hero plan, uses max(hero actual, plan target) without adding spend steps to the plan.
        /// </summary>
        public ProjectedStats GetProjectedStats(
            DevelopmentPlan plan,
            GameCatalog catalog,
            HeroSnapshot heroOrNull)
        {
            if (plan == null)
            {
                throw new ArgumentNullException(nameof(plan));
            }

            if (catalog == null)
            {
                throw new ArgumentNullException(nameof(catalog));
            }

            var attributes = new Dictionary<string, int>(catalog.Attributes.Count, StringComparer.Ordinal);
            var planAttrTargets = plan.GetAllAttributeTargets();
            for (int i = 0; i < catalog.Attributes.Count; i++)
            {
                string attrId = catalog.Attributes[i].Id;
                int planTarget = planAttrTargets.TryGetValue(attrId, out int t) ? Math.Max(1, t) : 1;
                if (heroOrNull != null)
                {
                    attributes[attrId] = Math.Max(heroOrNull.GetAttribute(attrId), planTarget);
                }
                else
                {
                    attributes[attrId] = planTarget;
                }
            }

            var focuses = new Dictionary<string, int>(catalog.Skills.Count, StringComparer.Ordinal);
            var startingSkills = new Dictionary<string, int>(catalog.Skills.Count, StringComparer.Ordinal);
            var planFocusTargets = plan.GetAllFocusTargets();
            for (int i = 0; i < catalog.Skills.Count; i++)
            {
                string skillId = catalog.Skills[i].Id;
                int planTarget = planFocusTargets.TryGetValue(skillId, out int f) ? Math.Max(0, f) : 0;
                if (heroOrNull != null)
                {
                    focuses[skillId] = Math.Max(heroOrNull.GetFocus(skillId), planTarget);
                    startingSkills[skillId] = Math.Max(0, heroOrNull.GetSkillValue(skillId));
                }
                else
                {
                    focuses[skillId] = planTarget;
                    startingSkills[skillId] = 0;
                }
            }

            return new ProjectedStats(attributes, focuses, startingSkills);
        }

        /// <summary>
        /// Finds the first skill level >= currentSkillLevel whose learning rate is &lt;= ZeroRateThreshold.
        /// That level itself is reachable from the previous level (or already attained if equal to currentSkillLevel).
        /// </summary>
        public int GetSkillCeiling(
            string skillId,
            IReadOnlyDictionary<string, int> projectedAttrs,
            int projectedFocus,
            int currentSkillLevel,
            GameCatalog catalog,
            ILearningRateEvaluator evaluator)
        {
            if (string.IsNullOrEmpty(skillId))
            {
                return Math.Max(0, currentSkillLevel);
            }

            if (catalog == null)
            {
                throw new ArgumentNullException(nameof(catalog));
            }

            if (evaluator == null)
            {
                throw new ArgumentNullException(nameof(evaluator));
            }

            var skill = catalog.GetSkill(skillId);
            if (skill == null)
            {
                return Math.Max(0, currentSkillLevel);
            }

            int startLevel = Math.Max(0, currentSkillLevel);
            int maxPerkRequired = GetMaxPerkRequirement(catalog, skillId);
            int maxThreshold = Math.Max(Math.Max(startLevel, maxPerkRequired), DefaultMaxSkillSearchCap);

            string attrTuple = BuildAttributeTupleKey(skill, projectedAttrs);
            var key = new CeilingCacheKey(
                evaluator,
                skillId,
                attrTuple,
                projectedFocus,
                startLevel,
                maxThreshold);

            if (_ceilingCache.TryGetValue(key, out int cachedCeiling))
            {
                return cachedCeiling;
            }

            int ceiling = maxThreshold;
            for (int lvl = startLevel; lvl <= maxThreshold; lvl++)
            {
                float rate = evaluator.CalculateLearningRate(projectedAttrs, projectedFocus, lvl, skillId);
                if (rate <= ZeroRateThreshold)
                {
                    ceiling = lvl;
                    break;
                }
            }

            _ceilingCache[key] = ceiling;
            return ceiling;
        }

        public bool IsPerkReachable(
            PerkDefinition perk,
            ProjectedStats projectedStats,
            GameCatalog catalog,
            ILearningRateEvaluator evaluator)
        {
            if (perk == null || projectedStats == null || catalog == null || evaluator == null)
            {
                return false;
            }

            int ceiling = GetSkillCeiling(
                perk.SkillId,
                projectedStats.Attributes,
                projectedStats.GetFocus(perk.SkillId),
                projectedStats.GetStartingSkillLevel(perk.SkillId),
                catalog,
                evaluator);

            return perk.RequiredSkillLevel <= ceiling;
        }

        public bool IsPerkReachable(
            string perkId,
            DevelopmentPlan plan,
            GameCatalog catalog,
            ILearningRateEvaluator evaluator,
            HeroSnapshot heroOrNull = null)
        {
            if (string.IsNullOrEmpty(perkId) || plan == null || catalog == null || evaluator == null)
            {
                return false;
            }

            var perk = catalog.GetPerk(perkId);
            if (perk == null)
            {
                return false;
            }

            var projected = GetProjectedStats(plan, catalog, heroOrNull);
            return IsPerkReachable(perk, projected, catalog, evaluator);
        }

        /// <summary>
        /// Removes unreachable perk IDs directly from draft.PerkIds and returns the removed IDs.
        /// Unknown perk IDs are left untouched so validation/diagnostics can surface them explicitly.
        /// </summary>
        public List<string> PruneUnreachablePerks(
            DevelopmentPlan draft,
            GameCatalog catalog,
            ILearningRateEvaluator evaluator,
            HeroSnapshot heroOrNull = null)
        {
            if (draft == null)
            {
                throw new ArgumentNullException(nameof(draft));
            }

            if (catalog == null)
            {
                throw new ArgumentNullException(nameof(catalog));
            }

            if (evaluator == null)
            {
                throw new ArgumentNullException(nameof(evaluator));
            }

            var removed = new List<string>();
            if (draft.PerkIds.Count == 0)
            {
                return removed;
            }

            var projected = GetProjectedStats(draft, catalog, heroOrNull);
            for (int i = draft.PerkIds.Count - 1; i >= 0; i--)
            {
                string perkId = draft.PerkIds[i];
                var perk = catalog.GetPerk(perkId);
                if (perk == null)
                {
                    continue;
                }

                if (!IsPerkReachable(perk, projected, catalog, evaluator))
                {
                    draft.PerkIds.RemoveAt(i);
                    removed.Add(perkId);
                }
            }

            removed.Reverse();
            return removed;
        }

        /// <summary>
        /// Evaluates a plan WITHOUT hero actuals (standalone portable build context)
        /// and returns all known perks in the plan that would be unreachable from a level-1/skill-0 baseline.
        /// </summary>
        public List<string> FindHeroDependentPerks(
            DevelopmentPlan plan,
            GameCatalog catalog,
            ILearningRateEvaluator evaluator)
        {
            if (plan == null)
            {
                throw new ArgumentNullException(nameof(plan));
            }

            if (catalog == null)
            {
                throw new ArgumentNullException(nameof(catalog));
            }

            if (evaluator == null)
            {
                throw new ArgumentNullException(nameof(evaluator));
            }

            var dependent = new List<string>();
            if (plan.PerkIds.Count == 0)
            {
                return dependent;
            }

            var standaloneProjected = GetProjectedStats(plan, catalog, heroOrNull: null);
            for (int i = 0; i < plan.PerkIds.Count; i++)
            {
                string perkId = plan.PerkIds[i];
                var perk = catalog.GetPerk(perkId);
                if (perk == null)
                {
                    continue;
                }

                if (!IsPerkReachable(perk, standaloneProjected, catalog, evaluator))
                {
                    dependent.Add(perkId);
                }
            }

            return dependent;
        }

        /// <summary>
        /// Creates a portable copy of heroPlan by appending missing attribute and focus steps
        /// (taking max(hero actual, plan target) clamped to catalog rules) in catalog order,
        /// so the resulting template captures the hero's existing attribute/focus foundation.
        /// </summary>
        public DevelopmentPlan BuildPortableCopyWithHeroBase(
            DevelopmentPlan heroPlan,
            HeroSnapshot hero,
            GameCatalog catalog,
            ILearningRateEvaluator evaluator)
        {
            if (heroPlan == null)
            {
                throw new ArgumentNullException(nameof(heroPlan));
            }

            if (hero == null)
            {
                throw new ArgumentNullException(nameof(hero));
            }

            if (catalog == null)
            {
                throw new ArgumentNullException(nameof(catalog));
            }

            if (evaluator == null)
            {
                throw new ArgumentNullException(nameof(evaluator));
            }

            var copy = heroPlan.Clone();

            int maxAttr = catalog.Rules.MaxAttribute;
            for (int i = 0; i < catalog.Attributes.Count; i++)
            {
                string attrId = catalog.Attributes[i].Id;
                int currentTarget = copy.GetAttributeTarget(attrId);
                int heroActual = hero.GetAttribute(attrId);
                int desired = Math.Max(currentTarget, heroActual);
                if (maxAttr > 0)
                {
                    desired = Math.Min(desired, maxAttr);
                }

                int missingSteps = desired - currentTarget;
                for (int s = 0; s < missingSteps; s++)
                {
                    copy.AttributeSteps.Add(attrId);
                }
            }

            int maxFocus = catalog.Rules.MaxFocusPerSkill;
            for (int i = 0; i < catalog.Skills.Count; i++)
            {
                string skillId = catalog.Skills[i].Id;
                int currentTarget = copy.GetFocusTarget(skillId);
                int heroActual = hero.GetFocus(skillId);
                int desired = Math.Max(currentTarget, heroActual);
                if (maxFocus > 0)
                {
                    desired = Math.Min(desired, maxFocus);
                }

                int missingSteps = desired - currentTarget;
                for (int s = 0; s < missingSteps; s++)
                {
                    copy.FocusSteps.Add(skillId);
                }
            }

            return copy;
        }

        private static int GetMaxPerkRequirement(GameCatalog catalog, string skillId)
        {
            var perks = catalog.GetPerksForSkill(skillId);
            int maxReq = 0;
            for (int i = 0; i < perks.Count; i++)
            {
                int req = perks[i].RequiredSkillLevel;
                if (req > maxReq)
                {
                    maxReq = req;
                }
            }

            return maxReq;
        }

        private static string BuildAttributeTupleKey(
            SkillDefinition skill,
            IReadOnlyDictionary<string, int> projectedAttrs)
        {
            int count = skill.AttributeIds.Count;
            if (count == 0)
            {
                return string.Empty;
            }

            if (count == 1)
            {
                int val = projectedAttrs != null && projectedAttrs.TryGetValue(skill.AttributeIds[0], out int v) ? v : 0;
                return val.ToString(System.Globalization.CultureInfo.InvariantCulture);
            }

            var sb = new StringBuilder(count * 4);
            for (int i = 0; i < count; i++)
            {
                if (i > 0)
                {
                    sb.Append('|');
                }

                int val = projectedAttrs != null && projectedAttrs.TryGetValue(skill.AttributeIds[i], out int v) ? v : 0;
                sb.Append(val);
            }

            return sb.ToString();
        }

        private readonly struct CeilingCacheKey : IEquatable<CeilingCacheKey>
        {
            private readonly ILearningRateEvaluator _evaluator;
            private readonly string _skillId;
            private readonly string _attributeTuple;
            private readonly int _focus;
            private readonly int _startingSkillLevel;
            private readonly int _maxThreshold;

            public CeilingCacheKey(
                ILearningRateEvaluator evaluator,
                string skillId,
                string attributeTuple,
                int focus,
                int startingSkillLevel,
                int maxThreshold)
            {
                _evaluator = evaluator;
                _skillId = skillId;
                _attributeTuple = attributeTuple;
                _focus = focus;
                _startingSkillLevel = startingSkillLevel;
                _maxThreshold = maxThreshold;
            }

            public bool Equals(CeilingCacheKey other)
            {
                return ReferenceEquals(_evaluator, other._evaluator) &&
                       _focus == other._focus &&
                       _startingSkillLevel == other._startingSkillLevel &&
                       _maxThreshold == other._maxThreshold &&
                       string.Equals(_skillId, other._skillId, StringComparison.Ordinal) &&
                       string.Equals(_attributeTuple, other._attributeTuple, StringComparison.Ordinal);
            }

            public override bool Equals(object obj)
            {
                return obj is CeilingCacheKey other && Equals(other);
            }

            public override int GetHashCode()
            {
                unchecked
                {
                    int hash = System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(_evaluator);
                    hash = (hash * 397) ^ StringComparer.Ordinal.GetHashCode(_skillId ?? string.Empty);
                    hash = (hash * 397) ^ StringComparer.Ordinal.GetHashCode(_attributeTuple ?? string.Empty);
                    hash = (hash * 397) ^ _focus;
                    hash = (hash * 397) ^ _startingSkillLevel;
                    hash = (hash * 397) ^ _maxThreshold;
                    return hash;
                }
            }
        }
    }
}

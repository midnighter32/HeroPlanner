using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using HeroPlanner.Core.Models;

namespace HeroPlanner.Core.Calculation
{
    public sealed class PerkConflict
    {
        public PerkConflict(string skillId, string desiredPerkId, string ownedAlternativePerkId)
        {
            SkillId = skillId ?? string.Empty;
            DesiredPerkId = desiredPerkId ?? string.Empty;
            OwnedAlternativePerkId = ownedAlternativePerkId ?? string.Empty;
        }

        public string SkillId { get; }

        public string DesiredPerkId { get; }

        public string OwnedAlternativePerkId { get; }
    }

    public sealed class SkillConflictGroup
    {
        public SkillConflictGroup(string skillId, IReadOnlyList<PerkConflict> conflicts)
        {
            SkillId = skillId ?? string.Empty;
            Conflicts = conflicts ?? Array.Empty<PerkConflict>();
        }

        public string SkillId { get; }

        public IReadOnlyList<PerkConflict> Conflicts { get; }
    }

    public sealed class ResetBranchQuote
    {
        public ResetBranchQuote(
            string skillId,
            int skillLevel,
            int price,
            IReadOnlyList<string> ownedPerkIds,
            IReadOnlyList<string> conflictPerkIds,
            IReadOnlyList<PerkBonusEffect> removedBonuses,
            IReadOnlyList<PerkBonusEffect> regainedBonuses)
        {
            SkillId = skillId ?? string.Empty;
            SkillLevel = skillLevel;
            Price = price;
            OwnedPerkIds = ownedPerkIds ?? Array.Empty<string>();
            ConflictPerkIds = conflictPerkIds ?? Array.Empty<string>();
            RemovedBonuses = removedBonuses ?? Array.Empty<PerkBonusEffect>();
            RegainedBonuses = regainedBonuses ?? Array.Empty<PerkBonusEffect>();
        }

        public string SkillId { get; }

        public int SkillLevel { get; }

        public int Price { get; }

        public IReadOnlyList<string> OwnedPerkIds { get; }

        public IReadOnlyList<string> ConflictPerkIds { get; }

        public IReadOnlyList<PerkBonusEffect> RemovedBonuses { get; }

        public IReadOnlyList<PerkBonusEffect> RegainedBonuses { get; }
    }

    public sealed class ResetQuote
    {
        public ResetQuote(
            IReadOnlyList<ResetBranchQuote> branches,
            int totalCost,
            int payerGoldBefore,
            int payerGoldAfter,
            bool hasEnoughGold,
            IReadOnlyList<string> droppedPerkIds,
            DevelopmentPlan adjustedPlan,
            HeroSnapshot simulatedPostResetHero,
            string fingerprint)
        {
            Branches = branches ?? Array.Empty<ResetBranchQuote>();
            TotalCost = totalCost;
            PayerGoldBefore = payerGoldBefore;
            PayerGoldAfter = payerGoldAfter;
            HasEnoughGold = hasEnoughGold;
            DroppedPerkIds = droppedPerkIds ?? Array.Empty<string>();
            AdjustedPlan = adjustedPlan;
            SimulatedPostResetHero = simulatedPostResetHero;
            Fingerprint = fingerprint ?? string.Empty;
        }

        public IReadOnlyList<ResetBranchQuote> Branches { get; }

        public int TotalCost { get; }

        public int PayerGoldBefore { get; }

        public int PayerGoldAfter { get; }

        public bool HasEnoughGold { get; }

        public IReadOnlyList<string> DroppedPerkIds { get; }

        public DevelopmentPlan AdjustedPlan { get; }

        public HeroSnapshot SimulatedPostResetHero { get; }

        /// <summary>
        /// Canonical snapshot of all material quote conditions used by Confirm to detect
        /// any change between Quote and Confirm before mutating hero state or gold.
        /// </summary>
        public string Fingerprint { get; }
    }

    public static class ResetQuoteCalculator
    {
        /// <summary>
        /// Authoritative reset price multiplier from Bannerlord's PerkResetCampaignBehavior.get_PerkResetCost.
        /// </summary>
        public const int ResetPricePerSkillLevel = 40;

        /// <summary>
        /// Detects perk conflicts where the plan desires a perk whose alternative is already owned by the hero.
        /// Missing perks, locked perks, and actual stats exceeding planned targets are NOT conflicts.
        /// </summary>
        public static IReadOnlyList<SkillConflictGroup> FindConflicts(
            HeroSnapshot hero,
            DevelopmentPlan plan,
            GameCatalog catalog)
        {
            if (hero == null || plan == null || catalog == null || plan.PerkIds.Count == 0)
            {
                return Array.Empty<SkillConflictGroup>();
            }

            var conflictsBySkill = new Dictionary<string, List<PerkConflict>>(StringComparer.Ordinal);
            var seenPerks = new HashSet<string>(StringComparer.Ordinal);

            for (int i = 0; i < plan.PerkIds.Count; i++)
            {
                string desiredId = plan.PerkIds[i];
                if (string.IsNullOrEmpty(desiredId) || !seenPerks.Add(desiredId))
                {
                    continue;
                }

                var perk = catalog.GetPerk(desiredId);
                if (perk == null || !perk.HasAlternative)
                {
                    continue;
                }

                if (hero.HasPerk(perk.AlternativePerkId))
                {
                    if (!conflictsBySkill.TryGetValue(perk.SkillId, out var list))
                    {
                        list = new List<PerkConflict>();
                        conflictsBySkill[perk.SkillId] = list;
                    }

                    list.Add(new PerkConflict(perk.SkillId, perk.Id, perk.AlternativePerkId));
                }
            }

            if (conflictsBySkill.Count == 0)
            {
                return Array.Empty<SkillConflictGroup>();
            }

            var groups = new List<SkillConflictGroup>(conflictsBySkill.Count);
            foreach (var kvp in conflictsBySkill)
            {
                kvp.Value.Sort((a, b) =>
                {
                    var pa = catalog.GetPerk(a.DesiredPerkId);
                    var pb = catalog.GetPerk(b.DesiredPerkId);
                    int cmp = (pa?.RequiredSkillValue ?? 0f).CompareTo(pb?.RequiredSkillValue ?? 0f);
                    if (cmp != 0)
                    {
                        return cmp;
                    }

                    cmp = (pa?.RowSlot ?? 0).CompareTo(pb?.RowSlot ?? 0);
                    if (cmp != 0)
                    {
                        return cmp;
                    }

                    return StringComparer.Ordinal.Compare(a.DesiredPerkId, b.DesiredPerkId);
                });

                groups.Add(new SkillConflictGroup(kvp.Key, kvp.Value));
            }

            groups.Sort((a, b) =>
            {
                int orderA = catalog.GetSkill(a.SkillId)?.DisplayOrder ?? int.MaxValue;
                int orderB = catalog.GetSkill(b.SkillId)?.DisplayOrder ?? int.MaxValue;
                int cmp = orderA.CompareTo(orderB);
                return cmp != 0 ? cmp : StringComparer.Ordinal.Compare(a.SkillId, b.SkillId);
            });

            return groups;
        }

        public static int CalculateResetPrice(HeroSnapshot hero, string skillId)
        {
            if (hero == null || string.IsNullOrEmpty(skillId))
            {
                return 0;
            }

            int skillValue = Math.Max(0, hero.GetSkillValue(skillId));
            return skillValue * ResetPricePerSkillLevel;
        }

        /// <summary>
        /// Builds a non-mutating paid reset quote for the selected skill branches,
        /// simulating permanent bonus removal, immediate bonus re-application from already-unlocked planned perks,
        /// and post-reset perk reachability pruning.
        /// </summary>
        public static ResetQuote BuildQuote(
            HeroSnapshot targetHero,
            int payerGold,
            DevelopmentPlan draftPlan,
            IReadOnlyList<string> selectedResetSkillIds,
            GameCatalog catalog,
            ILearningRateEvaluator evaluator)
        {
            if (targetHero == null)
            {
                throw new ArgumentNullException(nameof(targetHero));
            }

            if (draftPlan == null)
            {
                throw new ArgumentNullException(nameof(draftPlan));
            }

            if (catalog == null)
            {
                throw new ArgumentNullException(nameof(catalog));
            }

            if (evaluator == null)
            {
                throw new ArgumentNullException(nameof(evaluator));
            }

            var normalizedSkills = NormalizeSkillOrder(selectedResetSkillIds, catalog);
            var selectedSkillSet = new HashSet<string>(normalizedSkills, StringComparer.Ordinal);
            var allConflicts = FindConflicts(targetHero, draftPlan, catalog);
            var conflictsBySkill = allConflicts.ToDictionary(g => g.SkillId, g => g.Conflicts, StringComparer.Ordinal);

            // Prepare simulated post-reset hero state (skill values NEVER drop!)
            var simAttributes = new Dictionary<string, int>(catalog.Attributes.Count, StringComparer.Ordinal);
            for (int i = 0; i < catalog.Attributes.Count; i++)
            {
                string attrId = catalog.Attributes[i].Id;
                simAttributes[attrId] = targetHero.GetAttribute(attrId);
            }

            foreach (var kvp in targetHero.Attributes)
            {
                if (!simAttributes.ContainsKey(kvp.Key))
                {
                    simAttributes[kvp.Key] = kvp.Value;
                }
            }

            var simFocuses = new Dictionary<string, int>(catalog.Skills.Count, StringComparer.Ordinal);
            for (int i = 0; i < catalog.Skills.Count; i++)
            {
                string skillId = catalog.Skills[i].Id;
                simFocuses[skillId] = targetHero.GetFocus(skillId);
            }

            foreach (var kvp in targetHero.Focuses)
            {
                if (!simFocuses.ContainsKey(kvp.Key))
                {
                    simFocuses[kvp.Key] = kvp.Value;
                }
            }

            var simOwnedPerks = new HashSet<string>(targetHero.OwnedPerkIds, StringComparer.Ordinal);

            // Step 1: Collect owned perks and subtract their permanent bonuses across all selected reset branches.
            var ownedPerksPerBranch = new Dictionary<string, List<string>>(StringComparer.Ordinal);
            var removedBonusesPerBranch = new Dictionary<string, List<PerkBonusEffect>>(StringComparer.Ordinal);

            for (int i = 0; i < normalizedSkills.Count; i++)
            {
                string skillId = normalizedSkills[i];
                var branchOwned = new List<string>();
                var branchRemovedBonuses = new List<PerkBonusEffect>();

                var skillPerks = catalog.GetPerksForSkill(skillId);
                for (int p = 0; p < skillPerks.Count; p++)
                {
                    var perk = skillPerks[p];
                    if (!targetHero.HasPerk(perk.Id))
                    {
                        continue;
                    }

                    branchOwned.Add(perk.Id);
                    simOwnedPerks.Remove(perk.Id);

                    for (int b = 0; b < perk.PermanentBonuses.Count; b++)
                    {
                        var bonus = perk.PermanentBonuses[b];
                        branchRemovedBonuses.Add(bonus);
                        ApplyBonusDelta(simAttributes, simFocuses, bonus, subtract: true, catalog.Rules);
                    }
                }

                ownedPerksPerBranch[skillId] = branchOwned;
                removedBonusesPerBranch[skillId] = branchRemovedBonuses;
            }

            // Step 2: Re-apply permanent bonuses of planned perks in the reset branches
            // that are ALREADY immediately available at the hero's current skill level.
            // Do NOT count future perks whose RequiredSkillValue > hero's actual skill level!
            var regainedBonusesPerBranch = new Dictionary<string, List<PerkBonusEffect>>(StringComparer.Ordinal);
            for (int i = 0; i < normalizedSkills.Count; i++)
            {
                regainedBonusesPerBranch[normalizedSkills[i]] = new List<PerkBonusEffect>();
            }

            var immediatelyRegainedPerks = new List<PerkDefinition>();
            var seenPlannedPerks = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < draftPlan.PerkIds.Count; i++)
            {
                string perkId = draftPlan.PerkIds[i];
                if (string.IsNullOrEmpty(perkId) || !seenPlannedPerks.Add(perkId))
                {
                    continue;
                }

                var perk = catalog.GetPerk(perkId);
                if (perk == null || !selectedSkillSet.Contains(perk.SkillId))
                {
                    continue;
                }

                if (targetHero.GetSkillValue(perk.SkillId) >= perk.RequiredSkillValue)
                {
                    immediatelyRegainedPerks.Add(perk);
                }
            }

            immediatelyRegainedPerks.Sort((a, b) =>
            {
                int cmp = a.RequiredSkillValue.CompareTo(b.RequiredSkillValue);
                if (cmp != 0)
                {
                    return cmp;
                }

                int orderA = catalog.GetSkill(a.SkillId)?.DisplayOrder ?? int.MaxValue;
                int orderB = catalog.GetSkill(b.SkillId)?.DisplayOrder ?? int.MaxValue;
                cmp = orderA.CompareTo(orderB);
                if (cmp != 0)
                {
                    return cmp;
                }

                return StringComparer.Ordinal.Compare(a.Id, b.Id);
            });

            for (int i = 0; i < immediatelyRegainedPerks.Count; i++)
            {
                var perk = immediatelyRegainedPerks[i];
                if (perk.HasAlternative && simOwnedPerks.Contains(perk.AlternativePerkId))
                {
                    continue;
                }

                simOwnedPerks.Add(perk.Id);
                for (int b = 0; b < perk.PermanentBonuses.Count; b++)
                {
                    var bonus = perk.PermanentBonuses[b];
                    regainedBonusesPerBranch[perk.SkillId].Add(bonus);
                    ApplyBonusDelta(simAttributes, simFocuses, bonus, subtract: false, catalog.Rules);
                }
            }

            // Step 3: Build simulated post-reset snapshot and recompute perk reachability for the draft plan.
            var simulatedHero = targetHero.WithOverrides(
                attributes: simAttributes,
                focuses: simFocuses,
                skillValues: targetHero.SkillValues,
                ownedPerkIds: simOwnedPerks);

            var adjustedPlan = draftPlan.Clone();
            var projection = new LearningProjection();
            var droppedPerkIds = projection.PruneUnreachablePerks(adjustedPlan, catalog, evaluator, simulatedHero);

            // Step 4: Assemble per-branch quotes and total cost.
            var branchQuotes = new List<ResetBranchQuote>(normalizedSkills.Count);
            int totalCost = 0;
            for (int i = 0; i < normalizedSkills.Count; i++)
            {
                string skillId = normalizedSkills[i];
                int skillLevel = Math.Max(0, targetHero.GetSkillValue(skillId));
                int price = skillLevel * ResetPricePerSkillLevel;
                totalCost += price;

                IReadOnlyList<string> conflictPerkIds = conflictsBySkill.TryGetValue(skillId, out var cList)
                    ? cList.Select(c => c.DesiredPerkId).ToArray()
                    : Array.Empty<string>();

                branchQuotes.Add(new ResetBranchQuote(
                    skillId,
                    skillLevel,
                    price,
                    ownedPerksPerBranch[skillId],
                    conflictPerkIds,
                    removedBonusesPerBranch[skillId],
                    regainedBonusesPerBranch[skillId]));
            }

            int payerGoldAfter = payerGold - totalCost;
            bool hasEnoughGold = payerGold >= totalCost;

            string fingerprint = BuildFingerprint(
                targetHero.HeroId,
                allConflicts,
                branchQuotes,
                totalCost,
                droppedPerkIds,
                adjustedPlan);

            return new ResetQuote(
                branchQuotes,
                totalCost,
                payerGold,
                payerGoldAfter,
                hasEnoughGold,
                droppedPerkIds,
                adjustedPlan,
                simulatedHero,
                fingerprint);
        }

        private static List<string> NormalizeSkillOrder(
            IReadOnlyList<string> selectedResetSkillIds,
            GameCatalog catalog)
        {
            var result = new List<string>();
            if (selectedResetSkillIds == null || selectedResetSkillIds.Count == 0)
            {
                return result;
            }

            var seen = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < selectedResetSkillIds.Count; i++)
            {
                string skillId = selectedResetSkillIds[i];
                if (!string.IsNullOrEmpty(skillId) && seen.Add(skillId))
                {
                    result.Add(skillId);
                }
            }

            result.Sort((a, b) =>
            {
                int orderA = catalog.GetSkill(a)?.DisplayOrder ?? int.MaxValue;
                int orderB = catalog.GetSkill(b)?.DisplayOrder ?? int.MaxValue;
                int cmp = orderA.CompareTo(orderB);
                return cmp != 0 ? cmp : StringComparer.Ordinal.Compare(a, b);
            });

            return result;
        }

        private static void ApplyBonusDelta(
            Dictionary<string, int> attributes,
            Dictionary<string, int> focuses,
            PerkBonusEffect bonus,
            bool subtract,
            DevelopmentRules rules)
        {
            if (bonus == null || bonus.Delta == 0)
            {
                return;
            }

            if (bonus.Kind == PerkBonusKind.Attribute)
            {
                attributes.TryGetValue(bonus.TargetId, out int current);
                if (subtract)
                {
                    attributes[bonus.TargetId] = Math.Max(0, current - bonus.Delta);
                }
                else
                {
                    int added = current + bonus.Delta;
                    if (rules.MaxAttribute > 0)
                    {
                        added = Math.Max(current, Math.Min(added, rules.MaxAttribute));
                    }

                    attributes[bonus.TargetId] = added;
                }
            }
            else if (bonus.Kind == PerkBonusKind.Focus)
            {
                focuses.TryGetValue(bonus.TargetId, out int current);
                if (subtract)
                {
                    focuses[bonus.TargetId] = Math.Max(0, current - bonus.Delta);
                }
                else
                {
                    int added = current + bonus.Delta;
                    if (rules.MaxFocusPerSkill > 0)
                    {
                        added = Math.Max(current, Math.Min(added, rules.MaxFocusPerSkill));
                    }

                    focuses[bonus.TargetId] = added;
                }
            }
        }

        private static string BuildFingerprint(
            string heroId,
            IReadOnlyList<SkillConflictGroup> allConflicts,
            IReadOnlyList<ResetBranchQuote> branches,
            int totalCost,
            IReadOnlyList<string> droppedPerkIds,
            DevelopmentPlan adjustedPlan)
        {
            var sb = new StringBuilder(256);
            sb.Append("H:").Append(heroId ?? string.Empty);
            sb.Append("|T:").Append(totalCost.ToString(CultureInfo.InvariantCulture));

            sb.Append("|C:");
            for (int g = 0; g < allConflicts.Count; g++)
            {
                var group = allConflicts[g];
                sb.Append(group.SkillId).Append('[');
                for (int c = 0; c < group.Conflicts.Count; c++)
                {
                    if (c > 0)
                    {
                        sb.Append(',');
                    }

                    sb.Append(group.Conflicts[c].DesiredPerkId)
                        .Append('=')
                        .Append(group.Conflicts[c].OwnedAlternativePerkId);
                }

                sb.Append(']');
            }

            sb.Append("|B:");
            for (int i = 0; i < branches.Count; i++)
            {
                var b = branches[i];
                sb.Append(b.SkillId)
                    .Append(':').Append(b.SkillLevel.ToString(CultureInfo.InvariantCulture))
                    .Append(':').Append(b.Price.ToString(CultureInfo.InvariantCulture))
                    .Append(":O(").Append(string.Join(",", b.OwnedPerkIds)).Append(')')
                    .Append(":R(");
                AppendBonuses(sb, b.RemovedBonuses);
                sb.Append("):G(");
                AppendBonuses(sb, b.RegainedBonuses);
                sb.Append(");");
            }

            sb.Append("|D:").Append(string.Join(",", droppedPerkIds.OrderBy(x => x, StringComparer.Ordinal)));

            sb.Append("|P:")
                .Append(((int)adjustedPlan.FocusMode).ToString(CultureInfo.InvariantCulture)).Append(',')
                .Append(((int)adjustedPlan.AttributeMode).ToString(CultureInfo.InvariantCulture)).Append(',')
                .Append(string.Join(",", adjustedPlan.FocusSteps)).Append('|')
                .Append(string.Join(",", adjustedPlan.AttributeSteps)).Append('|')
                .Append(string.Join(",", adjustedPlan.PerkIds.OrderBy(x => x, StringComparer.Ordinal)));

            return sb.ToString();
        }

        private static void AppendBonuses(StringBuilder sb, IReadOnlyList<PerkBonusEffect> bonuses)
        {
            for (int i = 0; i < bonuses.Count; i++)
            {
                if (i > 0)
                {
                    sb.Append(',');
                }

                var e = bonuses[i];
                sb.Append(((int)e.Kind).ToString(CultureInfo.InvariantCulture))
                    .Append(':')
                    .Append(e.TargetId)
                    .Append(':')
                    .Append(e.Delta.ToString(CultureInfo.InvariantCulture));
            }
        }
    }
}

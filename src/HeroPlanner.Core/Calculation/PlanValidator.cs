using System;
using System.Collections.Generic;
using System.Globalization;
using HeroPlanner.Core.Models;

namespace HeroPlanner.Core.Calculation
{
    public static class PlanMessageCodes
    {
        public const string ErrPlanNull = "str_coop_heroplanner_err_plan_null";
        public const string ErrPlanEmpty = "str_coop_heroplanner_err_plan_empty";
        public const string ErrPlanJsonInvalid = "str_coop_heroplanner_err_plan_json_invalid";
        public const string ErrInvalidSpendMode = "str_coop_heroplanner_err_invalid_spend_mode";
        public const string ErrUnknownAttribute = "str_coop_heroplanner_err_unknown_attribute";
        public const string ErrUnknownSkill = "str_coop_heroplanner_err_unknown_skill";
        public const string ErrUnknownPerk = "str_coop_heroplanner_err_unknown_perk";
        public const string ErrAttributeLimit = "str_coop_heroplanner_err_attribute_limit";
        public const string ErrFocusLimit = "str_coop_heroplanner_err_focus_limit";
        public const string ErrBothAlternatives = "str_coop_heroplanner_err_both_alternatives";
        public const string ErrBranchSkillMissing = "str_coop_heroplanner_err_branch_skill_missing";
        public const string ErrBranchHasSpends = "str_coop_heroplanner_err_branch_has_spends";
        public const string ErrBuildHasSkillId = "str_coop_heroplanner_err_build_has_skill_id";
        public const string ErrPerkWrongSkill = "str_coop_heroplanner_err_perk_wrong_skill";
        public const string ErrPlanHasUnknownIds = "str_coop_heroplanner_err_plan_has_unknown_ids";
        public const string ErrPlanCorrupted = "str_coop_heroplanner_err_plan_corrupted";

        public const string ErrAccessDenied = "str_coop_heroplanner_err_access_denied";
        public const string ErrStaleRevision = "str_coop_heroplanner_err_stale_revision";
        public const string ErrResetSkillsEmpty = "str_coop_heroplanner_err_reset_skills_empty";
        public const string ErrResetNoOwnedPerks = "str_coop_heroplanner_err_reset_no_owned_perks";
        public const string ErrQuoteNotFoundOrExpired = "str_coop_heroplanner_err_quote_expired";
        public const string ErrQuoteActorChanged = "str_coop_heroplanner_err_quote_actor_changed";
        public const string ErrInsufficientGold = "str_coop_heroplanner_err_insufficient_gold";
        public const string ErrResetExecutionFailed = "str_coop_heroplanner_err_reset_execution_failed";
        public const string ErrExecutionPerkFailed = "str_coop_heroplanner_err_exec_perk_failed";
        public const string ErrExecutionAttributeFailed = "str_coop_heroplanner_err_exec_attr_failed";
        public const string ErrExecutionFocusFailed = "str_coop_heroplanner_err_exec_focus_failed";

        public const string QuoteConditionsChanged = "str_coop_heroplanner_quote_changed";

        public const string ErrTemplateNameEmpty = "str_coop_heroplanner_err_template_name_empty";
        public const string ErrTemplateNameConflict = "str_coop_heroplanner_err_template_name_conflict";
        public const string ErrTemplateNotFound = "str_coop_heroplanner_err_template_not_found";
        public const string ErrTemplateInvalidKind = "str_coop_heroplanner_err_template_invalid_kind";
        public const string ErrImportCorrupted = "str_coop_heroplanner_err_import_corrupted";
        public const string ErrImportVersion = "str_coop_heroplanner_err_import_version";
        public const string ErrLibraryCorrupted = "str_coop_heroplanner_err_library_corrupted";
        public const string ErrLibraryVersion = "str_coop_heroplanner_err_library_version";
        public const string ErrIoFailure = "str_coop_heroplanner_err_io_failure";
    }

    public sealed class ValidationError
    {
        public ValidationError(string messageCode, IDictionary<string, string> arguments = null)
        {
            MessageCode = messageCode ?? string.Empty;
            Arguments = arguments == null
                ? new Dictionary<string, string>(StringComparer.Ordinal)
                : new Dictionary<string, string>(arguments, StringComparer.Ordinal);
        }

        public string MessageCode { get; }

        public IReadOnlyDictionary<string, string> Arguments { get; }
    }

    public sealed class ValidationResult
    {
        public static readonly ValidationResult Success = new ValidationResult(Array.Empty<ValidationError>());

        public ValidationResult(IReadOnlyList<ValidationError> errors)
        {
            Errors = errors ?? Array.Empty<ValidationError>();
        }

        public bool IsValid => Errors.Count == 0;

        public IReadOnlyList<ValidationError> Errors { get; }

        public ValidationError FirstError => Errors.Count > 0 ? Errors[0] : null;
    }

    public sealed class UnknownPlanIds
    {
        public UnknownPlanIds(
            IReadOnlyList<string> unknownAttributes,
            IReadOnlyList<string> unknownSkills,
            IReadOnlyList<string> unknownPerks)
        {
            UnknownAttributes = unknownAttributes ?? Array.Empty<string>();
            UnknownSkills = unknownSkills ?? Array.Empty<string>();
            UnknownPerks = unknownPerks ?? Array.Empty<string>();

            var all = new List<string>(UnknownAttributes.Count + UnknownSkills.Count + UnknownPerks.Count);
            all.AddRange(UnknownAttributes);
            all.AddRange(UnknownSkills);
            all.AddRange(UnknownPerks);
            AllIds = all;
        }

        public IReadOnlyList<string> UnknownAttributes { get; }

        public IReadOnlyList<string> UnknownSkills { get; }

        public IReadOnlyList<string> UnknownPerks { get; }

        public IReadOnlyList<string> AllIds { get; }

        public bool HasAny => AllIds.Count > 0;
    }

    public static class PlanValidator
    {
        public static ValidationResult ValidatePlan(
            DevelopmentPlan plan,
            GameCatalog catalog,
            bool allowEmpty)
        {
            if (catalog == null)
            {
                throw new ArgumentNullException(nameof(catalog));
            }

            var errors = new List<ValidationError>();
            if (plan == null)
            {
                errors.Add(new ValidationError(PlanMessageCodes.ErrPlanNull));
                return new ValidationResult(errors);
            }

            if (!Enum.IsDefined(typeof(SpendMode), plan.FocusMode))
            {
                errors.Add(new ValidationError(
                    PlanMessageCodes.ErrInvalidSpendMode,
                    new Dictionary<string, string>(StringComparer.Ordinal)
                    {
                        ["MODE"] = ((int)plan.FocusMode).ToString(CultureInfo.InvariantCulture)
                    }));
            }

            if (!Enum.IsDefined(typeof(SpendMode), plan.AttributeMode))
            {
                errors.Add(new ValidationError(
                    PlanMessageCodes.ErrInvalidSpendMode,
                    new Dictionary<string, string>(StringComparer.Ordinal)
                    {
                        ["MODE"] = ((int)plan.AttributeMode).ToString(CultureInfo.InvariantCulture)
                    }));
            }

            if (!allowEmpty && plan.IsEmpty)
            {
                errors.Add(new ValidationError(PlanMessageCodes.ErrPlanEmpty));
            }

            // Validate attributes and limits
            var attrCounts = new Dictionary<string, int>(StringComparer.Ordinal);
            var reportedUnknownAttrs = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < plan.AttributeSteps.Count; i++)
            {
                string attrId = plan.AttributeSteps[i];
                if (string.IsNullOrEmpty(attrId) || !catalog.ContainsAttribute(attrId))
                {
                    string key = attrId ?? string.Empty;
                    if (reportedUnknownAttrs.Add(key))
                    {
                        errors.Add(new ValidationError(
                            PlanMessageCodes.ErrUnknownAttribute,
                            new Dictionary<string, string>(StringComparer.Ordinal) { ["ID"] = key }));
                    }

                    continue;
                }

                attrCounts.TryGetValue(attrId, out int count);
                attrCounts[attrId] = count + 1;
            }

            int maxAttr = catalog.Rules.MaxAttribute;
            if (maxAttr > 0)
            {
                foreach (var kvp in attrCounts)
                {
                    int target = 1 + kvp.Value;
                    if (target > maxAttr)
                    {
                        errors.Add(new ValidationError(
                            PlanMessageCodes.ErrAttributeLimit,
                            new Dictionary<string, string>(StringComparer.Ordinal)
                            {
                                ["ID"] = kvp.Key,
                                ["TARGET"] = target.ToString(CultureInfo.InvariantCulture),
                                ["MAX"] = maxAttr.ToString(CultureInfo.InvariantCulture)
                            }));
                    }
                }
            }

            // Validate focuses and limits
            var focusCounts = new Dictionary<string, int>(StringComparer.Ordinal);
            var reportedUnknownSkills = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < plan.FocusSteps.Count; i++)
            {
                string skillId = plan.FocusSteps[i];
                if (string.IsNullOrEmpty(skillId) || !catalog.ContainsSkill(skillId))
                {
                    string key = skillId ?? string.Empty;
                    if (reportedUnknownSkills.Add(key))
                    {
                        errors.Add(new ValidationError(
                            PlanMessageCodes.ErrUnknownSkill,
                            new Dictionary<string, string>(StringComparer.Ordinal) { ["ID"] = key }));
                    }

                    continue;
                }

                focusCounts.TryGetValue(skillId, out int count);
                focusCounts[skillId] = count + 1;
            }

            int maxFocus = catalog.Rules.MaxFocusPerSkill;
            if (maxFocus > 0)
            {
                foreach (var kvp in focusCounts)
                {
                    if (kvp.Value > maxFocus)
                    {
                        errors.Add(new ValidationError(
                            PlanMessageCodes.ErrFocusLimit,
                            new Dictionary<string, string>(StringComparer.Ordinal)
                            {
                                ["ID"] = kvp.Key,
                                ["TARGET"] = kvp.Value.ToString(CultureInfo.InvariantCulture),
                                ["MAX"] = maxFocus.ToString(CultureInfo.InvariantCulture)
                            }));
                    }
                }
            }

            // Validate perks and alternative exclusivity
            ValidatePerkList(plan.PerkIds, catalog, expectedSkillId: null, errors);

            return errors.Count == 0 ? ValidationResult.Success : new ValidationResult(errors);
        }

        public static ValidationResult ValidateBranch(
            string skillId,
            DevelopmentPlan plan,
            GameCatalog catalog,
            bool allowEmpty = false)
        {
            if (catalog == null)
            {
                throw new ArgumentNullException(nameof(catalog));
            }

            var errors = new List<ValidationError>();
            if (string.IsNullOrEmpty(skillId))
            {
                errors.Add(new ValidationError(PlanMessageCodes.ErrBranchSkillMissing));
            }
            else if (!catalog.ContainsSkill(skillId))
            {
                errors.Add(new ValidationError(
                    PlanMessageCodes.ErrUnknownSkill,
                    new Dictionary<string, string>(StringComparer.Ordinal) { ["ID"] = skillId }));
            }

            if (plan == null)
            {
                errors.Add(new ValidationError(PlanMessageCodes.ErrPlanNull));
                return new ValidationResult(errors);
            }

            if (!Enum.IsDefined(typeof(SpendMode), plan.FocusMode))
            {
                errors.Add(new ValidationError(
                    PlanMessageCodes.ErrInvalidSpendMode,
                    new Dictionary<string, string>(StringComparer.Ordinal)
                    {
                        ["MODE"] = ((int)plan.FocusMode).ToString(CultureInfo.InvariantCulture)
                    }));
            }

            if (!Enum.IsDefined(typeof(SpendMode), plan.AttributeMode))
            {
                errors.Add(new ValidationError(
                    PlanMessageCodes.ErrInvalidSpendMode,
                    new Dictionary<string, string>(StringComparer.Ordinal)
                    {
                        ["MODE"] = ((int)plan.AttributeMode).ToString(CultureInfo.InvariantCulture)
                    }));
            }

            if (plan.AttributeSteps.Count > 0 || plan.FocusSteps.Count > 0)
            {
                errors.Add(new ValidationError(PlanMessageCodes.ErrBranchHasSpends));
            }

            if (!allowEmpty && plan.PerkIds.Count == 0)
            {
                errors.Add(new ValidationError(PlanMessageCodes.ErrPlanEmpty));
            }

            string validSkillId = !string.IsNullOrEmpty(skillId) && catalog.ContainsSkill(skillId)
                ? skillId
                : null;
            ValidatePerkList(plan.PerkIds, catalog, expectedSkillId: validSkillId, errors);

            return errors.Count == 0 ? ValidationResult.Success : new ValidationResult(errors);
        }

        /// <summary>
        /// Identifies any attribute, skill, or perk IDs in a saved plan that do not exist in the current catalog.
        /// Never fuzzy-replaces unknown IDs.
        /// </summary>
        public static UnknownPlanIds FindUnknownIds(DevelopmentPlan plan, GameCatalog catalog)
        {
            if (catalog == null)
            {
                throw new ArgumentNullException(nameof(catalog));
            }

            if (plan == null)
            {
                return new UnknownPlanIds(Array.Empty<string>(), Array.Empty<string>(), Array.Empty<string>());
            }

            var unknownAttrs = new List<string>();
            var seenAttrs = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < plan.AttributeSteps.Count; i++)
            {
                string id = plan.AttributeSteps[i] ?? string.Empty;
                if ((id.Length == 0 || !catalog.ContainsAttribute(id)) && seenAttrs.Add(id))
                {
                    unknownAttrs.Add(id);
                }
            }

            var unknownSkills = new List<string>();
            var seenSkills = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < plan.FocusSteps.Count; i++)
            {
                string id = plan.FocusSteps[i] ?? string.Empty;
                if ((id.Length == 0 || !catalog.ContainsSkill(id)) && seenSkills.Add(id))
                {
                    unknownSkills.Add(id);
                }
            }

            var unknownPerks = new List<string>();
            var seenPerks = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < plan.PerkIds.Count; i++)
            {
                string id = plan.PerkIds[i] ?? string.Empty;
                if ((id.Length == 0 || !catalog.ContainsPerk(id)) && seenPerks.Add(id))
                {
                    unknownPerks.Add(id);
                }
            }

            return new UnknownPlanIds(unknownAttrs, unknownSkills, unknownPerks);
        }

        private static void ValidatePerkList(
            List<string> perkIds,
            GameCatalog catalog,
            string expectedSkillId,
            List<ValidationError> errors)
        {
            var seenPerks = new HashSet<string>(StringComparer.Ordinal);
            var reportedUnknownPerks = new HashSet<string>(StringComparer.Ordinal);
            var reportedConflictPairs = new HashSet<string>(StringComparer.Ordinal);

            for (int i = 0; i < perkIds.Count; i++)
            {
                string perkId = perkIds[i];
                if (string.IsNullOrEmpty(perkId) || !catalog.ContainsPerk(perkId))
                {
                    string key = perkId ?? string.Empty;
                    if (reportedUnknownPerks.Add(key))
                    {
                        errors.Add(new ValidationError(
                            PlanMessageCodes.ErrUnknownPerk,
                            new Dictionary<string, string>(StringComparer.Ordinal) { ["ID"] = key }));
                    }

                    continue;
                }

                var perk = catalog.GetPerk(perkId);
                if (expectedSkillId != null &&
                    !string.Equals(perk.SkillId, expectedSkillId, StringComparison.Ordinal))
                {
                    errors.Add(new ValidationError(
                        PlanMessageCodes.ErrPerkWrongSkill,
                        new Dictionary<string, string>(StringComparer.Ordinal)
                        {
                            ["PERK_ID"] = perk.Id,
                            ["SKILL_ID"] = perk.SkillId,
                            ["EXPECTED_SKILL_ID"] = expectedSkillId
                        }));
                }

                seenPerks.Add(perk.Id);
            }

            foreach (string perkId in seenPerks)
            {
                var perk = catalog.GetPerk(perkId);
                if (perk == null || !perk.HasAlternative)
                {
                    continue;
                }

                if (seenPerks.Contains(perk.AlternativePerkId))
                {
                    string first = StringComparer.Ordinal.Compare(perk.Id, perk.AlternativePerkId) <= 0
                        ? perk.Id
                        : perk.AlternativePerkId;
                    string second = string.Equals(first, perk.Id, StringComparison.Ordinal)
                        ? perk.AlternativePerkId
                        : perk.Id;
                    string pairKey = first + "|" + second;
                    if (reportedConflictPairs.Add(pairKey))
                    {
                        errors.Add(new ValidationError(
                            PlanMessageCodes.ErrBothAlternatives,
                            new Dictionary<string, string>(StringComparer.Ordinal)
                            {
                                ["PERK_A"] = first,
                                ["PERK_B"] = second
                            }));
                    }
                }
            }
        }
    }
}

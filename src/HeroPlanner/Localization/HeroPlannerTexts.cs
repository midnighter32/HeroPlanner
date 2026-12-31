using System;
using System.Collections.Generic;
using System.Globalization;
using HeroPlanner.Core.Calculation;
using HeroPlanner.Core.Models;
using HeroPlanner.Core.Serialization;
using TaleWorlds.Core;
using TaleWorlds.Localization;

namespace HeroPlanner.Localization
{
    public static class HeroPlannerTexts
    {
        private static readonly Dictionary<string, string> CodeAliases =
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                [PlanMessageCodes.ErrPlanEmpty] = "str_coop_heroplanner_empty_plan_error",
                [PlanMessageCodes.ErrAccessDenied] = "str_coop_heroplanner_access_denied",
                [PlanMessageCodes.ErrStaleRevision] = "str_coop_heroplanner_stale_revision",
                [PlanMessageCodes.ErrUnknownAttribute] = "str_coop_heroplanner_err_unknown_id",
                [PlanMessageCodes.ErrUnknownSkill] = "str_coop_heroplanner_err_unknown_id",
                [PlanMessageCodes.ErrUnknownPerk] = "str_coop_heroplanner_err_unknown_id",
                [PlanMessageCodes.ErrAttributeLimit] = "str_coop_heroplanner_err_exceeds_limit",
                [PlanMessageCodes.ErrFocusLimit] = "str_coop_heroplanner_err_exceeds_limit",
                [PlanMessageCodes.ErrBranchSkillMissing] = "str_coop_heroplanner_err_branch_missing_skill",
                [PlanMessageCodes.ErrBuildHasSkillId] = "str_coop_heroplanner_err_build_has_skill",
                [PlanMessageCodes.ErrPlanJsonInvalid] = "str_coop_heroplanner_err_parse_failed",
                [PlanMessageCodes.ErrImportCorrupted] = "str_coop_heroplanner_err_parse_failed",
                [PlanMessageCodes.ErrLibraryCorrupted] = "str_coop_heroplanner_err_parse_failed",
                [PlanMessageCodes.ErrImportVersion] = "str_coop_heroplanner_err_unknown_version",
                [PlanMessageCodes.ErrLibraryVersion] = "str_coop_heroplanner_err_unknown_version",
                [PlanMessageCodes.ErrTemplateNameEmpty] = "str_coop_heroplanner_err_name_empty",
                [PlanMessageCodes.ErrTemplateNameConflict] = "str_coop_heroplanner_name_conflict_body",
                [PlanMessageCodes.ErrIoFailure] = "str_coop_heroplanner_err_io_failed",
                [PlanMessageCodes.ErrPlanHasUnknownIds] = "str_coop_heroplanner_unknown_ids_warning",
                [PlanMessageCodes.ErrPlanCorrupted] = "str_coop_heroplanner_corrupted_state",
                [PlanMessageCodes.ErrInsufficientGold] = "str_coop_heroplanner_reset_insufficient_gold"
            };

        private static readonly Dictionary<string, string> FallbackTexts =
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                [PlanMessageCodes.ErrPlanNull] = "Plan is missing.",
                [PlanMessageCodes.ErrInvalidSpendMode] = "Invalid spend mode: {MODE}",
                [PlanMessageCodes.ErrResetSkillsEmpty] = "No skill branches were selected for reset.",
                [PlanMessageCodes.ErrResetNoOwnedPerks] = "Selected skill '{ID}' has no owned perks to reset.",
                [PlanMessageCodes.ErrQuoteNotFoundOrExpired] = "Reset quote expired or was already used. Please review a new quote.",
                [PlanMessageCodes.ErrQuoteActorChanged] = "Paying hero changed since the quote was generated. Please review a new quote.",
                [PlanMessageCodes.ErrResetExecutionFailed] = "Paid perk reset could not be completed.",
                [PlanMessageCodes.ErrExecutionPerkFailed] = "Automatic perk selection did not apply.",
                [PlanMessageCodes.ErrExecutionAttributeFailed] = "Automatic attribute increase did not apply.",
                [PlanMessageCodes.ErrExecutionFocusFailed] = "Automatic focus increase did not apply.",
                [PlanMessageCodes.ErrTemplateNotFound] = "Template was not found.",
                [PlanMessageCodes.ErrTemplateInvalidKind] = "Unsupported template kind: {KIND}",
                ["str_coop_heroplanner_coop_blocked"] = "HeroPlanner disabled: Coop v0.1.9 integration unavailable ({REASON})."
            };

        public static TextObject GetTextObject(string code, IReadOnlyDictionary<string, string> args = null)
        {
            if (string.IsNullOrEmpty(code))
            {
                return TextObject.GetEmpty();
            }

            string resolvedCode = ResolveCode(code);
            TextObject textObject = TryFindGameText(resolvedCode);
            if (textObject == null && !string.Equals(resolvedCode, code, StringComparison.Ordinal))
            {
                textObject = TryFindGameText(code);
            }

            if (textObject == null)
            {
                string fallback = ResolveFallback(code, resolvedCode);
                textObject = new TextObject("{=" + resolvedCode + "}" + fallback);
            }

            if (args != null && args.Count > 0)
            {
                var expandedArgs = ExpandAliasArguments(code, args);
                foreach (var kvp in expandedArgs)
                {
                    if (!string.IsNullOrEmpty(kvp.Key))
                    {
                        textObject.SetTextVariable(kvp.Key, kvp.Value ?? string.Empty);
                    }
                }
            }

            return textObject;
        }

        public static string Localize(string code, IReadOnlyDictionary<string, string> args = null)
        {
            if (string.IsNullOrEmpty(code))
            {
                return string.Empty;
            }

            return GetTextObject(code, args).ToString();
        }

        public static string FormatError(
            string code,
            IReadOnlyDictionary<string, string> args = null,
            GameCatalog catalog = null)
        {
            if (string.IsNullOrEmpty(code))
            {
                return string.Empty;
            }

            if (args == null || args.Count == 0 || catalog == null)
            {
                return Localize(code, args);
            }

            var resolvedArgs = new Dictionary<string, string>(args.Count, StringComparer.Ordinal);
            foreach (var kvp in args)
            {
                resolvedArgs[kvp.Key] = ResolveCatalogDisplayNameIfIdArg(kvp.Key, kvp.Value, catalog);
            }

            return Localize(code, resolvedArgs);
        }

        public static string FormatHistoryEntry(PlanHistoryEntry entry, GameCatalog catalog)
        {
            if (entry == null)
            {
                return string.Empty;
            }

            string reason = FormatHistoryReason(entry.ReasonCode, entry.MetricOrPrice);
            string target = ResolveHistoryTargetName(entry.ActionKind, entry.TargetId, catalog);

            switch (entry.ActionKind)
            {
                case HistoryActionKind.Perk:
                    return Localize("str_coop_heroplanner_hist_perk", new Dictionary<string, string>(StringComparer.Ordinal)
                    {
                        ["TARGET"] = target,
                        ["REASON"] = reason
                    });

                case HistoryActionKind.Attribute:
                    return Localize("str_coop_heroplanner_hist_attr", new Dictionary<string, string>(StringComparer.Ordinal)
                    {
                        ["TARGET"] = target,
                        ["BEFORE"] = entry.BeforeValue.ToString(CultureInfo.CurrentCulture),
                        ["AFTER"] = entry.AfterValue.ToString(CultureInfo.CurrentCulture),
                        ["REASON"] = reason
                    });

                case HistoryActionKind.Focus:
                    return Localize("str_coop_heroplanner_hist_focus", new Dictionary<string, string>(StringComparer.Ordinal)
                    {
                        ["TARGET"] = target,
                        ["BEFORE"] = entry.BeforeValue.ToString(CultureInfo.CurrentCulture),
                        ["AFTER"] = entry.AfterValue.ToString(CultureInfo.CurrentCulture),
                        ["REASON"] = reason
                    });

                case HistoryActionKind.ResetBranch:
                    return Localize("str_coop_heroplanner_hist_reset", new Dictionary<string, string>(StringComparer.Ordinal)
                    {
                        ["TARGET"] = target,
                        ["PRICE"] = ((int)Math.Round(entry.MetricOrPrice)).ToString(CultureInfo.CurrentCulture),
                        ["REASON"] = reason
                    });

                default:
                    return target;
            }
        }

        public static string FormatHistoryReason(HistoryReasonCode reasonCode, double metricOrPrice)
        {
            switch (reasonCode)
            {
                case HistoryReasonCode.Ordered:
                    return Localize("str_coop_heroplanner_reason_ordered");

                case HistoryReasonCode.SmartLowestFactor:
                    return Localize("str_coop_heroplanner_reason_smart_focus", new Dictionary<string, string>(StringComparer.Ordinal)
                    {
                        ["VALUE"] = metricOrPrice.ToString("0.00", CultureInfo.CurrentCulture)
                    });

                case HistoryReasonCode.SmartHighestGain:
                    return Localize("str_coop_heroplanner_reason_smart_attr", new Dictionary<string, string>(StringComparer.Ordinal)
                    {
                        ["VALUE"] = metricOrPrice.ToString("0.00", CultureInfo.CurrentCulture)
                    });

                case HistoryReasonCode.PlannedPerk:
                    return Localize("str_coop_heroplanner_reason_planned_perk");

                case HistoryReasonCode.ConfirmedReset:
                    return Localize("str_coop_heroplanner_reason_confirmed_reset");

                default:
                    return reasonCode.ToString();
            }
        }

        public static string FormatBonus(PerkBonusEffect bonus, GameCatalog catalog, bool isLoss = false)
        {
            if (bonus == null)
            {
                return string.Empty;
            }

            string targetName = bonus.Kind == PerkBonusKind.Attribute
                ? catalog?.GetAttribute(bonus.TargetId)?.DisplayName ?? bonus.TargetId
                : catalog?.GetSkill(bonus.TargetId)?.DisplayName ?? bonus.TargetId;

            int signedDelta = isLoss ? -Math.Abs(bonus.Delta) : Math.Abs(bonus.Delta);
            string sign = signedDelta >= 0 ? "+" : string.Empty;
            return sign + signedDelta.ToString(CultureInfo.CurrentCulture) + " " + targetName;
        }

        public static string FormatBonus(PerkBonusDto bonus, GameCatalog catalog, bool isLoss = false)
        {
            if (bonus == null)
            {
                return string.Empty;
            }

            var effect = new PerkBonusEffect((PerkBonusKind)bonus.Kind, bonus.TargetId ?? string.Empty, bonus.Delta);
            return FormatBonus(effect, catalog, isLoss);
        }

        public static string FormatBonusList(IEnumerable<PerkBonusEffect> bonuses, GameCatalog catalog, bool isLoss = false)
        {
            if (bonuses == null)
            {
                return string.Empty;
            }

            var parts = new List<string>();
            foreach (var bonus in bonuses)
            {
                if (bonus != null)
                {
                    parts.Add(FormatBonus(bonus, catalog, isLoss));
                }
            }

            return string.Join(", ", parts);
        }

        public static string FormatBonusList(IEnumerable<PerkBonusDto> bonuses, GameCatalog catalog, bool isLoss = false)
        {
            if (bonuses == null)
            {
                return string.Empty;
            }

            var parts = new List<string>();
            foreach (var bonus in bonuses)
            {
                if (bonus != null && !string.IsNullOrEmpty(bonus.TargetId))
                {
                    parts.Add(FormatBonus(bonus, catalog, isLoss));
                }
            }

            return string.Join(", ", parts);
        }

        private static TextObject TryFindGameText(string code)
        {
            try
            {
                if (GameTexts._gameTextManager != null &&
                    GameTexts.TryGetText(code, out TextObject found) &&
                    found != null)
                {
                    return found;
                }
            }
            catch
            {
                // Fall back gracefully when GameTexts is unavailable during early startup or tests.
            }

            return null;
        }

        private static string ResolveCode(string code)
        {
            return CodeAliases.TryGetValue(code, out string mapped) ? mapped : code;
        }

        private static string ResolveFallback(string originalCode, string resolvedCode)
        {
            if (FallbackTexts.TryGetValue(originalCode, out string fallback))
            {
                return fallback;
            }

            if (FallbackTexts.TryGetValue(resolvedCode, out fallback))
            {
                return fallback;
            }

            return originalCode;
        }

        private static Dictionary<string, string> ExpandAliasArguments(
            string originalCode,
            IReadOnlyDictionary<string, string> args)
        {
            var result = new Dictionary<string, string>(args.Count + 4, StringComparer.Ordinal);
            foreach (var kvp in args)
            {
                result[kvp.Key] = kvp.Value ?? string.Empty;
            }

            if (string.Equals(originalCode, PlanMessageCodes.ErrUnknownAttribute, StringComparison.Ordinal) ||
                string.Equals(originalCode, PlanMessageCodes.ErrUnknownSkill, StringComparison.Ordinal) ||
                string.Equals(originalCode, PlanMessageCodes.ErrUnknownPerk, StringComparison.Ordinal))
            {
                if (!result.ContainsKey("VALUE") && result.TryGetValue("ID", out string id))
                {
                    result["VALUE"] = id;
                }
            }
            else if (string.Equals(originalCode, PlanMessageCodes.ErrAttributeLimit, StringComparison.Ordinal) ||
                     string.Equals(originalCode, PlanMessageCodes.ErrFocusLimit, StringComparison.Ordinal))
            {
                if (result.TryGetValue("TARGET", out string targetVal) && !result.ContainsKey("VALUE"))
                {
                    result["VALUE"] = targetVal;
                }

                if (result.TryGetValue("ID", out string id))
                {
                    result["TARGET"] = id;
                }
            }
            else if (string.Equals(originalCode, PlanMessageCodes.ErrBothAlternatives, StringComparison.Ordinal))
            {
                if (!result.ContainsKey("PERK1") && result.TryGetValue("PERK_A", out string perkA))
                {
                    result["PERK1"] = perkA;
                }

                if (!result.ContainsKey("PERK2") && result.TryGetValue("PERK_B", out string perkB))
                {
                    result["PERK2"] = perkB;
                }
            }
            else if (string.Equals(originalCode, PlanMessageCodes.ErrPerkWrongSkill, StringComparison.Ordinal))
            {
                if (!result.ContainsKey("PERK") && result.TryGetValue("PERK_ID", out string perkId))
                {
                    result["PERK"] = perkId;
                }

                if (!result.ContainsKey("SKILL"))
                {
                    if (result.TryGetValue("EXPECTED_SKILL_ID", out string expectedSkill))
                    {
                        result["SKILL"] = expectedSkill;
                    }
                    else if (result.TryGetValue("SKILL_ID", out string skillId))
                    {
                        result["SKILL"] = skillId;
                    }
                }
            }
            else if (string.Equals(originalCode, PlanMessageCodes.ErrImportVersion, StringComparison.Ordinal) ||
                     string.Equals(originalCode, PlanMessageCodes.ErrLibraryVersion, StringComparison.Ordinal))
            {
                if (!result.ContainsKey("VALUE") && result.TryGetValue("VERSION", out string ver))
                {
                    result["VALUE"] = ver;
                }
            }
            else if (string.Equals(originalCode, PlanMessageCodes.ErrPlanJsonInvalid, StringComparison.Ordinal) ||
                     string.Equals(originalCode, PlanMessageCodes.ErrImportCorrupted, StringComparison.Ordinal) ||
                     string.Equals(originalCode, PlanMessageCodes.ErrLibraryCorrupted, StringComparison.Ordinal))
            {
                if (!result.ContainsKey("REASON"))
                {
                    result["REASON"] = originalCode;
                }
            }

            return result;
        }

        private static string ResolveHistoryTargetName(HistoryActionKind kind, string targetId, GameCatalog catalog)
        {
            if (string.IsNullOrEmpty(targetId) || catalog == null)
            {
                return targetId ?? string.Empty;
            }

            switch (kind)
            {
                case HistoryActionKind.Perk:
                    return catalog.GetPerk(targetId)?.DisplayName ?? targetId;

                case HistoryActionKind.Attribute:
                    return catalog.GetAttribute(targetId)?.DisplayName ?? targetId;

                case HistoryActionKind.Focus:
                case HistoryActionKind.ResetBranch:
                    return catalog.GetSkill(targetId)?.DisplayName ?? targetId;

                default:
                    return targetId;
            }
        }

        private static string ResolveCatalogDisplayNameIfIdArg(string key, string value, GameCatalog catalog)
        {
            if (string.IsNullOrEmpty(value))
            {
                return string.Empty;
            }

            switch (key)
            {
                case "PERK":
                case "PERK1":
                case "PERK2":
                case "PERK_A":
                case "PERK_B":
                case "PERK_ID":
                    return catalog.GetPerk(value)?.DisplayName ?? value;

                case "SKILL":
                case "SKILL_ID":
                case "EXPECTED_SKILL_ID":
                    return catalog.GetSkill(value)?.DisplayName ?? value;

                case "ID":
                    return catalog.GetAttribute(value)?.DisplayName
                        ?? catalog.GetSkill(value)?.DisplayName
                        ?? catalog.GetPerk(value)?.DisplayName
                        ?? value;

                default:
                    return value;
            }
        }
    }
}

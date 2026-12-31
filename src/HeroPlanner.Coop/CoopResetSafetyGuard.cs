using System;
using System.Reflection;
using GameInterface;
using HarmonyLib;
using Helpers;
using HeroPlanner.Contracts;
using TaleWorlds.CampaignSystem;
using TaleWorlds.Core;

namespace HeroPlanner.Coop
{
    /// <summary>
    /// Verifies that Coop's GameInterface Harmony prefix patch on
    /// <see cref="PerkHelper.ClearPerksForSkill(Hero, SkillObject)"/> is active before
    /// allowing paid perk resets in Coop (preventing vanilla PartyBase.MainParty access on headless servers).
    /// </summary>
    public sealed class CoopResetSafetyGuard : IResetSafetyGuard
    {
        private const string GameInterfaceAssemblyName = "GameInterface";

        private static readonly MethodInfo ClearPerksForSkillMethod =
            typeof(PerkHelper).GetMethod(
                nameof(PerkHelper.ClearPerksForSkill),
                BindingFlags.Public | BindingFlags.Static,
                binder: null,
                types: new[] { typeof(Hero), typeof(SkillObject) },
                modifiers: null);

        private static readonly Assembly GameInterfaceAssembly = typeof(ContainerProvider).Assembly;

        public bool IsPaidResetSafe(out string reason)
        {
            if (ClearPerksForSkillMethod == null)
            {
                reason = "Helpers.PerkHelper.ClearPerksForSkill(Hero, SkillObject) could not be resolved.";
                return false;
            }

            HarmonyLib.Patches patchInfo = Harmony.GetPatchInfo(ClearPerksForSkillMethod);
            if (patchInfo?.Prefixes != null)
            {
                for (int i = 0; i < patchInfo.Prefixes.Count; i++)
                {
                    Patch prefix = patchInfo.Prefixes[i];
                    Assembly declaringAssembly = prefix?.PatchMethod?.DeclaringType?.Assembly;
                    if (declaringAssembly == null)
                    {
                        continue;
                    }

                    if (ReferenceEquals(declaringAssembly, GameInterfaceAssembly) ||
                        string.Equals(
                            declaringAssembly.GetName().Name,
                            GameInterfaceAssemblyName,
                            StringComparison.OrdinalIgnoreCase))
                    {
                        reason = null;
                        return true;
                    }
                }
            }

            reason = "Coop GameInterface Harmony prefix patch for Helpers.PerkHelper.ClearPerksForSkill is not active; paid perk reset is blocked for server safety.";
            return false;
        }
    }
}

using HarmonyLib;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.CampaignBehaviors;

namespace HeroPlanner.Patches
{
    /// <summary>
    /// Suppresses vanilla CharacterDevelopmentCampaignBehavior automatic stat/perk allocation
    /// ONLY when a hero has an active, valid, eligible HeroPlanner plan.
    /// Never flips false to true, never touches AutoAllocateClanMemberPerks,
    /// and never suppresses NPC development when a hero leaves to an NPC clan.
    /// </summary>
    [HarmonyPatch(typeof(CharacterDevelopmentCampaignBehavior), "ShouldDevelopCharacterStats", new[] { typeof(Hero) })]
    internal static class CharacterDevelopmentPatches
    {
        [HarmonyPostfix]
        private static void Postfix([HarmonyArgument(0)] Hero hero, ref bool __result)
        {
            if (!__result || hero == null)
            {
                return;
            }

            var behavior = TaleWorlds.CampaignSystem.Campaign.Current?.GetCampaignBehavior<HeroPlanCampaignBehavior>();
            if (behavior != null && behavior.ShouldSuppressVanillaAutoDevelop(hero))
            {
                __result = false;
            }
        }
    }
}

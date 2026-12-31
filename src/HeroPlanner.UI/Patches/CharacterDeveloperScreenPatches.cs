using System;
using System.Reflection;
using HarmonyLib;
using HeroPlanner.Localization;
using HeroPlanner.UI.Controller;
using SandBox.GauntletUI;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.ViewModelCollection.CharacterDeveloper;
using TaleWorlds.CampaignSystem.ViewModelCollection.CharacterDeveloper.PerkSelection;
using TaleWorlds.Library;
using TaleWorlds.MountAndBlade.GauntletUI.Widgets.CharacterDeveloper;

namespace HeroPlanner.UI.Patches
{
    /// <summary>
    /// Harmony patches hooking GauntletCharacterDeveloperScreen lifecycle/input and guarding vanilla manual point
    /// actions against stale manual edits or concurrent in-flight HeroPlanner mutations.
    /// </summary>
    internal static class CharacterDeveloperScreenPatches
    {
        public static void ApplyAll(Harmony harmony)
        {
            if (harmony == null)
            {
                throw new ArgumentNullException(nameof(harmony));
            }

            Type screenType = typeof(GauntletCharacterDeveloperScreen);

            // Explicit IGameStateListener interface methods verified in SandBox.GauntletUI.dll
            PatchMethod(
                harmony,
                screenType,
                "TaleWorlds.Core.IGameStateListener.OnActivate",
                postfix: nameof(OnScreenActivatePostfix));

            PatchMethod(
                harmony,
                screenType,
                "TaleWorlds.Core.IGameStateListener.OnDeactivate",
                prefix: nameof(OnScreenDeactivatePrefix));

            PatchMethod(
                harmony,
                screenType,
                "TaleWorlds.Core.IGameStateListener.OnFinalize",
                prefix: nameof(OnScreenFinalizePrefix));

            PatchMethod(
                harmony,
                screenType,
                "OnFrameTick",
                prefix: nameof(OnScreenFrameTickPrefix),
                postfix: nameof(OnScreenFrameTickPostfix),
                parameterTypes: new[] { typeof(float) });

            // Vanilla manual-edit / pending-save / stale-manual protection
            PatchMethod(
                harmony,
                typeof(CharacterDeveloperVM),
                nameof(CharacterDeveloperVM.ApplyAllChanges),
                prefix: nameof(ApplyAllChangesPrefix));

            PatchMethod(
                harmony,
                typeof(CharacterDeveloperVM),
                nameof(CharacterDeveloperVM.ExecuteDone),
                prefix: nameof(ExecuteDonePrefix));

            PatchMethod(
                harmony,
                typeof(CharacterDeveloperHeroItemVM),
                nameof(CharacterDeveloperHeroItemVM.ApplyChanges),
                prefix: nameof(HeroApplyChangesPrefix),
                postfix: nameof(HeroApplyChangesPostfix));

            PatchMethod(
                harmony,
                typeof(SkillVM),
                nameof(SkillVM.ExecuteAddFocus),
                prefix: nameof(SkillExecuteAddFocusPrefix));

            PatchMethod(
                harmony,
                typeof(CharacterAttributeItemVM),
                nameof(CharacterAttributeItemVM.ExecuteAddAttributePoint),
                prefix: nameof(AttributeExecuteAddPointPrefix));

            PatchMethod(
                harmony,
                typeof(PerkSelectionVM),
                nameof(PerkSelectionVM.ApplySelectedPerks),
                prefix: nameof(PerkSelectionApplyPrefix));

            PatchMethod(
                harmony,
                typeof(PerkSelectionVM),
                "OnSelectPerk",
                prefix: nameof(PerkSelectionApplyPrefix),
                parameterTypes: new[] { typeof(PerkVM) });

            PatchMethod(
                harmony,
                typeof(PerkSelectionVM),
                "OnSelectPerk",
                prefix: nameof(PerkSelectionApplyPrefix),
                parameterTypes: new[] { typeof(PerkSelectionItemVM) });

            // Keep native planned/conflict perk shield tint alive whenever vanilla refreshes PerkItemButtonWidget visuals
            PatchMethod(
                harmony,
                typeof(PerkItemButtonWidget),
                "UpdatePerkStateVisual",
                postfix: nameof(PerkWidgetUpdateVisualPostfix),
                parameterTypes: new[] { typeof(int) });
        }

        private static void PatchMethod(
            Harmony harmony,
            Type targetType,
            string methodName,
            string prefix = null,
            string postfix = null,
            Type[] parameterTypes = null)
        {
            MethodInfo original = parameterTypes == null
                ? AccessTools.Method(targetType, methodName)
                : AccessTools.Method(targetType, methodName, parameterTypes);

            if (original == null)
            {
                UiHost.ActiveRuntime?.LogWarning(
                    "HeroPlanner.UI could not find patch target " + targetType.FullName + "::" + methodName);
                return;
            }

            HarmonyMethod prefixMethod = prefix != null
                ? new HarmonyMethod(typeof(CharacterDeveloperScreenPatches), prefix)
                : null;
            HarmonyMethod postfixMethod = postfix != null
                ? new HarmonyMethod(typeof(CharacterDeveloperScreenPatches), postfix)
                : null;

            harmony.Patch(original, prefix: prefixMethod, postfix: postfixMethod);
        }

        private static void OnScreenActivatePostfix(GauntletCharacterDeveloperScreen __instance)
        {
            try
            {
                UiHost.AttachScreen(__instance);
            }
            catch (Exception ex)
            {
                UiHost.ActiveRuntime?.LogError("Error attaching HeroPlanner UI to CharacterDeveloperScreen.", ex);
            }
        }

        private static void OnScreenDeactivatePrefix(GauntletCharacterDeveloperScreen __instance)
        {
            try
            {
                UiHost.DetachScreen(__instance);
            }
            catch (Exception ex)
            {
                UiHost.ActiveRuntime?.LogError("Error detaching HeroPlanner UI on screen deactivate.", ex);
            }
        }

        private static void OnScreenFinalizePrefix(GauntletCharacterDeveloperScreen __instance)
        {
            try
            {
                UiHost.DetachScreen(__instance);
            }
            catch (Exception ex)
            {
                UiHost.ActiveRuntime?.LogError("Error detaching HeroPlanner UI on screen finalize.", ex);
            }
        }

        private static bool OnScreenFrameTickPrefix(GauntletCharacterDeveloperScreen __instance, float dt)
        {
            CharacterDeveloperController controller = UiHost.GetController(__instance);
            if (controller != null && controller.IsModalInputCaptured)
            {
                try
                {
                    controller.OnModalFrameTick(dt);
                }
                catch (Exception ex)
                {
                    UiHost.ActiveRuntime?.LogError("Error during HeroPlanner modal frame tick.", ex);
                }

                // Prevent vanilla Exit/Confirm/Reset/Tab hotkeys from reaching CharacterDeveloper while modal is open
                return false;
            }

            return true;
        }

        private static void OnScreenFrameTickPostfix(GauntletCharacterDeveloperScreen __instance, float dt)
        {
            CharacterDeveloperController controller = UiHost.GetController(__instance);
            if (controller == null || controller.IsModalInputCaptured)
            {
                return;
            }

            try
            {
                controller.OnNormalFrameTick(dt);
            }
            catch (Exception ex)
            {
                UiHost.ActiveRuntime?.LogError("Error during HeroPlanner overlay frame tick.", ex);
            }
        }

        private static bool ExecuteDonePrefix(CharacterDeveloperVM __instance)
        {
            return ValidateVanillaApplyAllowed(__instance);
        }

        private static bool ApplyAllChangesPrefix(CharacterDeveloperVM __instance)
        {
            return ValidateVanillaApplyAllowed(__instance);
        }

        private static bool HeroApplyChangesPrefix(CharacterDeveloperHeroItemVM __instance)
        {
            CharacterDeveloperController controller = UiHost.ActiveController;
            if (controller == null || __instance == null)
            {
                return true;
            }

            Hero hero = __instance.Hero;
            if (hero == null)
            {
                return true;
            }

            if (controller.IsMutatingRequestInFlightForHero(hero))
            {
                ShowPendingSaveNotice();
                return false;
            }

            if (__instance.IsThereAnyChanges() && controller.IsHeroStaleManual(hero))
            {
                controller.PromptRefreshStaleHero(controller.Screen?._dataSource, hero);
                return false;
            }

            return true;
        }

        private static void HeroApplyChangesPostfix(CharacterDeveloperHeroItemVM __instance)
        {
            CharacterDeveloperController controller = UiHost.ActiveController;
            if (controller != null && __instance?.Hero != null)
            {
                controller.OnVanillaHeroApplied(__instance.Hero);
            }
        }

        private static bool SkillExecuteAddFocusPrefix(SkillVM __instance)
        {
            CharacterDeveloperController controller = UiHost.ActiveController;
            Hero hero = __instance?._heroItem?.Hero;
            if (controller != null && hero != null && controller.IsMutatingRequestInFlightForHero(hero))
            {
                ShowPendingSaveNotice();
                return false;
            }

            return true;
        }

        private static bool AttributeExecuteAddPointPrefix(CharacterAttributeItemVM __instance)
        {
            CharacterDeveloperController controller = UiHost.ActiveController;
            Hero hero = __instance?._hero;
            if (controller != null && hero != null && controller.IsMutatingRequestInFlightForHero(hero))
            {
                ShowPendingSaveNotice();
                return false;
            }

            return true;
        }

        private static bool PerkSelectionApplyPrefix(PerkSelectionVM __instance)
        {
            CharacterDeveloperController controller = UiHost.ActiveController;
            Hero hero = __instance?._developer?.Hero;
            if (controller != null && hero != null && controller.IsMutatingRequestInFlightForHero(hero))
            {
                ShowPendingSaveNotice();
                return false;
            }

            return true;
        }

        private static bool ValidateVanillaApplyAllowed(CharacterDeveloperVM vm)
        {
            CharacterDeveloperController controller = UiHost.ActiveController;
            if (controller == null || vm == null)
            {
                return true;
            }

            if (controller.IsModalInputCaptured)
            {
                return false;
            }

            if (controller.IsMutatingRequestInFlight)
            {
                ShowPendingSaveNotice();
                return false;
            }

            var heroList = vm._heroList;
            if (heroList != null)
            {
                for (int i = 0; i < heroList.Count; i++)
                {
                    CharacterDeveloperHeroItemVM item = heroList[i];
                    if (item?.Hero != null && item.IsThereAnyChanges() && controller.IsHeroStaleManual(item.Hero))
                    {
                        controller.PromptRefreshStaleHero(vm, item.Hero);
                        return false;
                    }
                }
            }

            return true;
        }

        private static void PerkWidgetUpdateVisualPostfix(PerkItemButtonWidget __instance)
        {
            try
            {
                UiHost.ActiveController?.OnVanillaPerkVisualUpdated(__instance);
            }
            catch (Exception ex)
            {
                UiHost.ActiveRuntime?.LogWarning("Error reapplying HeroPlanner perk visual: " + ex.Message);
            }
        }

        private static void ShowPendingSaveNotice()
        {
            InformationManager.DisplayMessage(new InformationMessage(
                HeroPlannerTexts.Localize("str_coop_heroplanner_pending_save"),
                Color.FromUint(0xFF439EFF)));
        }
    }
}

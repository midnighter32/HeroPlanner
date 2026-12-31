using System;
using Autofac;
using Common;
using Common.Messaging;
using Common.Network;
using Common.Serialization;
using GameInterface;
using GameInterface.Services.Clans;
using GameInterface.Services.ObjectManager;
using GameInterface.Services.Players;
using HeroPlanner.Contracts;
using HeroPlanner.Coop.Messages;
using HeroPlanner.Execution;
using TaleWorlds.Library;

namespace HeroPlanner.Coop
{
    internal static class CoopBridgeLog
    {
        public static void Warning(string message)
        {
            Print("[HeroPlanner.Coop][WARN] " + (message ?? string.Empty), Debug.DebugColor.Yellow);
        }

        public static void Error(string message, Exception ex = null)
        {
            string full = "[HeroPlanner.Coop][ERROR] " + (message ?? string.Empty);
            if (ex != null)
            {
                full += Environment.NewLine + ex;
            }

            Print(full, Debug.DebugColor.Red);
        }

        private static void Print(string text, Debug.DebugColor color)
        {
            try
            {
                Debug.Print(text, 0, color);
            }
            catch
            {
                // Logging must never crash gameplay or headless startup.
            }
        }
    }

    /// <summary>
    /// Dynamic entry point loaded by HeroPlanner.SubModule when the Coop module is active.
    /// Attaches Coop integration strictly when ContainerProvider reports an active Coop container.
    /// Fails closed on any version mismatch, DI resolution failure, or missing message registration.
    /// </summary>
    public sealed class CoopSessionActivator : ICoopBridgeEntryPoint
    {
        public static readonly Version SupportedCoopVersion = new Version(0, 1, 9);

        public CoopSessionActivator()
        {
        }

        public bool TryAttachSession(
            HeroPlanManager manager,
            out IHeroPlannerSession session,
            out IHeroEligibilityProvider eligibilityProvider,
            out IResetSafetyGuard resetSafetyGuard,
            out bool isCoopSessionActive,
            out string diagnosticError)
        {
            session = null;
            eligibilityProvider = null;
            resetSafetyGuard = null;
            isCoopSessionActive = false;
            diagnosticError = null;

            if (manager == null)
            {
                diagnosticError = "HeroPlanManager instance is null.";
                return false;
            }

            if (!ContainerProvider.TryGetContainer(out ILifetimeScope container) || container == null)
            {
                isCoopSessionActive = false;
                return false;
            }

            isCoopSessionActive = true;

            try
            {
                Version coopVersion = ModInformation.Version;
                if (coopVersion == null ||
                    coopVersion.Major != SupportedCoopVersion.Major ||
                    coopVersion.Minor != SupportedCoopVersion.Minor ||
                    coopVersion.Build != SupportedCoopVersion.Build)
                {
                    diagnosticError =
                        "Unsupported Coop version '" +
                        (coopVersion != null ? coopVersion.ToString() : "null") +
                        "'. HeroPlanner.Coop requires Coop v" + SupportedCoopVersion + ".";
                    return false;
                }

                bool isServer = ModInformation.IsServer;
                bool isClient = ModInformation.IsClient;
                if (isServer == isClient)
                {
                    diagnosticError =
                        "Invalid Coop runtime role state (IsServer=" + isServer + ", IsClient=" + isClient + ").";
                    return false;
                }

                if (!TryResolveRequired<IMessageBroker>(out IMessageBroker messageBroker, out diagnosticError) ||
                    !TryResolveRequired<INetwork>(out INetwork network, out diagnosticError) ||
                    !TryResolveRequired<IObjectManager>(out IObjectManager objectManager, out diagnosticError) ||
                    !TryResolveRequired<IPlayerManager>(out IPlayerManager playerManager, out diagnosticError) ||
                    !TryResolveRequired<ICoopClanPermissions>(out ICoopClanPermissions clanPermissions, out diagnosticError))
                {
                    return false;
                }

                if (ContainerProvider.TryResolve<ISerializableTypeMapper>(out ISerializableTypeMapper typeMapper) &&
                    typeMapper != null)
                {
                    bool hasPlanRequest = typeMapper.TryGetId(typeof(PlanRequest), out _);
                    bool hasPlanResponse = typeMapper.TryGetId(typeof(PlanResponse), out _);
                    if (!hasPlanRequest || !hasPlanResponse)
                    {
                        diagnosticError =
                            "HeroPlanner Coop messages are not registered in Coop's ISerializableTypeMapper " +
                            "(PlanRequest=" + hasPlanRequest + ", PlanResponse=" + hasPlanResponse + "). " +
                            "Ensure HeroPlanner loads after Coop and HeroPlanner.Coop is preloaded before Coop serialization initializes.";
                        return false;
                    }
                }

                var coopEligibility = new CoopEligibilityProvider(objectManager, playerManager, clanPermissions);
                var coopResetGuard = new CoopResetSafetyGuard();
                var coopSession = new CoopSession(
                    manager,
                    messageBroker,
                    network,
                    objectManager,
                    playerManager,
                    coopEligibility,
                    isServer);

                eligibilityProvider = coopEligibility;
                resetSafetyGuard = coopResetGuard;
                session = coopSession;
                return true;
            }
            catch (Exception ex)
            {
                diagnosticError = "Failed to initialize Coop bridge: " + ex.Message;
                CoopBridgeLog.Error(diagnosticError, ex);
                return false;
            }
        }

        private static bool TryResolveRequired<T>(out T instance, out string diagnosticError) where T : class
        {
            if (ContainerProvider.TryResolve<T>(out instance) && instance != null)
            {
                diagnosticError = null;
                return true;
            }

            instance = null;
            diagnosticError =
                "Failed to resolve required Coop service '" + typeof(T).FullName + "' from ContainerProvider.";
            return false;
        }
    }
}

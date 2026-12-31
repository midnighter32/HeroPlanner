using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using HarmonyLib;
using HeroPlanner.Adapters;
using HeroPlanner.Contracts;
using HeroPlanner.Core.Calculation;
using HeroPlanner.Core.Models;
using HeroPlanner.Execution;
using HeroPlanner.Localization;
using HeroPlanner.Patches;
using TaleWorlds.CampaignSystem;
using TaleWorlds.Core;
using TaleWorlds.Library;
using TaleWorlds.ModuleManager;
using TaleWorlds.MountAndBlade;

namespace HeroPlanner
{
    internal static class HeroPlannerLog
    {
        public static void Info(string message)
        {
            Print("[HeroPlanner] " + (message ?? string.Empty), Debug.DebugColor.White);
        }

        public static void Warning(string message)
        {
            Print("[HeroPlanner][WARN] " + (message ?? string.Empty), Debug.DebugColor.Yellow);
        }

        public static void Error(string message, Exception ex = null)
        {
            string full = "[HeroPlanner][ERROR] " + (message ?? string.Empty);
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

    internal sealed class HeroPlannerRuntime : IHeroPlannerRuntime, IDisposable
    {
        private HeroPlanManager _attachedManager;
        private bool _disposed;

        public HeroPlannerRuntime(IHeroPlannerSession session, HeroPlanManager attachedManager)
        {
            Session = session ?? throw new ArgumentNullException(nameof(session));
            _attachedManager = attachedManager;
        }

        public IHeroPlannerSession Session { get; private set; }

        public HeroPlanManager Manager
        {
            get
            {
                if (_disposed)
                {
                    return null;
                }

                var behavior = TaleWorlds.CampaignSystem.Campaign.Current?.GetCampaignBehavior<HeroPlanCampaignBehavior>();
                return behavior?.Manager ?? _attachedManager;
            }
        }

        public bool IsBlocked => _disposed || Session == null || Session.IsBlocked;

        public string BlockDiagnostic
        {
            get
            {
                if (!IsBlocked || Session == null)
                {
                    return string.Empty;
                }

                var args = new Dictionary<string, string>(StringComparer.Ordinal)
                {
                    ["REASON"] = Session.BlockReasonDetail ?? string.Empty
                };
                return HeroPlannerTexts.Localize(Session.BlockReasonCode, args);
            }
        }

        public GameCatalog BuildCatalog()
        {
            return BannerlordCatalogAdapter.BuildCatalog();
        }

        public HeroSnapshot BuildHeroSnapshot(Hero hero)
        {
            if (hero == null)
            {
                return null;
            }

            string heroId = Session?.ResolveNetworkHeroId(hero);
            return BannerlordCatalogAdapter.BuildHeroSnapshot(hero, heroId);
        }

        public ILearningRateEvaluator CreateLearningEvaluator()
        {
            return new BannerlordLearningEvaluator();
        }

        public string Localize(string code, IReadOnlyDictionary<string, string> args = null)
        {
            return HeroPlannerTexts.Localize(code, args);
        }

        public void LogInfo(string message)
        {
            HeroPlannerLog.Info(message);
        }

        public void LogWarning(string message)
        {
            HeroPlannerLog.Warning(message);
        }

        public void LogError(string message, Exception ex = null)
        {
            HeroPlannerLog.Error(message, ex);
        }

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            _attachedManager = null;
            Session = null;
        }
    }

    public class SubModule : MBSubModuleBase
    {
        private const string HarmonyId = "HeroPlanner.CorePatches";
        private const string CoopModuleId = "Coop";
        private const string CoopBridgeAssemblyName = "HeroPlanner.Coop";
        private const string CoopBridgeTypeName = "HeroPlanner.Coop.CoopSessionActivator";
        private const string UiAssemblyName = "HeroPlanner.UI";
        private const string UiHostTypeName = "HeroPlanner.UI.UiHost";

        private Harmony _harmony;
        private IHeroPlannerSession _activeSession;
        private IHeroPlannerUiHost _uiHost;
        private HeroPlannerRuntime _runtime;
        private HeroPlanManager _attachedManager;

        /// <summary>
        /// Active runtime for the current campaign game only.
        /// Set in OnGameStart and always cleared in OnGameEnd; never stores HeroPlanCampaignBehavior in static state.
        /// </summary>
        public static IHeroPlannerRuntime ActiveRuntime { get; private set; }

        protected override void OnSubModuleLoad()
        {
            base.OnSubModuleLoad();

            try
            {
                _harmony = new Harmony(HarmonyId);
                _harmony.CreateClassProcessor(typeof(CharacterDevelopmentPatches)).Patch();
                HeroPlannerLog.Info("Core Harmony patches installed.");
            }
            catch (Exception ex)
            {
                HeroPlannerLog.Error("Failed to install HeroPlanner core Harmony patches.", ex);
            }

            // Preload HeroPlanner.Coop assembly when Coop module is active so Coop's
            // SerializableTypeMapper discovers our [ProtoContract] messages when building its table.
            // Session detection still happens strictly in OnGameStart via ContainerProvider.TryGetContainer.
            if (IsCoopModuleActive())
            {
                try
                {
                    LoadSiblingAssembly(CoopBridgeAssemblyName);
                    HeroPlannerLog.Info("Preloaded HeroPlanner.Coop assembly for Coop message discovery.");
                }
                catch (Exception ex)
                {
                    HeroPlannerLog.Warning("Could not preload HeroPlanner.Coop during OnSubModuleLoad: " + ex.Message);
                }
            }
        }

        protected override void OnGameStart(Game game, IGameStarter gameStarterObject)
        {
            base.OnGameStart(game, gameStarterObject);

            CleanupActiveSession();

            if (!(gameStarterObject is CampaignGameStarter campaignStarter))
            {
                return;
            }

            var behavior = new HeroPlanCampaignBehavior();
            campaignStarter.AddBehavior(behavior);

            IHeroPlannerSession session;
            IHeroEligibilityProvider eligibilityProvider;
            IResetSafetyGuard resetSafetyGuard;

            if (IsCoopModuleActive())
            {
                ResolveCoopOrSingleplayerSession(
                    behavior.Manager,
                    out session,
                    out eligibilityProvider,
                    out resetSafetyGuard);
            }
            else
            {
                CreateSingleplayerSession(
                    behavior.Manager,
                    out session,
                    out eligibilityProvider,
                    out resetSafetyGuard);
            }

            behavior.Manager.AttachSession(session, eligibilityProvider, resetSafetyGuard);

            _attachedManager = behavior.Manager;
            _activeSession = session;
            _runtime = new HeroPlannerRuntime(session, behavior.Manager);
            ActiveRuntime = _runtime;

            HeroPlannerLog.Info("Campaign session initialized in mode: " + session.Mode);

            if (session.CanUseUi)
            {
                TryInitializeUiHost(_runtime);
            }
        }

        public override void OnGameEnd(Game game)
        {
            CleanupActiveSession();
            base.OnGameEnd(game);
        }

        private void ResolveCoopOrSingleplayerSession(
            HeroPlanManager manager,
            out IHeroPlannerSession session,
            out IHeroEligibilityProvider eligibilityProvider,
            out IResetSafetyGuard resetSafetyGuard)
        {
            try
            {
                Assembly bridgeAssembly = LoadSiblingAssembly(CoopBridgeAssemblyName);
                ICoopBridgeEntryPoint entryPoint = CreateInstanceImplementing<ICoopBridgeEntryPoint>(
                    bridgeAssembly,
                    CoopBridgeTypeName);

                bool attached = entryPoint.TryAttachSession(
                    manager,
                    out IHeroPlannerSession coopSession,
                    out IHeroEligibilityProvider coopEligibility,
                    out IResetSafetyGuard coopResetGuard,
                    out bool isCoopSessionActive,
                    out string diagnosticError);

                if (!isCoopSessionActive)
                {
                    CreateSingleplayerSession(manager, out session, out eligibilityProvider, out resetSafetyGuard);
                    return;
                }

                if (attached && coopSession != null && coopEligibility != null && coopResetGuard != null)
                {
                    session = coopSession;
                    eligibilityProvider = coopEligibility;
                    resetSafetyGuard = coopResetGuard;
                    return;
                }

                string reason = string.IsNullOrEmpty(diagnosticError)
                    ? "Coop v0.1.9 bridge failed to attach."
                    : diagnosticError;
                HeroPlannerLog.Error("Blocking HeroPlanner for active Coop session: " + reason);
                CreateBlockedSession(reason, out session, out eligibilityProvider, out resetSafetyGuard);
            }
            catch (Exception ex)
            {
                string reason = "Failed to load " + CoopBridgeAssemblyName + ": " + ex.Message;
                HeroPlannerLog.Error("Blocking HeroPlanner because Coop module is active and bridge could not be initialized.", ex);
                CreateBlockedSession(reason, out session, out eligibilityProvider, out resetSafetyGuard);
            }
        }

        private static void CreateSingleplayerSession(
            HeroPlanManager manager,
            out IHeroPlannerSession session,
            out IHeroEligibilityProvider eligibilityProvider,
            out IResetSafetyGuard resetSafetyGuard)
        {
            session = new SingleplayerSession(manager);
            eligibilityProvider = SingleplayerEligibilityProvider.Instance;
            resetSafetyGuard = SingleplayerResetSafetyGuard.Instance;
        }

        private static void CreateBlockedSession(
            string diagnosticDetail,
            out IHeroPlannerSession session,
            out IHeroEligibilityProvider eligibilityProvider,
            out IResetSafetyGuard resetSafetyGuard)
        {
            bool canUseUi = CanLoadUiAssemblyOnCurrentProcess();
            session = new BlockedSession("str_coop_heroplanner_coop_blocked", diagnosticDetail, canUseUi);
            eligibilityProvider = BlockedEligibilityProvider.Instance;
            resetSafetyGuard = new BlockedResetSafetyGuard(diagnosticDetail);
        }

        private void TryInitializeUiHost(IHeroPlannerRuntime runtime)
        {
            try
            {
                Assembly uiAssembly = LoadSiblingAssembly(UiAssemblyName);
                IHeroPlannerUiHost host = CreateInstanceImplementing<IHeroPlannerUiHost>(
                    uiAssembly,
                    UiHostTypeName);
                host.Initialize(runtime);
                _uiHost = host;
                HeroPlannerLog.Info("HeroPlanner.UI host initialized.");
            }
            catch (Exception ex)
            {
                HeroPlannerLog.Error("Failed to initialize HeroPlanner.UI host.", ex);
            }
        }

        private void CleanupActiveSession()
        {
            ActiveRuntime = null;

            if (_uiHost != null)
            {
                try
                {
                    _uiHost.Dispose();
                }
                catch (Exception ex)
                {
                    HeroPlannerLog.Error("Error disposing HeroPlanner.UI host.", ex);
                }

                _uiHost = null;
            }

            if (_activeSession != null)
            {
                try
                {
                    _activeSession.Dispose();
                }
                catch (Exception ex)
                {
                    HeroPlannerLog.Error("Error disposing HeroPlanner session.", ex);
                }

                _activeSession = null;
            }

            if (_attachedManager != null)
            {
                try
                {
                    _attachedManager.DetachSession();
                }
                catch (Exception ex)
                {
                    HeroPlannerLog.Error("Error detaching HeroPlanManager session.", ex);
                }

                _attachedManager = null;
            }

            if (_runtime != null)
            {
                _runtime.Dispose();
                _runtime = null;
            }
        }

        private static bool IsCoopModuleActive()
        {
            try
            {
                return ModuleHelper.IsModuleActive(CoopModuleId);
            }
            catch
            {
                return false;
            }
        }

        private static bool CanLoadUiAssemblyOnCurrentProcess()
        {
            try
            {
                string[] args = Environment.GetCommandLineArgs();
                for (int i = 0; i < args.Length; i++)
                {
                    string arg = args[i];
                    if (string.Equals(arg, "/server", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(arg, "-server", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(arg, "--server", StringComparison.OrdinalIgnoreCase))
                    {
                        return false;
                    }
                }

                string baseDir = Path.GetDirectoryName(typeof(SubModule).Assembly.Location);
                if (string.IsNullOrEmpty(baseDir))
                {
                    return false;
                }

                return File.Exists(Path.Combine(baseDir, UiAssemblyName + ".dll"));
            }
            catch
            {
                return false;
            }
        }

        private static Assembly LoadSiblingAssembly(string assemblySimpleName)
        {
            Assembly[] loadedAssemblies = AppDomain.CurrentDomain.GetAssemblies();
            for (int i = 0; i < loadedAssemblies.Length; i++)
            {
                Assembly loaded = loadedAssemblies[i];
                if (string.Equals(loaded.GetName().Name, assemblySimpleName, StringComparison.OrdinalIgnoreCase))
                {
                    return loaded;
                }
            }

            string baseDir = Path.GetDirectoryName(typeof(SubModule).Assembly.Location);
            if (string.IsNullOrEmpty(baseDir))
            {
                throw new InvalidOperationException("Unable to determine HeroPlanner.dll directory.");
            }

            string dllPath = Path.Combine(baseDir, assemblySimpleName + ".dll");
            if (!File.Exists(dllPath))
            {
                throw new FileNotFoundException("Assembly not found next to HeroPlanner.dll: " + dllPath, dllPath);
            }

            return Assembly.LoadFrom(dllPath);
        }

        private static T CreateInstanceImplementing<T>(Assembly assembly, string preferredTypeName) where T : class
        {
            if (assembly == null)
            {
                throw new ArgumentNullException(nameof(assembly));
            }

            Type targetType = assembly.GetType(preferredTypeName, throwOnError: false);
            if (targetType == null || targetType.IsAbstract || !typeof(T).IsAssignableFrom(targetType))
            {
                Type[] types;
                try
                {
                    types = assembly.GetTypes();
                }
                catch (ReflectionTypeLoadException ex)
                {
                    types = ex.Types;
                }

                targetType = null;
                if (types != null)
                {
                    for (int i = 0; i < types.Length; i++)
                    {
                        Type candidate = types[i];
                        if (candidate != null &&
                            !candidate.IsAbstract &&
                            !candidate.IsInterface &&
                            typeof(T).IsAssignableFrom(candidate))
                        {
                            targetType = candidate;
                            break;
                        }
                    }
                }
            }

            if (targetType == null)
            {
                throw new TypeLoadException(
                    "Could not find concrete type implementing " + typeof(T).FullName + " in assembly " + assembly.GetName().Name + ".");
            }

            object instance = Activator.CreateInstance(targetType, nonPublic: true);
            if (!(instance is T typed))
            {
                throw new InvalidCastException("Type " + targetType.FullName + " does not implement " + typeof(T).FullName + ".");
            }

            return typed;
        }
    }
}

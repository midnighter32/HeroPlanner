using System;
using HarmonyLib;
using HeroPlanner.Contracts;
using HeroPlanner.UI.Controller;
using HeroPlanner.UI.Patches;
using SandBox.GauntletUI;

namespace HeroPlanner.UI
{
    /// <summary>
    /// Graphical client UI host dynamically loaded by HeroPlanner.SubModule only in singleplayer
    /// and on Coop clients (never on dedicated/headless Coop servers).
    /// </summary>
    public sealed class UiHost : IHeroPlannerUiHost
    {
        private const string HarmonyId = "HeroPlanner.UIPatches";

        private static readonly object SyncRoot = new object();
        private static IHeroPlannerRuntime _activeRuntime;
        private static CharacterDeveloperController _activeController;

        private Harmony _harmony;
        private bool _disposed;

        public UiHost()
        {
        }

        internal static IHeroPlannerRuntime ActiveRuntime
        {
            get
            {
                lock (SyncRoot)
                {
                    return _activeRuntime;
                }
            }
        }

        internal static CharacterDeveloperController ActiveController
        {
            get
            {
                lock (SyncRoot)
                {
                    return _activeController;
                }
            }
        }

        public void Initialize(IHeroPlannerRuntime runtime)
        {
            if (runtime == null)
            {
                throw new ArgumentNullException(nameof(runtime));
            }

            lock (SyncRoot)
            {
                if (_disposed)
                {
                    throw new ObjectDisposedException(nameof(UiHost));
                }

                DisposeControllerUnsafe();
                _activeRuntime = runtime;
            }

            _harmony = new Harmony(HarmonyId);
            CharacterDeveloperScreenPatches.ApplyAll(_harmony);
            runtime.LogInfo("HeroPlanner.UI Harmony patches installed.");
        }

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;

            if (_harmony != null)
            {
                try
                {
                    _harmony.UnpatchAll(HarmonyId);
                }
                catch
                {
                    // Best-effort unpatch during game shutdown.
                }

                _harmony = null;
            }

            lock (SyncRoot)
            {
                DisposeControllerUnsafe();
                _activeRuntime = null;
            }
        }

        internal static void AttachScreen(GauntletCharacterDeveloperScreen screen)
        {
            if (screen == null)
            {
                return;
            }

            CharacterDeveloperController controllerToAttach;
            lock (SyncRoot)
            {
                if (_activeRuntime == null)
                {
                    return;
                }

                DisposeControllerUnsafe();
                controllerToAttach = new CharacterDeveloperController(screen, _activeRuntime);
                _activeController = controllerToAttach;
            }

            controllerToAttach.Attach();
        }

        internal static void DetachScreen(GauntletCharacterDeveloperScreen screen)
        {
            CharacterDeveloperController toDispose = null;
            lock (SyncRoot)
            {
                if (_activeController != null &&
                    (screen == null || ReferenceEquals(_activeController.Screen, screen)))
                {
                    toDispose = _activeController;
                    _activeController = null;
                }
            }

            toDispose?.Dispose();
        }

        internal static CharacterDeveloperController GetController(GauntletCharacterDeveloperScreen screen)
        {
            lock (SyncRoot)
            {
                if (_activeController != null &&
                    (screen == null || ReferenceEquals(_activeController.Screen, screen)))
                {
                    return _activeController;
                }

                return null;
            }
        }

        private static void DisposeControllerUnsafe()
        {
            CharacterDeveloperController existing = _activeController;
            _activeController = null;
            existing?.Dispose();
        }
    }
}

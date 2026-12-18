using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using Kolkata.UI;
using System;
using System.Collections;
using System.IO;
using System.Reflection;
using UnityEngine;
using UnityEngine.UIElements;

namespace Crossplay
{
    [BepInPlugin("mods.swyf.crossplay", "Crossplay", "2.0.1")]
    public sealed partial class Plugin : BaseUnityPlugin
    {
        internal const string AppId = "crossplay";
        private const string PrivateRoot = "crossplay-content";
        private static readonly Type Controller = typeof(KolkataOsController);
        private static readonly Assembly Game = Controller.Assembly;
        private static Harmony patches;
        private static ConfigEntry<bool> installed;
        private static FieldInfo definitions, runtimeDef, runtimeHost, autoSize, defId, openCallback;
        private static MethodInfo normalize, refresh, playback;
        private static Type definitionType;
        private static Viewer viewer;
        private static int blockThrough = -1;
        internal static ManualLogSource Log;
        internal static string Folder;

        private void Awake()
        {
            Log = Logger;
            Folder = Path.GetDirectoryName(Info.Location);
            Language.Init(Config);
            installed = Config.Bind("Crossplay", "Installed", false, "Descargado desde Scamazon en este PC.");
            patches = new Harmony(Info.Metadata.GUID);
            try
            {
                var store = Game.GetType("Kolkata.UI.KolkataOsScamazonApp", true);
                var runtime = Game.GetType("Kolkata.UI.KolkataOsAppRuntime", true);
                definitionType = Game.GetType("Kolkata.UI.KolkataOsAppDefinition", true);
                definitions = Field(Controller, "m_appDefinitions");
                runtimeDef = Field(runtime, "Definition");
                runtimeHost = Field(runtime, "WindowContent");
                autoSize = Field(runtime, "NeedsAutoSize");
                defId = Field(definitionType, "id");
                openCallback = Field(store, "m_openAppById");
                normalize = Method(Controller, "NormalizeDefinition");
                refresh = Method(Controller, "RefreshApplicationAccessRuntimes");
                playback = Method(Controller, "get_IsPlayback");

                // Install both privacy guards first. Fail closed on incompatible game builds.
                Hook(Game.GetType("KolkataGameViewCapture", true), "CopyTextureWithoutFlip", nameof(GuardVideo), true);
                Hook(Controller, "CapturePlaybackControls", nameof(GuardControls), true);
                Hook(Controller, "CreateWindow", nameof(AfterWindow));
                Hook(store, "BuildContent", nameof(AfterStore));
                Hook(Controller, "BuildDesktop", nameof(AfterDesktop));
                SetupAudio();
                Log.LogInfo("Crossplay listo. Scamazon y filtros de privacidad activos.");
            }
            catch (Exception ex)
            {
                patches.UnpatchSelf();
                Log.LogError("Crossplay desactivado. No se pudo integrar con esta versión del juego. " + ex);
            }
        }

        private static FieldInfo Field(Type t, string name) =>
            AccessTools.Field(t, name) ?? throw new MissingFieldException(t.FullName, name);
        private static MethodInfo Method(Type t, string name) =>
            AccessTools.DeclaredMethod(t, name) ?? throw new MissingMethodException(t.FullName, name);
        private static void Hook(Type t, string name, string handler, bool prefix = false)
        {
            var patch = new HarmonyMethod(Method(typeof(Plugin), handler));
            patches.Patch(Method(t, name), prefix ? patch : null, prefix ? null : patch);
        }

        // Kolkata's local WebRTC and WebM paths both use this copy. Never alter the player's display.
        private static void GuardVideo(ref Texture __0)
        {
            if (viewer?.Visible == true || (blockThrough >= 0 && Time.frameCount <= blockThrough))
                __0 = viewer?.SharedTexture ?? Texture2D.blackTexture;
        }

        private static void GuardControls(ref VisualElement __0)
        {
            if (__0 != null && __0.name == PrivateRoot) __0 = null;
        }

        private static void AfterDesktop(KolkataOsController __instance)
        {
            try
            {
                if (installed.Value && !(bool)playback.Invoke(__instance, null))
                    Register(__instance);
            }
            catch (Exception ex) { Log.LogError("No se pudo añadir el acceso directo. " + ex); }
        }

        // Register after the game's initial folder layout. No product, currency or server request is involved.
        private static void Register(KolkataOsController controller)
        {
            var list = (IList)definitions.GetValue(controller);
            foreach (var existing in list)
                if (existing != null && (string)defId.GetValue(existing) == AppId) return;

            var def = Activator.CreateInstance(definitionType, true);
            void Set(string name, object value) => Field(definitionType, name).SetValue(def, value);
            Set("id", AppId);
            Set("contentType", AppId);
            Set("title", "Crossplay");
            Set("iconSvg", Path.Combine(Folder, "Crossplay.svg"));
            Set("accentColor", "#183554");
            Set("showOnDesktop", true);
            Set("desktopOrder", 65);
            Set("initialState", "closed");
            Set("windowLeft", 196f);
            Set("windowTop", 94f);
            Set("windowWidth", 880f);
            Set("windowHeight", 574f);
            Set("minWindowWidth", 620f);
            Set("minWindowHeight", 305f);
            normalize.Invoke(controller, new[] { def });
            list.Add(def);
            try { refresh.Invoke(controller, null); }
            catch { list.Remove(def); throw; }
        }

        private static void AfterStore(object __instance, object __0)
        {
            try
            {
                var open = (Action<string>)openCallback.GetValue(__instance);
                var controller = open?.Target as KolkataOsController;
                if (controller == null || (bool)playback.Invoke(controller, null)) return;
                var host = (VisualElement)runtimeHost.GetValue(__0);
                var catalog = host.Q<ScrollView>(null, "scamazon__catalog");
                if (catalog == null || catalog.Q("crossplay-download") != null) return;
                Action download = () =>
                {
                    if (controller == null) return;
                    Register(controller);
                    installed.Value = true;
                    open(AppId);
                };
                catalog.Insert(0, Ui.StoreItem(installed.Value, download));
                Log.LogDebug("Crossplay disponible en Scamazon.");
            }
            catch (Exception ex) { Log.LogError("No se pudo crear la oferta de Scamazon. " + ex); }
        }

        private static void AfterWindow(KolkataOsController __instance, object __0)
        {
            try
            {
                if ((string)defId.GetValue(runtimeDef.GetValue(__0)) != AppId) return;
                var host = (VisualElement)runtimeHost.GetValue(__0);
                host.name = PrivateRoot;
                host.Clear();
                autoSize.SetValue(__0, false);
                StopViewer();
                viewer = new Viewer(__instance, host);
                Log.LogInfo("Ventana de Crossplay creada.");
            }
            catch (Exception ex) { Log.LogError("No se pudo crear la ventana. " + ex); }
        }

        private void Update()
        {
            try { UpdateAudio(); }
            catch (Exception e) { Log.LogWarning(e.Message); }
            if (viewer == null) return;
            try
            {
                if (viewer.Visible) blockThrough = Time.frameCount + 3;
                viewer.Tick();
            }
            catch (Exception ex)
            {
                StopViewer();
                Log.LogError("Crossplay detenido. " + ex);
            }
        }

        private static void StopViewer()
        {
            var old = viewer;
            if (old?.Visible == true) blockThrough = Time.frameCount + 3;
            old?.Hide();
            viewer = null;
        }

        private void OnApplicationQuit() => StopViewer();
        private void OnDestroy()
        {
            StopViewer();
            ClearAudio();
            patches?.UnpatchSelf();
        }
    }
}


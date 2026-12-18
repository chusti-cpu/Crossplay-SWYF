using static Crossplay.Language;
using System;
using System.IO;
using Kolkata.UI;
using UnityEngine;
using UnityEngine.UIElements;
using static Crossplay.Ui;

namespace Crossplay
{
    internal sealed class Viewer
    {
        private readonly KolkataOsController controller;
        private readonly VisualElement host;
        private WindowSource target;
        private WindowCapture capture;
        private Texture2D texture;
        private Image screen;
        private VideoCrop crop;
        private Label status, message;
        private bool allWindows, sharing, confirming;
        private VisualElement bar;
        private Label mode;
        private Rect region;
        private string title;
        private RenderTexture output;
        private float lastVideo;
        internal Texture SharedTexture => sharing ? output : null;

        private void Private()
        {
            sharing = confirming = false;
            capture?.StopSound();
            if (output != null) UnityEngine.Object.Destroy(output);
            output = null;
            if (bar != null) RefreshBar();
        }

        private void RefreshBar()
        {
            bar.Clear();
            mode = Stretch(Text(sharing ? T("Compartiendo con la sala", "Sharing with the lobby") : T("Privado", "Private"), 14, sharing ? Alert : Mint, true));
            mode.style.whiteSpace = WhiteSpace.Normal;
            mode.style.flexBasis = 0;
            bar.Add(mode);
            if (confirming)
            {
                mode.text = T("La sala verá el recorte y oirá todo ", "The lobby will see the crop and hear all audio from ") + target.Program + T(", incluso otras pestañas.", ", including other tabs.");
                bar.Add(ActionButton(T("Cancelar", "Cancel"), Private));
                bar.Add(ActionButton(T("Emitir", "Go live"), () =>
                {
                    if (!confirming || !ValidFrame()) { Private(); return; }
                    confirming = false;
                    sharing = true;
                    RefreshBar();
                }, true));
            }
            else if (sharing) bar.Add(ActionButton(T("Dejar de compartir", "Stop sharing"), Private, true));
            else bar.Add(ActionButton(T("Compartir", "Share"), () =>
            {
                if (texture == null || crop.Selecting || capture.Status != 1) return;
                if (screen.uv == new Rect(0,0,1,1)) { mode.text = T("Primero pulsa Recortar y marca el vídeo.", "Choose Crop and frame the video first."); return; }
                region = screen.uv;
                title = target.CurrentTitle();
                if (title.Length == 0) return;
                confirming = true;
                RefreshBar();
            }));
        }

        private bool ValidFrame() => capture.Status == 1 && !crop.Selecting && screen.uv == region &&
            target.Exists && !target.Minimized && target.CurrentTitle() == title &&
            Time.realtimeSinceStartup - lastVideo < 1;

        private void Publish()
        {
            bool first = output == null;
            if (first) output = new RenderTexture(1280, 720, 0);
            var active = RenderTexture.active;
            try { Graphics.Blit(texture, output, region.size, region.position); }
            finally { RenderTexture.active = active; }
            if (first) capture.StartSound();
        }
        private float startTime, nextCheck;
        internal bool Visible { get; private set; }

        internal Viewer(KolkataOsController controller, VisualElement host)
        {
            this.controller = controller;
            this.host = host;
            host.AddToClassList("kolkata-unlocalized");
            Pad(host, 0, 0);
            host.style.flexGrow = 1;
            host.style.overflow = Overflow.Hidden;
            host.style.backgroundColor = Ink;
            host.RegisterCallback<DetachFromPanelEvent>(_ => Hide());
        }

        internal void Tick()
        {
            var os = KolkataOsSingleton.Instance;
            if (controller == null || !controller.isActiveAndEnabled || host.panel == null ||
                !controller.IsAppOpen(Plugin.AppId) || os == null || os.Controller != controller || !os.IsVisible)
            {
                if (Visible) Hide();
                return;
            }

            if (!Visible)
            {
                Visible = true;
                allWindows = false;
                SelectWindow();
            }
            if (capture == null) return;
            try { Pump(); }
            catch (Exception ex)
            {
                Plugin.Log.LogWarning("Captura interrumpida. " + ex.GetType().Name);
                SelectWindow(T("Se interrumpió la captura. Vuelve a elegir la ventana.", "Capture stopped. Select the window again."));
            }
        }

        internal void Hide()
        {
            Release();
            host.Clear();
            Visible = false;
        }

        private void Release()
        {
            bar = null;
            Private();
            crop?.Pause();
            crop = null;
            capture?.Dispose();
            capture = null;
            target = null;
            if (screen != null) screen.image = null;
            screen = null;
            if (texture != null) UnityEngine.Object.Destroy(texture);
            texture = null;
            message = status = null;
        }

        private void SelectWindow(string error = null)
        {
            Release();
            host.Clear();
            var header = Row(Panel, 58, 18);
            header.Add(Stretch(Text(T("Elegir ventana", "Choose a window"), 20, Color.white, true)));
            header.Add(ActionButton(allWindows ? T("Navegadores", "Browsers") : T("Ver todas", "Show all"), () =>
            {
                allWindows = !allWindows;
                SelectWindow();
            }));
            header.Add(ActionButton(T("Actualizar", "Refresh"), () => SelectWindow()));
            host.Add(header);

            var scroll = new ScrollView(ScrollViewMode.Vertical);
            scroll.style.flexGrow = 1;
            scroll.style.flexShrink = 1;
            scroll.horizontalScrollerVisibility = ScrollerVisibility.Hidden;
            Pad(scroll.contentContainer, 18, 12);
            host.Add(scroll);
            void Hint(string text, Color color, int size = 15)
            {
                var info = Text(text, size, color);
                info.style.whiteSpace = WhiteSpace.Normal;
                info.style.marginBottom = 10;
                info.style.flexShrink = 0;
                scroll.Add(info);
            }
            if (error != null) Hint(error, Alert);
            Hint(T("Deja YouTube en una ventana aparte, sin minimizar. Vuelve con Alt+Tab y pulsa Ver. Usa Recortar para enmarcar el vídeo.", "Keep YouTube open in a separate window without minimizing it. Alt+Tab back, select Watch, then Crop to frame the video."), Muted);
            var windows = WindowSource.List(allWindows);
            if (windows.Count == 0)
            {
                Hint(T("No hay ventanas disponibles", "No windows available"), Color.white, 19);
                Hint(T("Abre YouTube en el navegador, deja la pestaña activa y pulsa Actualizar. También puedes pulsar Ver todas para elegir otra aplicación.", "Leave YouTube in the active tab and select Refresh. Select Show all to choose another app."), Muted);
            }

            foreach (var window in windows)
            {
                var item = Row(Panel, 68, 14);
                Round(item, 8);
                item.style.marginBottom = 8;
                var details = new VisualElement();
                details.style.flexGrow = 1;
                details.style.flexShrink = 1;
                details.style.minWidth = 0;
                var kind = window.YouTube ? "YouTube  ·  " + window.Program : window.Program;
                details.Add(Text(window.Minimized ? kind + T("  ·  Minimizada", "  ·  Minimized") : kind, 13, window.Minimized ? Alert : Mint, true));
                details.Add(Text(window.Title, 16, Color.white));
                item.Add(details);
                var play = ActionButton(T("Ver", "Watch"), () => Start(window), true);
                play.style.minWidth = 68;
                item.Add(play);
                scroll.Add(item);
            }
            var footer = Row(Panel, 48, 18);
            footer.Add(Stretch(Text(T("Privado hasta que pulses Compartir y confirmes.", "Private until you select Share and confirm."), 13, Muted)));
            footer.Add(ActionButton(T("English", "Español (España)"), () =>
            {
                Language.Toggle();
                SelectWindow();
            }));
            host.Add(footer);
        }

        private void Start(WindowSource source)
        {
            if (!Visible || capture != null) return;
            if (!source.Exists) { SelectWindow(T("Esa ventana se ha cerrado.", "That window has closed.")); return; }
            if (source.Minimized) { SelectWindow(T("Restaura la ventana de Windows y vuelve con Alt+Tab sin minimizarla.", "Restore the window and Alt+Tab back without minimizing it.")); return; }
            try
            {
                target = source;
                capture = new WindowCapture(Path.Combine(Plugin.Folder, "Crossplay.Capture.exe"), source);
                startTime = nextCheck = Time.realtimeSinceStartup;
                host.Clear();
                var stage = new VisualElement();
                stage.style.backgroundColor = Color.black;
                stage.style.flexGrow = 1;
                stage.style.minHeight = 0;
                stage.style.overflow = Overflow.Hidden;
                stage.style.justifyContent = Justify.Center;
                stage.style.alignItems = Align.Center;
                screen = new Image { scaleMode = ScaleMode.ScaleToFit, pickingMode = PickingMode.Ignore };
                screen.style.position = Position.Absolute;
                screen.style.left = screen.style.right = screen.style.top = screen.style.bottom = 0;
                stage.Add(screen);
                message = Text(T("Conectando con Windows…", "Connecting to Windows…"), 16, Color.white);
                message.style.whiteSpace = WhiteSpace.Normal;
                message.style.unityTextAlign = TextAnchor.MiddleCenter;
                Pad(message, 22, 10);
                stage.Add(message);
                host.Add(stage);
                var controls = Row(Panel, 46, 10);
                status = Stretch(Text(T("Conectando", "Connecting"), 14, Mint, true));
                controls.Add(status);
                crop = new VideoCrop(stage, screen, controls);
                controls.Add(ActionButton(T("Detener", "Stop"), () => SelectWindow(), true));
                host.Add(controls);
                bar = Row(Panel, 64, 10);
                host.Add(bar);
                RefreshBar();
            }
            catch (Exception ex)
            {
                Plugin.Log.LogWarning("Error al iniciar el capturador. " + ex.GetType().Name);
                SelectWindow(T("No se pudo iniciar Crossplay.Capture.exe. Comprueba la instalación.", "Could not start Crossplay.Capture.exe. Check your installation."));
            }
        }

        private void Pump()
        {
            float now = Time.realtimeSinceStartup;
            int state = capture.Status;
            if (state < 0 || now >= nextCheck)
            {
                nextCheck = now + 0.5f;
                if (state == -1 || !target.Exists)
                {
                    SelectWindow(T("Se ha cerrado la ventana de Windows.", "The selected window has closed."));
                    return;
                }
                if (state < 0 || capture.Exited || (state == 0 && now - startTime > 12))
                {
                    SelectWindow(T("Windows no pudo capturar esa ventana. Prueba con otra o comprueba los permisos de captura.", "Windows could not capture that window. Try another one or check capture permissions."));
                    return;
                }
            }
            if ((sharing || confirming) && !ValidFrame()) Private();
            if (sharing && output != null)
            {
                Plugin.SendAudio(capture);
                if (capture.SoundFailed) mode.text = T("Compartiendo sin audio", "Sharing without audio");
            }
            if (state == 2)
            {
                crop.Pause();
                screen.style.display = DisplayStyle.None;
                status.text = T("En pausa", "Paused");
                message.text = T("Restaura la ventana del PC y vuelve con Alt+Tab.", "Restore the window on your PC and Alt+Tab back.");
                message.style.display = DisplayStyle.Flex;
                return;
            }
            if (state != 1) return;
            var bytes = capture.ReadFrame(out int w, out int h);
            if (bytes == null) return;
            if (texture == null || texture.width != w || texture.height != h)
            {
                if (sharing || confirming) Private();
                if (texture != null) UnityEngine.Object.Destroy(texture);
                texture = new Texture2D(w, h, TextureFormat.BGRA32, false)
                {
                    name = "Crossplay", hideFlags = HideFlags.HideAndDontSave,
                    filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp
                };
                screen.image = texture;
            }
            texture.LoadRawTextureData(bytes);
            texture.Apply(false, false);
            lastVideo = now;
            if (sharing) Publish();
            screen.MarkDirtyRepaint();
            if (message.style.display != DisplayStyle.None)
            {
                message.style.display = DisplayStyle.None;
                screen.style.display = DisplayStyle.Flex;
                status.text = target.YouTube ? "YouTube" : T("En directo", "Live");
            }
        }
    }
}

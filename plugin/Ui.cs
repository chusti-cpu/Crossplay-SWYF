using static Crossplay.Language;
using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace Crossplay
{
    internal static class Ui
    {
        internal static readonly Color Ink = new Color32(14, 23, 38, 255);
        internal static readonly Color Panel = new Color32(26, 40, 61, 255);
        internal static readonly Color Soft = new Color32(48, 65, 87, 255);
        internal static readonly Color Mint = new Color32(93, 235, 200, 255);
        internal static readonly Color Muted = new Color32(185, 204, 223, 255);
        internal static readonly Color Alert = new Color32(255, 195, 122, 255);

        internal static void Pad(VisualElement item, int x, int y)
        {
            var s = item.style;
            s.paddingLeft = s.paddingRight = x;
            s.paddingTop = s.paddingBottom = y;
        }

        internal static void Round(VisualElement item, int radius)
        {
            var s = item.style;
            s.borderTopLeftRadius = s.borderTopRightRadius = s.borderBottomLeftRadius = s.borderBottomRightRadius = radius;
        }

        internal static VisualElement Row(Color color, int height, int inset = 12)
        {
            var el = new VisualElement();
            el.style.flexDirection = FlexDirection.Row;
            el.style.alignItems = Align.Center;
            el.style.backgroundColor = color;
            el.style.height = height;
            el.style.flexShrink = 0;
            Pad(el, inset, 0);
            return el;
        }

        internal static Label Text(string text, int size, Color color, bool bold = false)
        {
            var label = new Label(text) { pickingMode = PickingMode.Ignore, enableRichText = false };
            var s = label.style;
            s.fontSize = size;
            s.color = color;
            s.whiteSpace = WhiteSpace.NoWrap;
            s.unityTextAlign = TextAnchor.MiddleLeft;
            s.overflow = Overflow.Hidden;
            s.textOverflow = TextOverflow.Ellipsis;
            s.flexShrink = 1;
            s.marginLeft = s.marginRight = s.marginTop = s.marginBottom = 0;
            if (bold) s.unityFontStyleAndWeight = FontStyle.Bold;
            Pad(label, 0, 0);
            return label;
        }

        internal static Label Stretch(Label label)
        {
            label.style.flexGrow = 1;
            label.style.minWidth = 0;
            return label;
        }

        internal static Button ActionButton(string caption, Action clicked, bool primary = false)
        {
            var b = new Button(clicked) { text = caption, focusable = false, enableRichText = false };
            var s = b.style;
            var fill = primary ? Mint : Soft;
            s.backgroundColor = fill;
            s.backgroundImage = StyleKeyword.None;
            s.color = primary ? Ink : Color.white;
            s.borderTopWidth = s.borderBottomWidth = s.borderLeftWidth = s.borderRightWidth = 0;
            s.fontSize = 14;
            s.unityFontStyleAndWeight = FontStyle.Bold;
            s.unityTextAlign = TextAnchor.MiddleCenter;
            s.height = 32;
            s.flexShrink = 0;
            s.marginLeft = 7;
            s.marginRight = s.marginTop = s.marginBottom = 0;
            Round(b, 6);
            Pad(b, 12, 0);
            b.RegisterCallback<PointerEnterEvent>(_ => s.backgroundColor = Color.Lerp(fill, Color.white, 0.18f));
            b.RegisterCallback<PointerLeaveEvent>(_ => s.backgroundColor = fill);
            return b;
        }

        internal static VisualElement StoreItem(bool installed, Action download)
        {
            var row = Row(Ink, 74, 16);
            row.name = "crossplay-download";
            row.AddToClassList("kolkata-unlocalized");
            row.style.marginBottom = 10;
            row.style.marginTop = 4;
            Round(row, 8);
            var icon = Row(Mint, 40, 0);
            icon.style.width = 44;
            icon.style.marginRight = 14;
            icon.style.justifyContent = Justify.Center;
            Round(icon, 8);
            icon.Add(Text("PC", 17, Ink, true));
            row.Add(icon);
            var details = new VisualElement();
            details.style.flexGrow = 1;
            details.style.flexShrink = 1;
            details.style.minWidth = 0;
            details.Add(Text("Crossplay", 20, Color.white, true));
            var subtitle = Text("", 14, Muted);
            details.Add(subtitle);
            row.Add(details);
            Button button = null;
            button = ActionButton(installed ? T("Abrir", "Open") : T("Descargar gratis", "Download for free"), () =>
            {
                try
                {
                    download();
                    installed = true;
                    button.text = T("Abrir", "Open");
                }
                catch (Exception ex)
                {
                    Plugin.Log.LogError("No se pudo abrir Crossplay. " + ex);
                    button.text = T("Reintentar", "Retry");
                }
            }, true);
            button.name = "crossplay-install";
            row.Add(button);
            void RefreshLanguage()
            {
                subtitle.text = T("YouTube y ventanas de tu PC  ·  Día 1", "YouTube and PC windows  ·  Day 1");
                button.text = installed ? T("Abrir", "Open") : T("Descargar gratis", "Download for free");
            }
            row.RegisterCallback<AttachToPanelEvent>(_ => { Language.Changed += RefreshLanguage; RefreshLanguage(); });
            row.RegisterCallback<DetachFromPanelEvent>(_ => Language.Changed -= RefreshLanguage);
            return row;
        }
    }
}
